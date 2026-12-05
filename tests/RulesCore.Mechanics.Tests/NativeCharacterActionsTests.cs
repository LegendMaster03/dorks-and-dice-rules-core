using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCharacterActionsTests
{
    [Fact]
    public void AuthoredEarnedActionsAndDistinctEquippedWeaponsArePartialCandidates()
    {
        using var f = new Fixture();
        NativeInventoryOccurrenceInput[] items = [
            new("first", "item.weapon", 1, true, true, false),
            new("second", "item.weapon", 1, true, true, false),
            new("stored", "item.weapon", 1, true, false, false),
            new("stack", "item.weapon", 2, true, true, false),
            new("not-carried", "item.weapon", 1, false, true, false),
            new("unqualified", "item.unqualified", 1, true, true, false),
            new("unknown-attunement", "item.unknown-attunement", 1, true, true, false),
            new("unattuned", "item.attuned", 1, true, true, false),
            new("attuned", "item.attuned", 1, true, true, true),
            new("custom", null, 1, true, true, false)
        ];
        var projection = NativeCharacterActions.Project(f.Catalog,
            Grants("feature.attack", "feature.attack", "feature.passive", "feature.limited"),
            items, NativeInventoryResolver.Project(f.Catalog, items));
        Assert.Equal("partial", projection.Status);
        Assert.Equal(new[] { "feature:feature.attack", "feature:feature.limited", "weapon:attuned", "weapon:first", "weapon:second" },
            projection.Actions.Select(action => action.ActionKey));
        Assert.All(projection.Actions, action => Assert.Equal("partial", action.State));
        Assert.True(projection.Actions[1].LimitedUse);
        Assert.Null(projection.Actions[0].ActionType);
        Assert.Equal("second", projection.Actions[4].SourceOccurrenceId);
        Assert.Equal("item.weapon", projection.Actions[4].SourceConceptKey);
        Assert.Contains(projection.Issues, issue => issue.Code == "action-coverage-partial");
        Assert.Contains(projection.Issues, issue => issue.Path == "stack");
        Assert.Contains(projection.Issues, issue => issue.Path == "not-carried");
        Assert.Contains(projection.Issues, issue => issue.Path == "unqualified");
        Assert.Contains(projection.Issues, issue => issue.Path == "unknown-attunement");
        Assert.Contains(projection.Issues, issue => issue.Path == "unattuned");
        Assert.Contains(projection.Issues, issue => issue.Path == "custom" &&
            issue.Code == "action-equipment-classification-unresolved");
    }

    [Fact]
    public void FutureFeatureCategoryUsesTheSameAuthoredActionContract()
    {
        using var f = new Fixture();
        var result = NativeCharacterActions.Project(f.Catalog, Grants("feature.future"), null, null);
        Assert.Equal("feature:feature.future", Assert.Single(result.Actions).ActionKey);
        Assert.Equal("partial", Assert.Single(result.Actions).State);
        Assert.Equal(new NativeActionFeatureGrant("class.fixture", "occurrence", 3, "selection", 1),
            Assert.Single(result.Actions).FeatureGrant);
        Assert.Empty(NativeCharacterActions.Project(f.Catalog, [], null, null).Actions);
    }

    [Fact]
    public void UnknownOrInvalidInventoryAndUnownedOrMalformedFeaturesDoNotAuthorizeActions()
    {
        using var f = new Fixture();
        var projection = NativeCharacterActions.Project(f.Catalog, Grants("feature.bad", "feature.missing"), null, null);
        Assert.Empty(projection.Actions);
        Assert.Equal("partial", projection.Status);
        Assert.Contains(projection.Issues, issue => issue.Code == "action-inventory-unavailable");
        Assert.Contains(projection.Issues, issue => issue.Code == "action-definition-unresolved");
        NativeInventoryOccurrenceInput[] items = [
            new("same", "item.weapon", 1, true, true, false),
            new("same", "item.weapon", 1, true, true, false)
        ];
        var invalid = NativeCharacterActions.Project(f.Catalog, Grants("feature.attack"), items,
            NativeInventoryResolver.Project(f.Catalog, items));
        Assert.Equal("feature:feature.attack", Assert.Single(invalid.Actions).ActionKey);
    }

    [Fact]
    public void NativeCharacterProjectionWithholdsActionProjectionForInvalidRequests()
    {
        using var f = new Fixture();
        var projector = new NativeCharacterProjector(f.Catalog);
        var request = new NativeCharacterRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            new Dictionary<string, int>(), [],
            InventoryOccurrences: [new("sword", "item.weapon", 1, true, true, false)]);
        var valid = projector.Project(request);
        Assert.Equal("weapon:sword", Assert.Single(valid.ActionProjection!.Actions).ActionKey);
        Assert.Null(projector.Project(request with { Fingerprint = "stale" }).ActionProjection);
    }

    private static IEnumerable<NativeGrantedFeaturePresentation> Grants(params string[] ids) =>
        ids.Select(id => new NativeGrantedFeaturePresentation(id, id, "fixture", "class.fixture", 3, null,
            ClassOccurrenceId: "occurrence", AcquisitionDecisionId: "selection", DecisionAcquisitionLevel: 1));

    [Fact]
    public void UnresolvedExecutionDependenciesAreIndependentOfEarnedFeatureIdentity()
    {
        using var doc = System.Text.Json.JsonDocument.Parse("""
            {"definition":{"executionDependencies":[{"key":"turn","reason":"Verified turn required"}]}}
            """);
        Assert.Equal(new NativeFeatureExecutionDependency("turn", "Verified turn required"),
            Assert.Single(NativeFeatureExecutionPresentation.Read(doc.RootElement)!));
        using var malformed = System.Text.Json.JsonDocument.Parse("""
            {"executionDependencies":[{"key":"turn","reason":"Turn"},{"key":"turn","reason":"Duplicate"}]}
            """);
        Assert.Equal("execution-metadata-unavailable",
            Assert.Single(NativeFeatureExecutionPresentation.Read(malformed.RootElement)!).Key);
        using var empty = System.Text.Json.JsonDocument.Parse("{}");
        Assert.Null(NativeFeatureExecutionPresentation.Read(empty.RootElement));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string path = Path.Combine(Path.GetTempPath(), "actions-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public Fixture()
        {
            var package = Path.Combine(path, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "items.json"),
                """
                [
                  {"id":"equipment.weapon","name":"Weapon","kind":"equipment-type","equipmentCategory":"weapon","groupIds":[]},
                  {"id":"item.weapon","name":"Weapon","kind":"item","equipmentTypeId":"equipment.weapon","inventoryCategory":"weapon","weight":1,"weightUnit":"lb","requiresAttunement":false},
                  {"id":"item.unknown-attunement","name":"Unknown attunement","kind":"item","equipmentTypeId":"equipment.weapon","weight":1,"weightUnit":"lb"},
                  {"id":"item.attuned","name":"Attuned weapon","kind":"item","equipmentTypeId":"equipment.weapon","weight":1,"weightUnit":"lb","requiresAttunement":true},
                  {"id":"item.unqualified","name":"Unknown weapon","kind":"item","inventoryCategory":"weapon","weight":1,"weightUnit":"lb","requiresAttunement":false},
                  {"id":"feature.attack","name":"Attack","kind":"classFeature","definition":{"description":"Manual attack","actionPresentation":{"kind":"attack","limitedUse":false,"unresolvedReason":"Host attack"}}},
                  {"id":"feature.limited","name":"Rite","kind":"classFeature","definition":{"actionPresentation":{"kind":"activity","actionType":"other","limitedUse":true,"unresolvedReason":"Ledger unavailable"}}},
                  {"id":"feature.passive","name":"Passive","kind":"classFeature","definition":{"description":"Not an action"}},
                  {"id":"feature.bad","name":"Bad","kind":"classFeature","definition":{"actionPresentation":{"kind":"attack"}}},
                  {"id":"feature.future","name":"Future","kind":"future-class-feature","actionPresentation":{"kind":"activity","limitedUse":false,"unresolvedReason":"Manual"}}
                ]
                """);
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(path, "first-party-001"));
        }
        public void Dispose() => Directory.Delete(path, true);
    }
}
