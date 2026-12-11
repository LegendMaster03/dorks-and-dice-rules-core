namespace RulesCore.Mechanics;

/// <summary>Two replacement candidates for one verified commitment point.
/// A resolved plan is not a persisted transaction. The owner must compare
/// both original revisions and commit both replacements and receipts together.</summary>
public sealed record NativeCombatCommitmentPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeOffensiveAttackGrant? OffensiveAttack = null, string? Reason = null,
    string? ConsumedGrantedReactionId = null,
    IReadOnlyList<NativeCombatExecutionRevision>? AttackCapacityReadRevisions = null);

/// <summary>Additional Reaction resource owners must verify and receive the
/// exact grant use with the event and activity candidates atomically.</summary>
public interface INativeGrantedReactionCommitmentAuthority : INativeGrantedReactionActivityAuthority
{
    bool CanReceiveGrantedReactionAtomically(NativeCombatActivityState activity,
        NativeCombatEventState events, NativeCombatActivityCommand commitment,
        NativeCombatEventCommand checkpoint, NativeCombatCommitmentPlan candidate);
}

/// <summary>Compose the existing activity and event planners at an explicitly
/// verified commitment point. Neither opening nor a provisional or final
/// checkpoint universally incurs a cost. An activity occurrence may be
/// committed only once; the authority must verify and retain that receipt.
/// Independently granted Reaction resources require their exact owner gate.
/// No new Reaction allowance, trigger, outcome, refund or persistence policy.</summary>
public static class NativeCombatCommitmentResolution
{
    private static NativeCombatCommitmentPlan Fail(string status, string reason) =>
        new(status, Reason: reason);

    public static NativeCombatCommitmentPlan Plan(
        NativeCombatActivityState activity, NativeCombatEventState events,
        NativeCombatActivityCommand commitment, NativeCombatEventCommand checkpoint,
        INativeCombatActivityAuthority activityAuthority, INativeCombatEventAuthority eventAuthority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(commitment);
        ArgumentNullException.ThrowIfNull(checkpoint);
        ArgumentNullException.ThrowIfNull(activityAuthority);
        ArgumentNullException.ThrowIfNull(eventAuthority);

        if (activity.EncounterId != events.EncounterId ||
            commitment.EncounterId != activity.EncounterId ||
            checkpoint.EncounterId != events.EncounterId ||
            commitment.EventId != checkpoint.ActivityId ||
            checkpoint.CommandId == commitment.EventId ||
            commitment.ActorId != activity.ActorId ||
            checkpoint.Operation is not (NativeCombatEventOperation.Open or
                NativeCombatEventOperation.Provisional or NativeCombatEventOperation.Resolve) ||
            commitment.Kind is NativeCombatActivityKind.StartTurn or NativeCombatActivityKind.EndTurn or
                NativeCombatActivityKind.ExpireDefense or NativeCombatActivityKind.ExpireChargeExposure)
            return Fail("invalid-input", "Exact activity occurrence, encounter and separate checkpoint required.");

        var opening = checkpoint.Operation == NativeCombatEventOperation.Open
            ? checkpoint.Opening : events.Stack?.LastOrDefault()?.Opening;
        if (opening is null || opening.ActivityId != commitment.EventId ||
            opening.ActorId != commitment.ActorId || opening.SourceId != commitment.SourceId ||
            opening.Kind != (commitment.Payment is NativeCombatPayment.Reaction or NativeCombatPayment.GrantedReaction
                ? NativeCombatEventKind.Reaction : NativeCombatEventKind.Activity) ||
            commitment.Payment == NativeCombatPayment.GrantedReaction &&
                (opening.ResourceAuthorizationId != commitment.GrantedReactionId ||
                 commitment.GrantedReactionId == checkpoint.CommandId ||
                 commitment.GrantedReactionId == checkpoint.EvidenceId))
            return Fail("invalid-input", "The event must identify the exact actor, source, activity and ordinary payment kind.");

        if (activity.Revision != commitment.ExpectedRevision ||
            events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "The activity or encounter event state changed.");

        // The owner verifies the exact correlated commitment and checkpoint
        // (including receipts and independently sourced eligibility) through
        // the existing authority interfaces. Neither planner writes state.
        var paid = NativeCombatActivityResolution.Plan(activity, commitment, activityAuthority);
        if (paid.Status != "resolved" || paid.State is not { } nextActivity)
            return Fail(paid.Status, paid.Reason ?? "Activity commitment rejected.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, eventAuthority);
        if (advanced.Status != "resolved" || advanced.State is not { } nextEvents)
            return Fail(advanced.Status, advanced.Reason ?? "Event checkpoint rejected.");

        var candidate = new NativeCombatCommitmentPlan("resolved", nextActivity, nextEvents,
            paid.OffensiveAttack, ConsumedGrantedReactionId: paid.ConsumedGrantedReactionId,
            AttackCapacityReadRevisions: paid.AttackCapacityReadRevisions);
        if (paid.AttackCapacityReadRevisions is not null &&
            (activityAuthority is not INativeCreatureAttackCapacityCommitmentAuthority capacityAuthority ||
             !capacityAuthority.CanReceiveCreatureAttackCapacityAtomically(activity, events, commitment, checkpoint, candidate)))
            return Fail("owner-transaction-unavailable", "Exact projected attack capacity, activity and checkpoint require atomic receiving.");
        if (commitment.Payment == NativeCombatPayment.GrantedReaction &&
            (activityAuthority is not INativeGrantedReactionCommitmentAuthority grantAuthority ||
             !grantAuthority.CanReceiveGrantedReactionAtomically(activity, events, commitment, checkpoint, candidate)))
            return Fail("owner-transaction-unavailable", "The exact additional Reaction grant and event require atomic receiving.");
        return candidate;
    }
}
