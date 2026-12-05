namespace RulesCore.Mechanics;

public enum NativeGrappleOperation { Initiate, Pin, EscapeForce, EscapeArtist, EscapePinForce,
    EscapePinArtist, Release, Throw, MoveHeld, Break }
public enum NativeGrappleBreakCause { HolderIncapacitated, BeyondReach, ExplicitEffect }

/// <summary>One directional relationship. Limb identity is scoped to the
/// holder. Pin is a state of this exact hold, not a second grapple.</summary>
public sealed record NativeGrappleHold(string Id, string HolderId, string HeldId,
    string LimbId, bool Pinned = false);
public sealed record NativeGrappleState(string EncounterId, long Revision,
    IReadOnlyList<NativeGrappleHold> Holds);

/// <summary>Exact completed melee Touch attack receipt. The attack owner
/// verifies the hit, profile, actor/target, roll and settlement. No extra
/// attack expenditure is implied by the receipt.</summary>
public sealed record NativeGrappleContact(string EventId, bool Hit);

public sealed record NativeGrappleMovement(string HolderSizeId, string HeldSizeId,
    decimal Distance, decimal OrdinaryCost, decimal MovementLimit);

public sealed record NativeGrappleCommand(string EventId, long ExpectedRevision,
    long ExpectedActivityRevision, string ActorId, string TargetId, string SourceId,
    NativeGrappleOperation Operation, string HoldId, string? LimbId = null,
    string? AttackSequenceId = null, string? GrantedActionId = null,
    NativePhysicalContestRequest? Contest = null, NativeGrappleContact? Contact = null,
    bool VerifiedSizeException = false, NativeGrappleMovement? Movement = null,
    decimal? ThrowDistance = null, NativeGrappleBreakCause? BreakCause = null);

public interface INativeGrappleAuthority : INativeCombatActivityAuthority, INativePhysicalContestAuthority
{
    /// <summary>Verify current relationship/activity revisions and actual
    /// source, anatomy/limb availability, contact receipt (including effective
    /// Touch AC and no separate payment), physical prerequisites, sizes,
    /// contest, exact path and movement or break evidence, event identity
    /// and non-replay. Resolve timing/interruption settlement and specific
    /// exceptions. Commit all candidates, condition occurrences and position
    /// changes atomically at the owning host.</summary>
    bool Authorizes(NativeGrappleState state, NativeCombatActivityState activity, NativeGrappleCommand command);
}

/// <summary>Exact condition provenance. Removal targets only the selected
/// hold's condition occurrence, never the whole condition family.</summary>
public sealed record NativeGrappleConditionChange(string TargetId, string ConditionId,
    string SourceOccurrenceId, bool Add);
public sealed record NativeGrapplePositionChange(string MoverId, string TargetId, decimal Distance,
    bool MoveTogether);

public sealed record NativeGrapplePlan(string Status, NativeGrappleState? State = null,
    NativeCombatActivityState? ActivityState = null, bool? Succeeded = null,
    NativePhysicalContestResult? Contest = null,
    IReadOnlyList<NativeGrappleConditionChange>? Conditions = null,
    NativeGrapplePositionChange? Position = null, string? Reason = null);

public static class NativeGrappleResolution
{
    private const int Limit = 10_000;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeGrapplePlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeGrappleState Initialize(string encounterId)
    {
        if (!Id(encounterId)) throw new ArgumentException("Encounter identity required.", nameof(encounterId));
        return new(encounterId, 0, []);
    }

    internal static bool Valid(NativeGrappleState state) =>
        Id(state.EncounterId) && state.Revision is >= 0 and < long.MaxValue &&
        state.Holds is not null && state.Holds.Count <= Limit &&
        state.Holds.All(h => h is not null && Id(h.Id) && Id(h.HolderId) && Id(h.HeldId) &&
            h.HolderId != h.HeldId && Id(h.LimbId)) &&
        state.Holds.Select(h => h.Id).Distinct(StringComparer.Ordinal).Count() == state.Holds.Count &&
        state.Holds.Select(h => (h.HolderId, h.LimbId)).Distinct().Count() == state.Holds.Count;

