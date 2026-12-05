using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeConditionOccurrenceResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeConditionOccurrenceAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeConditionOccurrenceSnapshot snapshot,
            NativeConditionOccurrenceCommand command, NativeConditionOccurrencePlan candidate) => allow;
    }
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog not found.");
    }
    private static NativeConditionOccurrenceSnapshot State(NativeCatalogSnapshot catalog,
        params NativeConditionOccurrence[] roots) =>
        new("encounter", catalog.RulesetId, catalog.Fingerprint, 0, roots);
    private static NativeConditionOccurrence O(string id, string source) => new("target", "condition." + id, source);
    private static NativeConditionOccurrencePlan Apply(NativeCatalogSnapshot catalog,
        NativeConditionOccurrenceSnapshot state, params NativeConditionOccurrenceChange[] changes)
    {
        var result = NativeConditionOccurrenceResolution.Plan(catalog, state,
            new("event-" + state.Revision, state.ScopeId, state.Revision, changes), new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.NotNull(result.Snapshot);
        return result;
    }
    [Fact]
    public void HealthConditionsExpandAndRecoveryRetainsProneAndIndependentSources()
    {
        var catalog = Catalog();
        var s = State(catalog, O("helpless", "spell"));
        var result = Apply(catalog, s, NativeConditionOccurrenceChange.From(
            new NativeHealthConditionChange("target", "condition.unconscious", "hp", true)));
        Assert.Equal(2, result.Snapshot!.Roots.Count);
        Assert.Contains(result.Contributions!, x => x.Root == O("unconscious", "hp") &&
            x.EffectiveConditionId == "condition.incapacitated");
        Assert.Equal("drop-held-objects", Assert.Single(result.OnApply!).EventKind);
        Assert.Equal(new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp"),
            Assert.Single(result.ConcentrationEnds!));
        result = Apply(catalog, result.Snapshot, NativeConditionOccurrenceChange.From(
            new NativeHealthConditionChange("target", "condition.unconscious", "hp", false)));
        Assert.Contains(O("prone", "hp"), result.Snapshot!.Roots);
        Assert.Contains(O("helpless", "spell"), result.Snapshot.Roots);
        Assert.DoesNotContain(result.Contributions!, x => x.EffectiveConditionId == "condition.incapacitated");
        Assert.Empty(result.OnApply!);
        Assert.Empty(result.ConcentrationEnds!);
        Assert.Single(s.Roots);
    }
    [Fact]
    public void PinRequiresIndependentLinkedGrappleAndEscapePreservesOtherHolds()
    {
        var catalog = Catalog();
        var s = State(catalog, O("grappled", "hold-a"), O("grappled", "hold-b"));
        var missing = NativeConditionOccurrenceResolution.Plan(catalog, s,
            new("bad-pin", s.ScopeId, 0, [new(O("pinned", "hold-c"), true)]), new Authority());
        Assert.Equal("adjudication-required", missing.Status);
        Assert.Null(missing.Snapshot);
        var result = Apply(catalog, s, NativeConditionOccurrenceChange.From(
            new NativeGrappleConditionChange("target", "condition.pinned", "hold-a", true)));
        Assert.Contains(result.Contributions!, x => x.Root == O("pinned", "hold-a") &&
            x.EffectiveConditionId == "condition.grappled");
        Assert.DoesNotContain(result.Contributions!, x => x.EffectiveConditionId == "condition.helpless");
        var orphan = NativeConditionOccurrenceResolution.Plan(catalog, result.Snapshot!,
            new("orphan", s.ScopeId, 1, [new(O("grappled", "hold-a"), false)]), new Authority());
        Assert.Equal("adjudication-required", orphan.Status);
        result = Apply(catalog, result.Snapshot!, new NativeConditionOccurrenceChange(O("pinned", "hold-a"), false));
        Assert.Equal(2, result.Snapshot!.Roots.Count);
        result = Apply(catalog, result.Snapshot, new NativeConditionOccurrenceChange(O("grappled", "hold-a"), false));
        Assert.Equal(O("grappled", "hold-b"), Assert.Single(result.Snapshot!.Roots));
    }
    [Fact]
    public void HeldDazedAndNauseatedPreserveTheirDifferentMaintenanceRules()
    {
        var catalog = Catalog();
        var s = State(catalog);
        var result = Apply(catalog, s, new NativeConditionOccurrenceChange(O("held", "spell"), true), new(O("dazed", "effect"), true));
        Assert.Empty(result.ConcentrationEnds!);
        Assert.Contains(result.Contributions!, x => x.EffectiveConditionId == "condition.helpless");
        Assert.DoesNotContain(result.Contributions!, x => x.EffectiveConditionId == "condition.incapacitated");
        result = Apply(catalog, result.Snapshot!, new NativeConditionOccurrenceChange(O("nauseated", "nausea"), true));
        Assert.Equal("condition.nauseated", Assert.Single(result.ConcentrationEnds!).ConditionId);
    }
    [Fact]
    public void ExactRemovalDuplicateStaleAndUnauthorizedPlansWithholdAllCandidates()
    {
        var catalog = Catalog();
        var s = State(catalog, O("prone", "trip"));
        var c = new NativeConditionOccurrenceCommand("event", s.ScopeId, 0, [new(O("prone", "trip"), false)]);
        var denied = NativeConditionOccurrenceResolution.Plan(catalog, s, c, new Authority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Snapshot);
        Assert.Null(denied.Contributions);
        Assert.Null(denied.OnApply);
        Assert.Null(denied.ConcentrationEnds);
        Assert.Equal("stale-revision", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { ExpectedRevision = 1 }, new Authority()).Status);
        Assert.Equal("ineligible", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("prone", "other"), false)] }, new Authority()).Status);
        Assert.Equal("duplicate", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("prone", "trip"), true)] }, new Authority()).Status);
        Assert.Equal("adjudication-required", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("panicked", "fear"), true)] }, new Authority()).Status);
        Assert.Equal("adjudication-required", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("exhaustion", "fatigue"), true)] }, new Authority()).Status);
    }
}
