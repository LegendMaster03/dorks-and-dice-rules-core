using System.Text.Json.Nodes;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardCharacterBindingTests
{
    private const string Cooking = "artistic-expression.bard.cooking";
    private const string Singing = "artistic-expression.bard.singing";
    private const string Fusion = "artistic-technique.bard.fusion-cuisine";
    private const string Suggestion = "artistic-technique.bard.suggestion";
    private const string Choice = "advancement.class.bard.artistic-expression";

    private sealed class Authority(bool allowed) : INativeBardCharacterAuthority
    {
        public bool Authorizes(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic) => allowed && characterId == "character";
        public bool AuthorizesExpertise(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic,
            IReadOnlyDictionary<string, string> selections) => allowed && characterId == "character";
    }

    private static string NativeRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native");
            if (File.Exists(Path.Combine(path, "classes", "base", "bard", "bard.json"))) return path;
        }
        throw new InvalidOperationException("Bard profile unavailable.");
    }

    private static void WithCatalog(bool enabled, Action<NativeCatalogSnapshot> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "bard-binding-" + Guid.NewGuid().ToString("N"));
        try
        {
            var native = Path.Combine(root, "first-party-001", "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(root, "first-party-001", "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            var source = NativeRoot();
            var profile = JsonNode.Parse(File.ReadAllText(Path.Combine(source,
                "classes", "base", "bard", "bard.json")))!.AsObject();
            profile["selectable"] = enabled;
            File.WriteAllText(Path.Combine(native, "bard.json"), profile.ToJsonString());
            foreach (var path in new[] { "features/classes/bard/features.json",
                "rules/bard-artistic-expressions.json", "competencies.json", "skills.json" })
                File.Copy(Path.Combine(source, path), Path.Combine(native, Path.GetFileName(path)));
            test(NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static NativeCharacterRequest Request(NativeCatalogSnapshot catalog, int level) => new(
        catalog.RulesetId, catalog.Fingerprint,
        new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12,
            ["constitution"] = 14, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 },
        [new("class.bard", level, "bard")],
        Skills: new Dictionary<string, NativeSkillTraining>(),
        Competencies: new Dictionary<string, NativeSkillTraining>());

    private static NativeBardArtisticAdvancementState History(NativeCatalogSnapshot catalog, bool singing)
    {
        var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", singing ? Singing : Cooking)!;
        for (var level = 1; level <= 3; level++)
        {
            var next = NativeBardArtisticAdvancement.Advance(catalog, state, state.Revision, level,
                singing ? null : 1, singing ? level > 1 : null,
                level == 3 ? (singing ? Suggestion : Fusion) : null);
            Assert.Equal("resolved", next.Status);
            state = Assert.IsType<NativeBardArtisticAdvancementState>(next.State);
        }
        return state;
    }

    [Fact]
    public void VerifiedTrainingComposerCombinesBardWithExistingSourcesWithoutReprojectableFalseBaseline() =>
        WithCatalog(true, catalog =>
        {
            var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Cooking)!;
            state = NativeBardArtisticAdvancement.Advance(catalog, state, 0, 1, 0, null).State!;
            var request = Request(catalog, 1);
            // Equipment is not used by the training reducer.
            var life = new NativeLifeExperienceEarnedProjection([], [], null!, [], [], []);
            var verified = new NativeVerifiedBardTraining("character", state, new Authority(true));
            var result = NativeCharacterTrainingComposer.Compose(catalog, request, life,
                [new("fixture.background", "background:skill", "skill.arcana")], [],
                new Dictionary<string, string>(), new Dictionary<string, string>(),
                NativeCompetencyDuplicateProficiencyPolicy.AddRank, bard: verified);
            Assert.Equal("resolved", result.Status);
            Assert.Equal(Cooking, result.Bard!.ExpressionId);
            Assert.Equal(1, result.Projection!.Values["competency.cooking.level"].Value);
            Assert.Equal(1, result.Projection.Values["skill.arcana.proficient"].Value);
            Assert.DoesNotContain(Choice, result.Projection.RequiredChoices);
            Assert.Null(result.ComposedPrimary);
            var rejected = NativeCharacterTrainingComposer.Compose(catalog, request, life,
                [], [new(Cooking, "fake", "competency.cooking", Ranks: 1)],
                new Dictionary<string, string>(), new Dictionary<string, string>(),
                NativeCompetencyDuplicateProficiencyPolicy.AddRank, bard: verified);
            Assert.Equal("invalid", rejected.Status);
        });

    [Fact]
    public void AlreadyProficientSingingAcquisitionDoesNotCreateADuplicateGrant() =>
        WithCatalog(true, catalog =>
        {
            var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Singing)!;
            state = NativeBardArtisticAdvancement.Advance(catalog, state, 0, 1, null, true).State!;
            var training = NativeBardArtisticAdvancement.ProjectTraining(catalog, state);
            Assert.Equal("resolved", training.Status);
            Assert.Empty(training.SkillGrants);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundHistoryUsesOrdinaryTrainingAndResolvesOnlyExpressionChoice(bool singing) =>
        WithCatalog(true, catalog =>
        {
            var history = History(catalog, singing);
            var request = Request(catalog, 3) with
            {
                Competencies = new Dictionary<string, NativeSkillTraining>
                    { ["competency.cooking"] = new(Ranks: 1) }
            };
            var unbound = new NativeCharacterProjector(catalog).Project(request);
            Assert.Contains(Choice, unbound.RequiredChoices);
            var result = NativeBardCharacterBinding.Project(catalog, "character", request, history, new Authority(true));
            Assert.Equal("resolved", result.Status);
            Assert.Equal(singing ? Singing : Cooking, result.ExpressionId);
            Assert.Equal(singing ? Suggestion : Fusion, Assert.Single(result.TechniqueIds));
            var character = Assert.IsType<NativeCharacterProjection>(result.Character);
            Assert.DoesNotContain(Choice, character.RequiredChoices);
            Assert.Contains(result.TechniqueIds[0], character.FeatureIds);
            Assert.Contains(result.ExpressionId!, character.FeatureIds);
            Assert.Contains(character.GrantedFeatures!, f => f.Id == result.TechniqueIds[0] && f.AcquisitionLevel == 3);
            Assert.Contains(character.ActionProjection!.Actions, a => a.SourceConceptKey == result.ExpressionId);
            Assert.DoesNotContain(character.ActionProjection.Actions, a =>
                a.SourceConceptKey == (singing ? Cooking : Singing));
            Assert.All(character.ActionProjection.Actions, a => Assert.Equal("partial", a.State));
            // Cooking already met the cap at acquisition; the skipped grant stays skipped.
            Assert.Equal(1, character.Values["competency.cooking.level"].Value);
            if (singing)
            {
                Assert.Equal(1, character.Values["skill.perform-sing.proficient"].Value);
                var pool = Assert.Single(character.Resources.Where(r => r.Id == NativeBardSinging.ResourceId));
                Assert.Equal(3, pool.Maximum);
                Assert.Equal("long-rest", pool.Recovery);
                Assert.Null(pool.Current);
            }
            else Assert.DoesNotContain(character.Resources, r => r.Id == NativeBardSinging.ResourceId);
        });

    [Theory]
    [InlineData(1, false, false, true, 0)]
    [InlineData(3, false, false, true, 1)]
    [InlineData(3, true, false, true, 3)]
    [InlineData(3, true, true, true, 6)]
    [InlineData(3, false, false, false, 0)]
    public void ProficiencyContributionIsExclusive(int bonus, bool proficient, bool expertise,
        bool half, int expected) =>
        Assert.Equal(expected, NativeSkillProficiencyContribution.Evaluate(bonus, proficient, expertise, half));

    [Fact]
    public void ExpertiseAndJackOfAllTradesUseOneProficiencyContribution() =>
        WithCatalog(true, catalog =>
        {
            var history = History(catalog, false);
            var request = Request(catalog, 3) with
            {
                Skills = new Dictionary<string, NativeSkillTraining>
                {
                    ["skill.arcana"] = new(Proficient: true),
                    ["skill.appraise"] = new(Proficient: true),
                    ["skill.animal-handling"] = new(),
                    ["skill.balance"] = new(),
                    ["skill.tumble"] = new(),
                    ["skill.acrobatics"] = new()
                },
                Competencies = new Dictionary<string, NativeSkillTraining>
                {
                    ["competency.cooking"] = new(Ranks: 1, Ability: "wisdom")
                }
            };
            var selections = new Dictionary<string, string>
            {
                ["bard:expertise:2:1"] = "skill.arcana",
                ["bard:expertise:2:2"] = "skill.appraise"
            };
            var ordinary = new NativeCharacterProjector(catalog).Project(request);
            Assert.Equal(2, ordinary.ExpertiseChoices!.Count);
            Assert.All(ordinary.ExpertiseChoices, c => Assert.Equal("incomplete", c.Status));
            Assert.Equal(2, ordinary.Values["skill.arcana.total"].Value);
            var result = NativeBardCharacterBinding.Project(catalog, "character", request, history,
                new Authority(true), expertiseSelections: selections);
            var character = Assert.IsType<NativeCharacterProjection>(result.Character);
            Assert.All(character.ExpertiseChoices!, c => Assert.Equal("resolved", c.Status));
            Assert.Equal(4, character.Values["skill.arcana.total"].Value);
            Assert.Equal(4, character.Values["skill.arcana.proficiency-contribution"].Value);
            Assert.Equal(2, character.Values["skill.animal-handling.total"].Value);
            Assert.Equal(0, character.Values["skill.animal-handling.proficient"].Value);
            Assert.Equal(2, character.Values["skill.acrobatics.total"].Value);
            Assert.False(character.Values.ContainsKey("skill.acrobatics.proficiency-contribution"));
            Assert.Equal(2, character.Values["competency.cooking.total"].Value);

            selections["bard:expertise:2:2"] = "skill.arcana";
            var duplicate = NativeBardCharacterBinding.Project(catalog, "character", request, history,
                new Authority(true), expertiseSelections: selections).Character!;
            Assert.Contains(duplicate.ExpertiseChoices!, c => c.Status == "invalid");
            Assert.Equal(4, duplicate.Values["skill.arcana.total"].Value);

            selections["bard:expertise:2:2"] = "skill.animal-handling";
            var untrained = NativeBardCharacterBinding.Project(catalog, "character", request, history,
                new Authority(true), expertiseSelections: selections).Character!;
            Assert.Contains(untrained.ExpertiseChoices!, c => c.Status == "invalid");
            Assert.Equal(2, untrained.Values["skill.animal-handling.total"].Value);
        });

    [Fact]
    public void GatedClassDoesNotAcceptEvenAuthorizedHistory() =>
        WithCatalog(false, catalog =>
        {
            var result = NativeBardCharacterBinding.Project(catalog, "character", Request(catalog, 3),
                History(catalog, false), new Authority(true));
            Assert.Equal("class-not-selectable", Assert.Single(result.Issues).Code);
            Assert.Null(result.Character);
        });

    [Fact]
    public void RejectsUnauthorizedMismatchedAndAlreadyComposedHistory() =>
        WithCatalog(true, catalog =>
        {
            var history = History(catalog, false);
            var request = Request(catalog, 3);
            var authority = new Authority(true);
            Assert.Equal("bard-history-unauthorized", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request, history, new Authority(false)).Issues).Code);
            Assert.Equal("bard-occurrence-mismatch", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", Request(catalog, 2), history, authority).Issues).Code);
            Assert.Equal("bard-occurrence-mismatch", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request, history with { ClassOccurrenceId = "other" }, authority).Issues).Code);
            Assert.Equal("bard-training-already-composed", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request with { EarnedCompetencyTraining =
                    [new(Cooking, "bard:artistic-training:1", "competency.cooking", Ranks: 1)] },
                history, authority).Issues).Code);
            Assert.Equal("bard-history-invalid", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request, history with { Revision = 0 }, authority).Issues).Code);
        });
}
