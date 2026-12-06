namespace RulesCore.Mechanics;

public enum NativeCombatMovementCause
{
    OwnMovementOrAction, CompelledUsingOwnMovementOrAction, ForcedDisplacement, Teleportation
}
public enum NativeCombatMovementResponseKind { OrdinaryOpportunityAttack, AuthoredMovementReaction }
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
    string? AdditionalReactionGrantId = null);

public interface INativeCombatMovementResponseAuthority
{
    /// <summary>Verify exact current mover and reactor snapshots, actual
    /// movement/cause/checkpoint, reach and perception, applicable source,
    /// all condition restrictions (including Flat-Footed for opportunity
    /// attacks), and explicit exceptions or additional Reaction grants.
    /// Verify turn-start reach and the actual/adjudicated turn-end or
    /// declared intended sequence endpoint relative to this reactor.
    /// Reevaluate material changes; no unverified client assertion suffices.</summary>
    bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
        NativeCombatMovementResponseRequest request);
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
            (r.Kind == NativeCombatMovementResponseKind.OrdinaryOpportunityAttack
                ? r.AuthoredGrantId is not null || r.AuthoredTiming is not null ||
                    r.AuthoredTriggerSatisfied || r.SpecificDisengageException || r.AdditionalReactionGrantId is not null
                : !Id(r.AuthoredGrantId) || r.AuthoredTiming is not { } timing || !Enum.IsDefined(timing)))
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
        else if (!r.AuthoredTriggerSatisfied)
            return Reject("not-triggered", "The independently authored movement trigger is not satisfied.");

        if (!r.ResponseEligible || (ordinary && (!r.PerceivesMover || r.OpportunityAttackProhibited)))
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
            : new("eligible", r.AuthoredTiming);
    }
}
