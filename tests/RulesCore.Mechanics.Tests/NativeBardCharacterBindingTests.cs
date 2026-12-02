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
            Assert.DoesNotContain(result.TechniqueIds[0], character.FeatureIds);
            // Cooking already met the cap at acquisition; the skipped grant stays skipped.
            Assert.Equal(1, character.Values["competency.cooking.level"].Value);
            if (singing)
                Assert.Equal(1, character.Values["skill.perform-sing.proficient"].Value);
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
