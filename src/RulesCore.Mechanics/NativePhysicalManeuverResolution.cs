namespace RulesCore.Mechanics;

public enum NativePhysicalManeuverKind { Trip, Shove, BullRush, Drag, Reposition, Overrun, Tumble }

/// <summary>Exact staged movement segment. Cost is verified expenditure,
/// not necessarily distance. The geometry owner supplies the path and
/// current effective movement ceiling.</summary>
public sealed record NativeManeuverMovement(string EventId, decimal Distance,
    decimal Cost, decimal MovementLimit);

public sealed record NativeManeuverDisplacement(decimal RequestedDistance,
    decimal ClearDistance, bool BlockedBySolidObstruction);

public sealed record NativeManeuverTumbleCheck(string EventId, int SkillTotal, int DefenderReflexModifier);

/// <summary>One ordinary maneuver attempt. Approach is newly spent
/// movement before the contest; prior approach already paid is not repeated.
/// Follow is newly spent movement after a successful contest. Contact
/// receipt is only used for Trip, through a separately granted replacement
/// or a previously paid movement Reaction.</summary>
public sealed record NativePhysicalManeuverRequest(string EncounterId, string EventId,
    string ActorId, string TargetId, string SourceId, long ExpectedActivityRevision,
    NativePhysicalManeuverKind Kind, string ActorSizeId, string TargetSizeId,
    string? AttackSequenceId = null, string? GrantedActionId = null,
    NativeGrappleContact? Contact = null, NativePhysicalContestRequest? Contest = null,
    NativeManeuverTumbleCheck? Tumble = null, bool VerifiedSizeException = false,
    NativeManeuverMovement? Approach = null, NativeManeuverMovement? Follow = null,
    NativeManeuverDisplacement? Displacement = null, string? TripAttackReplacementGrantId = null);

/// <summary>Exact acquired capability for this procedure; not a new action
/// resource or an inferred benefit of an ordinary skill/weapon modifier.</summary>
public sealed record NativePhysicalManeuverCapability(string GrantId, string EncounterId,
    string ActorId, string TargetId, string SourceId, string EventId, NativePhysicalManeuverKind Kind,
    long ExpectedActivityRevision);

public interface INativePhysicalManeuverAuthority : INativeCombatActivityAuthority, INativePhysicalContestAuthority
{
    // Load the actual acquired applicable source occurrence. A generic
    // authorization or the existence of a contest resolver does not grant it.
    // Paid Overrun follow uses the separately verified historical commitment.
    NativePhysicalManeuverCapability? LoadCapability(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest request) => null;

    /// <summary>Verify exact source and entitlement, current actor/target,
    /// timing, reach/contact, suitable anatomy, actual size, selected rolls,
    /// Trip melee Touch receipt (no additional payment), actual explicit
    /// attack-replacement grant if that path is selected, Tumble training and
    /// Reflex, approach and follow paths, legal destination, movement cost and
    /// remaining allowance, specific exceptions, and non-replay. Verify the
    /// required Bull Rush approach whether already paid or staged here.
    /// Resolve interruption at the appropriate commit point and commit all
    /// resource/position/condition changes with event receipts atomically.</summary>
    bool Authorizes(NativeCombatActivityState activity, NativePhysicalManeuverRequest request);
}

public sealed record NativePhysicalManeuverPlan(string Status,
    NativeCombatActivityState? ActivityState = null, bool? Succeeded = null,
    NativePhysicalContestResult? Contest = null,
    decimal? DisplacementAllowance = null, NativeSpatialDisplacementResult? Displacement = null,
    NativeGrappleConditionChange? Condition = null, bool PassageAuthorized = false,
    bool StopsBeforeOccupiedSpace = false, string? Reason = null);

