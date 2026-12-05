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

    private sealed class MagicAuthority(bool allowMagic = true, bool allowComposition = true) : INativeConditionMagicAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => allowMagic;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => allowComposition;
    }

    private static NativeMagicEffectOccurrence Effect(string id, string maintainer,
        NativeMagicEffectPhase phase = NativeMagicEffectPhase.Active) =>
        new(id, "spell.fixture", "source", "grant", "create-" + id, maintainer, ["recipient"],
            2, 2, phase, 0, 10,
            [new("commitment", NativeMagicMaintenanceKind.Concentration, maintainer, "maintenance")],
            null, null, phase == NativeMagicEffectPhase.Suppressed ? [new("suppression", null)] : []);

    private static NativeMagicLifecycleSnapshot Magic(NativeCatalogSnapshot c) =>
        new(c.RulesetId, c.Fingerprint, "magic", 3, 1,
            [Effect("a", "target"), Effect("b", "target", NativeMagicEffectPhase.Suppressed),
                Effect("other", "other-actor")], [], []);

    [Fact]
    public void UnconsciousTerminatesAllExactMaintainedOccurrencesAndPreservesOtherActors()
    {
        var catalog = Catalog();
        var s = State(catalog);
        var m = Magic(catalog);
        var change = NativeConditionOccurrenceChange.From(
            new NativeHealthConditionChange("target", "condition.unconscious", "hp", true));
        var cause = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var r = new NativeConditionMagicRequest(new("condition-event", s.ScopeId, 0, [change]), m.ScopeId, 3,
            [new("end-a", "evidence-a", "a", "commitment", cause),
                new("end-b", "evidence-b", "b", "commitment", cause)]);
        var result = NativeConditionMagicSettlement.Plan(catalog, s, m, r, new MagicAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Contains(result.Conditions!.Contributions!, x => x.EffectiveConditionId == "condition.incapacitated");
        Assert.Equal("drop-held-objects", Assert.Single(result.Conditions.OnApply!).EventKind);
        Assert.Equal(5L, result.Magic!.Revision);
        Assert.Equal(2, result.Magic.Receipts.Count);
        Assert.All(result.Magic.Occurrences.Where(x => x.Id != "other"),
            x => Assert.Equal(NativeMagicEffectPhase.Terminated, x.Phase));
        Assert.Equal(NativeMagicEffectPhase.Active, result.Magic.Occurrences.Single(x => x.Id == "other").Phase);
        Assert.Empty(s.Roots);
        Assert.Equal(NativeMagicEffectPhase.Active, m.Occurrences[0].Phase);
        var incomplete = NativeConditionMagicSettlement.Plan(catalog, s, m,
            r with { Terminations = [r.Terminations[0]] }, new MagicAuthority());
        Assert.Equal("adjudication-required", incomplete.Status);
        Assert.Null(incomplete.Conditions);
        Assert.Null(incomplete.Magic);
        var denied = NativeConditionMagicSettlement.Plan(catalog, s, m, r, new MagicAuthority(allowMagic: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Magic);
        Assert.Equal("invalid-input", NativeConditionMagicSettlement.Plan(catalog, s, m,
            r with { Terminations = [r.Terminations[0], r.Terminations[1] with { MaintenanceId = "wrong" }] },
            new MagicAuthority()).Status);
        Assert.Equal("stale-revision", NativeConditionMagicSettlement.Plan(catalog, s, m,
            r with { ExpectedMagicRevision = 2 }, new MagicAuthority()).Status);
    }

    [Fact]
    public void HeldAndDazedDoNotTerminateConcentrationAndRecoveryDoesNotRestoreIt()
    {
        var catalog = Catalog();
        var s = State(catalog);
        var m = Magic(catalog);
        var r = new NativeConditionMagicRequest(new("condition-event", s.ScopeId, 0,
            [new(O("held", "spell"), true), new(O("dazed", "effect"), true)]), m.ScopeId, 3, []);
        var result = NativeConditionMagicSettlement.Plan(catalog, s, m, r, new MagicAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Same(m, result.Magic);
        Assert.Empty(result.Conditions!.ConcentrationEnds!);
        Assert.Equal("unauthorized", NativeConditionMagicSettlement.Plan(catalog, s, m,
            r, new MagicAuthority(allowComposition: false)).Status);
        var ended = m with { Occurrences = m.Occurrences.Select(x => x.Id == "other" ? x :
            x with { Phase = NativeMagicEffectPhase.Terminated, Suppressions = [], EndReason = "Condition" }).ToArray() };
        s = State(catalog, O("unconscious", "hp"));
        r = new(new("recover", s.ScopeId, 0, [new(O("unconscious", "hp"), false)]), m.ScopeId, 3, []);
        result = NativeConditionMagicSettlement.Plan(catalog, s, ended, r, new MagicAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Contains(O("prone", "hp"), result.Conditions!.Snapshot!.Roots);
        Assert.Same(ended, result.Magic);
    }
}
