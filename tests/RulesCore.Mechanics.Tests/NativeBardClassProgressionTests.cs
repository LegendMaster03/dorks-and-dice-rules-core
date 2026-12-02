using System.Text.Json.Nodes;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardClassProgressionTests
{
    private static string NativeRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var native = Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native");
            if (File.Exists(Path.Combine(native, "classes", "base", "bard", "bard.json")))
                return native;
        }
        throw new InvalidOperationException("Bard profile unavailable.");
    }

    private static NativeCharacterRequest Request(NativeCatalogSnapshot catalog, int level) => new(
        catalog.RulesetId, catalog.Fingerprint,
        new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12,
            ["constitution"] = 14, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 },
        level == 0 ? [] : [new("class.bard", level, "bard")]);

    [Fact]
    public void PublishedBardIsSelectableButArtisticAcquisitionRemainsMandatory()
    {
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Directory.GetParent(Directory.GetParent(NativeRoot())!.FullName)!.FullName, "first-party-001"));
        var eligibility = new NativeAdvancementEligibility(catalog).Evaluate(new(
            catalog.RulesetId, catalog.Fingerprint, "class.bard", Request(catalog, 0)));
        Assert.Equal("eligible", eligibility.Status);
        var input = Request(catalog, 5) with { AbilityScoresAreBaseInputs = true,
            AbilityImprovements = new Dictionary<string, string> { ["bard:4"] = "charisma,charisma" } };
        var projection = new NativeCharacterProjector(catalog).Project(input);
        Assert.Contains("class-feature.bard.bardic-inspiration-level-1", projection.FeatureIds);
        Assert.Contains(projection.Resources, r => r.Id == "resource.bardic-inspiration");
        Assert.Equal(18, projection.Values["ability.charisma.score"].Value);
        Assert.Contains("advancement.class.bard.artistic-expression", projection.RequiredChoices);
        Assert.DoesNotContain(projection.Issues, i => i.Code == "class-not-selectable");
        Assert.Equal("class.bard", Assert.Single(projection.ClassDecisionTracks!).ClassId);
    }

    [Theory]
    [InlineData(1, "long-rest")]
    [InlineData(5, "short-or-long-rest")]
    public void IsolatedEnabledFixtureProjectsApprovedSharedResources(int level, string recovery)
    {
        var root = Path.Combine(Path.GetTempPath(), "bard-profile-" + Guid.NewGuid().ToString("N"));
        try
        {
            var native = Path.Combine(root, "first-party-001", "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(root, "first-party-001", "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            // Isolate the progression calculation from unrelated catalog content.
            var profile = JsonNode.Parse(File.ReadAllText(Path.Combine(NativeRoot(),
                "classes", "base", "bard", "bard.json")))!.AsObject();
            profile["selectable"] = true;
            File.WriteAllText(Path.Combine(native, "bard.json"), profile.ToJsonString());
            File.Copy(Path.Combine(NativeRoot(), "features", "classes", "bard", "features.json"),
                Path.Combine(native, "features.json"));
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var projection = new NativeCharacterProjector(catalog).Project(Request(catalog, level) with
            {
                CurrentResources = new Dictionary<string, int> { ["resource.bardic-inspiration"] = 1 }
            });
            var resource = Assert.Single(projection.Resources.Where(r => r.Id == "resource.bardic-inspiration"));
            var ordinary = NativeCharacterOrdinaryCasting.Project(catalog, Request(catalog, level) with
            {
                CurrentResources = new Dictionary<string, int> { ["resource.spell-points"] = 1 }
            }, NativeOrdinaryCastingProfile.SpellPoints, 0);
            Assert.Equal("resolved", ordinary.Status);
            Assert.Equal((level + 1) / 2, ordinary.EffectiveLevel);
            Assert.Equal("resource.bardic-inspiration", resource.Id);
            Assert.Equal(3, resource.Maximum);
            Assert.Equal(1, resource.Current);
            Assert.Equal(recovery, resource.Recovery);
            Assert.Equal(level == 1 ? 1 : 3,
                NativeResourceResolution.Recover(resource, 1, NativeRecoveryEvent.ShortRest).Current);
            Assert.Contains("class-feature.bard.bardic-inspiration-level-1", projection.FeatureIds);
            Assert.Contains("advancement.class.bard.artistic-expression", projection.RequiredChoices);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