public static class NativePhysicalManeuverResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativePhysicalManeuverPlan Fail(string status, string reason) => new(status, Reason: reason);
    private static bool ValidMovement(NativeManeuverMovement? m) => m is null ||
        Id(m.EventId) && m.Distance is > 0 and <= 1_000_000m &&
        m.Cost is > 0 and <= 1_000_000m && m.MovementLimit is >= 0 and <= 1_000_000m;

    private static NativeSpatialManeuver SizeProcedure(NativePhysicalManeuverKind kind) => kind switch
    {
        NativePhysicalManeuverKind.Trip => NativeSpatialManeuver.Trip,
        NativePhysicalManeuverKind.Shove => NativeSpatialManeuver.Shove,
        NativePhysicalManeuverKind.BullRush => NativeSpatialManeuver.BullRush,
        NativePhysicalManeuverKind.Drag => NativeSpatialManeuver.Drag,
        NativePhysicalManeuverKind.Reposition => NativeSpatialManeuver.Reposition,
        _ => NativeSpatialManeuver.Overrun
    };
    private static NativePhysicalContestKind ContestProcedure(NativePhysicalManeuverKind kind) => kind switch
    {
        NativePhysicalManeuverKind.Trip => NativePhysicalContestKind.Trip,
        NativePhysicalManeuverKind.Shove => NativePhysicalContestKind.Shove,
        NativePhysicalManeuverKind.BullRush => NativePhysicalContestKind.BullRush,
        NativePhysicalManeuverKind.Drag => NativePhysicalContestKind.Drag,
        NativePhysicalManeuverKind.Reposition => NativePhysicalContestKind.Reposition,
        _ => NativePhysicalContestKind.Overrun
    };

    public static NativePhysicalManeuverPlan Plan(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest r, INativePhysicalManeuverAuthority authority) =>
        PlanCore(activity, r, authority, false);

    // Only the integrated historical Reaction receiver may use the already
    // paid path. Public callers cannot waive the ordinary payment checks.
    internal static NativePhysicalManeuverPlan PlanPaidTrip(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest r, INativePhysicalManeuverAuthority authority) =>
        PlanCore(activity, r, authority, true);

    internal static NativePhysicalManeuverPlan PlanOverrunPreFollow(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest r, INativePhysicalManeuverAuthority authority) =>
        PlanCore(activity, r, authority, false, overrunPreFollow: true);

    internal static NativePhysicalManeuverPlan PlanPaidOverrun(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest r, INativePhysicalManeuverAuthority authority) =>
        PlanCore(activity, r, authority, false, paidOverrun: true);

    internal static NativePhysicalManeuverPlan PlanPaidReplacementTrip(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest r, INativePhysicalManeuverAuthority authority) =>
        PlanCore(activity, r, authority, false, paidReplacement: true);

    private static NativePhysicalManeuverPlan PlanCore(NativeCombatActivityState activity,
        NativePhysicalManeuverRequest r, INativePhysicalManeuverAuthority authority, bool paidTrip,
        bool overrunPreFollow = false, bool paidOverrun = false, bool paidReplacement = false)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(authority);
        if (r.Kind == NativePhysicalManeuverKind.Drag)
            return Fail("ineligible", "Standalone Drag is not available; use the applicable authored Pull, Wrap or held-movement procedure.");
        bool trip = r.Kind == NativePhysicalManeuverKind.Trip;
        bool tumble = r.Kind == NativePhysicalManeuverKind.Tumble;
        bool passage = tumble || r.Kind == NativePhysicalManeuverKind.Overrun;
        bool displacement = !trip && !passage;
        bool together = r.Kind is NativePhysicalManeuverKind.BullRush or NativePhysicalManeuverKind.Drag;
        bool attackPayment = !paidTrip && (r.Kind is NativePhysicalManeuverKind.Trip or NativePhysicalManeuverKind.Shove
            or NativePhysicalManeuverKind.Reposition);
        bool actionPayment = !attackPayment && !tumble && !paidTrip && !paidOverrun;
        if ((overrunPreFollow || paidOverrun) &&
            (r.Kind != NativePhysicalManeuverKind.Overrun || r.Approach is not null ||
                overrunPreFollow && r.Follow is not null || paidOverrun && r.GrantedActionId is not null))
            return Fail("invalid-input", "Use the exact Overrun contest commitment or already paid follow path.");
        if (trip && !paidTrip && !Id(r.TripAttackReplacementGrantId))
            return Fail("ineligible", "Trip requires a paid movement Reaction or explicit attack-replacement grant.");
        if (paidReplacement && (!trip || r.Approach is not null || r.Follow is not null) ||
            paidTrip && (!trip || r.Approach is not null || r.Follow is not null) ||
            (!trip || paidTrip) && r.TripAttackReplacementGrantId is not null)
            return Fail("invalid-input", "The selected Trip payment path does not accept this grant or movement.");
        bool needsContest = !tumble && (!trip || r.Contact?.Hit == true);
        if (!Enum.IsDefined(r.Kind) || !Id(r.EncounterId) || !Id(r.ActorId) ||
            !Id(r.TargetId) || r.ActorId == r.TargetId || !Id(r.EventId) || !Id(r.SourceId) ||
            r.EncounterId != activity.EncounterId || r.ActorId != activity.ActorId ||
            NativeCombatSize.Difference(r.ActorSizeId, r.TargetSizeId) is null ||
            activity.Revision < 0 ||
            (attackPayment ? !Id(r.AttackSequenceId) : r.AttackSequenceId is not null) ||
            (r.GrantedActionId is not null && (!actionPayment || !Id(r.GrantedActionId))) ||
            (trip ? r.Contact is null || !Id(r.Contact.EventId) : r.Contact is not null) ||
            (needsContest != (r.Contest is not null)) ||
            (tumble ? r.Tumble is null || !Id(r.Tumble.EventId) : r.Tumble is not null) ||
            (r.VerifiedSizeException && (tumble || passage)) ||
            (!displacement && r.Displacement is not null) ||
            (trip && r.Follow is not null) ||
            !ValidMovement(r.Approach) || !ValidMovement(r.Follow))
            return Fail("invalid-input", "Invalid maneuver or associated evidence.");
        var movementIds = new[] { r.EventId, r.Approach?.EventId, r.Follow?.EventId }
            .Where(id => id is not null).ToArray();
        if (movementIds.Distinct(StringComparer.Ordinal).Count() != movementIds.Length)
            return Fail("invalid-input", "Each resource commitment needs a distinct event identity.");
        if (activity.Revision != r.ExpectedActivityRevision)
            return Fail("stale-revision", "Actor activity state changed.");
        if (!paidOverrun && !paidReplacement && (trip && !paidTrip ||
            r.Kind is NativePhysicalManeuverKind.BullRush or NativePhysicalManeuverKind.Reposition or NativePhysicalManeuverKind.Overrun))
        {
            var grant = authority.LoadCapability(activity, r);
            if (grant is null)
                return Fail("ineligible", "The exact acquired maneuver capability is required.");
            if (!Id(grant.GrantId) || grant.EncounterId != r.EncounterId || grant.ActorId != r.ActorId ||
                grant.TargetId != r.TargetId || grant.SourceId != r.SourceId || grant.EventId != r.EventId ||
                grant.Kind != r.Kind || grant.ExpectedActivityRevision != activity.Revision ||
                trip && grant.GrantId != r.TripAttackReplacementGrantId)
                return Fail("invalid-input", "Acquired maneuver grant does not match this exact attempt.");
        }
        if (!authority.Authorizes(activity, r))
            return Fail("unauthorized", "The exact maneuver, movement and current evidence were not verified.");
        if (!tumble)
        {
            var eligibility = NativeSpatialResolution.ManeuverSize(SizeProcedure(r.Kind),
                r.ActorSizeId, r.TargetSizeId, r.VerifiedSizeException);
            if (eligibility.Status != "resolved" || eligibility.Eligible != true)
                return Fail(eligibility.Status == "resolved" ? "ineligible" : eligibility.Status,
                    eligibility.Reason ?? "Target exceeds applicable size eligibility.");
        }

        NativePhysicalContestResult? contest = null;
        if (r.Contest is { } check)
        {
            if (check.EncounterId != r.EncounterId || check.SourceId != r.SourceId ||
                check.Initiator?.ActorId != r.ActorId || check.Opponent?.ActorId != r.TargetId ||
                check.Initiator.SizeId != r.ActorSizeId || check.Opponent.SizeId != r.TargetSizeId ||
                check.Kind != ContestProcedure(r.Kind))
                return Fail("invalid-input", "Contest evidence must match the maneuver participants and applicable sizes.");
            contest = NativePhysicalContests.Resolve(check, authority);
        }
        else if (tumble)
            contest = NativePhysicalContests.Tumble(r.Tumble!.SkillTotal, r.Tumble.DefenderReflexModifier);
        if (contest is not null && (contest.Status != "resolved" || contest.Succeeded is null))
            return Fail(contest.Status, contest.Reason ?? "Contest requires settlement.");
        bool success = (!trip || r.Contact!.Hit) && (contest?.Succeeded ?? true);

        decimal? allowance = null;
        NativeSpatialDisplacementResult? moved = null;
        if (!success && (r.Displacement is not null || r.Follow is not null))
            return Fail("invalid-input", "A failed attempt cannot authorize successful displacement or passage.");
        if (success && displacement)
        {
            allowance = NativePhysicalContests.DisplacementAllowance(ContestProcedure(r.Kind), contest!.Margin!.Value);
            if (r.Displacement is not { } d || allowance is not decimal maximum ||
                d.RequestedDistance <= 0 || d.RequestedDistance > maximum ||
                (!together && d.RequestedDistance != maximum))
                return Fail("invalid-input", "Successful displacement needs a legal path within the procedure's allowance.");
            moved = NativeSpatialResolution.ForcedDisplacement(d.RequestedDistance, d.ClearDistance, d.BlockedBySolidObstruction);
            if (moved.Status != "resolved" || moved.Distance is not decimal actual)
                return Fail(moved.Status, moved.Reason ?? "Displacement path unresolved.");
            if (together && (actual == 0 ? r.Follow is not null : r.Follow?.Distance != actual))
                return Fail("invalid-input", "Bull Rush and Drag require matching actual follow movement.");
        }
        if (success && passage && r.Follow is null && !overrunPreFollow)
            return Fail("invalid-input", "Successful passage needs its actual movement segment.");

        // Compose resource candidates in procedure order. The owning host
        // settles staged event windows and does not roll back already committed
        // approach movement on interruption or later rejected settlement.
        var next = activity;
        NativePhysicalManeuverPlan? Pay(NativeCombatActivityCommand command)
        {
            var result = NativeCombatActivityResolution.Plan(next, command, authority);
            if (result.Status != "resolved" || result.State is not { } paid)
                return Fail(result.Status, result.Reason ?? "Maneuver payment rejected.");
            next = paid;
            return null;
        }
        NativePhysicalManeuverPlan? Move(NativeManeuverMovement? segment) => segment is null ? null :
            Pay(new(segment.EventId, next.Revision, next.EncounterId, next.ActorId, next.TurnId,
                r.SourceId, NativeCombatActivityKind.Move, MovementCost: segment.Cost,
                MovementLimit: segment.MovementLimit));

        var failure = Move(r.Approach);
        if (failure is not null) return failure;
        if (!tumble && !paidTrip && !paidOverrun && !paidReplacement)
        {
            failure = Pay(new(r.EventId, next.Revision, next.EncounterId, next.ActorId, next.TurnId,
                r.SourceId, attackPayment ? NativeCombatActivityKind.ReplaceAttack : NativeCombatActivityKind.Action,
                attackPayment ? NativeCombatPayment.AttackSlot : r.GrantedActionId is null
                    ? NativeCombatPayment.PrimaryAction : NativeCombatPayment.GrantedAction,
                AttackSequenceId: r.AttackSequenceId, GrantedActionId: r.GrantedActionId));
            if (failure is not null) return failure;
        }
        failure = Move(r.Follow);
        if (failure is not null) return failure;

        return new("resolved", next, success, contest, allowance, moved,
            trip && success ? new(r.TargetId, "condition.prone", r.EventId, true) : null,
            passage && success, passage && !success);
    }
}
