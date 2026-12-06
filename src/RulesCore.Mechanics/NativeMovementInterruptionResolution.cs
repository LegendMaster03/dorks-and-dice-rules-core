namespace RulesCore.Mechanics;

/// <summary>Exact movement checkpoint and ordinary Reaction commitment.
/// A source-authorized authored response may use the same ordinary allowance;
/// additional Reaction grants require their own receiving contract.</summary>
public sealed record NativeMovementInterruptionRequest(NativeCombatMovementResponseRequest Response,
    long ExpectedMoverRevision, NativeCombatActivityCommand Reaction,
    NativeCombatEventCommand Opening);
public sealed record NativeMovementAttackGrant(string EncounterId, string MovementEventId,
    string CheckpointId, string ReactionEventId, string ReactorId, string TargetId, string SourceId);
// Historical paid Trip entitlement, not an ordinary damaging attack grant.
public sealed record NativeMovementTripGrant(string EncounterId, string MovementEventId,
    string CheckpointId, string ReactionEventId, string ReactorId, string TargetId,
    string SourceId, string TriggerEvidenceId, long PaidActivityRevision,
    NativeTripPassageEvidence Passage)
{
    public const string NativeSourceId = "rule.combat-capabilities";
    internal bool Matches(NativeCombatActivityState actor, NativeCombatEventState events,
        string procedure, string target, string source) =>
        EncounterId == actor.EncounterId && EncounterId == events.EncounterId &&
        ReactorId == actor.ActorId && TargetId == target && ReactorId != TargetId &&
        ReactionEventId == procedure && SourceId == source && SourceId == NativeSourceId &&
        PaidActivityRevision > 0 && PaidActivityRevision <= actor.Revision &&
        actor.Budget is { ReactionAvailable: false } &&
        Passage is { Hostile: true, IntendsPassage: true, OverrunBypassReceiptId: null } &&
        Passage.EntryReactorId == actor.ActorId &&
        events.Stack is { Count: >= 2 } &&
        events.Stack[^2].Opening.ActivityId == MovementEventId &&
        events.Stack[^2].Opening.ActorId == target &&
        events.Stack[^1].Opening is { Kind: NativeCombatEventKind.Reaction } opening &&
        opening.ActivityId == procedure && opening.ActorId == actor.ActorId &&
        opening.SourceId == source && opening.ParentId == MovementEventId &&
        opening.EvidenceId == CheckpointId && opening.TriggerEvidenceId == TriggerEvidenceId;
}
public interface INativeMovementInterruptionAuthority : INativeCombatMovementResponseAuthority,
    INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    /// <summary>Verify current snapshots, exact parent movement segment and
    /// checkpoint, actual reach/cause/perception, source, trigger and order,
    /// receipt uniqueness, resource commitment and complete relevant facts.
    /// Any returned attack grant must be consumed at most once by the exact
    /// authorized melee attack under the child event, not an Attack Action.</summary>
    bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
        NativeCombatEventState events, NativeMovementInterruptionRequest request);
}
public sealed record NativeMovementInterruptionPlan(string Status,
    NativeCombatActivityState? Reactor = null, NativeCombatEventState? Events = null,
    NativeMovementAttackGrant? OrdinaryAttack = null, string? Reason = null,
    NativeMovementTripGrant? Trip = null);

