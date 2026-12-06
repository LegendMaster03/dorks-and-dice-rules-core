namespace RulesCore.Mechanics;

public enum NativeCombatMovementCause
{
    OwnMovementOrAction, CompelledUsingOwnMovementOrAction, ForcedDisplacement, Teleportation
}
public enum NativeCombatMovementResponseKind { OrdinaryOpportunityAttack, AuthoredMovementReaction, OrdinaryTrip }

// Actual entry into this reactor's ordinary melee reach and declared passage.
// The owner verifies that the entry and exit belong to the same movement
// sequence, and any successful Overrun receipt applies to this opponent.
public sealed record NativeTripPassageEvidence(string MovementSequenceId, string EntryCheckpointId,
    string EntryReactorId, bool Hostile, bool IntendsPassage, string? OverrunBypassReceiptId = null);
// Candidate issued only by successful Overrun settlement; the actual owner
// retains it atomically with paid passage and verifies its current applicability.
public sealed record NativeOverrunBypassReceipt(string ReceiptId, string EncounterId,
    string MoverId, string ReactorId, string? TurnId, string MovementSequenceId,
    string EntryCheckpointId, string OverrunEventId, string PassageEventId, string PathEvidenceId,
    long PaidActivityRevision, bool PendingPassage = false);

public enum NativeCombatReachEndEvidence { Unknown, WithinReach, OutsideReach, IntendedWithinReach, IntendedOutsideReach }

/// <summary>Facts for one reactor and one actual movement checkpoint, not a
/// five-foot step or a required whole-turn path. For live movement the
/// verified intended sequence endpoint supplies provisional protection;
/// changed intentions or interruptions require DM adjudication.</summary>
public sealed record NativeCombatMovementResponseRequest(
    string EncounterId, string MovementEventId, string CheckpointId, string EvidenceId,
    NativeCombatMovementResponseKind Kind, NativeCombatMovementCause Cause,
    bool WithinReachBefore, bool WithinReachAfter,
    bool PerceivesMover, bool ResponseEligible, bool OpportunityAttackProhibited,
    string? AuthoredGrantId = null, bool AuthoredTriggerSatisfied = false,
    NativeCombatEventPhase? AuthoredTiming = null, bool SpecificDisengageException = false,
    bool? WithinReachAtMoverTurnStart = null,
    NativeCombatReachEndEvidence ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.Unknown,
    string? AdditionalReactionGrantId = null, NativeTripPassageEvidence? TripPassage = null);

public interface INativeCombatMovementResponseAuthority
{
    /// <summary>Verify exact current mover and reactor snapshots, actual
    /// movement/cause/checkpoint, reach and perception, applicable source,
    /// all condition restrictions (including Flat-Footed for opportunity
    /// attacks), and explicit exceptions or additional Reaction grants.
    /// Verify turn-start reach and the actual/adjudicated turn-end or
    /// declared intended sequence endpoint relative to this reactor.
    /// Reevaluate material changes; no unverified client assertion suffices.
    /// For Trip verify actual entry from outside, same sequence/reactor,
    /// intent, hostility, exact contact eligibility and any successful paid
    /// Overrun exception for this reactor; no global movement immunity.</summary>
    bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
        NativeCombatMovementResponseRequest request);

    /// <summary>Load the actual retained successful Overrun contest or passage
    /// receipt, verifying that this is still the same passage, not a later
    /// reentry or changed path. A pending receipt must refer to the current
    /// unsettled movement child; do not load after cancellation or completion.
    /// Unimplemented owners fail closed; a client-supplied ID is not proof.</summary>
    NativeOverrunBypassReceipt? LoadOverrunBypass(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatMovementResponseRequest request) => null;
}

public sealed record NativeCombatMovementResponseResult(string Status,
    NativeCombatEventPhase? Timing = null, int? OrdinaryMeleeAttacks = null,
    string? Reason = null);

