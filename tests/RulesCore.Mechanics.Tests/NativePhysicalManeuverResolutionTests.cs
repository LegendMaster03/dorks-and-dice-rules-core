using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativePhysicalManeuverResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativePhysicalManeuverAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativePhysicalManeuverRequest r) => allowed;
        public NativePhysicalManeuverCapability? LoadCapability(NativeCombatActivityState a, NativePhysicalManeuverRequest r) =>
            Grant(a, r);
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allowed;
        public bool Authorizes(NativePhysicalContestRequest r) => allowed;
    }
    private static NativePhysicalManeuverCapability Grant(NativeCombatActivityState a, NativePhysicalManeuverRequest r) =>
        new(r.TripAttackReplacementGrantId ?? "fixture-acquired-capability", r.EncounterId, r.ActorId, r.TargetId,
            r.SourceId, r.EventId, r.Kind, a.Revision);

    private sealed class MissingGrantAuthority : INativePhysicalManeuverAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativePhysicalManeuverRequest r) => true;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
    }

    [Fact]
    public void StandaloneDragAndAcquiredManeuversWithoutGrantDoNotSpendActivity()
    {
        var actor = Activity();
        var drag = Request(actor, NativePhysicalManeuverKind.Drag, Contest(NativePhysicalContestKind.Drag));
        Assert.Equal("ineligible", NativePhysicalManeuverResolution.Plan(actor, drag, new Authority()).Status);
        var overrun = Request(actor, NativePhysicalManeuverKind.Overrun, Contest(NativePhysicalContestKind.Overrun))
            with { Follow = new("follow", 5, 5, 30) };
        var denied = NativePhysicalManeuverResolution.Plan(actor, overrun, new MissingGrantAuthority());
        Assert.Equal("ineligible", denied.Status);
        Assert.Null(denied.ActivityState);
        Assert.True(actor.PrimaryActionAvailable);
        Assert.Equal(0m, actor.MovementSpent);
        var attack = Activity(true);
        var trip = Request(attack, NativePhysicalManeuverKind.Trip, Contest(NativePhysicalContestKind.Trip));
        Assert.Equal("ineligible", NativePhysicalManeuverResolution.Plan(attack, trip, new MissingGrantAuthority()).Status);
        var reposition = Request(attack, NativePhysicalManeuverKind.Reposition, Contest(NativePhysicalContestKind.Reposition));
        Assert.Equal("ineligible", NativePhysicalManeuverResolution.Plan(attack, reposition, new MissingGrantAuthority()).Status);
    }

    private static NativeCombatActivityState Activity(bool attack = false,
        string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        return !attack ? a : NativeCombatActivityResolution.Plan(a,
            new("sequence", a.Revision, a.EncounterId, a.ActorId, a.TurnId, "attack",
                NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
                AttackCapacityGrants: [new("extra", 2)]), new Authority()).State!;
    }
    private static NativePhysicalContestRequest Contest(NativePhysicalContestKind kind, int roll = 18,
        string targetSize = "size.medium") => new("encounter", "contest", "maneuver", kind,
            new("actor", "size.medium", roll, 0, 0, 0),
            new("target", targetSize, 8, 0, 0, 0));
    private static NativePhysicalManeuverRequest Request(NativeCombatActivityState a,
        NativePhysicalManeuverKind kind, NativePhysicalContestRequest? contest = null) =>
        new("encounter", "maneuver-event", a.ActorId, "target", "maneuver", a.Revision,
            kind, "size.medium", "size.medium",
            AttackSequenceId: kind is NativePhysicalManeuverKind.Trip or NativePhysicalManeuverKind.Shove
                or NativePhysicalManeuverKind.Reposition ? "sequence" : null,
            Contact: kind == NativePhysicalManeuverKind.Trip ? new("touch", true) : null, Contest: contest,
            TripAttackReplacementGrantId: kind == NativePhysicalManeuverKind.Trip ? "fixture-explicit-trip-grant" : null);
    private static NativePhysicalManeuverPlan Apply(NativeCombatActivityState a, NativePhysicalManeuverRequest r)
    {
        var result = NativePhysicalManeuverResolution.Plan(a, r, new Authority());
        Assert.Equal("resolved", result.Status);
        return result;
    }
    private static void Reject(NativeCombatActivityState a, NativePhysicalManeuverRequest r, string status, bool allow = true)
    {
        var result = NativePhysicalManeuverResolution.Plan(a, r, new Authority(allow));
        Assert.Equal(status, result.Status);
        Assert.Null(result.ActivityState);
        Assert.Null(result.Displacement);
        Assert.Null(result.Condition);
    }

    [Fact]
    public void TripConsumesOneAttackOnHitOrMissAndOnlySuccessAppliesProne()
    {
        var a = Activity(true);
        var r = Request(a, NativePhysicalManeuverKind.Trip, Contest(NativePhysicalContestKind.Trip));
        Reject(a, r with { TripAttackReplacementGrantId = null }, "ineligible");
        var hit = Apply(a, r);
        Assert.True(hit.Succeeded);
        Assert.Equal("condition.prone", hit.Condition!.ConditionId);
        Assert.Equal(1, hit.ActivityState!.AttackSequences[0].Remaining);
        var miss = Apply(a, r with { Contact = new("touch", false), Contest = null });
        Assert.False(miss.Succeeded);
        Assert.Null(miss.Condition);
        Assert.Equal(1, miss.ActivityState!.AttackSequences[0].Remaining);
        var tied = Apply(a, r with { Contest = Contest(NativePhysicalContestKind.Trip, 8) });
        Assert.False(tied.Succeeded);
        Assert.Null(tied.Condition);
        Assert.Equal(1, tied.ActivityState!.AttackSequences[0].Remaining);
        Reject(a, r with { TargetSizeId = "size.huge", Contact = new("touch", false), Contest = null }, "ineligible");
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.Shove, NativePhysicalContestKind.Shove)]
    [InlineData(NativePhysicalManeuverKind.Reposition, NativePhysicalContestKind.Reposition)]
    public void AttackReplacementDisplacementUsesFixedAllowanceAndActualClearDistance(
        NativePhysicalManeuverKind kind, NativePhysicalContestKind check)
    {
        var a = Activity(true);
        var r = Request(a, kind, Contest(check)) with { Displacement = new(5, 3, true) };
        var result = Apply(a, r);
        Assert.Equal(5m, result.DisplacementAllowance);
        Assert.Equal(3m, result.Displacement!.Distance);
        Assert.True(result.Displacement.StoppedByObstruction);
        Assert.Equal(0m, result.ActivityState!.MovementSpent);
        Assert.Equal(1, result.ActivityState.AttackSequences[0].Remaining);
        Reject(a, r with { Displacement = new(10, 10, false) }, "invalid-input");
        var tied = Apply(a, r with { Contest = Contest(check, 8), Displacement = null });
        Assert.False(tied.Succeeded);
        Assert.Null(tied.Displacement);
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.BullRush, NativePhysicalContestKind.BullRush)]
    public void TogetherMovementPaysActionApproachAndActualFollow(
        NativePhysicalManeuverKind kind, NativePhysicalContestKind check)
    {
        var a = Activity();
        var r = Request(a, kind, Contest(check)) with
        {
            Approach = new("approach", 5, 5, 30), Displacement = new(15, 10, true),
            Follow = new("follow", 10, 20, 30)
        };
        var result = Apply(a, r);
        Assert.Equal(15m, result.DisplacementAllowance);
        Assert.Equal(10m, result.Displacement!.Distance);
        Assert.Equal(25m, result.ActivityState!.MovementSpent);
        Assert.False(result.ActivityState.PrimaryActionAvailable);
        Reject(a, r with { Follow = new("follow", 5, 5, 30) }, "invalid-input");
        Reject(a, r with { Follow = new("follow", 10, 30, 30) }, "unavailable");
        var fail = Apply(a, r with { Contest = Contest(check, 8), Follow = null, Displacement = null });
        Assert.False(fail.Succeeded);
        Assert.Equal(5m, fail.ActivityState!.MovementSpent);
        Assert.False(fail.ActivityState.PrimaryActionAvailable);
    }

    [Fact]
    public void OverrunAllowsLargeTargetAndFailedPassageStopsBeforeOccupiedSpace()
    {
        var a = Activity();
        var r = Request(a, NativePhysicalManeuverKind.Overrun, Contest(NativePhysicalContestKind.Overrun, 20, "size.huge"))
            with { TargetSizeId = "size.huge", Approach = new("approach", 5, 5, 30), Follow = new("pass", 10, 20, 30) };
        var result = Apply(a, r);
        Assert.True(result.PassageAuthorized);
        Assert.Equal(25m, result.ActivityState!.MovementSpent);
        Assert.False(result.ActivityState.PrimaryActionAvailable);
        var failed = Apply(a, r with { Contest = Contest(NativePhysicalContestKind.Overrun, 8, "size.huge"), Follow = null });
        Assert.True(failed.StopsBeforeOccupiedSpace);
        Assert.Equal(5m, failed.ActivityState!.MovementSpent);
    }

    [Fact]
    public void TumbleOnlyPaysMovementAndUsesReflexDc()
    {
        var a = Activity();
        var r = Request(a, NativePhysicalManeuverKind.Tumble) with
            { Tumble = new("skill", 13, 3), Follow = new("pass", 5, 10, 30) };
        var result = Apply(a, r);
        Assert.True(result.PassageAuthorized);
        Assert.True(result.ActivityState!.PrimaryActionAvailable);
        Assert.Equal(10m, result.ActivityState.MovementSpent);
        var fail = Apply(a, r with { Tumble = new("skill", 12, 3), Follow = null });
        Assert.True(fail.StopsBeforeOccupiedSpace);
        Assert.Equal(a, fail.ActivityState);
    }

    [Fact]
    public void ExactIdentityAuthorityAndSizeLimitsAreEnforced()
    {
        var a = Activity(true);
        var r = Request(a, NativePhysicalManeuverKind.Reposition, Contest(NativePhysicalContestKind.Reposition)) with
            { Displacement = new(5, 5, false) };
        Reject(a, r, "unauthorized", false);
        Reject(a, r with { ExpectedActivityRevision = a.Revision + 1 }, "stale-revision");
        Reject(a, r with { TargetSizeId = "size.huge" }, "ineligible");
        Reject(a, r with { Contest = Contest(NativePhysicalContestKind.Shove) }, "invalid-input");
        Reject(a, r with { Follow = new(r.EventId, 5, 5, 30) }, "invalid-input");
    }

    private sealed class SettlementAuthority(bool allowCondition = true, bool allowEvent = true) :
        INativePhysicalManeuverExecutionAuthority, INativeCombatTimedContestAuthority,
        INativeCombatTimedAbilityCheckAuthority, INativeCombatTimedRollAuthority,
        INativeMovementInterruptionAuthority, INativeMovementContinuationAuthority, INativeOverrunCancellationAuthority,
        INativeCriticalAttackEvidenceAuthority, INativePaidTripCriticalZeroAuthority, INativeDirectZeroAuthority,
        INativeSpecializedZeroAuthority, INativeContactAdjudicationAuthority, INativeContactReplacementAuthority,
        INativeHistoricalContactZeroAuthority, INativeGrappleExecutionAuthority,
        INativeMovementResponseGeometryAuthority, INativeMovementAttackSettlementAuthority
    {
        internal NativeMovementResponseGeometry? Geometry { get; set; }
        internal NativeMovementAttackGrant? IssuedMovementAttack { get; set; }
        internal NativeVerifiedCombatAttackRequest? HistoricalMovementAttack { get; set; }
        internal bool MovementAttackConsumed { get; set; }
        public NativeMovementResponseGeometry? LoadGeometry(NativeCombatActivityState mover,
            NativeCombatActivityState reactor, NativeCombatEventState events, NativeMovementResponseGeometryRequest request) => Geometry;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState reactor, NativeCombatActivityState mover,
            NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
            NativeMovementAttackSettlementRequest r) =>
            Receive && !MovementAttackConsumed && r.Grant == IssuedMovementAttack && r.Attack == HistoricalMovementAttack;
        internal bool VerifyZeroContinuation { get; set; } = true;
        public bool AuthorizesHistoricalContactZero(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeHistoricalContactZero zero) => VerifyZeroContinuation;
        public NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeConditionOccurrenceSnapshot conditions,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> activities, long mapping,
            NativeGrappleExecutionRequest r) => History;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeConditionOccurrenceSnapshot conditions,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> activities, long mapping,
            NativeGrappleExecutionRequest r, NativeGrappleExecutionPlan candidate) => Receive;
        internal bool VerifyReplacement { get; set; } = true;
        public bool AuthorizesContactReplacement(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeCombatEventState e, NativeContactReplacementRequest r) => VerifyReplacement;
        public bool CanReceiveContactReplacementAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeCombatEventState e, NativeContactReplacementRequest r,
            NativeContactReplacementPlan p) => Receive;
        public bool AuthorizesHistoricalContactReplacement(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeContactReplacementCommitment p) => VerifyReplacement;
        internal bool VerifyGmContact { get; set; } = true;
        public bool AuthorizesContactAdjudication(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeVerifiedCriticalAttackRequest r,
            NativeHistoricalContactAdjudication gm) => VerifyGmContact;
        public bool AuthorizesPaidTripCriticalZero(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, NativePaidTripCriticalZeroRequest r) => VerifyCriticalContact;
        public bool AuthorizesDirectZero(NativeCatalogSnapshot c, NativeHealthState h,
            NativeCombatRecoveryRequest r, NativeHealthResult p) => VerifyCriticalContact;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot m, NativeMagicConcentrationDamageEvidence r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot m, NativeMagicLifecycleEvent r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => allowCondition;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => Receive;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext t, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long rev, NativeCombatSpecializedDamageRequest r) => true;
        public bool AuthorizesSpecializedZero(NativeCatalogSnapshot c, NativeCombatTargetContext t, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long rev, NativeCombatSpecializedZeroRequest r) => VerifyCriticalContact;
        internal bool VerifyCriticalContact { get; set; } = true;
        public bool Authorizes(NativeCriticalChainRequest r) => VerifyCriticalContact;
        public bool AuthorizesCriticalAttack(NativeCatalogSnapshot c, NativeVerifiedCriticalAttackRequest r) => VerifyCriticalContact;
        public bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
            NativeCombatMovementResponseRequest request) => true;
        internal NativeOverrunBypassReceipt? Bypass { get; set; }
        public NativeOverrunBypassReceipt? LoadOverrunBypass(NativeCombatActivityState mover,
            NativeCombatActivityState reactor, NativeCombatMovementResponseRequest request) => Bypass;
        public bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
            NativeCombatEventState events, NativeMovementInterruptionRequest request) => true;
        public bool Authorizes(NativeCombatActivityState mover, NativeCombatEventState events,
            NativeCombatActivityCommand movement, NativeCombatEventCommand checkpoint) => true;
        public bool Authorizes(NativeCombatActivityState a, NativePhysicalManeuverRequest r) => true;
        public NativePhysicalManeuverCapability? LoadCapability(NativeCombatActivityState a, NativePhysicalManeuverRequest r) =>
            Grant(a, r);
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand r) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand r) => allowEvent;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allowCondition;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a, NativeForcedDisplacementRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a,
            NativePhysicalManeuverSettlementRequest r) => true;
        public NativeOverrunCommitment? LoadPendingOverrun(NativeCatalogSnapshot c, NativeCombatActivityState mover,
            NativeCombatActivityState target, NativeCombatEventState events, string receiptId) => History?.PaidOverrun;
        public bool CanReceiveCancellationAtomically(NativeCatalogSnapshot c, NativeCombatActivityState mover,
            NativeCombatActivityState target, NativeCombatEventState events, NativeOverrunCancellationRequest request,
            NativeOverrunCancellationPlan candidate) => Receive;
        internal NativeManeuverHistoricalEvidence? History { get; set; }
        internal bool Receive { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long revision, NativeCombatEventState e) => true;
        public NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativePhysicalManeuverExecutionRequest r) => History;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, NativeCombatEventState e,
            IReadOnlyList<NativeCombatActivityState> activities, long revision, NativePhysicalManeuverExecutionRequest r,
            NativePhysicalManeuverExecutionPlan p) => Receive;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r, NativeCombatTimedContestPlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState? b,
            NativeCombatEventState e, long revision, NativeCombatTimedAbilityCheckRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState? b,
            NativeCombatEventState e, long revision, NativeCombatTimedAbilityCheckRequest r, NativeCombatTimedAbilityCheckPlan p) => true;
    }

    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }
    private static NativeCombatEventState Events(NativePhysicalManeuverRequest r) =>
        new("encounter", 2, [new(new(r.EventId, r.ActorId, r.SourceId, NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.Before)]);
    private static NativeCombatEventCommand Complete(NativePhysicalManeuverRequest r) =>
        new("complete", 2, "encounter", NativeCombatEventOperation.Resolve, r.EventId,
            EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TripReceivesOnlyActualProneAndCommitsOneReplacement(bool hit)
    {
        var c = Catalog();
        var a = Activity(true);
        var g = new NativeGrappleState("encounter", 0, []);
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0,
            [new("target", "condition.prone", "independent")]);
        var m = Request(a, NativePhysicalManeuverKind.Trip, hit ? Contest(NativePhysicalContestKind.Trip) : null)
            with { Contact = new("touch", hit) };
        var e = Events(m);
        var r = new NativePhysicalManeuverSettlementRequest(m, Complete(m), 0, 0,
            ConditionEventId: hit ? "apply-prone" : null);
        var result = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [], r, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(1, result.Maneuver!.ActivityState!.AttackSequences[0].Remaining);
        Assert.Equal(hit, result.Maneuver.Succeeded);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        if (hit)
        {
            Assert.Equal(2, result.Conditions!.Snapshot!.Roots.Count);
            Assert.Contains(new NativeConditionOccurrence("target", "condition.prone", m.EventId),
                result.Conditions.Snapshot.Roots);
        }
        else Assert.Null(result.Conditions);
        Assert.Single(s.Roots);
        Assert.Equal(2, a.AttackSequences[0].Remaining);
        var denied = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [], r,
            new SettlementAuthority(allowEvent: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Maneuver);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Events);
        Assert.Equal("invalid-input", NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [],
            r with { ConditionEventId = hit ? null : "invented-prone" }, new SettlementAuthority()).Status);
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.Shove, NativePhysicalContestKind.Shove)]
    [InlineData(NativePhysicalManeuverKind.Reposition, NativePhysicalContestKind.Reposition)]
    public void DisplacingReplacementReceivesExactPathAndHoldBreak(
        NativePhysicalManeuverKind kind, NativePhysicalContestKind contest)
    {
        var c = Catalog();
        var a = Activity(true);
        var g = new NativeGrappleState("encounter", 0, [new("hold", "actor", "target", "hand", true)]);
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0,
            [new("target", "condition.grappled", "hold"), new("target", "condition.pinned", "hold")]);
        var m = Request(a, kind, Contest(contest)) with { Displacement = new(5, 3, true) };
        var e = Events(m);
        var checkpoint = Complete(m);
        var d = new NativeForcedDisplacementRequest("encounter", m.EventId, m.ActorId, m.SourceId, m.TargetId,
            "path", 5, 3, true, 0, 0, [new("hold", 5, 5, 8, 5, "reach", "break")],
            checkpoint, "remove-hold-conditions");
        var r = new NativePhysicalManeuverSettlementRequest(m, checkpoint, 0, 0, Displacement: d);
        var result = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a], r, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3m, result.Position!.Distance);
        Assert.Empty(result.Grapples!.Holds);
        Assert.Empty(result.Conditions!.Snapshot!.Roots);
        Assert.Equal(1, result.Maneuver!.ActivityState!.AttackSequences[0].Remaining);
        Assert.Equal(0m, result.Maneuver.ActivityState.MovementSpent);
        Assert.Equal("break", Assert.Single(result.BreakReceiptIds!));
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal("invalid-input", NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a],
            r with { Displacement = d with { ClearDistance = 5 } }, new SettlementAuthority()).Status);
        Assert.Equal("reevaluation-required", NativePhysicalManeuverSettlement.Plan(c, a, g, s,
            e with { Stack = [e.Stack[0] with { NeedsReevaluation = true }] }, [a], r, new SettlementAuthority()).Status);
        var rejected = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a], r,
            new SettlementAuthority(allowCondition: false));
        Assert.Equal("unauthorized", rejected.Status);
        Assert.Null(rejected.Maneuver);
        Assert.Null(rejected.Position);
        Assert.Null(rejected.Grapples);
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.BullRush, NativePhysicalContestKind.BullRush)]
    public void CoupledMovementEvaluatesBothMovingEndpointsOnceAndSpendsOnlyActorMovement(
        NativePhysicalManeuverKind kind, NativePhysicalContestKind contest)
    {
        var c = Catalog();
        var a = Activity();
        var g = new NativeGrappleState("encounter", 0,
            [new("together", "actor", "target", "hand"),
             new("reciprocal", "target", "actor", "hand"),
             new("stationary", "third", "actor", "hand", true)]);
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0,
            [new("target", "condition.grappled", "together"), new("actor", "condition.grappled", "reciprocal"),
             new("actor", "condition.grappled", "stationary"), new("actor", "condition.pinned", "stationary")]);
        var third = NativeCombatActivityResolution.Initialize("encounter", "third",
            NativeActionBudgetExperiment.Independent).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target",
            NativeActionBudgetExperiment.Independent).State!;
        // Fixture authority verifies the applicable movement/hold restrictions
        // and the already-completed approach. Geometry is joint, not two exits.
        var m = Request(a, kind, Contest(contest)) with
            { Displacement = new(15, 10, true), Follow = new("follow", 10, 20, 30) };
        var e = Events(m);
        var joint = new NativeCoupledManeuverEvidence("actor-path", "path",
            [new("together", 5, 5, 5, 5, "joint-one"),
             new("reciprocal", 5, 5, 5, 5, "joint-two"),
             new("stationary", 5, 5, 15, 5, "joint-three", "break")], "remove");
        var r = new NativePhysicalManeuverSettlementRequest(m, Complete(m), 0, 0, Coupled: joint);
        var result = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third], r, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(20m, result.Maneuver!.ActivityState!.MovementSpent);
        Assert.False(result.Maneuver.ActivityState.PrimaryActionAvailable);
        Assert.Equal(10m, result.CoupledPosition!.ActorMovement!.Distance);
        Assert.Equal(10m, result.CoupledPosition.Target.Distance);
        Assert.Equal(NativeCombatMovementCause.OwnMovementOrAction, result.CoupledPosition.ActorCause);
        Assert.Equal(NativeCombatMovementCause.ForcedDisplacement, result.CoupledPosition.Target.Cause);
        Assert.Equal(new[] { "together", "reciprocal" }, result.Grapples!.Holds.Select(x => x.Id).ToArray());
        Assert.Equal(2, result.Conditions!.Snapshot!.Roots.Count);
        Assert.Equal("break", Assert.Single(result.BreakReceiptIds!));
        Assert.Equal(0m, target.MovementSpent);
        Assert.Equal(0m, a.MovementSpent);
        Assert.Equal("adjudication-required", NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third],
            r with { Coupled = joint with { HoldReach = [joint.HoldReach[0], joint.HoldReach[1]] } },
            new SettlementAuthority()).Status);
        Assert.Equal("invalid-input", NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third],
            r with { Coupled = joint with { HoldReach = [joint.HoldReach[0], joint.HoldReach[1],
                joint.HoldReach[2] with { BreakEventId = "follow" }] } }, new SettlementAuthority()).Status);
        var denied = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third],
            r, new SettlementAuthority(allowEvent: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.CoupledPosition);
        Assert.Null(denied.Maneuver);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        var fail = m with { Contest = Contest(contest, 8), Displacement = null, Follow = null };
        result = NativePhysicalManeuverSettlement.Plan(c, a, g, s, Events(fail), [a, target, third],
            new(fail, Complete(fail), 0, 0), new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Maneuver!.Succeeded);
        Assert.False(result.Maneuver.ActivityState!.PrimaryActionAvailable);
        Assert.Null(result.CoupledPosition);
        Assert.Same(g, result.Grapples);
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.Overrun)]
    [InlineData(NativePhysicalManeuverKind.Tumble)]
    public void PassageUsesExactActorPathAndRetainsOnlyApplicableHolds(NativePhysicalManeuverKind kind)
    {
        var c = Catalog();
        var a = Activity();
        var g = new NativeGrappleState("encounter", 0,
            [new("hold", "third", "actor", "hand"), new("unrelated", "third", "target", "other")]);
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0,
            [new("actor", "condition.grappled", "hold"), new("target", "condition.grappled", "unrelated")]);
        var third = NativeCombatActivityResolution.Initialize("encounter", "third",
            NativeActionBudgetExperiment.Independent).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target",
            NativeActionBudgetExperiment.Independent).State!;
        bool overrun = kind == NativePhysicalManeuverKind.Overrun;
        // Authority verifies actual permission to move despite the hold,
        // clearance, legal endpoint and already-completed approach.
        var m = Request(a, kind, overrun ? Contest(NativePhysicalContestKind.Overrun) : null) with
        {
            Tumble = overrun ? null : new("skill", 13, 3),
            Follow = new("pass", 5, 10, 30)
        };
        var e = Events(m);
        var through = new NativePassageManeuverEvidence("path",
            [new("hold", 5, 5, 10, 5, "reach", "break")], "remove");
        var r = new NativePhysicalManeuverSettlementRequest(m, Complete(m), 0, 0, Passage: through);
        var result = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third], r, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Maneuver!.PassageAuthorized);
        Assert.Equal(10m, result.Maneuver.ActivityState!.MovementSpent);
        Assert.Equal(!overrun, result.Maneuver.ActivityState.PrimaryActionAvailable);
        Assert.Equal("actor", result.PassagePosition!.ActorId);
        Assert.Equal("target", result.PassagePosition.OccupantId);
        Assert.Equal(5m, result.PassagePosition.Movement.Distance);
        Assert.Equal(NativeCombatMovementCause.OwnMovementOrAction, result.PassagePosition.Cause);
        Assert.Null(result.Position);
        Assert.Equal("unrelated", Assert.Single(result.Grapples!.Holds).Id);
        Assert.Equal("unrelated", Assert.Single(result.Conditions!.Snapshot!.Roots).SourceOccurrenceId);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(0m, target.MovementSpent);
        Assert.Equal("invalid-input", NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third],
            r with { Passage = null }, new SettlementAuthority()).Status);
        Assert.Equal("adjudication-required", NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third],
            r with { Passage = through with { HoldReach = [] } }, new SettlementAuthority()).Status);
        Assert.Equal("reevaluation-required", NativePhysicalManeuverSettlement.Plan(c, a, g, s,
            e with { Stack = [e.Stack[0] with { NeedsReevaluation = true }] }, [a, target, third], r,
            new SettlementAuthority()).Status);
        var denied = NativePhysicalManeuverSettlement.Plan(c, a, g, s, e, [a, target, third], r,
            new SettlementAuthority(allowEvent: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.PassagePosition);
        Assert.Null(denied.Maneuver);
        Assert.Null(denied.Grapples);
        var fail = m with { Contest = overrun ? Contest(NativePhysicalContestKind.Overrun, 8) : null,
            Tumble = overrun ? null : new("skill", 12, 3), Follow = null };
        result = NativePhysicalManeuverSettlement.Plan(c, a, g, s, Events(fail), [a, target, third],
            new(fail, Complete(fail), 0, 0), new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Maneuver!.StopsBeforeOccupiedSpace);
        Assert.False(result.Maneuver.PassageAuthorized);
        Assert.Equal(0m, result.Maneuver.ActivityState!.MovementSpent);
        Assert.Equal(!overrun, result.Maneuver.ActivityState.PrimaryActionAvailable);
        Assert.Null(result.PassagePosition);
        Assert.Same(g, result.Grapples);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Trip, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Shove, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Reposition, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.BullRush, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Overrun, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Tumble, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Trip, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Shove, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Reposition, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.BullRush, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Overrun, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Tumble, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Trip, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Shove, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Reposition, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.BullRush, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Overrun, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativePhysicalManeuverKind.Tumble, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Trip, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Shove, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Reposition, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.BullRush, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Overrun, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativePhysicalManeuverKind.Tumble, true)]
    public void ActualTimedRollReceivesManeuverWithoutReclaimingHistoricalEvidence(string policy, NativePhysicalManeuverKind kind, bool failed)
    {
        var c = Catalog();
        bool replace = kind is NativePhysicalManeuverKind.Trip or NativePhysicalManeuverKind.Shove or NativePhysicalManeuverKind.Reposition;
        bool coupled = kind is NativePhysicalManeuverKind.BullRush or NativePhysicalManeuverKind.Drag;
        bool passage = kind is NativePhysicalManeuverKind.Overrun or NativePhysicalManeuverKind.Tumble;
        bool tumble = kind == NativePhysicalManeuverKind.Tumble;
        var a = Activity(replace, policy);
        var b = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var g = NativeGrappleResolution.Initialize("encounter");
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        bool missedContact = failed && kind == NativePhysicalManeuverKind.Trip;
        var m = Request(a, kind, tumble || missedContact ? null :
            Contest(Enum.Parse<NativePhysicalContestKind>(kind.ToString()), failed ? 5 : 18)) with {
            Contact = kind == NativePhysicalManeuverKind.Trip ? new("touch", !missedContact) : null,
            Displacement = failed ? null : coupled ? new(10, 10, false) :
                kind is NativePhysicalManeuverKind.Shove or NativePhysicalManeuverKind.Reposition ? new(5, 3, true) : null,
            Follow = failed ? null : coupled ? new("follow", 10, 10, 30) : passage ? new("follow", 5, 10, 30) : null
        };
        var e = Events(m);
        var authority = new SettlementAuthority();
        NativeCombatTimedActivityScope Scope(string actor) => new(c.RulesetId, c.Fingerprint, actor + "-effects", 0, []);
        NativeCombatEventCommand RollCheckpoint(string receipt) => new(receipt + "-checkpoint", e.Revision,
            "encounter", NativeCombatEventOperation.Provisional, m.EventId, EvidenceId: receipt);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 3,
            new("actor", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                "target", 0));
        NativeContactReplacementCommitment? paidReplacement = null;
        if (kind == NativePhysicalManeuverKind.Trip)
        {
            var declaration = new NativeContactReplacementRequest(NativeContactReplacementKind.Trip, mapping,
                new(m.EventId, a.Revision, "encounter", "actor", a.TurnId, m.SourceId,
                    NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: m.AttackSequenceId),
                RollCheckpoint("paid"), g.Revision, TripGrantId: m.TripAttackReplacementGrantId);
            var paid = NativeContactReplacement.Plan(c, a, b, g, e, 3, declaration, authority);
            Assert.Equal("ready-for-owner-commit", paid.Status);
            paidReplacement = paid.Commitment!;
            a = paid.Activity!;
            e = paid.Events!;
            m = m with { ExpectedActivityRevision = a.Revision };
            Assert.Equal(1, a.AttackSequences[0].Remaining);
        }
        NativeCombatTimedRollPlan? contact = null;
        NativeCombatTimedContestPlan? contest = null;
        NativeCombatTimedAbilityCheckPlan? skill = null;
        if (kind == NativePhysicalManeuverKind.Trip)
        {
            var attack = new NativeVerifiedCombatAttackRequest("encounter", m.EventId, "actor", "target", m.SourceId,
                c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 6, 0,
                    NativeCombatWeaponQualification.Proficient), missedContact ? 2 : 15, null, NativeDefenseProfile.Touch,
                new Dictionary<string, int>());
            contact = NativeCombatTimedRoll.Plan(c, a, e, 0,
                new("actor-effects", 0, "touch", new("encounter", "touch", "actor",
                    NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target"), RollCheckpoint("touch"),
                    a.Revision, Attack: attack, PaidReplacement: paidReplacement), authority);
            Assert.Equal("ready-for-owner-commit", contact.Status);
            Assert.Equal(!missedContact, contact.Attack!.Attack!.Hit);
            e = contact.Events!;
        }
        string receipt;
        if (missedContact) receipt = "touch";
        else if (tumble)
        {
            receipt = "skill";
            skill = NativeCombatTimedAbilityCheck.Plan(c, a, e, 0,
                new(Scope("actor"), new("actor", "dexterity", failed ? 12 : 13, null, []), m.SourceId, receipt,
                    a.Revision, 0, RollCheckpoint(receipt), "skill.tumble", new("target", b.Revision, 3)), authority, b);
            Assert.Equal("ready-for-owner-commit", skill.Status);
            m = m with { Tumble = skill.Tumble };
            e = skill.Events!;
        }
        else
        {
            receipt = "contest-roll";
            contest = NativeCombatTimedContest.Plan(c, a, b, e, 0, 0,
                new(m.Contest!, Scope("actor"), Scope("target"),
                    new("actor", "strength", failed ? 5 : 18, null, []), new("target", "strength", 8, null, []),
                    a.Revision, b.Revision, receipt, RollCheckpoint(receipt)), authority);
            Assert.Equal("ready-for-owner-commit", contest.Status);
            Assert.Equal(!failed, contest.Contest!.Succeeded);
            e = contest.Events!;
        }
        authority.History = new(contact, contest, skill, PaidReplacement: paidReplacement);
        var cp = Complete(m) with { ExpectedRevision = e.Revision };
        var settlement = new NativePhysicalManeuverSettlementRequest(m, cp, s.Revision, g.Revision,
            ConditionEventId: !failed && kind == NativePhysicalManeuverKind.Trip ? "prone" : null,
            Displacement: !failed && replace && kind != NativePhysicalManeuverKind.Trip ?
                new("encounter", m.EventId, m.ActorId, m.SourceId, m.TargetId, "path", 5, 3, true, 0, 0, [], cp) : null,
            Coupled: !failed && coupled ? new("actor-path", "path", []) : null,
            Passage: !failed && passage ? new("path", [],
                OverrunScope: kind == NativePhysicalManeuverKind.Overrun ? new("passage-sequence", "entry") : null) : null);

        var r = new NativePhysicalManeuverExecutionRequest(mapping, settlement, receipt);
        NativePhysicalManeuverExecutionPlan Plan(NativePhysicalManeuverExecutionRequest request,
            NativeCombatEventState? state = null) =>
            NativePhysicalManeuverExecution.Plan(c, a, b, g, s, state ?? e, [a, b], 3, request, authority);
        if (kind == NativePhysicalManeuverKind.Overrun)
        {
            var savedHistory = authority.History!;
            var scope = new NativeOverrunPassageScope("split-sequence", "split-entry");
            var movementOpening = new NativeCombatEventOpening("passage-window", "actor", m.SourceId,
                NativeCombatEventKind.Activity, "declared-path", ParentId: m.EventId, Timing: NativeCombatEventPhase.During);
            var pre = r with { OverrunPreFollow = scope,
                Settlement = new(m with { Follow = null }, new("open-passage", e.Revision, "encounter",
                    NativeCombatEventOperation.Open, movementOpening.ActivityId, movementOpening), s.Revision, g.Revision) };
            var prepared = Plan(pre);
            if (failed)
            {
                Assert.Equal("ineligible", prepared.Status);
                Assert.Null(prepared.Envelope);
                Assert.Null(prepared.OverrunCommitment);
            }
            else
            {
                Assert.Equal("ready-for-owner-commit", prepared.Status);
                var commitment = Assert.IsType<NativeOverrunCommitment>(prepared.OverrunCommitment);
                var mover = prepared.Settlement!.Maneuver!.ActivityState!;
                Assert.False(mover.PrimaryActionAvailable);
                Assert.Equal(0m, mover.MovementSpent);
                Assert.Null(prepared.Settlement.PassagePosition);
                Assert.True(commitment.Bypass.PendingPassage);
                Assert.Contains(commitment.Bypass.ReceiptId, prepared.Envelope!.NewReceiptIds);
                Assert.DoesNotContain(receipt, prepared.Envelope.NewReceiptIds);
                Assert.DoesNotContain("contest", prepared.Envelope.NewReceiptIds);
                var current = prepared.Settlement.Events!;
                var trip = new NativeCombatMovementResponseRequest("encounter", movementOpening.ActivityId,
                    "exit", "exit-facts", NativeCombatMovementResponseKind.OrdinaryTrip,
                    NativeCombatMovementCause.OwnMovementOrAction, true, false, true, true, false,
                    TripPassage: new("split-sequence", "split-entry", "target", true, true, commitment.Bypass.ReceiptId));
                authority.Bypass = commitment.Bypass;
                Assert.Equal("suppressed", NativeCombatMovementResponses.Evaluate(mover, b, trip, authority).Status);
                Assert.Equal("invalid-input", NativeCombatMovementResponses.Evaluate(mover, b,
                    trip with { MovementEventId = "other" }, authority).Status);
                var opportunity = trip with { Kind = NativeCombatMovementResponseKind.OrdinaryOpportunityAttack, TripPassage = null };
                Assert.Equal("eligible", NativeCombatMovementResponses.Evaluate(mover, b, opportunity, authority).Status);
                NativeMovementReachMeasurement Reach(decimal feet, string id) => new("ordinary-reach", feet, 5, id);
                authority.Geometry = new("encounter", movementOpening.ActivityId, "actor", "target",
                    "exit", "exit-facts", "positions", 7, "split-sequence", 3, NativeCombatMovementCause.OwnMovementOrAction,
                    Reach(5, "before"), Reach(10, "after"), true, true, true, true, false,
                    new("encounter", "actor", "target", "split-sequence", "split-entry", mover.TurnId, 1,
                        Reach(10, "entry-before"), Reach(5, "entry-after"), NativeCombatMovementCause.OwnMovementOrAction, true),
                    commitment.Bypass.ReceiptId);
                var geometryRequest = new NativeMovementResponseGeometryRequest("positions", 7, current.Revision,
                    mover.Revision, b.Revision, trip);
                Assert.Equal("suppressed", NativeMovementResponseGeometryReceiving.Plan(mover, b, current, geometryRequest, authority).Status);
                var geometryAttack = NativeMovementResponseGeometryReceiving.Plan(mover, b, current,
                    geometryRequest with { Response = opportunity }, authority);
                Assert.Equal("eligible", geometryAttack.Status);
                Assert.Equal(new NativeCombatExecutionRevision("position", "positions", 7, 7), geometryAttack.PositionRead);
                var reaction = NativeMovementInterruptionResolution.Begin(mover, b, current,
                    new(geometryAttack.Response!, mover.Revision, new("opportunity", b.Revision, "encounter", "target",
                        b.TurnId, "opportunity", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction),
                        new("open-opportunity", current.Revision, "encounter", NativeCombatEventOperation.Open, "opportunity",
                            new("opportunity", "target", "opportunity", NativeCombatEventKind.Reaction,
                                "exit", NativeCombatTriggerKind.Event, movementOpening.ActivityId,
                                NativeCombatEventPhase.Before, "exit-facts", "reaction-resource"))), authority);
                Assert.Equal("resolved", reaction.Status);
                var reactor = reaction.Reactor!;
                Assert.False(reactor.Budget.ReactionAvailable);
                current = reaction.Events!;
                authority.IssuedMovementAttack = reaction.OrdinaryAttack!;
                NativeCombatEventState AdvanceOpportunity(NativeCombatEventCommand command)
                {
                    var advanced = NativeCombatEventResolution.Plan(current, command, authority);
                    Assert.Equal("resolved", advanced.Status);
                    return advanced.State!;
                }
                current = AdvanceOpportunity(new("opportunity-ready", current.Revision, "encounter",
                    NativeCombatEventOperation.Provisional, "opportunity", EvidenceId: "grant-ready"));
                current = AdvanceOpportunity(new("open-opportunity-attack", current.Revision, "encounter",
                    NativeCombatEventOperation.Open, "opportunity-attack", new("opportunity-attack", "target",
                        "opportunity", NativeCombatEventKind.Activity, "attack-opening", ParentId: "opportunity",
                        Timing: NativeCombatEventPhase.During)));
                var attack = new NativeVerifiedCombatAttackRequest("encounter", "opportunity-attack", "target", "actor",
                    "opportunity", c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
                    new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                        NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
                var rolled = NativeCombatTimedRoll.Plan(c, reactor, current, 0,
                    new("target-effects", 0, "opportunity-roll",
                        new("encounter", "opportunity-roll", "target", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "actor"),
                        new("opportunity-roll-cp", current.Revision, "encounter", NativeCombatEventOperation.Provisional,
                            "opportunity-attack", EvidenceId: "opportunity-roll"), reactor.Revision, Attack: attack), authority);
                Assert.Equal("ready-for-owner-commit", rolled.Status);
                current = rolled.Events!;
                authority.HistoricalMovementAttack = rolled.CommittedAttack!;
                var health = new NativeHealthState("actor-health", 5, 30, 20, null, false, false, []);
                var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
                var damage = new NativeCombatHealthSettlementRequest(new("encounter", "opportunity-damage", "opportunity",
                    "actor", health.OwnerId, health.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Attack,
                    5, Attack: rolled.CommittedAttack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
                    magic.ScopeId, magic.Revision, []);
                var attackRequest = new NativeMovementAttackSettlementRequest(reaction.OrdinaryAttack!, reactor.Revision,
                    mover.Revision, rolled.CommittedAttack!, new("finish-opportunity-attack", current.Revision, "encounter",
                        NativeCombatEventOperation.Resolve, "opportunity-attack", EvidenceId: "opportunity-hit",
                        Outcome: NativeCombatEventOutcome.Completed), damage);
                NativeMovementAttackSettlementPlan SettleAttack() =>
                    NativeMovementAttackSettlement.Plan(c, reactor, mover, current, health, magic, attackRequest, authority);
                authority.Receive = false;
                var refusedAttack = SettleAttack();
                Assert.Equal("unauthorized", refusedAttack.Status);
                Assert.Null(refusedAttack.Damage);
                Assert.Null(refusedAttack.ConsumedGrant);
                authority.Receive = true;
                var acceptedAttack = SettleAttack();
                Assert.Equal("resolved", acceptedAttack.Status);
                Assert.Equal(15, acceptedAttack.Damage!.Health!.CurrentHitPoints);
                Assert.Equal(reaction.OrdinaryAttack, acceptedAttack.ConsumedGrant);
                authority.MovementAttackConsumed = true;
                Assert.Equal("unauthorized", SettleAttack().Status);
                var receivedHealth = acceptedAttack.Damage.Health!;
                current = acceptedAttack.Events!;
                current = AdvanceOpportunity(new("close-opportunity-attack", current.Revision, "encounter",
                    NativeCombatEventOperation.Close, "opportunity-attack", EvidenceId: "attack-closed"));
                Assert.True(current.Stack[^1].NeedsReevaluation);
                current = AdvanceOpportunity(new("reevaluate-opportunity", current.Revision, "encounter",
                    NativeCombatEventOperation.Reevaluate, "opportunity", EvidenceId: "attack-received",
                    Reevaluation: NativeCombatReevaluation.Continue));
                current = NativeCombatEventResolution.Plan(current, new("resolve-opportunity", current.Revision,
                    "encounter", NativeCombatEventOperation.Resolve, "opportunity",
                    EvidenceId: "opportunity-outcome", Outcome: NativeCombatEventOutcome.Completed), authority).State!;
                current = NativeCombatEventResolution.Plan(current, new("close-opportunity", current.Revision,
                    "encounter", NativeCombatEventOperation.Close, "opportunity", EvidenceId: "closed-opportunity"), authority).State!;
                Assert.True(current.Stack[^1].NeedsReevaluation);
                authority.History = savedHistory with { PaidOverrun = commitment };
                NativePhysicalManeuverExecutionPlan Finish(NativeCombatEventState state, NativePhysicalManeuverRequest maneuver,
                    NativeOverrunPassageScope requestedScope) =>
                    NativePhysicalManeuverExecution.Plan(c, mover, reactor, g, s, state, [mover, reactor], 3,
                        r with { Settlement = new(maneuver, new("finish-passage", state.Revision, "encounter",
                            NativeCombatEventOperation.Resolve, movementOpening.ActivityId,
                            EvidenceId: "actual-passage", Outcome: NativeCombatEventOutcome.Completed),
                            s.Revision, g.Revision, Passage: new("actual-passage", [], OverrunScope: requestedScope)) }, authority);
                var follow = m with { EventId = movementOpening.ActivityId, ExpectedActivityRevision = mover.Revision };
                Assert.Equal("reevaluation-required", Finish(current, follow, scope).Status);
                var cancellation = new NativeOverrunCancellationRequest(commitment.Bypass.ReceiptId,
                    mover.Revision, reactor.Revision, new("cancel-passage", current.Revision,
                        "encounter", NativeCombatEventOperation.Reevaluate, movementOpening.ActivityId,
                        EvidenceId: "no-longer-legal", Reevaluation: NativeCombatReevaluation.Cancel));
                NativeOverrunCancellationPlan Cancel(NativeOverrunCancellationRequest request) =>
                    NativePhysicalOverrunCancellation.Plan(c, mover, reactor, current, request, authority);
                Assert.Equal("stale-revision", Cancel(cancellation with { ExpectedMoverRevision = mover.Revision - 1 }).Status);
                Assert.Equal("unauthorized", Cancel(cancellation with { BypassReceiptId = "other" }).Status);
                authority.Receive = false;
                var refused = Cancel(cancellation);
                Assert.Equal("owner-transaction-unavailable", refused.Status);
                Assert.Null(refused.Events);
                Assert.Null(refused.InvalidatedBypassReceiptId);
                authority.Receive = true;
                var cancelled = Cancel(cancellation);
                Assert.Equal("ready-for-owner-commit", cancelled.Status);
                Assert.Equal(commitment.Bypass.ReceiptId, cancelled.InvalidatedBypassReceiptId);
                Assert.Equal(m.EventId, cancelled.ParentEventId);
                Assert.Equal(NativeCombatEventOutcome.Cancelled, cancelled.Events!.Stack[^1].Outcome);
                Assert.Equal(NativeCombatEventOutcome.Cancelled, cancelled.Outcome);
                foreach (var (reevaluate, outcome) in new[] {
                    (NativeCombatReevaluation.Fail, NativeCombatEventOutcome.Failed),
                    (NativeCombatReevaluation.Delay, NativeCombatEventOutcome.Delayed) })
                {
                    var terminal = Cancel(cancellation with { Cancellation = cancellation.Cancellation with {
                        CommandId = "settle-" + outcome, EvidenceId = "disposition-" + outcome, Reevaluation = reevaluate } });
                    Assert.Equal("ready-for-owner-commit", terminal.Status);
                    Assert.Equal(outcome, terminal.Outcome);
                    Assert.Equal(outcome, terminal.Events!.Stack[^1].Outcome);
                    Assert.Equal(commitment.Bypass.ReceiptId, terminal.InvalidatedBypassReceiptId);
                    Assert.Equal("invalid-timing", Finish(terminal.Events!, follow, scope).Status);
                }
                Assert.Equal("invalid-timing", Cancel(cancellation with { Cancellation = cancellation.Cancellation with {
                    Reevaluation = NativeCombatReevaluation.Continue } }).Status);
                Assert.False(mover.PrimaryActionAvailable);
                Assert.Equal(0m, mover.MovementSpent);
                Assert.False(reactor.Budget.ReactionAvailable);
                Assert.Equal("invalid-timing", Finish(cancelled.Events!, follow, scope).Status);
                current = NativeCombatEventResolution.Plan(current, new("resume-passage", current.Revision,
                    "encounter", NativeCombatEventOperation.Reevaluate, movementOpening.ActivityId,
                    EvidenceId: "verified-remaining-path", Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
                foreach (var outcome in new[] { NativeCombatEventOutcome.Failed,
                    NativeCombatEventOutcome.Delayed, NativeCombatEventOutcome.Cancelled })
                {
                    var terminal = Cancel(cancellation with { Cancellation = new("terminal-" + outcome, current.Revision,
                        "encounter", NativeCombatEventOperation.Resolve, movementOpening.ActivityId,
                        EvidenceId: "terminal-evidence-" + outcome, Outcome: outcome) });
                    Assert.Equal("ready-for-owner-commit", terminal.Status);
                    Assert.Equal(outcome, terminal.Outcome);
                    Assert.Equal(commitment.Bypass.ReceiptId, terminal.InvalidatedBypassReceiptId);
                    Assert.Equal("invalid-timing", Finish(terminal.Events!, follow, scope).Status);
                }
                Assert.Equal("invalid-timing", Cancel(cancellation with { Cancellation = new("terminal-completed",
                    current.Revision, "encounter", NativeCombatEventOperation.Resolve, movementOpening.ActivityId,
                    EvidenceId: "completed", Outcome: NativeCombatEventOutcome.Completed) }).Status);
                Assert.Equal("invalid-input", Finish(current, follow, scope with { MovementSequenceId = "other" }).Status);
                authority.Receive = false;
                Assert.Equal("owner-transaction-unavailable", Finish(current, follow, scope).Status);
                authority.Receive = true;
                var finished = Finish(current, follow, scope);
                Assert.Equal("ready-for-owner-commit", finished.Status);
                Assert.False(finished.Settlement!.Maneuver!.ActivityState!.PrimaryActionAvailable);
                Assert.Equal(10m, finished.Settlement.Maneuver.ActivityState.MovementSpent);
                Assert.False(finished.Settlement.OverrunBypass!.PendingPassage);
                Assert.Equal(m.EventId, finished.Settlement.OverrunBypass.OverrunEventId);
                Assert.DoesNotContain(m.EventId, finished.Envelope!.NewReceiptIds);
                Assert.DoesNotContain(movementOpening.ActivityId, finished.Envelope.NewReceiptIds);
                Assert.DoesNotContain(receipt, finished.Envelope.NewReceiptIds);
                Assert.Contains("follow", finished.Envelope.NewReceiptIds);
                Assert.DoesNotContain("opportunity-damage", finished.Envelope.NewReceiptIds);
                Assert.DoesNotContain("opportunity-roll", finished.Envelope.NewReceiptIds);
                Assert.Equal(15, receivedHealth.CurrentHitPoints);
                Assert.True(authority.MovementAttackConsumed);
                Assert.Equal("invalid-timing", Finish(finished.Settlement.Events!, follow, scope).Status);
                authority.History = savedHistory;
                authority.Bypass = null;
            }
        }
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(!failed, result.Settlement!.Maneuver!.Succeeded);
        if (!failed && kind == NativePhysicalManeuverKind.Overrun)
        {
            var bypass = Assert.IsType<NativeOverrunBypassReceipt>(result.Settlement.OverrunBypass);
            Assert.Contains(bypass.ReceiptId, result.Envelope!.NewReceiptIds);
            Assert.Equal("follow", bypass.PassageEventId);
            var mover = result.Settlement.Maneuver.ActivityState!;
            var response = new NativeCombatMovementResponseRequest("encounter", "remaining-move", "exit", "exit-facts",
                NativeCombatMovementResponseKind.OrdinaryTrip, NativeCombatMovementCause.OwnMovementOrAction,
                true, false, true, true, false,
                TripPassage: new("passage-sequence", "entry", "target", true, true, bypass.ReceiptId));
            Assert.Equal("evidence-required", NativeCombatMovementResponses.Evaluate(mover, b, response, authority).Status);
            authority.Bypass = bypass;
            Assert.Equal("suppressed", NativeCombatMovementResponses.Evaluate(mover, b, response, authority).Status);
            Assert.Equal("eligible", NativeCombatMovementResponses.Evaluate(mover, b, response with {
                Kind = NativeCombatMovementResponseKind.OrdinaryOpportunityAttack, TripPassage = null }, authority).Status);
            Assert.Equal("invalid-input", NativeCombatMovementResponses.Evaluate(mover, b, response with {
                TripPassage = response.TripPassage! with { MovementSequenceId = "later" } }, authority).Status);
        }
        else Assert.Null(result.Settlement.OverrunBypass);
        if (failed)
        {
            Assert.Null(result.Settlement.Conditions);
            Assert.Null(result.Settlement.Position);
            Assert.Null(result.Settlement.PassagePosition);
            Assert.Null(result.Settlement.CoupledPosition);
            Assert.Same(g, result.Settlement.Grapples);
            Assert.Equal(0m, result.Settlement.Maneuver.ActivityState!.MovementSpent);
            Assert.Equal(passage, result.Settlement.Maneuver.StopsBeforeOccupiedSpace);
            Assert.DoesNotContain("follow", result.Envelope!.NewReceiptIds);
            Assert.DoesNotContain("prone", result.Envelope.NewReceiptIds);
        }
        Assert.Equal(NativeCombatEventPhase.After, result.Settlement.Events!.Stack[^1].Phase);
        Assert.DoesNotContain(receipt, result.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("contest", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("touch", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain(result.Envelope.Revisions, x => x.Domain == "timed-effects");
        Assert.Contains(result.Envelope.Revisions, x => x.Domain == "activity" &&
            x.OwnerId == "target" && x.ExpectedRevision == x.CandidateRevision);
        if (replace) Assert.Equal(1, result.Settlement.Maneuver.ActivityState!.AttackSequences[0].Remaining);
        else Assert.Equal(tumble, result.Settlement.Maneuver.ActivityState!.PrimaryActionAvailable);
        if (tumble || paidReplacement is not null) Assert.DoesNotContain(m.EventId, result.Envelope.NewReceiptIds);
        else Assert.Contains(m.EventId, result.Envelope.NewReceiptIds);
        Assert.Equal("invalid-timing", Plan(r with { HistoricalRollReceiptId = "wrong" }).Status);
        Assert.Equal("reevaluation-required", Plan(r,
            e with { Stack = [e.Stack[^1] with { NeedsReevaluation = true }] }).Status);
        var aliasedCheckpoint = cp with { CommandId = receipt + "-checkpoint" };
        Assert.Equal("duplicate-event", Plan(r with { Settlement = settlement with {
            Resolution = aliasedCheckpoint,
            Displacement = settlement.Displacement is { } d ? d with { Resolution = aliasedCheckpoint } : null
        } }).Status);
        authority.Receive = false;
        var denied = Plan(r);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.Settlement);
        authority.Receive = true;
        Assert.Equal("invalid-timing", Plan(r with { Settlement = settlement with {
            Resolution = cp with { ExpectedRevision = result.Settlement.Events.Revision } } },
            result.Settlement.Events).Status);
        authority.History = null;
        Assert.Equal("unauthorized", Plan(r).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, 0)]
    [InlineData(NativeActionBudgetExperiment.Independent, 1)]
    [InlineData(NativeActionBudgetExperiment.Independent, 2)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 0)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 1)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 2)]
    [InlineData(NativeActionBudgetExperiment.Independent, 3)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 3)]
    [InlineData(NativeActionBudgetExperiment.Independent, 4)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 4)]
    [InlineData(NativeActionBudgetExperiment.Independent, 5)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 5)]
    [InlineData(NativeActionBudgetExperiment.Independent, 6)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 6)]
    public void NativePassageTripReceivesPaidReactionAndActualHistoricalContact(string policy, int outcome)
    {
        var c = Catalog();
        var authority = new SettlementAuthority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        b = NativeCombatActivityResolution.Plan(b, new("target-start", b.Revision, "encounter", "target",
            "target-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        // Disengage paid on this turn does not protect against Trip from a
        // reactor whose reach the mover entered after the turn began.
        bool disengage = outcome is 0 or 2;
        if (disengage)
        {
            var paidDisengage = NativeCombatActivityResolution.Plan(b, new("disengage", b.Revision,
                "encounter", "target", "target-turn", "disengage", NativeCombatActivityKind.Disengage,
                NativeCombatPayment.PrimaryAction), authority);
            Assert.Equal("resolved", paidDisengage.Status);
            b = paidDisengage.State!;
        }
        const string source = NativeMovementTripGrant.NativeSourceId;
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("movement", "target", "move", NativeCombatEventKind.Activity, "path"), NativeCombatEventPhase.Before)]);
        var response = new NativeCombatMovementResponseRequest("encounter", "movement", "exit", "exit-facts",
            NativeCombatMovementResponseKind.OrdinaryTrip, NativeCombatMovementCause.OwnMovementOrAction,
            true, false, true, true, false, TripPassage: new("path-sequence", "entry", "actor", true, true));
        NativeMovementReachMeasurement Reach(decimal feet, string id) => new("ordinary-reach", feet, 5, id);
        var geometry = new NativeMovementResponseGeometry("encounter", "movement", "target", "actor",
            "exit", "exit-facts", "positions", 7, "path-sequence", 3, NativeCombatMovementCause.OwnMovementOrAction,
            Reach(5, "before"), Reach(10, "after"), true, true, true, true, false,
            new("encounter", "target", "actor", "path-sequence", "entry", b.TurnId, 1,
                Reach(10, "entry-before"), Reach(5, "entry-after"), NativeCombatMovementCause.OwnMovementOrAction, true));
        var geometryRequest = new NativeMovementResponseGeometryRequest("positions", 7, e.Revision,
            b.Revision, a.Revision, response);
        if (disengage)
        {
            authority.Geometry = geometry;
            Assert.Equal("adjudication-required", NativeMovementResponseGeometryReceiving.Plan(b, a, e, geometryRequest, authority).Status);
            var start = new NativeMovementEndpointEvidence("encounter", "target", "actor", b.TurnId!, "turn-start",
                Reach(5, "start"), true);
            var end = new NativeMovementEndpointEvidence("encounter", "target", "actor", b.TurnId!, "path-sequence",
                Reach(10, "end"), false);
            authority.Geometry = geometry with { TurnStart = start, Endpoint = end };
            Assert.Equal("suppressed", NativeMovementResponseGeometryReceiving.Plan(b, a, e, geometryRequest, authority).Status);
            Assert.Equal("suppressed", NativeMovementResponseGeometryReceiving.Plan(b, a, e,
                geometryRequest with { Response = response with { Kind = NativeCombatMovementResponseKind.OrdinaryOpportunityAttack,
                    TripPassage = null } }, authority).Status);
            geometry = geometry with { TurnStart = start with { Reach = Reach(10, "outside-at-start") }, Endpoint = end };
        }
        authority.Geometry = geometry;
        var projected = NativeMovementResponseGeometryReceiving.Plan(b, a, e, geometryRequest, authority);
        Assert.Equal("eligible", projected.Status);
        Assert.Equal(new NativeCombatExecutionRevision("position", "positions", 7, 7), projected.PositionRead);
        response = projected.Response!;
        var opening = new NativeCombatEventOpening("trip-reaction", "actor", source, NativeCombatEventKind.Reaction,
            "exit", NativeCombatTriggerKind.Event, "movement", NativeCombatEventPhase.Before, "exit-facts", "resource");
        var begin = NativeMovementInterruptionResolution.Begin(b, a, e,
            new(response, b.Revision, new("trip-reaction", a.Revision, "encounter", "actor",
                a.TurnId, source, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction),
                new("open-trip", e.Revision, "encounter", NativeCombatEventOperation.Open, "trip-reaction", opening)), authority);
        Assert.Equal("resolved", begin.Status);
        Assert.NotNull(begin.Trip);
        Assert.Null(begin.OrdinaryAttack);
        a = begin.Reactor!;
        e = begin.Events!;
        Assert.False(a.Budget.ReactionAvailable);
        Assert.Empty(a.AttackSequences);
        bool fumble = outcome >= 5;
        bool hit = outcome != 0 && !fumble, success = outcome >= 2 && !fumble;
        bool critical = outcome >= 3;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "trip-reaction", "actor", "target", source,
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 6, 0,
                NativeCombatWeaponQualification.Proficient), fumble ? 1 : critical ? 20 : hit ? 15 : 2, null, NativeDefenseProfile.Touch,
            new Dictionary<string, int>());
        NativeCombatEventCommand RollCheckpoint(string receipt) => new(receipt + "-checkpoint", e.Revision,
            "encounter", NativeCombatEventOperation.Provisional, "trip-reaction", EvidenceId: receipt);
        var roll = new NativeCombatTimedRollRequest("actor-effects", 0, "touch",
            new("encounter", "touch", "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target"),
            RollCheckpoint("touch"), a.Revision, Attack: attack, PaidTrip: begin.Trip);
        Assert.Equal("invalid-timing", NativeCombatTimedRoll.Plan(c, a, e, 0,
            roll with { PaidTrip = null }, authority).Status);
        var contact = NativeCombatTimedRoll.Plan(c, a, e, 0, roll, authority);
        Assert.Equal("ready-for-owner-commit", contact.Status);
        Assert.Equal(hit, contact.Attack!.Attack!.Hit);
        e = contact.Events!;
        NativePhysicalContestRequest? check = null;
        NativeCombatTimedContestPlan? contest = null;
        string receipt = "touch";
        if (hit)
        {
            receipt = "contest-roll";
            check = Contest(NativePhysicalContestKind.Trip, success ? 18 : 8) with { SourceId = source };
            NativeCombatTimedActivityScope Scope(string who) => new(c.RulesetId, c.Fingerprint, who + "-effects", 0, []);
            contest = NativeCombatTimedContest.Plan(c, a, b, e, 0, 0,
                new(check, Scope("actor"), Scope("target"),
                    new("actor", "strength", success ? 18 : 8, null, []), new("target", "strength", 8, null, []),
                    a.Revision, b.Revision, receipt, RollCheckpoint(receipt)), authority);
            Assert.Equal("ready-for-owner-commit", contest.Status);
            Assert.Equal(success, contest.Contest!.Succeeded);
            e = contest.Events!;
        }
        NativeVerifiedCriticalAttackRequest? criticalContact = critical
            ? new(contact.CommittedAttack!, new("encounter", "trip-reaction", "actor",
                NativeCriticalRollScope.Attack, outcome is 4 or 5 or 6, outcome is 4 or 5 or 6, fumble ? 1 : 20, true,
                contact.CommittedAttack!.CriticalThreatMinimum, outcome switch { 4 => [20, 2], 5 => [2], 6 => [1, 2], _ => [] }, "target"),
                "critical-contact")
            : null;
        NativeHistoricalContactAdjudication? gm = null;
        if (fumble)
        {
            var consequence = NativeVerifiedCriticalAttack.Resolve(c, criticalContact!, authority).Consequence!;
            Assert.Equal(NativeCriticalOutcome.GmAdjudication, consequence.Outcome);
            var received = NativeCombatEventResolution.Plan(e, RollCheckpoint("gm-received"), authority);
            Assert.Equal("resolved", received.Status);
            var envelope = new NativeCombatExecutionEnvelope(c.RulesetId, c.Fingerprint, "encounter", "actor", "target",
                source, "trip-reaction", "gm-received", "gm-received-checkpoint",
                ["gm-received", "gm-received-checkpoint"],
                [new("events", "encounter", e.Revision, received.State!.Revision)]);
            gm = new("critical-contact", consequence, envelope, received.State!, ["gm-effect"]);
            receipt = "gm-received";
            e = received.State!;
        }
        var history = new NativeManeuverHistoricalEvidence(contact, contest, PaidTrip: begin.Trip,
            CriticalContact: criticalContact, ContactAdjudication: gm);
        authority.History = history;
        var m = new NativePhysicalManeuverRequest("encounter", "trip-reaction", "actor", "target", source, a.Revision,
            NativePhysicalManeuverKind.Trip, "size.medium", "size.medium", Contact: new("touch", hit), Contest: check);
        var cp = Complete(m) with { ExpectedRevision = e.Revision };
        var g = NativeGrappleResolution.Initialize("encounter");
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 3,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, "target", 0));
        var r = new NativePhysicalManeuverExecutionRequest(mapping,
            new(m, cp, s.Revision, g.Revision, ConditionEventId: success ? "prone" : null), receipt);
        NativePhysicalManeuverExecutionPlan Finish() =>
            NativePhysicalManeuverExecution.Plan(c, a, b, g, s, e, [a, b], 3, r, authority);
        authority.History = history with { PaidTrip = null };
        Assert.Equal("invalid-input", Finish().Status);
        authority.History = history with { PaidTrip = begin.Trip! with { TargetId = "other" } };
        Assert.Equal("invalid-input", Finish().Status);
        if (critical)
        {
            authority.History = history with { CriticalContact = null };
            Assert.Equal("critical-resolution-required", Finish().Status);
            authority.History = history with { CriticalContact = criticalContact! with { CriticalEvidenceId = "touch" } };
            Assert.Equal("invalid-input", Finish().Status);
            if (!fumble)
            {
                authority.History = history with { CriticalContact = criticalContact! with {
                    Chain = criticalContact.Chain with { Enabled = true, ScopeEnabled = true, EscalationFaces = [20, 20] } } };
                Assert.Equal("receiver-required", Finish().Status);
            }
            else
            {
                authority.History = history with { ContactAdjudication = null };
                Assert.Equal("receiver-required", Finish().Status);
                authority.History = history with { ContactAdjudication = gm! with { ConsequenceReceiptIds = ["touch"] } };
                Assert.Equal("invalid-input", Finish().Status);
                authority.History = history;
                authority.VerifyGmContact = false;
                Assert.Equal("unauthorized", Finish().Status);
                authority.VerifyGmContact = true;
            }
            authority.History = history;
            authority.VerifyCriticalContact = false;
            Assert.Equal("unauthorized", Finish().Status);
            authority.VerifyCriticalContact = true;
        }
        authority.History = history;
        authority.Receive = false;
        Assert.Equal("owner-transaction-unavailable", Finish().Status);
        authority.Receive = true;
        var result = Finish();
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(success, result.Settlement!.Maneuver!.Succeeded);
        Assert.Equal(a, result.Settlement.Maneuver.ActivityState);
        Assert.DoesNotContain(m.EventId, result.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("touch", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("critical-contact", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("gm-effect", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("gm-received", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("entry", result.Envelope.NewReceiptIds);
        if (success)
            Assert.Contains(new NativeConditionOccurrence("target", "condition.prone", m.EventId),
                result.Settlement.Conditions!.Snapshot!.Roots);
        else Assert.Null(result.Settlement.Conditions);
        var closed = NativeCombatEventResolution.Plan(result.Settlement.Events!,
            new("close-trip", result.Settlement.Events!.Revision, "encounter", NativeCombatEventOperation.Close,
                m.EventId, EvidenceId: "trip-closed"), authority);
        Assert.Equal("resolved", closed.Status);
        Assert.True(closed.State!.Stack[^1].NeedsReevaluation);
        var move = new NativeCombatActivityCommand("movement", b.Revision, "encounter", "target", b.TurnId,
            "move", NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 30);
        Assert.Equal("reevaluation-required", NativeMovementContinuation.Commit(b, closed.State, move,
            new("resume-move", closed.State.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "movement", EvidenceId: "remaining-path"), authority).Status);
        Assert.False(a.Budget.ReactionAvailable);
        Assert.Equal(0m, b.MovementSpent);
        // The fixture owner adjudicates the current path after receiving the
        // actual Trip or GM consequence, not a universal stop-on-prone rule.
        bool cancel = success || fumble;
        var retainedConditions = result.Settlement.Conditions?.Snapshot ?? s;
        Assert.Equal(success, retainedConditions.Roots.Contains(new("target", "condition.prone", m.EventId)));
        var resumed = NativeCombatEventResolution.Plan(closed.State, new("reevaluate-move", closed.State.Revision,
            "encounter", NativeCombatEventOperation.Reevaluate, "movement", EvidenceId: cancel ? "path-cancelled" : "path-reverified",
            Reevaluation: cancel ? NativeCombatReevaluation.Cancel : NativeCombatReevaluation.Continue), authority);
        Assert.Equal("resolved", resumed.Status);
        e = resumed.State!;
        var movementCheckpoint = new NativeCombatEventCommand("resume-move", e.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "movement", EvidenceId: "remaining-path");
        var continued = NativeMovementContinuation.Commit(b, e, move, movementCheckpoint, authority);
        if (cancel)
        {
            Assert.Equal("invalid-input", continued.Status);
            Assert.Null(continued.Activity);
        }
        else
        {
            Assert.Equal("resolved", continued.Status);
            b = continued.Activity!;
            e = continued.Events!;
            Assert.Equal(5m, b.MovementSpent);
            Assert.Equal("stale-revision", NativeMovementContinuation.Commit(b, e, move, movementCheckpoint, authority).Status);
            e = NativeCombatEventResolution.Plan(e, new("finish-move", e.Revision, "encounter",
                NativeCombatEventOperation.Resolve, "movement", EvidenceId: "moved",
                Outcome: NativeCombatEventOutcome.Completed), authority).State!;
        }
        var final = NativeCombatEventResolution.Plan(e, new("close-move", e.Revision, "encounter",
            NativeCombatEventOperation.Close, "movement", EvidenceId: "move-closed"), authority);
        Assert.Equal("resolved", final.Status);
        Assert.Empty(final.State!.Stack);
        Assert.Equal(cancel ? 0m : 5m, b.MovementSpent);
        Assert.False(a.Budget.ReactionAvailable);
        Assert.Equal(!disengage, b.PrimaryActionAvailable);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, 20, 0)]
    [InlineData(NativeActionBudgetExperiment.Independent, 1, 0)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 20, 0)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 1, 0)]
    [InlineData(NativeActionBudgetExperiment.Independent, 20, 1)]
    [InlineData(NativeActionBudgetExperiment.Independent, 1, 1)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 20, 1)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 1, 1)]
    [InlineData(NativeActionBudgetExperiment.Independent, 20, 2)]
    [InlineData(NativeActionBudgetExperiment.Independent, 1, 2)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 20, 2)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 1, 2)]
    public void PaidTripTripleCriticalReceivesActualMappedZeroBeforeFurtherManeuverDisposition(string policy, int die, int path)
    {
        var c = Catalog();
        var authority = new SettlementAuthority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        b = NativeCombatActivityResolution.Plan(b, new("target-start", b.Revision, "encounter", "target",
            "target-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        string source = path == 0 ? NativeMovementTripGrant.NativeSourceId : path == 1 ? "granted-trip" : "grapple";
        NativeMovementTripGrant? trip = null;
        NativeContactReplacementCommitment? replacement = null;
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("movement", "target", "move", NativeCombatEventKind.Activity, "path"), NativeCombatEventPhase.Before)]);
        var response = new NativeCombatMovementResponseRequest("encounter", "movement", "exit", "exit-facts",
            NativeCombatMovementResponseKind.OrdinaryTrip, NativeCombatMovementCause.OwnMovementOrAction,
            true, false, true, true, false, TripPassage: new("path-sequence", "entry", "actor", true, true));
        var opening = new NativeCombatEventOpening("trip-reaction", "actor", source, NativeCombatEventKind.Reaction,
            "exit", NativeCombatTriggerKind.Event, "movement", NativeCombatEventPhase.Before, "exit-facts", "resource");
        if (path == 0)
        {
            var begin = NativeMovementInterruptionResolution.Begin(b, a, e,
                new(response, b.Revision, new("trip-reaction", a.Revision, "encounter", "actor",
                    a.TurnId, source, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction),
                    new("open-trip", e.Revision, "encounter", NativeCombatEventOperation.Open, "trip-reaction", opening)), authority);
            Assert.Equal("resolved", begin.Status);
            a = begin.Reactor!;
            e = begin.Events!;
            trip = begin.Trip;
        }
        else
        {
            a = NativeCombatActivityResolution.Plan(a, new("actor-start", a.Revision, "encounter", "actor",
                "actor-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
            a = NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, "encounter", "actor",
                "actor-turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
                AttackCapacityGrants: [new("extra", 2)]), authority).State!;
            e = new("encounter", 1, [new(new("trip-reaction", "actor", source, NativeCombatEventKind.Activity,
                "replacement-opening"), NativeCombatEventPhase.Before)]);
            var targetMap = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 3,
                new("actor", "combatant-model.standard", "size.medium"),
                new("target", "combatant-model.complex", "size.medium"),
                new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                    "hp-owner", 5));
            var declaration = new NativeContactReplacementRequest(path == 1 ? NativeContactReplacementKind.Trip :
                NativeContactReplacementKind.Grapple, targetMap,
                new("trip-reaction", a.Revision, "encounter", "actor", a.TurnId, source,
                    NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
                new("pay-contact", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "trip-reaction",
                    EvidenceId: "paid-contact"), 0, HoldId: path == 2 ? "hold" : null,
                LimbId: path == 2 ? "hand" : null, TripGrantId: path == 1 ? "actual-trip-grant" : null);
            var empty = NativeGrappleResolution.Initialize("encounter");
            NativeContactReplacementPlan Pay(NativeContactReplacementRequest r) =>
                NativeContactReplacement.Plan(c, a, b, empty, e, 3, r, authority);
            authority.VerifyReplacement = false;
            Assert.Equal("unauthorized", Pay(declaration).Status);
            authority.VerifyReplacement = true;
            authority.Receive = false;
            var deniedPayment = Pay(declaration);
            Assert.Equal("owner-transaction-unavailable", deniedPayment.Status);
            Assert.Null(deniedPayment.Activity);
            Assert.Null(deniedPayment.Events);
            authority.Receive = true;
            Assert.Equal(2, a.AttackSequences[0].Remaining);
            var paid = Pay(declaration);
            Assert.True(paid.Status == "ready-for-owner-commit", paid.Status + ": " + paid.Reason);
            replacement = paid.Commitment!;
            a = paid.Activity!;
            e = paid.Events!;
            Assert.Equal(1, a.AttackSequences[0].Remaining);
            Assert.Equal("invalid-input", Pay(declaration).Status);
        }
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "trip-reaction", "actor", "target", source,
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 6, 0,
                NativeCombatWeaponQualification.Proficient), die, null, NativeDefenseProfile.Touch, new Dictionary<string, int>());
        var contact = NativeCombatTimedRoll.Plan(c, a, e, 0,
            new("actor-effects", 0, "touch",
                new("encounter", "touch", "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target"),
                new("touch-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "trip-reaction", EvidenceId: "touch"),
                a.Revision, Attack: attack, PaidTrip: trip, PaidReplacement: replacement), authority);
        Assert.Equal("ready-for-owner-commit", contact.Status);
        Assert.Equal("critical-resolution-required", contact.Attack!.Status);
        e = contact.Events!;
        attack = contact.CommittedAttack!;
        var chain = new NativeCriticalChainRequest("encounter", "trip-reaction", "actor",
            NativeCriticalRollScope.Attack, true, true, die, true, attack.CriticalThreatMinimum, [die, die], "target");
        var critical = new NativeVerifiedCriticalAttackRequest(attack, chain, "critical-contact");
        string recipient = die == 20 ? "target" : "actor";
        var h = new NativeHealthState("hp-owner", 5, 30, 12, new("temporary", 7), false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var g = NativeGrappleResolution.Initialize("encounter");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var state = new NativeCombatHealthExecutionState(h, magic, conditions, g, e, [a, b]);
        var actorBinding = new NativeCombatantBinding("actor", "combatant-model.standard", "size.medium");
        var targetBinding = die == 20 ? new NativeCombatantBinding("target", "combatant-model.complex", "size.medium") : actorBinding;
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 3,
            actorBinding, targetBinding, new(recipient, recipient, NativeCombatTargetKind.Creature,
                NativeCombatDamageReceiverKind.OrdinaryHealth, h.OwnerId, h.Revision));
        var evidence = new NativeDirectZeroEvidence("trip-reaction", critical.CriticalEvidenceId, CriticalChain: chain, Attack: attack);
        var recovery = new NativeCombatRecoveryRequest("encounter", recipient, h.OwnerId, source, c.RulesetId, c.Fingerprint,
            new("direct-zero", h.Revision, NativeHealthOperation.ReduceToZero), "zero-root", DirectZero: evidence);
        var cp = new NativeCombatEventCommand("zero-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
            "trip-reaction", EvidenceId: "zero-received");
        var consequences = new NativeConditionRelationshipRequest(new(
            new("zero-condition", "encounter", conditions.Revision,
                [new(new(recipient, "condition.unconscious", "zero-root"), true)]),
            magic.ScopeId, magic.Revision, []), g.Revision, []);
        var ordinary = new NativeCombatHealthExecutionRequest(cp, magic.ScopeId, magic.Revision, conditions.Revision, g.Revision,
            Recovery: recovery, Consequences: consequences);
        var request = new NativePaidTripCriticalZeroRequest(trip, contact, critical, mapping, 3, Ordinary: ordinary,
            Replacement: replacement);
        NativeCombatTargetExecutionPlan Plan(NativePaidTripCriticalZeroRequest r) =>
            NativePaidTripCriticalZero.Plan(c, a, b, e, 3, r, authority, state);
        if (trip is not null)
            Assert.Equal("invalid-input", Plan(request with { PaidTrip = trip with { TargetId = "other" } }).Status);
        else
        {
            Assert.Equal("invalid-input", Plan(request with { Replacement = null }).Status);
            authority.VerifyReplacement = false;
            Assert.Equal("unauthorized", Plan(request).Status);
            authority.VerifyReplacement = true;
        }
        Assert.Equal("invalid-input", Plan(request with { Ordinary = ordinary with {
            Checkpoint = cp with { EvidenceId = "touch" } } }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedMappingRevision = 2 }).Status);
        authority.Receive = false;
        var denied = Plan(request);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ordinary);
        authority.Receive = true;
        var settled = Plan(request);
        Assert.True(settled.Status == "ready-for-owner-commit", settled.Status + ": " + settled.Reason);
        Assert.Equal(0, settled.Ordinary!.Health!.CurrentHitPoints);
        Assert.Equal(h.TemporaryHitPoints, settled.Ordinary.Health.TemporaryHitPoints);
        Assert.Null(settled.Ordinary.Mitigation);
        Assert.Null(settled.Ordinary.DamageTriggers);
        Assert.Equal(recipient, settled.Ordinary.Envelope!.TargetId);
        Assert.Contains(new NativeConditionOccurrence(recipient, "condition.unconscious", "zero-root"),
            settled.Ordinary.Conditions!.Snapshot!.Roots);
        Assert.DoesNotContain("touch", settled.Ordinary.Envelope.NewReceiptIds);
        Assert.DoesNotContain("trip-reaction", settled.Ordinary.Envelope.NewReceiptIds);
        Assert.Equal(NativeCombatEventPhase.During, settled.Ordinary.Events!.Stack[^1].Phase);
        Assert.Equal("zero-received", settled.Ordinary.Events.Stack[^1].ProvisionalEvidenceId);
        if (path == 0)
        {
            Assert.False(a.Budget.ReactionAvailable);
            Assert.Empty(a.AttackSequences);
        }
        else Assert.Equal(1, a.AttackSequences[0].Remaining);
        Assert.Equal(12, h.CurrentHitPoints);
        // Alternative vitality remains an exact source-specific handoff.
        var special = new NativeCombatSpecializedZeroRequest("direct-zero", source, recipient, cp, evidence);
        var specialized = NativePaidTripCriticalZero.Plan(c, a, b, e, 3, request with {
            Recipient = mapping with { Target = mapping.Target with {
                ReceiverKind = NativeCombatDamageReceiverKind.SourceSpecific, ReceiverOwnerId = "special-owner",
                ProcedureId = "authored-vitality" } },
            Ordinary = null, Specialized = special }, authority);
        Assert.Equal("receiver-required", specialized.Status);
        Assert.Equal(special, specialized.SpecializedZero!.ExactEvidence);
        Assert.Null(specialized.Ordinary);

        // Actual fixture owner elects terminal cancellation after the
        // received zero consequence. This is not an automatic rule that
        // every triple contact cancels a maneuver or its parent movement.
        var receivedEvents = settled.Ordinary.Events!;
        var receivedState = state with {
            Health = settled.Ordinary.Health!, Magic = settled.Ordinary.Magic!,
            Conditions = settled.Ordinary.Conditions!.Snapshot!, Grapples = settled.Ordinary.Grapples!,
            Events = receivedEvents
        };
        Assert.Equal("invalid-input", NativePaidTripCriticalZero.Plan(c, a, b, receivedEvents,
            3, request, authority, receivedState).Status);

        // Independent branch: the trusted procedure owner can authorize
        // continued receiving only after it verifies the actual committed
        // non-damage consequence and any still-eligible opposed check.
        // This fixture does not create a universal rule that a zero-HP
        // creature may act or resist a contest.
        var current = receivedEvents;
        NativePhysicalContestRequest? check = null;
        NativeCombatTimedContestPlan? contested = null;
        string latest = "zero-received";
        if (die == 20)
        {
            check = Contest(path == 2 ? NativePhysicalContestKind.Grapple : NativePhysicalContestKind.Trip)
                with { SourceId = source };
            if (path == 2) check = check with {
                Initiator = check.Initiator with { BaseAttackBonus = 2 },
                Opponent = check.Opponent with { BaseAttackBonus = 2 }
            };
            var actorEffects = new NativeCombatTimedActivityScope(c.RulesetId, c.Fingerprint, "actor-effects", 0, []);
            var targetEffects = new NativeCombatTimedActivityScope(c.RulesetId, c.Fingerprint, "target-effects", 0, []);
            contested = NativeCombatTimedContest.Plan(c, a, b, current, 0, 0,
                new(check, actorEffects, targetEffects, new("actor", "strength", 18, null, []),
                    new("target", "strength", 8, null, ["condition.unconscious"]), a.Revision, b.Revision, "after-zero-contest",
                    new("after-zero-checkpoint", current.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "trip-reaction", EvidenceId: "after-zero-contest")), authority);
            Assert.Equal("ready-for-owner-commit", contested.Status);
            current = contested.Events!;
            latest = "after-zero-contest";
        }
        var history = new NativeManeuverHistoricalEvidence(contact, contested, PaidTrip: trip,
            CriticalContact: critical, PaidReplacement: replacement, ContactZero: new(request, settled));
        var maneuverMap = mapping with {
            TargetCombatant = new("target", "combatant-model.complex", "size.medium"),
            Target = new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                "target-health", 0)
        };
        var finish = new NativeCombatEventCommand("settle-after-zero", current.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "trip-reaction", EvidenceId: "maneuver-completed", Outcome: NativeCombatEventOutcome.Completed);
        var currentConditions = receivedState.Conditions;
        var currentGrapples = receivedState.Grapples;
        var tripCommand = new NativePhysicalManeuverRequest("encounter", "trip-reaction", "actor", "target", source,
            a.Revision, NativePhysicalManeuverKind.Trip, "size.medium", "size.medium",
            AttackSequenceId: path == 1 ? "sequence" : null, Contact: new("touch", die == 20), Contest: check,
            TripAttackReplacementGrantId: path == 1 ? "actual-trip-grant" : null);
        var grappleCommand = new NativeGrappleCommand("trip-reaction", currentGrapples.Revision, a.Revision,
            "actor", "target", source, NativeGrappleOperation.Initiate, "hold", "hand",
            AttackSequenceId: "sequence", Contest: check, Contact: new("touch", die == 20));
        (string Status, NativeCombatExecutionEnvelope? Envelope, NativeCombatActivityState? Activity) Continue()
        {
            if (path == 2)
            {
                var result = NativeGrappleExecution.Plan(c, a, b, currentGrapples, currentConditions, current, [a, b], 3,
                    new(maneuverMap, grappleCommand, finish, currentConditions.Revision, latest,
                        die == 20 ? "hold-root" : null), authority);
                return (result.Status, result.Envelope, result.Grapple?.ActivityState);
            }
            else
            {
                var result = NativePhysicalManeuverExecution.Plan(c, a, b, currentGrapples, currentConditions, current,
                    [a, b], 3, new(maneuverMap, new(tripCommand, finish, currentConditions.Revision,
                        currentGrapples.Revision, ConditionEventId: die == 20 ? "prone-root" : null), latest), authority);
                return (result.Status, result.Envelope, result.Settlement?.Maneuver?.ActivityState);
            }
        }
        authority.History = history with { ContactZero = null };
        Assert.Equal("receiver-required", Continue().Status);
        authority.History = history with { ContactZero = history.ContactZero! with {
            Received = settled with { Ordinary = settled.Ordinary with { Envelope =
                settled.Ordinary.Envelope! with { TargetId = "other" } } } } };
        Assert.Equal("invalid-input", Continue().Status);
        authority.History = history;
        authority.VerifyZeroContinuation = false;
        Assert.Equal("unauthorized", Continue().Status);
        authority.VerifyZeroContinuation = true;
        var continued = Continue();
        Assert.Equal("ready-for-owner-commit", continued.Status);
        Assert.Equal(a, continued.Activity);
        Assert.DoesNotContain("direct-zero", continued.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("zero-received", continued.Envelope.NewReceiptIds);
        Assert.DoesNotContain("trip-reaction", continued.Envelope.NewReceiptIds);

        var stop = new NativeCombatEventCommand("stop-trip", receivedEvents.Revision,
            "encounter", NativeCombatEventOperation.Resolve, "trip-reaction",
            EvidenceId: "trip-terminal", Outcome: NativeCombatEventOutcome.Cancelled);
        var terminal = NativeCombatEventResolution.Plan(receivedEvents, stop, authority);
        Assert.Equal("resolved", terminal.Status);
        Assert.Equal(NativeCombatEventOutcome.Cancelled, terminal.State!.Stack[^1].Outcome);
        var closed = NativeCombatEventResolution.Plan(terminal.State,
            new("close-trip", terminal.State.Revision, "encounter", NativeCombatEventOperation.Close,
                "trip-reaction", EvidenceId: "trip-closed"), authority);
        Assert.Equal("resolved", closed.Status);
        Assert.Equal(NativeCombatEventOutcome.Cancelled, closed.ClosedEvent!.Outcome);
        if (path == 0)
        {
            Assert.True(closed.State!.Stack[^1].NeedsReevaluation);
            var movement = new NativeCombatActivityCommand("movement", b.Revision, "encounter", "target",
                b.TurnId, "move", NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 30);
            Assert.Equal("reevaluation-required", NativeMovementContinuation.Commit(b, closed.State, movement,
                new("continue-move", closed.State.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "movement", EvidenceId: "remaining-path"), authority).Status);
        }
        else Assert.Empty(closed.State!.Stack);
        Assert.Equal(0, receivedState.Health.CurrentHitPoints);
        Assert.Equal(h.TemporaryHitPoints, receivedState.Health.TemporaryHitPoints);
        if (path == 0)
        {
            Assert.False(a.Budget.ReactionAvailable);
            Assert.Empty(a.AttackSequences);
        }
        else Assert.Equal(1, a.AttackSequences[0].Remaining);
        Assert.Equal(0m, b.MovementSpent);
    }

}