public static class NativeMovementInterruptionResolution
{
    private static NativeMovementInterruptionPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeMovementInterruptionPlan Begin(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeMovementInterruptionRequest request, INativeMovementInterruptionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(reactor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(mover) || !NativeCombatActivityResolution.Valid(reactor) ||
            r.Response is not { } response || r.Reaction is not { } payment ||
            r.Opening is not { Opening: { } opening } checkpoint ||
            events.EncounterId != response.EncounterId || mover.EncounterId != events.EncounterId ||
            reactor.EncounterId != events.EncounterId ||
            events.Stack?.LastOrDefault() is not { } parent ||
            parent.Opening.ActivityId != response.MovementEventId || parent.Opening.ActorId != mover.ActorId ||
            opening.ParentId != response.MovementEventId || opening.ActorId != reactor.ActorId ||
            opening.Trigger != NativeCombatTriggerKind.Event || opening.Kind != NativeCombatEventKind.Reaction ||
            opening.TriggerEvidenceId != response.EvidenceId || opening.EvidenceId != response.CheckpointId ||
            checkpoint.Operation != NativeCombatEventOperation.Open ||
            payment.Kind != NativeCombatActivityKind.Reaction || payment.Payment != NativeCombatPayment.Reaction ||
            response.Kind == NativeCombatMovementResponseKind.AuthoredMovementReaction &&
                payment.SourceId != response.AuthoredGrantId ||
            response.Kind == NativeCombatMovementResponseKind.OrdinaryTrip &&
                payment.SourceId != NativeMovementTripGrant.NativeSourceId)
            return Fail("invalid-input", "Exact movement parent, trigger, checkpoint and ordinary Reaction required.");
        if (mover.Revision != r.ExpectedMoverRevision || reactor.Revision != payment.ExpectedRevision ||
            events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Current mover, reactor or event state changed.");
        if (parent.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the suspended movement before another response.");
        var eligibility = NativeCombatMovementResponses.Evaluate(mover, reactor, response, authority);
        if (eligibility.Status != "eligible")
            return Fail(eligibility.Status, eligibility.Reason ?? "Movement response ineligible.");
        if (response.AdditionalReactionGrantId is not null)
            return Fail("adjudication-required", "Explicit additional Reaction grants require their own resource receiver.");
        if (eligibility.Timing != parent.Phase || opening.Timing != parent.Phase)
            return Fail("invalid-timing", "Response must interrupt its exact eligible movement window.");
        if (!authority.Authorizes(mover, reactor, events, r))
            return Fail("unauthorized", "Exact movement response commitment not verified.");
        var committed = NativeCombatCommitmentResolution.Plan(reactor, events, payment, checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Reaction commitment rejected.");
        var attack = eligibility.OrdinaryMeleeAttacks == 1
            ? new NativeMovementAttackGrant(events.EncounterId, response.MovementEventId,
                response.CheckpointId, payment.EventId, reactor.ActorId, mover.ActorId, payment.SourceId)
            : null;
        var trip = response.Kind == NativeCombatMovementResponseKind.OrdinaryTrip
            ? new NativeMovementTripGrant(events.EncounterId, response.MovementEventId,
                response.CheckpointId, payment.EventId, reactor.ActorId, mover.ActorId, payment.SourceId,
                response.EvidenceId, committed.Activity.Revision, response.TripPassage!)
            : null;
        return new("resolved", committed.Activity, committed.Events, attack, Trip: trip);
    }
}

/// <summary>Verified continuation of one movement segment after any required
/// reevaluation. The actual geometry owner supplies current movement cost,
/// position and remaining allowance; no predicted path or automatic resume.</summary>
public interface INativeMovementContinuationAuthority : INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    bool Authorizes(NativeCombatActivityState mover, NativeCombatEventState events,
        NativeCombatActivityCommand movement, NativeCombatEventCommand checkpoint);
}
public static class NativeMovementContinuation
{
    public static NativeCombatCommitmentPlan Commit(NativeCombatActivityState mover,
        NativeCombatEventState events, NativeCombatActivityCommand movement,
        NativeCombatEventCommand checkpoint, INativeMovementContinuationAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(movement);
        ArgumentNullException.ThrowIfNull(checkpoint);
        ArgumentNullException.ThrowIfNull(authority);
        if (movement.Kind != NativeCombatActivityKind.Move || movement.Payment != NativeCombatPayment.None ||
            checkpoint.Operation != NativeCombatEventOperation.Provisional ||
            events.Stack?.LastOrDefault() is not { } parent ||
            parent.Opening.ActivityId != movement.EventId || parent.Opening.ActorId != mover.ActorId ||
            parent.Phase == NativeCombatEventPhase.After)
            return new("invalid-input", Reason: "Current unsettled movement checkpoint required.");
        if (parent.NeedsReevaluation)
            return new("reevaluation-required", Reason: "Reevaluate current movement and geometry before committing.");
        if (!authority.Authorizes(mover, events, movement, checkpoint))
            return new("unauthorized", Reason: "Actual current movement continuation not verified.");
        return NativeCombatCommitmentResolution.Plan(mover, events, movement, checkpoint, authority, authority);
    }
}