/// <summary>Evaluates eligibility; never spends a Reaction, changes position,
/// creates a grant, or automatically stops movement. Recheck at commitment.</summary>
public static class NativeCombatMovementResponses
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeCombatMovementResponseResult Reject(string status, string reason) =>
        new(status, Reason: reason);

    public static NativeCombatMovementResponseResult Evaluate(
        NativeCombatActivityState mover, NativeCombatActivityState reactor,
        NativeCombatMovementResponseRequest request, INativeCombatMovementResponseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(reactor);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!Id(r.EncounterId) || !Id(r.MovementEventId) || !Id(r.CheckpointId) || !Id(r.EvidenceId) ||
            !Id(mover.ActorId) || !Id(reactor.ActorId) || mover.ActorId == reactor.ActorId ||
            mover.EncounterId != r.EncounterId || reactor.EncounterId != r.EncounterId ||
            mover.Budget is null || reactor.Budget is null ||
            mover.Budget.PolicyId != reactor.Budget.PolicyId ||
            !Enum.IsDefined(r.Kind) || !Enum.IsDefined(r.Cause) ||
            !Enum.IsDefined(r.ReachAtMoverTurnEnd) ||
            (r.AdditionalReactionGrantId is not null && !Id(r.AdditionalReactionGrantId)) ||
            (r.Kind == NativeCombatMovementResponseKind.AuthoredMovementReaction
                ? !Id(r.AuthoredGrantId) || r.AuthoredTiming is not { } timing || !Enum.IsDefined(timing) ||
                    r.TripPassage is not null
                : r.AuthoredGrantId is not null || r.AuthoredTiming is not null ||
                    r.AuthoredTriggerSatisfied || r.SpecificDisengageException || r.AdditionalReactionGrantId is not null) ||
            (r.Kind == NativeCombatMovementResponseKind.OrdinaryTrip
                ? r.TripPassage is not { } trip || !Id(trip.MovementSequenceId) ||
                    !Id(trip.EntryCheckpointId) || trip.EntryCheckpointId == r.CheckpointId ||
                    trip.EntryReactorId != reactor.ActorId ||
                    trip.OverrunBypassReceiptId is not null && !Id(trip.OverrunBypassReceiptId)
                : r.TripPassage is not null))
            return Reject("invalid-input", "Invalid movement response identity, policy or source.");
        if (!authority.Authorizes(mover, reactor, r))
            return Reject("unauthorized", "The exact movement and response evidence was not verified.");

        bool ordinary = r.Kind == NativeCombatMovementResponseKind.OrdinaryOpportunityAttack;
        if (ordinary)
        {
            if (!r.WithinReachBefore || r.WithinReachAfter ||
                r.Cause is not (NativeCombatMovementCause.OwnMovementOrAction or
                    NativeCombatMovementCause.CompelledUsingOwnMovementOrAction))
                return Reject("not-triggered", "Ordinary opportunity attacks require leaving melee reach using the mover's movement or action.");
        }
        else if (r.Kind == NativeCombatMovementResponseKind.OrdinaryTrip)
        {
            var passage = r.TripPassage!;
            if (!passage.Hostile || !passage.IntendsPassage || !r.WithinReachBefore || r.WithinReachAfter ||
                r.Cause is not (NativeCombatMovementCause.OwnMovementOrAction or
                    NativeCombatMovementCause.CompelledUsingOwnMovementOrAction))
                return Reject("not-triggered", "Trip requires actual hostile passage into and then out of this reactor's reach.");
            if (passage.OverrunBypassReceiptId is { } receiptId)
            {
                var receipt = authority.LoadOverrunBypass(mover, reactor, r);
                if (receipt is null)
                    return Reject("evidence-required", "Actual committed Overrun passage receipt required.");
                if (receipt.ReceiptId != receiptId || receipt.EncounterId != r.EncounterId ||
                    receipt.MoverId != mover.ActorId || receipt.ReactorId != reactor.ActorId ||
                    receipt.TurnId != mover.TurnId || receipt.MovementSequenceId != passage.MovementSequenceId ||
                    receipt.EntryCheckpointId != passage.EntryCheckpointId ||
                    !Id(receipt.OverrunEventId) || !Id(receipt.PassageEventId) || !Id(receipt.PathEvidenceId) ||
                    receipt.PaidActivityRevision <= 0 || receipt.PaidActivityRevision > mover.Revision ||
                    receipt.PendingPassage && receipt.PassageEventId != r.MovementEventId)
                    return Reject("invalid-input", "Overrun receipt does not match this paid passage.");
                return Reject("suppressed", "The verified scoped Overrun passage bypasses Trip.");
            }
        }
        else if (!r.AuthoredTriggerSatisfied)
            return Reject("not-triggered", "The independently authored movement trigger is not satisfied.");

        if (!r.ResponseEligible || (ordinary && (!r.PerceivesMover || r.OpportunityAttackProhibited)) ||
            r.Kind == NativeCombatMovementResponseKind.OrdinaryTrip && !r.PerceivesMover)
            return Reject("ineligible", "Applicable perception, attack eligibility or response restrictions prevent activation.");
        if (reactor.Budget.OnTurn && reactor.FullTurnAllowed is { } allowed &&
            (allowed & NativeCombatTurnActivity.Reaction) == 0)
            return Reject("ineligible", "The reactor's Full-Turn Action prohibits Reactions during this turn.");

        if (mover.Budget.OnTurn && mover.Disengaged)
        {
            if (ordinary)
                return Reject("suppressed", "Disengage suppresses ordinary opportunity attacks this turn.");
            if (!r.SpecificDisengageException)
            {
                if (r.WithinReachAtMoverTurnStart is null ||
                    (r.WithinReachAtMoverTurnStart == true && r.ReachAtMoverTurnEnd == NativeCombatReachEndEvidence.Unknown))
                    return Reject("adjudication-required", "Extended Disengage protection requires verified turn-start reach and intended sequence endpoint or actual/adjudicated end reach.");
                if (r.WithinReachAtMoverTurnStart == true &&
                    r.ReachAtMoverTurnEnd is NativeCombatReachEndEvidence.OutsideReach or
                        NativeCombatReachEndEvidence.IntendedOutsideReach)
                    return Reject("suppressed", "Disengage suppresses this movement Reaction for this reactor.");
            }
        }

        if (!reactor.Budget.ReactionAvailable && r.AdditionalReactionGrantId is null)
            return Reject("unavailable", "The applicable Reaction allowance is spent.");

        return ordinary
            ? new("eligible", NativeCombatEventPhase.Before, 1)
            : new("eligible", r.Kind == NativeCombatMovementResponseKind.OrdinaryTrip
                ? NativeCombatEventPhase.Before : r.AuthoredTiming);
    }
}
