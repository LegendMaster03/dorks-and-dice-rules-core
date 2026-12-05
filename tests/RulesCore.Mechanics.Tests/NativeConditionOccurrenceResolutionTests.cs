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

    private sealed class RelationshipAuthority(bool allowBreak = true) : INativeConditionRelationshipAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => allowBreak;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => false;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
    }

    [Fact]
    public void IncapacitatedHolderBreaksOnlyOutgoingHoldsAndSettlesMagicWithoutPayment()
    {
        var catalog = Catalog();
        var h = new NativeGrappleState("encounter", 2,
            [new("hold-a", "target", "b", "left", true), new("hold-b", "target", "c", "right"),
                new("reciprocal", "b", "target", "hand")]);
        var s = State(catalog, new("b", "condition.grappled", "hold-a"),
            new("b", "condition.pinned", "hold-a"), new("c", "condition.grappled", "hold-b"),
            new("target", "condition.grappled", "reciprocal"));
        var m = Magic(catalog);
        var activity = NativeCombatActivityResolution.Initialize("encounter", "target",
            NativeActionBudgetExperiment.Independent).State!;
        var root = O("unconscious", "hp");
        var cause = new NativeConditionContribution(root, "condition.incapacitated");
        var end = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var cm = new NativeConditionMagicRequest(new("condition", "encounter", 0,
            [new(root, true), new(new("b", "condition.pinned", "hold-a"), false),
                new(new("b", "condition.grappled", "hold-a"), false),
                new(new("c", "condition.grappled", "hold-b"), false)]), m.ScopeId, m.Revision,
            [new("end-a", "evidence-a", "a", "commitment", end),
                new("end-b", "evidence-b", "b", "commitment", end)]);
        var r = new NativeConditionRelationshipRequest(cm, 2,
            [new("break-a", "hold-a", cause), new("break-b", "hold-b", cause)]);
        var result = NativeConditionRelationshipSettlement.Plan(catalog, s, m, h, [activity], r,
            new RelationshipAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("reciprocal", Assert.Single(result.Grapples!.Holds).Id);
        Assert.Equal(4L, result.Grapples.Revision);
        Assert.Contains(O("grappled", "reciprocal"), result.Conditions!.Snapshot!.Roots);
        Assert.DoesNotContain(result.Conditions.Snapshot.Roots, x => x.SourceOccurrenceId is "hold-a" or "hold-b");
        Assert.Equal(2, result.Magic!.Receipts.Count);
        Assert.Equal(2, result.BreakReceiptIds!.Count);
        Assert.Equal(3, h.Holds.Count);
        Assert.Equal(4, s.Roots.Count);
        var denied = NativeConditionRelationshipSettlement.Plan(catalog, s, m, h, [activity], r,
            new RelationshipAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Magic);
        Assert.Equal("adjudication-required", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [activity], r with { Breaks = [r.Breaks[0]] }, new RelationshipAuthority()).Status);
        Assert.Equal("invalid-input", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [activity], r with { Breaks = [r.Breaks[0], r.Breaks[1] with { EventId = "end-a" }] },
            new RelationshipAuthority()).Status);
        Assert.Equal("stale-revision", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [activity], r with { ExpectedGrappleRevision = 1 }, new RelationshipAuthority()).Status);
    }

    [Fact]
    public void DazedHolderDoesNotAutomaticallyBreakAndUnrelatedRemovalIsRejected()
    {
        var catalog = Catalog();
        var h = new NativeGrappleState("encounter", 0, [new("hold", "target", "b", "hand")]);
        var s = State(catalog, new NativeConditionOccurrence("b", "condition.grappled", "hold"));
        var m = Magic(catalog);
        var cm = new NativeConditionMagicRequest(new("condition", "encounter", 0,
            [new(O("dazed", "effect"), true)]), m.ScopeId, m.Revision, []);
        var r = new NativeConditionRelationshipRequest(cm, 0, []);
        var result = NativeConditionRelationshipSettlement.Plan(catalog, s, m, h, [], r, new RelationshipAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Same(h, result.Grapples);
        Assert.Same(m, result.Magic);
        var bad = r with { ConditionMagic = cm with { Conditions = cm.Conditions with
            { Changes = [new(O("dazed", "effect"), true), new(new("b", "condition.grappled", "hold"), false)] } } };
        Assert.Equal("invalid-input", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [], bad, new RelationshipAuthority()).Status);
    }

    private sealed class DisplacementAuthority(bool allowBreak = true, bool allowEvent = true) :
        INativeForcedDisplacementAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a,
            NativeForcedDisplacementRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeGrappleState g, NativeCombatActivityState a, NativeGrappleCommand c) => allowBreak;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => false;
        public bool Authorizes(NativePhysicalContestRequest c) => false;
        public bool Authorizes(NativeCombatEventState e, NativeCombatEventCommand c) => allowEvent;
    }

    [Fact]
    public void ForcedDisplacementBreaksOnlyExactOutOfReachHoldsWithoutMovementPayment()
    {
        var c = Catalog();
        var g = new NativeGrappleState("encounter", 2,
            [new("pin", "a", "target", "left", true),
             new("keep", "b", "target", "hand"),
             new("outgoing", "target", "a", "hand"),
             new("unrelated", "b", "c", "other")]);
        var s = State(c, O("grappled", "pin"), O("pinned", "pin"), O("grappled", "keep"),
            new("a", "condition.grappled", "outgoing"), new("c", "condition.grappled", "unrelated"));
        var e = new NativeCombatEventState("encounter", 4,
            [new(new("displace", "pusher", "shove", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "approach")]);
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", NativeActionBudgetExperiment.Independent).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var r = new NativeForcedDisplacementRequest("encounter", "displace", "pusher", "shove", "target", "path",
            10, 5, true, 2, 0,
            [new("pin", 5, 5, 10, 5, "reach-pin", "break-pin"),
             new("keep", 5, 10, 10, 10, "reach-keep"),
             new("outgoing", 5, 5, 10, 5, "reach-outgoing", "break-outgoing")],
            new("complete", 4, "encounter", NativeCombatEventOperation.Resolve, "displace",
                EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed), "conditions");
        var result = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target], r, new DisplacementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(5m, result.Position!.Distance);
        Assert.Equal(NativeCombatMovementCause.ForcedDisplacement, result.Position.Cause);
        Assert.True(result.StoppedByObstruction);
        Assert.Equal(4L, result.Grapples!.Revision);
        Assert.Equal(new[] { "keep", "unrelated" }, result.Grapples.Holds.Select(x => x.Id).ToArray());
        Assert.Equal(2, result.Conditions!.Snapshot!.Roots.Count);
        Assert.Contains(O("grappled", "keep"), result.Conditions.Snapshot.Roots);
        Assert.Empty(result.Conditions.OnApply!);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(2, result.BreakReceiptIds!.Count);
        Assert.Equal(4, g.Holds.Count);
        Assert.Equal(5, s.Roots.Count);
        Assert.Equal(0m, target.MovementSpent);
        var denied = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target], r,
            new DisplacementAuthority(allowEvent: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Position);
        Assert.Null(denied.Events);
        Assert.Equal("adjudication-required", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
            r with { HoldReach = [r.HoldReach[0], r.HoldReach[1]] }, new DisplacementAuthority()).Status);
        Assert.Equal("invalid-input", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
            r with { ClearDistance = 0 }, new DisplacementAuthority()).Status);
        Assert.Equal("unauthorized", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
            r, new DisplacementAuthority(allowBreak: false)).Status);
    }

    [Fact]
    public void BlockedDisplacementWithinReachPreservesRelationshipsAndConditions()
    {
        var c = Catalog();
        var g = new NativeGrappleState("encounter", 0, [new("hold", "a", "target", "hand")]);
        var s = State(c, O("grappled", "hold"));
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("displace", "pusher", "shove", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var r = new NativeForcedDisplacementRequest("encounter", "displace", "pusher", "shove", "target", "path",
            5, 0, true, 0, 0, [new("hold", 5, 5, 5, 5, "reach")],
            new("complete", 1, "encounter", NativeCombatEventOperation.Resolve, "displace",
                EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed));
        var result = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [], r, new DisplacementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0m, result.Position!.Distance);
        Assert.Same(g, result.Grapples);
        Assert.Null(result.Conditions);
        Assert.Empty(result.BreakReceiptIds!);
        Assert.Equal("stale-revision", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [],
            r with { ExpectedConditionRevision = 1 }, new DisplacementAuthority()).Status);
    }
}
