using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMovementResponseGeometryTests
{
    private sealed class Authority(NativeMovementResponseGeometry? geometry,
        NativeOverrunBypassReceipt? bypass = null, bool allow = true, bool receive = true) :
        INativeMovementResponseGeometryAuthority, INativeCombatTimedActivityAuthority
    {
        public NativeMovementResponseGeometry? LoadGeometry(NativeCombatActivityState m,
            NativeCombatActivityState r, NativeCombatEventState e, NativeMovementResponseGeometryRequest request) => geometry;
        public NativeOverrunBypassReceipt? LoadOverrunBypass(NativeCombatActivityState m,
            NativeCombatActivityState r, NativeCombatMovementResponseRequest request) => bypass;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => allow;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => allow;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand cp) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, decimal speed) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r,
            NativeCombatTimedActivityPlan p) => receive;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r,
            NativeCombatTimedActivityPlan p) => receive;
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
    private static NativeMovementReachMeasurement Reach(decimal distance, string evidence) =>
        new("ordinary-melee-reach", distance, 5, evidence);
    private static NativeMovementResponseGeometry Geometry(NativeCombatActivityState mover) =>
        new("encounter", "movement", "mover", "reactor", "exit", "exit-evidence", "position", 7,
            "sequence", 3, NativeCombatMovementCause.OwnMovementOrAction, Reach(5, "before"), Reach(6, "after"),
            true, true, true, true, false, new("encounter", "mover", "reactor", "sequence",
                "entry", mover.TurnId, 1, Reach(6, "entry-before"), Reach(5, "entry-after"),
                NativeCombatMovementCause.OwnMovementOrAction, true));
    private static NativeCombatEventState Event(NativeCombatActivityState mover) =>
        new("encounter", 1, [new(new("movement", mover.ActorId, "move", NativeCombatEventKind.Activity,
            "opening"), NativeCombatEventPhase.Before)]);
    private static NativeCombatMovementResponseRequest Response(NativeCombatMovementResponseKind kind) =>
        new("encounter", "movement", "exit", "exit-evidence", kind,
            NativeCombatMovementCause.OwnMovementOrAction, false, false, false, false, true);

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void HistoricalEntryAndCurrentExitProjectTripAndOrdinaryReactionIndependently(string policy)
    {
        var a = new Authority(null);
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter", "mover",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), a).State!;
        var reactor = NativeCombatActivityResolution.Initialize("encounter", "reactor", policy).State!;
        var events = Event(mover);
        var g = Geometry(mover);
        var request = new NativeMovementResponseGeometryRequest("position", 7, events.Revision,
            mover.Revision, reactor.Revision, Response(NativeCombatMovementResponseKind.OrdinaryTrip));
        NativeMovementResponseGeometryPlan Plan(NativeMovementResponseGeometry? facts, NativeMovementResponseGeometryRequest? r = null,
            NativeOverrunBypassReceipt? bypass = null, NativeCombatEventState? e = null) =>
            NativeMovementResponseGeometryReceiving.Plan(mover, reactor, e ?? events, r ?? request, new Authority(facts, bypass));
        var trip = Plan(g);
        Assert.Equal("eligible", trip.Status);
        Assert.Equal("entry", trip.Response!.TripPassage!.EntryCheckpointId);
        Assert.True(trip.Response.WithinReachBefore);
        Assert.False(trip.Response.WithinReachAfter);
        Assert.True(trip.Response.PerceivesMover);
        Assert.Equal(new NativeCombatExecutionRevision("position", "position", 7, 7), trip.PositionRead);
        Assert.Equal("not-triggered", Plan(g with { Entry = null }).Status);
        Assert.Equal("not-triggered", Plan(g with { IntendsPassage = false }).Status);
        Assert.Equal("not-triggered", Plan(g with { Hostile = false }).Status);
        Assert.Equal("not-triggered", Plan(g with { AttemptedAfter = Reach(5, "still-in") }).Status);
        Assert.Equal("not-triggered", Plan(g with { Before = Reach(6, "outside"), AttemptedAfter = Reach(5, "entry") }).Status);
        Assert.Equal("not-triggered", Plan(g with { Entry = g.Entry! with { ContinuousPassage = false } }).Status);
        Assert.Equal("not-triggered", Plan(g with { Entry = g.Entry! with { Before = Reach(5, "already-in") } }).Status);
        Assert.Equal("invalid-input", Plan(g with { Entry = g.Entry! with { ReactorId = "other" } }).Status);
        Assert.Equal("invalid-input", Plan(g with { Entry = g.Entry! with { MovementSequenceId = "old-sequence" } }).Status);
        Assert.Equal("invalid-input", Plan(g with { Entry = g.Entry! with { SequenceOrdinal = 3 } }).Status);
        Assert.Equal("invalid-input", Plan(g with { Entry = g.Entry! with { After = Reach(5, "other") with {
            ReachScopeId = "temporary-contact-reach" } } }).Status);
        Assert.Equal("not-triggered", Plan(g with { Cause = NativeCombatMovementCause.ForcedDisplacement }).Status);
        Assert.Equal("stale-revision", Plan(g with { PositionRevision = 6 }).Status);
        Assert.Equal("evidence-required", Plan(null).Status);
        var interrupted = events with { Stack = [events.Stack[0] with { NeedsReevaluation = true }] };
        Assert.Equal("reevaluation-required", Plan(g, e: interrupted).Status);
        var bypass = new NativeOverrunBypassReceipt("bypass", "encounter", "mover", "reactor", mover.TurnId,
            "sequence", "entry", "overrun", "movement", "path", mover.Revision, true);
        var overrunning = g with { OverrunBypassReceiptId = "bypass" };
        Assert.Equal("suppressed", Plan(overrunning, bypass: bypass).Status);
        Assert.Equal("evidence-required", Plan(overrunning).Status);
        var oa = request with { Response = Response(NativeCombatMovementResponseKind.OrdinaryOpportunityAttack) };
        Assert.Equal("eligible", Plan(overrunning, oa, bypass).Status);
        Assert.Null(Plan(overrunning, oa, bypass).Response!.TripPassage);
        Assert.Equal("eligible", Plan(g with { Entry = null, IntendsPassage = false }, oa).Status);

        var paid = new NativeCombatActivityCommand("trip", reactor.Revision, "encounter", "reactor", reactor.TurnId,
            NativeMovementTripGrant.NativeSourceId, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var opening = new NativeCombatEventCommand("trip-open", events.Revision, "encounter", NativeCombatEventOperation.Open,
            "trip", new("trip", "reactor", NativeMovementTripGrant.NativeSourceId, NativeCombatEventKind.Reaction,
                "exit", NativeCombatTriggerKind.Event, "movement", NativeCombatEventPhase.Before, "exit-evidence", "resource"));
        var committed = NativeMovementInterruptionResolution.Begin(mover, reactor, events,
            new(trip.Response, mover.Revision, paid, opening), new Authority(g));
        Assert.Equal("resolved", committed.Status);
        Assert.NotNull(committed.Trip);
        Assert.Null(committed.OrdinaryAttack);
        Assert.False(committed.Reactor!.Budget.ReactionAvailable);
        Assert.True(reactor.Budget.ReactionAvailable);
        Assert.Equal(0m, mover.MovementSpent);

        // The same exact passage is projected and paid through the shared timed
        // receiver; no second Reaction or ordinary damaging attack is granted.
        var catalog = Catalog();
        var timedRequest = new NativeCombatTimedReactionRequest(
            new(catalog.RulesetId, catalog.Fingerprint, "effects", 4, []),
            new(request.Response, mover.Revision, paid, opening), request);
        var timed = NativeCombatTimedActivity.PlanMovementReaction(catalog, mover, reactor, events, 4,
            timedRequest, new Authority(g));
        Assert.Equal("ready-for-owner-commit", timed.Status);
        Assert.Equal(committed.Trip, timed.Trip);
        Assert.Null(timed.OrdinaryAttack);
        Assert.False(timed.Activity!.Budget.ReactionAvailable);
        Assert.Contains(trip.PositionRead!, timed.Envelope!.Revisions);
        Assert.Equal(committed.Events!.Revision, timed.Events!.Revision);
        var stale = NativeCombatTimedActivity.PlanMovementReaction(catalog, mover, reactor, events, 4,
            timedRequest, new Authority(g with { PositionRevision = 6 }));
        Assert.Equal("stale-revision", stale.Status);
        Assert.Null(stale.Trip);
        Assert.Null(stale.Envelope);
        var refused = NativeCombatTimedActivity.PlanMovementReaction(catalog, mover, reactor, events, 4,
            timedRequest, new Authority(g, receive: false));
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Trip);
        Assert.Null(refused.Activity);
        Assert.Null(refused.Envelope);
        Assert.True(reactor.Budget.ReactionAvailable);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void DisengageUsesVerifiedSequenceEndpointAndAdjudicationAfterInterruption(string policy)
    {
        var auth = new Authority(null);
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter", "mover",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), auth).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("disengage", mover.Revision, "encounter", "mover",
            "turn", "disengage", NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction), auth).State!;
        var reactor = NativeCombatActivityResolution.Initialize("encounter", "reactor", policy).State!;
        var events = Event(mover);
        var g = Geometry(mover);
        var request = new NativeMovementResponseGeometryRequest("position", 7, events.Revision,
            mover.Revision, reactor.Revision, Response(NativeCombatMovementResponseKind.OrdinaryTrip));
        NativeMovementResponseGeometryPlan Plan(NativeMovementResponseGeometry facts, NativeCombatEventState? e = null,
            NativeMovementResponseGeometryRequest? r = null) =>
            NativeMovementResponseGeometryReceiving.Plan(mover, reactor, e ?? events, r ?? request, new Authority(facts));
        var start = new NativeMovementEndpointEvidence("encounter", "mover", "reactor", "turn", "turn-start",
            Reach(5, "start-reach"), true);
        var endpoint = new NativeMovementEndpointEvidence("encounter", "mover", "reactor", "turn", "sequence",
            Reach(10, "intended-end"), false);
        Assert.Equal("adjudication-required", Plan(g).Status);
        Assert.Equal("adjudication-required", Plan(g with { TurnStart = start }).Status);
        Assert.Equal("suppressed", Plan(g with { TurnStart = start, Endpoint = endpoint }).Status);
        Assert.Equal("eligible", Plan(g with { TurnStart = start, Endpoint = endpoint with { Reach = Reach(5, "return") } }).Status);
        Assert.Equal("eligible", Plan(g with { TurnStart = start with { Reach = Reach(10, "outside-start") } }).Status);
        Assert.Equal("adjudication-required", Plan(g with { TurnStart = start, Endpoint = endpoint with {
            MovementSequenceId = "old" } }).Status);
        var changed = g with { TurnStart = start, Endpoint = endpoint, MaterialChangeOrInterruption = true };
        Assert.Equal("adjudication-required", Plan(changed).Status);
        Assert.Equal("suppressed", Plan(changed with { Endpoint = endpoint with { ActualOrAdjudicated = true } }).Status);
        var reevaluated = events with { Stack = [events.Stack[0] with { ReevaluationEvidenceId = "changed-path" }] };
        Assert.Equal("adjudication-required", Plan(g with { TurnStart = start, Endpoint = endpoint }, reevaluated).Status);
        var oa = request with { Response = Response(NativeCombatMovementResponseKind.OrdinaryOpportunityAttack) };
        Assert.Equal("suppressed", Plan(g, r: oa).Status);
    }
}
