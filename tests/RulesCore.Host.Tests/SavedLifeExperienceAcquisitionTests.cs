using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class SavedLifeExperienceAcquisitionTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("First-party native ruleset missing.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PersistedSourcesPreserveOccurrenceIdentityAndWithholdMissingContent(long originRevision)
    {
        var snapshot = Catalog();
        var proposal = new NativeLifeExperienceProposal("upbringing.elf.wood", "background.sage");
        var input = new NativeSavedLifeExperienceInput(proposal, Guid.NewGuid(), Guid.NewGuid());
        var result = NativeSavedLifeExperienceSources.Resolve(snapshot, input, acquisition: true);
        Assert.NotNull(result);
        Assert.Null(result.EarnedProjection);
        Assert.Contains(result.Issues, issue => issue.Code == "starting-item-unverified");
        var same = NativeSavedLifeExperienceSources.Resolve(snapshot, input, acquisition: true);
        Assert.Equal(result.CandidateGrants.Select(g => g.OccurrenceId), same!.CandidateGrants.Select(g => g.OccurrenceId));
        Assert.Contains(result.Sources, source => source.SourceId == "upbringing.elf.general");
        Assert.Null(NativeSavedLifeExperienceSources.Resolve(snapshot, input with { UpbringingSelectionId = Guid.Empty }, true));
        Assert.Null(NativeSavedLifeExperienceSources.Resolve(snapshot, input with { BackgroundSelectionId = null }, true));
        Assert.Null(NativeSavedLifeExperienceSources.Resolve(snapshot, input with { BackgroundSelectionId = input.UpbringingSelectionId }, true));
    }

    [Theory]
    [InlineData("background.sage", "skill.perception", "cooking", false, 5)]
    [InlineData("background.criminal", "skill.stealth", "thieves-tools", true, 3)]
    public void StreetRaisedPairPreservesNativeCandidateBenefitsAndWithholdsEarnedGrants(
        string backgroundId, string skill, string competency, bool duplicates, int itemCount)
    {
        var snapshot = Catalog();
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["upbringing.street-raised/street-raised-formative-skill"] = [skill],
            ["upbringing.street-raised/street-raised-community-competency"] = [competency],
            // These are proposed open language selections, not published or
            // independently verified language identities.
            ["upbringing.street-raised/street-raised-community-language"] = ["language.common"]
        };
        if (!duplicates) choices["background.sage/sage-learned-language"] = ["language.elvish"];
        var proposal = new NativeLifeExperienceProposal("upbringing.street-raised", backgroundId, choices);
        var resolver = new NativeLifeExperienceResolver(snapshot);
        var discovered = resolver.Resolve(proposal);
        foreach (var choice in discovered.Choices.Where(c => c.Kind == "equipment-type"))
            choices[choice.Key] = choice.OptionIds.Take(choice.Count).ToArray();
        discovered = resolver.Resolve(proposal);
        if (duplicates)
        {
            var duplicateSkill = Assert.Single(discovered.Choices, c => c.Kind == "duplicate-skill");
            var duplicateTool = Assert.Single(discovered.Choices, c => c.Kind == "duplicate-tool");
            Assert.DoesNotContain("skill.stealth", duplicateSkill.OptionIds);
            Assert.DoesNotContain("equipment.tool.thieves-tools", duplicateTool.OptionIds);
            choices[duplicateSkill.Key] = [duplicateSkill.OptionIds[0]];
            choices[duplicateTool.Key] = [duplicateTool.OptionIds[0]];
        }
        var input = new NativeSavedLifeExperienceInput(proposal, Guid.NewGuid(), Guid.NewGuid());
        var result = NativeSavedLifeExperienceSources.Resolve(snapshot, input, acquisition: true);
        Assert.NotNull(result);
        Assert.NotEqual("invalid", result.Status);
        Assert.Null(result.EarnedProjection);
        Assert.Equal(itemCount, result.StartingItems.Count);
        Assert.All(result.StartingItems, item => Assert.Null(item.VerifiedItemId));
        Assert.Contains(result.Issues, issue => issue.Code == "starting-item-unverified");
        Assert.Contains(result.Issues, issue => issue.Code == "language-choice-unverified");
        Assert.All(result.CandidateGrants, grant => Assert.StartsWith("life:", grant.OccurrenceId));
        Assert.All(result.CandidateGrants.Where(g => g.Kind == "skill-training"), g =>
        {
            Assert.True(g.Proficient == true);
            Assert.Null(g.Ranks);
        });
        if (duplicates)
        {
            Assert.Single(result.CandidateGrants.Where(g => g.Kind == "skill-training" && g.TargetId == "skill.stealth"));
            Assert.Single(result.CandidateGrants.Where(g => g.OriginalTargetId == "skill.stealth"));
            Assert.Single(result.EquipmentReplacements);
            Assert.Empty(result.CandidateGrants.Where(g => g.Kind == "competency-training"));
        }
        else
        {
            Assert.Contains(result.CandidateGrants, g => g.TargetId == "skill.arcana");
            Assert.Contains(result.CandidateGrants, g => g.TargetId == "skill.history");
            var grant = Assert.Single(result.CandidateGrants, g => g.Kind == "competency-training");
            Assert.Equal("competency.cooking", grant.TargetId);
            Assert.Null(grant.Proficient);
            Assert.Equal(1, grant.Ranks);
        }
    }

}
