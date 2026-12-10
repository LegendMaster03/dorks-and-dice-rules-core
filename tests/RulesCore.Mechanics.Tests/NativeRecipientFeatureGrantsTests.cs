using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeRecipientFeatureGrantsTests
{
    [Fact]
    public void LateBindingAndIndependentSourcesPreserveAllAcquisitions()
    {
        var a = Feature("class.a", "a", 1);
        var b = Feature("class.b", "b", 1);
        var c = Feature("class.b", "b", 2, repeatable: true);
        var late = NativeRecipientFeatureGrants.Resolve([a, b, c], []);
        Assert.Empty(late.Contributions);
        Assert.All(late.Applicability, x => Assert.Equal("unbound", x.Status));
        var bound = NativeRecipientFeatureGrants.Resolve([a, b, c],
            [Bind(a), Bind(b), Bind(c)]);
        Assert.Equal(2, bound.Contributions.Count);
        var duplicate = Assert.Single(bound.Contributions, x => x.Provenance.Count == 2);
        Assert.Equal("creature-1", duplicate.RecipientOccurrenceId);
        Assert.NotNull(duplicate.SkillModifier());
        var independent = NativeRecipientFeatureGrants.Resolve([a, b, c],
            [Bind(a), Bind(b) with { Eligibility = "ineligible" }, Bind(c) with { Available = false }]);
        Assert.Single(independent.Contributions);
        Assert.Contains(independent.Applicability, x => x.Status == "ineligible");
        Assert.Contains(independent.Applicability, x => x.Status == "unavailable");
        Assert.Equal(3, independent.Applicability.Count);
    }

    [Fact]
    public void RepeatableAndDistinctRecipientsDoNotCollapseAndDurableStateIsNotReplayed()
    {
        var a = Feature("class.a", "a", 1, repeatable: true);
        var b = Feature("class.a", "a", 2, repeatable: true);
        var durable = Feature("class.b", "b", 1);
        durable = durable with { Grants = [durable.Grants[0] with { Persistence = "creature-permanent" }] };
        var result = NativeRecipientFeatureGrants.Resolve([a, b, durable],
            [Bind(a), Bind(b), Bind(a) with { RecipientOccurrenceId = "creature-2" }, Bind(durable)]);
        Assert.Equal(3, result.Contributions.Count);
        Assert.Equal(3, result.Contributions.Select(x => x.OccurrenceKey).Distinct().Count());
        Assert.Contains(result.Applicability, x => x.Status == "requires-state-owner");
    }

    [Fact]
    public void ExistingClassProgressionProjectsSeparateRecipientAcquisitionOccurrences()
    {
        var root = Path.Combine(Path.GetTempPath(), "recipient-grants-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(dir, "native"));
            File.WriteAllText(Path.Combine(dir, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(dir, "native", "classes.json"), """
                [
                  {"id":"class.fixture","name":"Fixture","kind":"class","definition":{"hitDie":{"number":1,"faces":8},"progression":[
                    {"level":1,"featureGrants":["class-feature.fixture.personal","class-feature.fixture.directed"]},
                    {"level":2,"featureGrants":["class-feature.fixture.directed"]}
                  ]}},
                  {"id":"class-feature.fixture.personal","name":"Personal","kind":"classFeature","parentClass":"class.fixture","classLevel":1,"definition":{}},
                  {"id":"class-feature.fixture.capability","name":"Capability","kind":"classFeature","definition":{}},
                  {"id":"class-feature.fixture.directed","name":"Directed","kind":"classFeature","definition":{},"recipientGrants":[
                    {"id":"companion","recipient":"companion","effectKind":"capability","effectId":"class-feature.fixture.capability","persistence":"entitlement","repeatable":true,"eligibilityKey":"fixture","executor":"companion","resourceProvider":"character"},
                    {"id":"relationship","recipient":"relationship","effectKind":"capability","effectId":"class-feature.fixture.capability","persistence":"relationship-dependent","repeatable":false,"eligibilityKey":"fixture","executor":"character","resourceProvider":"character"}
                  ]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var request = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 10,
                    ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
                [new("class.fixture", 2, "fixture")]);
            var projected = new NativeCharacterProjector(catalog).Project(request);
            Assert.NotEqual("invalid", projected.Status);
            Assert.Contains("class-feature.fixture.personal", projected.FeatureIds);
            Assert.DoesNotContain("class-feature.fixture.directed", projected.FeatureIds);
            Assert.NotNull(projected.RecipientFeatureAcquisitions);
            Assert.Equal(new[] { 1, 2 }, projected.RecipientFeatureAcquisitions!.Select(x => x.Identity.AcquisitionLevel));
            Assert.All(projected.RecipientFeatureAcquisitions!, x => Assert.Equal(2, x.Grants.Count));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static NativeRecipientFeatureAcquisition Feature(string source, string occurrence, int level, bool repeatable = false)
    {
        var id = new NativeFeatureAcquisitionIdentity("class-feature.fixture", source, occurrence, level);
        return new(id, "Fixture", [new(new(id, "skill"), "companion", "skill-modifier", "skill.fixture",
            2, "entitlement", repeatable, "fixture", null, null)]);
    }

    private static NativeRecipientGrantBinding Bind(NativeRecipientFeatureAcquisition feature) =>
        new(feature.Grants[0].Identity, "creature-1", "eligible", true);
}
