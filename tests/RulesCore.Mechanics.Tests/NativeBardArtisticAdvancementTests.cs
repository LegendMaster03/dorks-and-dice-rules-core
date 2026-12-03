using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardArtisticAdvancementTests
{
    private const string Cooking = "artistic-expression.bard.cooking";
    private const string Singing = "artistic-expression.bard.singing";
    private const string Fusion = "artistic-technique.bard.fusion-cuisine";
    private const string Chef = "artistic-technique.bard.chef-de-cuisine";
    private const string Suggestion = "artistic-technique.bard.suggestion";

    private static NativeCatalogSnapshot Catalog()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "bard-artistic-expressions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Native Bard rules unavailable.");
    }

    private static NativeBardArtisticAdvancementState Step(NativeCatalogSnapshot catalog,
        NativeBardArtisticAdvancementState state, int level, int? training, bool? skill = null,
        string? technique = null, string? specialization = null)
    {
        var result = NativeBardArtisticAdvancement.Advance(catalog, state, state.Revision,
            level, training, skill, technique, specialization);
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeBardArtisticAdvancementState>(result.State);
    }

    [Fact]
    public void SkippedGrantStaysSkippedAndEarnedTrainingUsesExistingReducer()
    {
        var catalog = Catalog();
        var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Cooking)!;
        state = Step(catalog, state, 1, 1); // Independent level already meets cap.
        Assert.Equal(0, state.Levels[0].CompetencyIncrement);
        state = Step(catalog, state, 2, 1);
        state = Step(catalog, state, 3, 1, specialization: NativeBardCookingSpecializations.SlowCookingId);
        state = Step(catalog, state, 4, 1);
        state = Step(catalog, state, 5, 2);
        state = Step(catalog, state, 6, 2);
        for (int level = 7; level <= 14; level++)
            state = Step(catalog, state, level, level >= 8 ? 6 : 2,
                technique: level == 10 ? Fusion : level == 14 ? Chef : null);
        var training = NativeBardArtisticAdvancement.ProjectTraining(catalog, state);
        Assert.Equal("resolved", training.Status);
        var grant = Assert.Single(training.CompetencyGrants);
        Assert.Equal("bard:artistic-training:4", grant.OccurrenceId);
        Assert.Equal("competency.cooking", grant.CompetencyId);
        Assert.False(grant.Proficient);
        var existing = new NativeCompetencyTrainingGrant("background.example", "background:training", "competency.cooking", Ranks: 1);
        var combined = NativeCompetencyTraining.CombineValidated(catalog, [existing, grant]);
        Assert.Equal("resolved", combined.Status);
        Assert.Equal(2, combined.Training["competency.cooking"].Ranks);
        Assert.Equal(new[] { Fusion, Chef }, training.TechniqueIds);
        Assert.Equal(0, state.Levels[0].CompetencyIncrement);
        Assert.Equal(14L, state.Revision);
    }

    [Fact]
    public void RevisionAndMilestonePreventReplayAndUnsupportedTechniqueGrants()
    {
        var catalog = Catalog();
        var initial = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Cooking)!;
        var one = Step(catalog, initial, 1, 0);
        Assert.Empty(initial.Levels);
        Assert.Equal("stale-revision", NativeBardArtisticAdvancement.Advance(catalog, one, 0, 2, 1, null).Status);
        Assert.Equal("invalid-level", NativeBardArtisticAdvancement.Advance(catalog, one, 1, 1, 1, null).Status);
        Assert.Equal("invalid-technique", NativeBardArtisticAdvancement.Advance(catalog, one, 1, 2, 1, null, Fusion).Status);
        var two = Step(catalog, one, 2, 1);
        Assert.Equal("choice-required", NativeBardArtisticAdvancement.Advance(catalog, two, 2, 3, 1, null).Status);
        Assert.Equal("resolved", NativeBardArtisticAdvancement.Advance(catalog, two, 2, 3, 1, null,
            selectedSpecializationId: NativeBardCookingSpecializations.SlowCookingId).Status);
        Assert.Equal("invalid-technique", NativeBardArtisticAdvancement.Advance(catalog, two, 2, 3, 1, null, Chef, NativeBardCookingSpecializations.SlowCookingId).Status);
        var forged = one with { Levels = [one.Levels[0] with { CompetencyIncrement = 0 }] };
        Assert.Equal("invalid", NativeBardArtisticAdvancement.ProjectTraining(catalog, forged).Status);
    }

    [Fact]
    public void SingingSuppliesOneExistingSkillGrantAndNoCompetencyLevels()
    {
        var catalog = Catalog();
        var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Singing)!;
        state = Step(catalog, state, 1, null, false);
        state = Step(catalog, state, 2, null, true);
        var preview = NativeBardArtisticAdvancement.Advance(catalog, state, state.Revision, 3, null, true);
        Assert.Equal("choice-required", preview.Status);
        Assert.Equal(3, preview.SpecializationOptions!.Count);
        for (int level = 3; level <= 10; level++)
            state = Step(catalog, state, level, null, true, level == 10 ? Suggestion : null,
                level == 3 ? NativeBardSingingSpecializations.ChantingId : null);
        var training = NativeBardArtisticAdvancement.ProjectTraining(catalog, state);
        Assert.Equal("resolved", training.Status);
        Assert.Empty(training.CompetencyGrants);
        Assert.Equal("skill.perform-sing", Assert.Single(training.SkillGrants).SkillId);
        Assert.Equal(Suggestion, Assert.Single(training.TechniqueIds));
        Assert.Equal(NativeBardSingingSpecializations.ChantingId, training.SpecializationId);
    }
}
