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
    [InlineData(true)]
    [InlineData(false)]
    public void BardWarlockMulticlassUsesTrackLevelsAndStartingClassGrants(bool bardFirst)
    {
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Directory.GetParent(Directory.GetParent(NativeRoot())!.FullName)!.FullName, "first-party-001"));
        var bard = new NativeAdvancement("class.bard", 3, "bard");
        var warlock = new NativeAdvancement("class.warlock", 2, "warlock");
        var skills = bardFirst
            ? new Dictionary<string, string> { ["bard:1"] = "skill.arcana", ["bard:2"] = "skill.history", ["bard:3"] = "skill.appraise" }
            : new Dictionary<string, string> { ["warlock:1"] = "skill.arcana", ["warlock:2"] = "skill.history", ["bard:1"] = "skill.appraise" };
        var input = Request(catalog, 3) with
        {
            Advancements = bardFirst ? [bard, warlock] : [warlock, bard],
            Skills = new Dictionary<string, NativeSkillTraining>(),
            Competencies = new Dictionary<string, NativeSkillTraining>(),
            ClassSkillSelections = skills,
            CurrentResources = new Dictionary<string, int> { ["resource.spell-points"] = 4, ["resource.pact-magic"] = 1 }
        };
        var eligibility = new NativeAdvancementEligibility(catalog);
        var initial = input with { Advancements = bardFirst ? [bard] : [warlock] };
        Assert.Equal("eligible", eligibility.Evaluate(new(catalog.RulesetId, catalog.Fingerprint,
            bardFirst ? "class.warlock" : "class.bard", initial)).Status);
        Assert.Equal("eligible", eligibility.Evaluate(new(catalog.RulesetId, catalog.Fingerprint, "class.bard", input)).Status);
        Assert.Equal("eligible", eligibility.Evaluate(new(catalog.RulesetId, catalog.Fingerprint, "class.warlock", input)).Status);

        var projection = new NativeCharacterProjector(catalog).Project(input);
        Assert.Equal(5, projection.Values["advancement.total-level"].Value);
        Assert.Equal(3, projection.Values["proficiency.bonus"].Value);
        Assert.Equal(bardFirst ? 4 : 1, projection.Values["save.dexterity"].Value);
        Assert.Equal(bardFirst ? 1 : 4, projection.Values["save.wisdom"].Value);
        Assert.Equal(6, projection.Values["save.charisma"].Value);
        Assert.Equal(3, projection.Values["combat.base-attack-bonus"].Value);
        Assert.Equal(3, projection.Values["save.fortitude"].Value);
        Assert.Equal(4, projection.Values["save.reflex"].Value);
        Assert.Equal(7, projection.Values["save.will"].Value);
        Assert.Equal(3, projection.ClassSkillChoices!.Count);
        Assert.All(projection.ClassSkillChoices, c => Assert.Equal("resolved", c.Status));
        Assert.Contains("class-feature.bard.artistic-expression", projection.FeatureIds);
        Assert.Contains("class-feature.warlock.pact-magic", projection.FeatureIds);
        var pact = Assert.Single(projection.Resources, r => r.Id == "resource.pact-magic");
        Assert.Equal(2, pact.Maximum);
        Assert.Equal(1, pact.Current);
        Assert.Equal("short-or-long-rest", pact.Recovery);
        var ordinary = NativeCharacterOrdinaryCasting.Project(catalog, input, NativeOrdinaryCastingProfile.SpellPoints, 0);
        Assert.Equal("resolved", ordinary.Status);
        Assert.Equal(2, ordinary.EffectiveLevel);
        var points = Assert.Single(ordinary.Ordinary!.Resources);
        Assert.Equal(6, points.Maximum);
        Assert.Equal(4, points.Current);
        Assert.Equal("long-rest", points.Recovery);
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
