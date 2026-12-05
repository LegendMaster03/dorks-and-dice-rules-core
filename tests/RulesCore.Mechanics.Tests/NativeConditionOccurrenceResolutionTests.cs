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

    private sealed class ExecutionAuthority(bool receive = true, bool allowEvent = true,
        bool allowBreak = true, bool allowMapping = true, bool allowTargetReceive = true) : INativeCombatTargetExecutionAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => allowBreak;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand r) => false;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand r) => allowEvent;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => allowMapping;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r,
            NativeCombatHealthExecutionPlan p) => allowTargetReceive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long revision, NativeCombatSpecializedDamageRequest r) => allowMapping;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void HealthExecutionReceivesZeroConditionMagicAndHoldsAsOneCandidate(string policy)
    {
        var c = Catalog();
        var h = new NativeHealthState("health-owner", 5, 30, 5, null, false, false, []);
        var m = Magic(c);
        var g = new NativeGrappleState("encounter", 2,
            [new("hold", "target", "b", "hand", true), new("incoming", "b", "target", "hand")]);
        var s = State(c, new("b", "condition.grappled", "hold"), new("b", "condition.pinned", "hold"),
            O("grappled", "incoming"), O("helpless", "spell"));
        var actor = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var e = new NativeCombatEventState("encounter", 4,
            [new(new("attack", "attacker", "weapon", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        var current = new NativeCombatHealthExecutionState(h, m, s, g, e, [actor]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "attacker", "target", "weapon",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision, c.RulesetId,
                c.Fingerprint, NativeDamageOriginKind.Attack, 8, Attack: attack,
                AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), m.ScopeId, m.Revision, [],
            OrdinaryZeroPolicyId: NativeHealthResolution.OrdinaryDeathSavePolicy, ZeroConditionOccurrenceId: "hp");
        var root = O("unconscious", "hp");
        var end = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var consequences = new NativeConditionRelationshipRequest(
            new(new("condition", s.ScopeId, s.Revision, [new(root, true),
                new(new("b", "condition.grappled", "hold"), false),
                new(new("b", "condition.pinned", "hold"), false)]), m.ScopeId, m.Revision,
                [new("end-a", "evidence-a", "a", "commitment", end),
                 new("end-b", "evidence-b", "b", "commitment", end)]),
            g.Revision, [new("break", "hold", new(root, "condition.incapacitated"))]);
        var r = new NativeCombatHealthExecutionRequest(
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, s.Revision, g.Revision, Damage: damage, Consequences: consequences);
        NativeCombatHealthExecutionPlan Plan(NativeCombatHealthExecutionRequest request,
            ExecutionAuthority? authority = null, NativeCombatHealthExecutionState? state = null) =>
            NativeCombatHealthExecution.Plan(c, state ?? current, request, authority ?? new());
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(0, result.Health!.CurrentHitPoints);
        Assert.False(result.Health.Dead);
        Assert.Contains(root, result.Conditions!.Snapshot!.Roots);
        Assert.Contains(O("helpless", "spell"), result.Conditions.Snapshot.Roots);
        Assert.Equal("drop-held-objects", Assert.Single(result.Conditions.OnApply!).EventKind);
        Assert.Equal("incoming", Assert.Single(result.Grapples!.Holds).Id);
        Assert.Equal(NativeMagicEffectPhase.Active, result.Magic!.Occurrences.Single(x => x.Id == "other").Phase);
        Assert.All(result.Magic.Occurrences.Where(x => x.Id != "other"),
            x => Assert.Equal(NativeMagicEffectPhase.Terminated, x.Phase));
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal("attack", result.Envelope!.ActivityId);
        Assert.Equal("damage", result.Envelope.OperationId);
        Assert.Equal("attacker", result.Envelope.ActorId);
        Assert.Equal("target", result.Envelope.TargetId);
        Assert.Equal(c.Fingerprint, result.Envelope.Fingerprint);
        Assert.Equal(new[] { "damage", "checkpoint", "condition", "end-a", "end-b", "break" },
            result.Envelope.NewReceiptIds);
        Assert.Equal(new NativeCombatExecutionRevision("health", h.OwnerId, h.Revision, result.Health.Revision),
            result.Envelope.Revisions.Single(x => x.Domain == "health"));
        Assert.Equal(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            result.Envelope.Revisions.Single(x => x.Domain == "activity"));

        void Rejected(string expected, NativeCombatHealthExecutionPlan rejected)
        {
            Assert.Equal(expected, rejected.Status);
            Assert.Null(rejected.Envelope);
            Assert.Null(rejected.Health);
            Assert.Null(rejected.Magic);
            Assert.Null(rejected.Conditions);
            Assert.Null(rejected.Grapples);
            Assert.Null(rejected.Events);
        }
        Rejected("adjudication-required", Plan(r with { Consequences = null }));
        Rejected("owner-transaction-unavailable", Plan(r, new ExecutionAuthority(receive: false)));
        Rejected("unauthorized", Plan(r, new ExecutionAuthority(allowEvent: false)));
        Rejected("unauthorized", Plan(r, new ExecutionAuthority(allowBreak: false)));
        Rejected("stale-revision", Plan(r with { ExpectedConditionRevision = 1 }));
        Rejected("invalid-input", Plan(r with { Checkpoint = r.Checkpoint with { CommandId = "end-a" } }));
        Rejected("invalid-input", Plan(r with { Checkpoint = r.Checkpoint with { CommandId = "attack" } }));
        Rejected("invalid-input", Plan(r with { Consequences = consequences with {
            ConditionMagic = consequences.ConditionMagic with {
                Conditions = consequences.ConditionMagic.Conditions with { Changes =
                    [.. consequences.ConditionMagic.Conditions.Changes, new(O("prone", "unrelated"), true)] }
            } } }));
        Rejected("adjudication-required", Plan(r with { Consequences = consequences with {
            ConditionMagic = consequences.ConditionMagic with { Terminations = [consequences.ConditionMagic.Terminations[0]] }
        } }));
        Rejected("stale-revision", Plan(r, state: current with { Health = result.Health }));
        Assert.Equal(5, h.CurrentHitPoints);
        Assert.Equal(2, g.Holds.Count);
        Assert.Equal(4, s.Roots.Count);
        Assert.Equal(NativeMagicEffectPhase.Active, m.Occurrences[0].Phase);
        Assert.Equal(NativeCombatEventPhase.During, e.Stack[^1].Phase);
    }

    [Fact]
    public void HealthExecutionRecoveryPreservesIndependentSourcesAndPersistentProne()
    {
        var c = Catalog();
        var h = new NativeHealthState("health-owner", 5, 30, 0, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var s = State(c, O("unconscious", "hp"), O("helpless", "spell"));
        var g = NativeGrappleResolution.Initialize("encounter");
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("heal", "healer", "healing-source", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var current = new NativeCombatHealthExecutionState(h, m, s, g, e, []);
        var recovery = new NativeCombatRecoveryRequest("encounter", "target", h.OwnerId, "healing-source",
            c.RulesetId, c.Fingerprint, new("heal", h.Revision, NativeHealthOperation.Heal, 4), "hp");
        var cm = new NativeConditionMagicRequest(new("condition", s.ScopeId, s.Revision,
            [new(O("unconscious", "hp"), false)]), m.ScopeId, m.Revision, []);
        var r = new NativeCombatHealthExecutionRequest(new("checkpoint", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "heal", EvidenceId: "healed",
            Outcome: NativeCombatEventOutcome.Completed), m.ScopeId, m.Revision, s.Revision, g.Revision,
            Recovery: recovery, Consequences: new(cm, g.Revision, []));
        var result = NativeCombatHealthExecution.Plan(c, current, r, new ExecutionAuthority());
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(4, result.Health!.CurrentHitPoints);
        Assert.Contains(O("prone", "hp"), result.Conditions!.Snapshot!.Roots);
        Assert.Contains(O("helpless", "spell"), result.Conditions.Snapshot.Roots);
        Assert.DoesNotContain(O("unconscious", "hp"), result.Conditions.Snapshot.Roots);
        Assert.Same(m, result.Magic);
        Assert.Same(g, result.Grapples);
        Assert.Equal("healer", result.Envelope!.ActorId);
        Assert.Equal("target", result.Envelope.TargetId);
        var wrong = NativeCombatHealthExecution.Plan(c, current, r with { Consequences = r.Consequences! with {
            ConditionMagic = cm with { Conditions = cm.Conditions with { Changes = [new(O("helpless", "spell"), false)] } }
        } }, new ExecutionAuthority());
        Assert.Equal("invalid-input", wrong.Status);
        Assert.Null(wrong.Health);
        Assert.Null(wrong.Envelope);
        Assert.Equal(0, h.CurrentHitPoints);
        Assert.Contains(O("unconscious", "hp"), s.Roots);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void MixedCombatantsReceiveOrdinaryDamageThroughTheSameHealthAndEventContract(string policy, bool reverse)
    {
        var c = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", policy).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "b", policy).State!;
        var h = new NativeHealthState("b-health", 5, 30, 20, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var s = State(c);
        var g = NativeGrappleResolution.Initialize("encounter");
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("attack", "a", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.During,
                ProvisionalEvidenceId: "hit")]);
        var state = new NativeCombatHealthExecutionState(h, m, s, g, e, [a, b]);
        // A huge/above-named Standard and a Medium Complex combatant use
        // the same shared encounter without a classification-derived grant.
        var standard = "combatant-model.standard";
        var complex = "combatant-model.complex";
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("a", reverse ? complex : standard, reverse ? "size.medium" : "size.index.6"),
            new("b", reverse ? standard : complex, reverse ? "size.index.6" : "size.medium"),
            new("b", "b", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, h.OwnerId, h.Revision));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "a", "b", "weapon",
            c.RulesetId, c.Fingerprint, "melee", context.Actor.SizeId, context.TargetCombatant.SizeId,
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                50, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "b", h.OwnerId, h.Revision, c.RulesetId, c.Fingerprint,
                NativeDamageOriginKind.Attack, 8, Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            m.ScopeId, m.Revision, []);
        var request = new NativeCombatHealthExecutionRequest(
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, s.Revision, g.Revision, Damage: damage);
        NativeCombatTargetExecutionPlan Plan(NativeCombatTargetContext ctx, ExecutionAuthority? authority = null,
            long rev = 4) => NativeCombatTargetExecution.PlanOrdinary(c, ctx, rev, state, request, authority ?? new());
        var result = Plan(context);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(12, result.Ordinary!.Health!.CurrentHitPoints);
        Assert.Equal("b", result.Ordinary.Envelope!.TargetId);
        Assert.Equal(new NativeCombatExecutionRevision("target-mapping", "roster", 4, 4),
            result.Ordinary.Envelope.Revisions.Single(x => x.Domain == "target-mapping"));
        Assert.Equal(NativeCombatEventPhase.After, result.Ordinary.Events!.Stack[^1].Phase);
        Assert.Null(result.Specialized);
        Assert.Equal(20, h.CurrentHitPoints);
        Assert.Equal("stale-revision", Plan(context, rev: 5).Status);
        Assert.Equal("unauthorized", Plan(context, new ExecutionAuthority(allowMapping: false)).Status);
        var denied = Plan(context, new ExecutionAuthority(allowTargetReceive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ordinary);
        Assert.Equal("invalid-input", Plan(context with { Target = context.Target with { TargetId = "component" } }).Status);
        var alternative = context with { Target = context.Target with {
            ReceiverKind = NativeCombatDamageReceiverKind.SourceSpecific, ProcedureId = "authored-vitality"
        } };
        var unavailable = Plan(alternative);
        Assert.Equal("receiver-required", unavailable.Status);
        Assert.Null(unavailable.Ordinary);
        Assert.Null(unavailable.Specialized);
        Assert.Equal(NativeCombatEventPhase.During, e.Stack[^1].Phase);
    }

    [Fact]
    public void ComponentDamageHandoffPreservesExactTargetAndDoesNotAdvanceOrInventVitality()
    {
        var c = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", NativeActionBudgetExperiment.Independent).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "b", NativeActionBudgetExperiment.Independent).State!;
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("attack", "a", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.During,
                ProvisionalEvidenceId: "hit")]);
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("a", "combatant-model.standard", "size.medium"),
            new("b", "combatant-model.complex", "size.medium"),
            new("device", "b", NativeCombatTargetKind.Component, NativeCombatDamageReceiverKind.SourceSpecific,
                "device-owner", 7, "authored-device-receiver"));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "a", "device", "weapon",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var request = new NativeCombatSpecializedDamageRequest("damage", "weapon", "device",
            new(c.RulesetId, c.Fingerprint, 20, 50, [3]),
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed), attack);
        NativeCombatTargetExecutionPlan Plan(NativeCombatSpecializedDamageRequest r,
            NativeCombatTargetContext? ctx = null, long rev = 7, ExecutionAuthority? authority = null) =>
            NativeCombatTargetExecution.PrepareSpecializedDamage(c, ctx ?? context, 4, a, b, e, rev, r, authority ?? new());
        var result = Plan(request);
        Assert.Equal("receiver-required", result.Status);
        Assert.Null(result.Ordinary);
        Assert.Equal(7, result.Specialized!.Mitigation.FinalDamage);
        Assert.Null(result.Specialized.Mitigation.ProposedHitPoints);
        Assert.Equal("device", result.Specialized.Context.Target.TargetId);
        Assert.Equal("b", result.Specialized.Context.Target.CombatantId);
        Assert.Equal("authored-device-receiver", result.Specialized.Context.Target.ProcedureId);
        Assert.Equal(new NativeCombatExecutionRevision("specialized-receiver", "device-owner", 7, 7),
            result.Specialized.ReadDependencies.Single(x => x.Domain == "specialized-receiver"));
        Assert.All(result.Specialized.ReadDependencies, x => Assert.Equal(x.ExpectedRevision, x.CandidateRevision));
        Assert.Equal("invalid-input", Plan(request with { Attack = attack with { DefenderId = "b" } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Damage = request.Damage with {
            CurrentHitPoints = 4, MaximumHitPoints = 10 } }).Status);
        Assert.Equal("rounding-unresolved", Plan(request with { Damage = request.Damage with { IncomingDamage = 3 } }).Status);
        Assert.Equal("critical-resolution-required", Plan(request with { Attack = attack with { FirstDie = 20 } }).Status);
        Assert.Equal("stale-revision", Plan(request, rev: 8).Status);
        Assert.Null(Plan(request, authority: new ExecutionAuthority(allowMapping: false)).Specialized);
        Assert.Equal("invalid-input", Plan(request, context with { Target = context.Target with {
            ReceiverKind = NativeCombatDamageReceiverKind.OrdinaryHealth, ProcedureId = null } }).Status);
        Assert.Equal("invalid-input", Plan(request, context with { Target = context.Target with { ProcedureId = null } }).Status);
        Assert.Equal(NativeCombatEventPhase.During, e.Stack[^1].Phase);
        Assert.Equal(2, e.Revision);
    }
}
