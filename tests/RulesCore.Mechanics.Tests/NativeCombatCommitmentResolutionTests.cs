using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatCommitmentResolutionTests
{
    private sealed class Authority(bool activityAllowed = true, bool eventAllowed = true) :
        INativeCombatActivityAuthority, INativeCombatEventAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => activityAllowed;
        public bool Authorizes(NativeCombatEventState state, NativeCombatEventCommand command) => eventAllowed;
    }

    private static NativeCombatActivityState Actor(string id, string policy) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Initialize("encounter", id, policy).State);

    private static NativeCombatActivityCommand Activity(NativeCombatActivityState s, string id,
        NativeCombatActivityKind kind, NativeCombatPayment payment = NativeCombatPayment.None) =>
        new(id, s.Revision, s.EncounterId, s.ActorId, s.TurnId, "ordinary-source", kind, payment);

    private static NativeCombatActivityState Advance(NativeCombatActivityState s, NativeCombatActivityCommand c)
    {
        var result = NativeCombatActivityResolution.Plan(s, c, new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatActivityState>(result.State);
    }

    private static NativeCombatEventState Events() =>
        Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Initialize("encounter").State);

    private static NativeCombatEventCommand Checkpoint(NativeCombatEventState s,
        string id, NativeCombatEventOperation operation) =>
        new("checkpoint-" + s.Revision, s.Revision, s.EncounterId, operation, id,
            EvidenceId: operation == NativeCombatEventOperation.Open ? null : "evidence-" + s.Revision);

    private static NativeCombatEventCommand Opening(NativeCombatEventState s,
        NativeCombatActivityCommand activity, string? parent = null,
        NativeCombatEventPhase? timing = null) =>
        Checkpoint(s, activity.EventId, NativeCombatEventOperation.Open) with
        {
            Opening = activity.Payment == NativeCombatPayment.Reaction
                ? new(activity.EventId, activity.ActorId, activity.SourceId, NativeCombatEventKind.Reaction,
                    "opening-evidence", NativeCombatTriggerKind.Event, parent, timing, "trigger-evidence", "reaction-receipt")
                : new(activity.EventId, activity.ActorId, activity.SourceId, NativeCombatEventKind.Activity,
                    "opening-evidence", ParentId: parent, Timing: timing)
        };

    private static NativeCombatEventState Advance(NativeCombatEventState s, NativeCombatEventCommand c)
    {
        var result = NativeCombatEventResolution.Plan(s, c, new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatEventState>(result.State);
    }

    private static NativeCombatEventState Finish(NativeCombatEventState s, string id,
        NativeCombatEventOutcome outcome = NativeCombatEventOutcome.Completed)
    {
        s = Advance(s, Checkpoint(s, id, NativeCombatEventOperation.Resolve) with { Outcome = outcome });
        return Advance(s, Checkpoint(s, id, NativeCombatEventOperation.Close));
    }

    private static NativeCombatEventState Reevaluate(NativeCombatEventState s, string id) =>
        Advance(s, Checkpoint(s, id, NativeCombatEventOperation.Reevaluate) with
            { Reevaluation = NativeCombatReevaluation.Continue });

    private static (NativeCombatActivityState, NativeCombatEventState) Commit(
        NativeCombatActivityState activity, NativeCombatEventState events,
        NativeCombatActivityCommand command, NativeCombatEventCommand checkpoint)
    {
        var authority = new Authority();
        var result = NativeCombatCommitmentResolution.Plan(activity, events, command, checkpoint, authority, authority);
        Assert.Equal("resolved", result.Status);
        return (Assert.IsType<NativeCombatActivityState>(result.Activity),
            Assert.IsType<NativeCombatEventState>(result.Events));
    }

    private static void Reject(NativeCombatActivityState activity, NativeCombatEventState events,
        NativeCombatActivityCommand command, NativeCombatEventCommand checkpoint, string status,
        bool activityAllowed = true, bool eventAllowed = true)
    {
        var authority = new Authority(activityAllowed, eventAllowed);
        var result = NativeCombatCommitmentResolution.Plan(activity, events, command, checkpoint, authority, authority);
        Assert.Equal(status, result.Status);
        Assert.Null(result.Activity);
        Assert.Null(result.Events);
        Assert.Null(result.OffensiveAttack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void MovementCommitsOnlyAfterNestedResponsesAndReevaluation(string policy)
    {
        var mover = Actor("mover", policy);
        mover = Advance(mover, Activity(mover, "start", NativeCombatActivityKind.StartTurn) with { TurnId = "turn" });
        var reactor = Actor("reactor", policy);
        var second = Actor("second", policy);
        var events = Events();
        var move = Activity(mover, "move", NativeCombatActivityKind.Move) with { MovementCost = 5, MovementLimit = 30 };

        // Open the before window without spending movement. The actual movement
        // checkpoint is committed only after the original activity is reevaluated.
        events = Advance(events, Opening(events, move));
        var reaction = Activity(reactor, "reaction", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        (reactor, events) = Commit(reactor, events, reaction, Opening(events, reaction, "move", NativeCombatEventPhase.Before));
        var nested = Activity(second, "nested", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        (second, events) = Commit(second, events, nested, Opening(events, nested, "reaction", NativeCombatEventPhase.Before));
        Assert.False(reactor.Budget.ReactionAvailable);
        Assert.False(second.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, reactor.Budget.BonusActionAvailable);
        Assert.Equal(0m, mover.MovementSpent);
        events = Finish(events, "nested", NativeCombatEventOutcome.Cancelled);
        Assert.False(second.Budget.ReactionAvailable); // already committed, no implicit refund
        events = Reevaluate(events, "reaction");
        events = Finish(events, "reaction");
        Reject(mover, events, move, Checkpoint(events, "move", NativeCombatEventOperation.Provisional),
            "reevaluation-required");
        Assert.Equal(0m, mover.MovementSpent);
        events = Reevaluate(events, "move");
        (mover, events) = Commit(mover, events, move, Checkpoint(events, "move", NativeCombatEventOperation.Provisional));
        Assert.Equal(5m, mover.MovementSpent);
        events = Finish(events, "move");
        Assert.Empty(events.Stack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void AttackActionConstituentsAndReplacementShareOnePaidSequence(string policy)
    {
        var actor = Actor("actor", policy);
        actor = Advance(actor, Activity(actor, "start", NativeCombatActivityKind.StartTurn) with { TurnId = "turn" });
        var events = Events();
        var begin = Activity(actor, "attack-action", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction)
            with { AttackCapacityGrants = [new("extra-attack", 2)] };
        (actor, events) = Commit(actor, events, begin, Opening(events, begin));
        Assert.False(actor.PrimaryActionAvailable);
        events = Advance(events, Checkpoint(events, "attack-action", NativeCombatEventOperation.Provisional));
        var first = Activity(actor, "first-attack", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId };
        (actor, events) = Commit(actor, events, first, Opening(events, first, begin.EventId, NativeCombatEventPhase.During));
        Assert.Equal(1, Assert.Single(actor.AttackSequences).Remaining);
        events = Reevaluate(Finish(events, first.EventId), begin.EventId);
        var move = Activity(actor, "between-attacks", NativeCombatActivityKind.Move)
            with { MovementCost = 10, MovementLimit = 30 };
        (actor, events) = Commit(actor, events, move, Opening(events, move, begin.EventId, NativeCombatEventPhase.During));
        events = Reevaluate(Finish(events, move.EventId), begin.EventId);
        var replacement = Activity(actor, "replace-attack", NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId };
        (actor, events) = Commit(actor, events, replacement, Opening(events, replacement, begin.EventId, NativeCombatEventPhase.During));
        Assert.Equal(0, Assert.Single(actor.AttackSequences).Remaining);
        events = Reevaluate(Finish(events, replacement.EventId), begin.EventId);
        events = Finish(events, begin.EventId);
        Assert.Empty(events.Stack);
        Assert.Equal(10m, actor.MovementSpent);
        Assert.True(actor.Budget.BonusActionAvailable);
        actor = Advance(actor, Activity(actor, "end", NativeCombatActivityKind.EndTurn));
        Assert.Empty(actor.AttackSequences);
        Assert.Equal(0m, actor.MovementSpent);
    }

    [Fact]
    public void InvalidPairAndRejectedCheckpointExposeNeitherReplacement()
    {
        var actor = Actor("actor", NativeActionBudgetExperiment.Independent);
        actor = Advance(actor, Activity(actor, "start", NativeCombatActivityKind.StartTurn) with { TurnId = "turn" });
        var events = Events();
        var command = Activity(actor, "action", NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction);
        var checkpoint = Opening(events, command);
        Reject(actor, events, command, checkpoint with { Opening = checkpoint.Opening! with { ActorId = "other" } }, "invalid-input");
        Reject(actor, events, command, checkpoint with { Opening = checkpoint.Opening! with { SourceId = "other" } }, "invalid-input");
        Reject(actor, events, command, checkpoint with { CommandId = command.EventId }, "invalid-input");
        Reject(actor, events, command, checkpoint with { ExpectedRevision = 1 }, "stale-revision");
        Reject(actor, events, command with { ExpectedRevision = 0 }, checkpoint, "stale-revision");
        Reject(actor, events, command, checkpoint, "unauthorized", activityAllowed: false);
        Reject(actor, events, command, checkpoint, "unauthorized", eventAllowed: false);
        Assert.True(actor.PrimaryActionAvailable);
        Assert.Empty(events.Stack);
        (actor, events) = Commit(actor, events, command, checkpoint);
        Assert.False(actor.PrimaryActionAvailable);
        Assert.Single(events.Stack);
    }
}