    public static NativeGrapplePlan Plan(NativeGrappleState state, NativeCombatActivityState activity,
        NativeGrappleCommand c, INativeGrappleAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(authority);
        bool initiate = c.Operation == NativeGrappleOperation.Initiate;
        bool escape = c.Operation is NativeGrappleOperation.EscapeForce or NativeGrappleOperation.EscapeArtist
            or NativeGrappleOperation.EscapePinForce or NativeGrappleOperation.EscapePinArtist;
        bool technique = c.Operation is NativeGrappleOperation.EscapeArtist or NativeGrappleOperation.EscapePinArtist;
        bool escapePin = c.Operation is NativeGrappleOperation.EscapePinForce or NativeGrappleOperation.EscapePinArtist;
        bool pin = c.Operation == NativeGrappleOperation.Pin;
        bool throwing = c.Operation == NativeGrappleOperation.Throw;
        bool move = c.Operation == NativeGrappleOperation.MoveHeld;
        bool broken = c.Operation == NativeGrappleOperation.Break;
        bool replaceAttack = initiate || pin || throwing || escape && !technique;
        bool needsContest = (initiate && c.Contact?.Hit == true) || pin || throwing || escape;
        if (!Valid(state) || !Id(c.EventId) || !Id(c.SourceId) || !Id(c.ActorId) ||
            !Id(c.TargetId) || c.ActorId == c.TargetId || !Id(c.HoldId) ||
            state.EncounterId != activity.EncounterId || c.ActorId != activity.ActorId ||
            activity.Revision < 0 || !Enum.IsDefined(c.Operation) ||
            (initiate ? !Id(c.LimbId) || c.Contact is null || !Id(c.Contact.EventId) : c.LimbId is not null || c.Contact is not null) ||
            (replaceAttack ? !Id(c.AttackSequenceId) : c.AttackSequenceId is not null) ||
            (c.GrantedActionId is not null && (!technique || !Id(c.GrantedActionId))) ||
            (needsContest != (c.Contest is not null)) ||
            (c.VerifiedSizeException && !initiate && !pin) ||
            (move != (c.Movement is not null)) ||
            (throwing ? c.ThrowDistance is not >= 0 or > 5 : c.ThrowDistance is not null) ||
            (broken ? c.BreakCause is not { } cause || !Enum.IsDefined(cause) : c.BreakCause is not null))
            return Fail("invalid-input", "Invalid grapple operation or associated evidence.");
        if (state.Revision != c.ExpectedRevision || activity.Revision != c.ExpectedActivityRevision)
            return Fail("stale-revision", "Grapple or activity state changed.");

        var hold = state.Holds.SingleOrDefault(h => h.Id == c.HoldId);
        if (initiate)
        {
            if (hold is not null || state.Holds.Count >= Limit ||
                state.Holds.Any(h => h.HolderId == c.ActorId && h.LimbId == c.LimbId))
                return Fail("unavailable", "The hold identity or required limb is already occupied.");
        }
        else
        {
            if (hold is null || (escape ? hold.HeldId != c.ActorId || hold.HolderId != c.TargetId
                : hold.HolderId != c.ActorId || hold.HeldId != c.TargetId))
                return Fail("unavailable", "The exact directional hold is unavailable.");
            if (pin && hold.Pinned || escapePin && !hold.Pinned)
                return Fail("ineligible", "The selected hold is not in the required pin state.");
            if (escape && !escapePin && hold.Pinned)
                return Fail("adjudication-required", "Resolve the selected pin escape before assuming a direct grapple escape.");
        }

        if (!authority.Authorizes(state, activity, c))
            return Fail("unauthorized", "The exact procedure and current evidence were not verified.");

        NativePhysicalContestResult? contest = null;
        if (c.Contest is { } check)
        {
            if (check.EncounterId != state.EncounterId || check.SourceId != c.SourceId ||
                check.Initiator?.ActorId != c.ActorId || check.Opponent?.ActorId != c.TargetId ||
                check.Kind != (technique ? NativePhysicalContestKind.EscapeArtist : NativePhysicalContestKind.Grapple))
                return Fail("invalid-input", "Contest must match the selected hold procedure and participants.");
            if (initiate || pin)
            {
                var size = NativeSpatialResolution.ManeuverSize(initiate ? NativeSpatialManeuver.Grapple : NativeSpatialManeuver.Pin,
                    check.Initiator.SizeId, check.Opponent.SizeId, c.VerifiedSizeException);
                if (size.Status != "resolved" || size.Eligible != true)
                    return Fail(size.Status == "resolved" ? "ineligible" : size.Status, size.Reason ?? "Target exceeds applicable size limit.");
            }
            contest = NativePhysicalContests.Resolve(check, authority);
            if (contest.Status != "resolved" || contest.Succeeded is null)
                return Fail(contest.Status, contest.Reason ?? "Opposed check unresolved.");
        }

        var nextActivity = activity;
        if (!broken)
        {
            var kind = replaceAttack ? NativeCombatActivityKind.ReplaceAttack :
                technique ? NativeCombatActivityKind.Action :
                move ? NativeCombatActivityKind.Move : NativeCombatActivityKind.FreeActivity;
            var payment = replaceAttack ? NativeCombatPayment.AttackSlot : technique ?
                (c.GrantedActionId is null ? NativeCombatPayment.PrimaryAction : NativeCombatPayment.GrantedAction) :
                NativeCombatPayment.None;
            decimal movementCost = 0, limit = 0;
            if (move)
            {
                if (state.Holds.Count(h => h.HolderId == c.ActorId || h.HeldId == c.ActorId ||
                    h.HolderId == c.TargetId || h.HeldId == c.TargetId) != 1)
                    return Fail("adjudication-required", "Simultaneous hold movement conflicts are not finalized.");
                var m = c.Movement!;
                if (m.Distance <= 0 || m.OrdinaryCost <= 0 ||
                    NativePhysicalContests.GrappleMovementCost(m.HolderSizeId, m.HeldSizeId, m.OrdinaryCost) is not decimal cost)
                    return Fail("invalid-input", "Verified movement path and applicable size required.");
                movementCost = cost;
                limit = m.MovementLimit;
            }
            var paid = NativeCombatActivityResolution.Plan(activity,
                new(c.EventId, activity.Revision, state.EncounterId, c.ActorId, activity.TurnId,
                    c.SourceId, kind, payment, AttackSequenceId: c.AttackSequenceId,
                    MovementCost: movementCost, MovementLimit: limit, GrantedActionId: c.GrantedActionId), authority);
            if (paid.Status != "resolved" || paid.State is not { } a)
                return Fail(paid.Status, paid.Reason ?? "Grapple activity payment rejected.");
            nextActivity = a;
        }

        bool succeeded = (!initiate || c.Contact!.Hit) && (contest?.Succeeded ?? true);
        var holds = state.Holds.ToList();
        var conditions = new List<NativeGrappleConditionChange>();
        NativeGrapplePositionChange? position = null;
        void Condition(string condition, bool add) =>
            conditions.Add(new(hold!.HeldId, condition, hold.Id, add));
        if (succeeded)
        {
            if (initiate)
            {
                hold = new(c.HoldId, c.ActorId, c.TargetId, c.LimbId!);
                holds.Add(hold);
                Condition("condition.grappled", true);
            }
            else if (pin || escapePin)
            {
                holds[holds.IndexOf(hold!)] = hold! with { Pinned = pin };
                Condition("condition.pinned", pin);
            }
            else if (move)
            {
                position = new(c.ActorId, c.TargetId, c.Movement!.Distance, true);
            }
            else
            {
                holds.Remove(hold!);
                if (hold!.Pinned) Condition("condition.pinned", false);
                Condition("condition.grappled", false);
                if (throwing)
                {
                    conditions.Add(new(c.TargetId, "condition.prone", c.EventId, true));
                    position = new(c.ActorId, c.TargetId, c.ThrowDistance!.Value, false);
                }
            }
        }
        return new("resolved", state with { Revision = state.Revision + 1,
            Holds = Array.AsReadOnly(holds.ToArray()) }, nextActivity, succeeded, contest,
            Array.AsReadOnly(conditions.ToArray()), position);
    }
}
