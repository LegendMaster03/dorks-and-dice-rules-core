using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatMovementResponsesTests
{
    private sealed class Authority(bool allowed = true, NativeOverrunBypassReceipt? bypass = null) : INativeCombatMovementResponseAuthority, INativeCombatActivityAuthority
    {
        public NativeOverrunBypassReceipt? LoadOverrunBypass(NativeCombatActivityState mover,
            NativeCombatActivityState reactor, NativeCombatMovementResponseRequest request) => bypass;
        public bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
            NativeCombatMovementResponseRequest request) => allowed;
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => allowed;
    }

    private static NativeCombatActivityState Initial(string actor, string policy = NativeActionBudgetExperiment.Independent) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Initialize("encounter", actor, policy).State);

    private static NativeCombatActivityState Apply(NativeCombatActivityState state, NativeCombatActivityKind kind,
        NativeCombatPayment payment = NativeCombatPayment.None, string? turn = null)
    {
        var c = new NativeCombatActivityCommand("event-" + state.Revision, state.Revision, state.EncounterId,
            state.ActorId, turn ?? state.TurnId, "verified-source", kind, payment);
        var result = NativeCombatActivityResolution.Plan(state, c, new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatActivityState>(result.State);
    }

    private static NativeCombatActivityState Start(NativeCombatActivityState s) =>
        Apply(s, NativeCombatActivityKind.StartTurn, turn: "turn-" + s.Revision);
    private static NativeCombatMovementResponseRequest Ordinary() =>
        new("encounter", "move", "checkpoint", "verified-facts",
            NativeCombatMovementResponseKind.OrdinaryOpportunityAttack, NativeCombatMovementCause.OwnMovementOrAction,
            true, false, true, true, false);
    private static NativeCombatMovementResponseRequest Authored() => Ordinary() with
    {
        Kind = NativeCombatMovementResponseKind.AuthoredMovementReaction,
        AuthoredGrantId = "exact-grant", AuthoredTriggerSatisfied = true,
        AuthoredTiming = NativeCombatEventPhase.During
    };
    private static NativeCombatMovementResponseRequest Trip() => Ordinary() with
    {
        Kind = NativeCombatMovementResponseKind.OrdinaryTrip,
        TripPassage = new("sequence", "entry", "reactor", true, true)
    };

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TripRequiresPassageAndScopedOverrunDoesNotSuppressOpportunityAttack(string policy)
    {
        var mover = Start(Initial("mover", policy));
        var reactor = Initial("reactor", policy);
        var trip = Trip();
        Assert.Equal("eligible", Evaluate(mover, reactor, trip).Status);
        Assert.Null(Evaluate(mover, reactor, trip).OrdinaryMeleeAttacks);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, trip with { WithinReachBefore = false, WithinReachAfter = true }).Status);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, trip with { WithinReachAfter = true }).Status);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, trip with {
            TripPassage = trip.TripPassage! with { IntendsPassage = false } }).Status);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, trip with { Cause = NativeCombatMovementCause.ForcedDisplacement }).Status);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, trip with { Cause = NativeCombatMovementCause.Teleportation }).Status);
        Assert.Equal("invalid-input", Evaluate(mover, reactor, trip with { TripPassage = null }).Status);
        Assert.Equal("invalid-input", Evaluate(mover, reactor, trip with {
            TripPassage = trip.TripPassage! with { EntryReactorId = "other" } }).Status);
        var protectedTrip = trip with {
            TripPassage = trip.TripPassage! with { OverrunBypassReceiptId = "paid-overrun" } };
        Assert.Equal("evidence-required", Evaluate(mover, reactor, protectedTrip).Status);
        var bypass = new NativeOverrunBypassReceipt("paid-overrun", "encounter", "mover", "reactor",
            mover.TurnId, "sequence", "entry", "overrun", "follow", "path", mover.Revision);
        Assert.Equal("suppressed", NativeCombatMovementResponses.Evaluate(mover, reactor, protectedTrip, new Authority(bypass: bypass)).Status);
        foreach (var wrong in new[] { bypass with { ReactorId = "other" }, bypass with { MovementSequenceId = "other" },
            bypass with { EntryCheckpointId = "other" }, bypass with { TurnId = "old" },
            bypass with { PaidActivityRevision = mover.Revision + 1 } })
            Assert.Equal("invalid-input", NativeCombatMovementResponses.Evaluate(mover, reactor, protectedTrip,
                new Authority(bypass: wrong)).Status);
        Assert.Equal("eligible", Evaluate(mover, reactor, Ordinary()).Status);
        var disengaged = Apply(mover, NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction);
        Assert.Equal("eligible", Evaluate(disengaged, reactor, trip with { WithinReachAtMoverTurnStart = false }).Status);
        Assert.Equal("suppressed", Evaluate(disengaged, reactor, trip with { WithinReachAtMoverTurnStart = true,
            ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.IntendedOutsideReach }).Status);
        var spent = Apply(reactor, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        Assert.Equal("unavailable", Evaluate(mover, spent, trip).Status);
    }

    private static NativeCombatMovementResponseResult Evaluate(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatMovementResponseRequest r, bool allowed = true) =>
        NativeCombatMovementResponses.Evaluate(mover, reactor, r, new Authority(allowed));

    [Theory]
    [InlineData(NativeCombatMovementCause.OwnMovementOrAction, true, false, "eligible")]
    [InlineData(NativeCombatMovementCause.CompelledUsingOwnMovementOrAction, true, false, "eligible")]
    [InlineData(NativeCombatMovementCause.ForcedDisplacement, true, false, "not-triggered")]
    [InlineData(NativeCombatMovementCause.Teleportation, true, false, "not-triggered")]
    [InlineData(NativeCombatMovementCause.OwnMovementOrAction, false, true, "not-triggered")]
    [InlineData(NativeCombatMovementCause.OwnMovementOrAction, true, true, "not-triggered")]
    public void OrdinaryTriggerUsesReachExitAndMovementCause(NativeCombatMovementCause cause,
        bool before, bool after, string status)
    {
        var result = Evaluate(Start(Initial("mover")), Initial("reactor"),
            Ordinary() with { Cause = cause, WithinReachBefore = before, WithinReachAfter = after });
        Assert.Equal(status, result.Status);
        if (status == "eligible")
        {
            Assert.Equal(NativeCombatEventPhase.Before, result.Timing);
            Assert.Equal(1, result.OrdinaryMeleeAttacks);
        }
        else Assert.Null(result.OrdinaryMeleeAttacks);
    }

    [Fact]
    public void ConditionsPerceptionAndSpecificAttackEligibilityRemainRequired()
    {
        var mover = Start(Initial("mover"));
        var reactor = Initial("reactor");
        Assert.Equal("ineligible", Evaluate(mover, reactor, Ordinary() with { OpportunityAttackProhibited = true }).Status);
        Assert.Equal("ineligible", Evaluate(mover, reactor, Ordinary() with { PerceivesMover = false }).Status);
        Assert.Equal("ineligible", Evaluate(mover, reactor, Ordinary() with { ResponseEligible = false }).Status);
        Assert.Equal("unauthorized", Evaluate(mover, reactor, Ordinary(), false).Status);
        Assert.True(reactor.Budget.ReactionAvailable);
        // Flat-Footed's opportunity prohibition does not itself bar all other Reactions.
        Assert.Equal("eligible", Evaluate(mover, reactor, Authored() with { OpportunityAttackProhibited = true }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void DisengageSpendsActionAndExpiresAtOwnTurnEnd(string policy)
    {
        var mover = Start(Initial("mover", policy));
        var reactor = Initial("reactor", policy);
        Assert.Equal("eligible", Evaluate(mover, reactor, Ordinary()).Status);
        mover = Apply(mover, NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction);
        Assert.True(mover.Disengaged);
        Assert.False(mover.PrimaryActionAvailable);
        Assert.True(mover.Budget.BonusActionAvailable);
        Assert.Equal("suppressed", Evaluate(mover, reactor, Ordinary()).Status);
        mover = Apply(mover, NativeCombatActivityKind.EndTurn);
        Assert.False(mover.Disengaged);
        Assert.Equal("eligible", Evaluate(mover, reactor, Ordinary()).Status);
    }

    [Fact]
    public void ExtendedProtectionIsPerReactorAndDoesNotGuessFutureReach()
    {
        var mover = Apply(Start(Initial("mover")), NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction);
        var a = Initial("reactor-a");
        var b = Initial("reactor-b");
        var request = Authored();
        Assert.Equal("adjudication-required", Evaluate(mover, a, request).Status);
        Assert.Equal("adjudication-required", Evaluate(mover, a, request with { WithinReachAtMoverTurnStart = true }).Status);
        var outside = request with { WithinReachAtMoverTurnStart = true, ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.OutsideReach };
        Assert.Equal("suppressed", Evaluate(mover, a, outside).Status);
        Assert.Equal("eligible", Evaluate(mover, b, outside with { WithinReachAtMoverTurnStart = false }).Status);
        Assert.Equal("eligible", Evaluate(mover, a, outside with { ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.WithinReach }).Status);
        Assert.Equal("eligible", Evaluate(mover, a, outside with { SpecificDisengageException = true }).Status);
        var intended = outside with { ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.IntendedOutsideReach };
        Assert.Equal("suppressed", Evaluate(mover, a, intended).Status);
        Assert.Equal("eligible", Evaluate(mover, b, intended with { WithinReachAtMoverTurnStart = false }).Status);
        Assert.Equal("eligible", Evaluate(mover, a, intended with {
            ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.IntendedWithinReach }).Status);
        Assert.Equal("adjudication-required", Evaluate(mover, a, intended with {
            ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.Unknown }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ResourceAndFullTurnRestrictionsAreIndependentOfTriggers(string policy)
    {
        var mover = Start(Initial("mover", policy));
        var reactor = Initial("reactor", policy);
        var spent = Apply(reactor, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        Assert.Equal("unavailable", Evaluate(mover, spent, Ordinary()).Status);
        Assert.Equal("unavailable", Evaluate(mover, spent, Authored()).Status);
        Assert.Equal("eligible", Evaluate(mover, spent, Authored() with { AdditionalReactionGrantId = "verified-extra-reaction" }).Status);
        var restricted = Apply(Start(reactor), NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction);
        Assert.Equal("ineligible", Evaluate(mover, restricted, Ordinary()).Status);
        Assert.Equal("ineligible", Evaluate(mover, restricted, Authored()).Status);
    }

    [Fact]
    public void IndependentTriggerRequiresAnExactGrantAndHasNoAutomaticAttackCount()
    {
        var mover = Start(Initial("mover"));
        var reactor = Initial("reactor");
        var request = Authored() with { WithinReachAfter = true };
        var result = Evaluate(mover, reactor, request);
        Assert.Equal("eligible", result.Status);
        Assert.Equal(NativeCombatEventPhase.During, result.Timing);
        Assert.Null(result.OrdinaryMeleeAttacks);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, request with { AuthoredTriggerSatisfied = false }).Status);
        Assert.Equal("invalid-input", Evaluate(mover, reactor, request with { AuthoredGrantId = null }).Status);
        Assert.Equal("invalid-input", Evaluate(mover, reactor, Ordinary() with { SpecificDisengageException = true }).Status);
    }

    private sealed class SettlementAuthority(bool allowed = true) :
        INativeMovementInterruptionAuthority, INativeMovementContinuationAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allowed;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowed;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => allowed;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => allowed;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand p) => allowed;
    }

    private static NativeCombatEventState Advance(NativeCombatEventState e, NativeCombatEventCommand c)
    {
        var result = NativeCombatEventResolution.Plan(e, c, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        return result.State!;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualReachExitSpendsReactionBeforeMovementAndRequiresReevaluation(string policy)
    {
        var mover = Start(Initial("mover", policy));
        var reactor = Initial("reactor", policy);
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        events = Advance(events, new("open-move", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "move",
            new("move", "mover", "movement", NativeCombatEventKind.Activity, "path-evidence")));
        var pay = new NativeCombatActivityCommand("reaction", reactor.Revision, "encounter", "reactor",
            reactor.TurnId, "opportunity", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var response = Ordinary();
        var opening = new NativeCombatEventCommand("open-reaction", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "reaction",
            new("reaction", "reactor", "opportunity", NativeCombatEventKind.Reaction, response.CheckpointId,
                NativeCombatTriggerKind.Event, "move", NativeCombatEventPhase.Before, response.EvidenceId, "resource"));
        var request = new NativeMovementInterruptionRequest(response, mover.Revision, pay, opening);
        var result = NativeMovementInterruptionResolution.Begin(mover, reactor, events, request, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Reactor!.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Reactor.Budget.BonusActionAvailable);
        Assert.Equal(new NativeMovementAttackGrant("encounter", "move", "checkpoint", "reaction",
            "reactor", "mover", "opportunity"), result.OrdinaryAttack);
        Assert.Equal(0m, mover.MovementSpent);
        Assert.True(reactor.Budget.ReactionAvailable);

        var trip = Trip();
        var tripRequest = request with { Response = trip,
            Reaction = pay with { SourceId = NativeMovementTripGrant.NativeSourceId },
            Opening = opening with { Opening = opening.Opening! with { SourceId = NativeMovementTripGrant.NativeSourceId } } };
        var paidTrip = NativeMovementInterruptionResolution.Begin(mover, reactor, events, tripRequest, new SettlementAuthority());
        Assert.Equal("resolved", paidTrip.Status);
        Assert.Null(paidTrip.OrdinaryAttack);
        Assert.NotNull(paidTrip.Trip);
        Assert.False(paidTrip.Reactor!.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, paidTrip.Reactor.Budget.BonusActionAvailable);
        Assert.Equal("unavailable", Evaluate(mover, paidTrip.Reactor, Ordinary()).Status);

        var move = new NativeCombatActivityCommand("move", mover.Revision, "encounter", "mover",
            mover.TurnId, "movement", NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 30);
        var e = result.Events!;
        e = Advance(e, new("resolve", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "reaction",
            EvidenceId: "reaction-outcome", Outcome: NativeCombatEventOutcome.Completed));
        e = Advance(e, new("close", e.Revision, "encounter", NativeCombatEventOperation.Close, "reaction",
            EvidenceId: "close-evidence"));
        var blocked = NativeMovementContinuation.Commit(mover, e, move,
            new("movement-commit", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "move",
                EvidenceId: "path"), new SettlementAuthority());
        Assert.Equal("reevaluation-required", blocked.Status);
        Assert.Null(blocked.Activity);
        var cancelled = Advance(e, new("cancel", e.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
            "move", EvidenceId: "cannot-move", Reevaluation: NativeCombatReevaluation.Cancel));
        Assert.Equal("invalid-input", NativeMovementContinuation.Commit(mover, cancelled, move,
            new("movement-commit", cancelled.Revision, "encounter", NativeCombatEventOperation.Provisional, "move",
                EvidenceId: "path"), new SettlementAuthority()).Status);
        Assert.False(result.Reactor.Budget.ReactionAvailable);
        e = Advance(e, new("modify", e.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
            "move", EvidenceId: "updated-path", Reevaluation: NativeCombatReevaluation.Modify));
        var continued = NativeMovementContinuation.Commit(mover, e, move with { MovementCost = 10 },
            new("movement-commit", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "move",
                EvidenceId: "updated-path"), new SettlementAuthority());
        Assert.Equal("resolved", continued.Status);
        Assert.Equal(10m, continued.Activity!.MovementSpent);
        Assert.Equal(0m, mover.MovementSpent);

        foreach (var cause in new[] { NativeCombatMovementCause.ForcedDisplacement, NativeCombatMovementCause.Teleportation })
        {
            var denied = NativeMovementInterruptionResolution.Begin(mover, reactor, events,
                request with { Response = response with { Cause = cause } }, new SettlementAuthority());
            Assert.Equal("not-triggered", denied.Status);
            Assert.Null(denied.Reactor);
            Assert.Null(denied.Events);
        }
        var disengaged = Apply(mover, NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction);
        Assert.Equal("suppressed", NativeMovementInterruptionResolution.Begin(disengaged, reactor, events,
            request with { ExpectedMoverRevision = disengaged.Revision }, new SettlementAuthority()).Status);
        Assert.Equal("stale-revision", NativeMovementInterruptionResolution.Begin(mover, reactor, events,
            request with { ExpectedMoverRevision = mover.Revision + 1 }, new SettlementAuthority()).Status);
        Assert.Equal("unauthorized", NativeMovementInterruptionResolution.Begin(mover, reactor, events,
            request, new SettlementAuthority(false)).Status);
    }
}
