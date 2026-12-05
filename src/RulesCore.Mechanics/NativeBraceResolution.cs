namespace RulesCore.Mechanics;

public enum NativeBraceSupportKind { Surface, Object, Creature }
public enum NativeBraceOperation { Activate, Observe, ConsumeFirstAttack }

/// <summary>Exact support and next logical start boundary, with an independent
/// first-attack grant. Consuming the grant does not terminate the posture.</summary>
public sealed record NativeBraceOccurrence(string Id, string SourceId, string SupportId,
    NativeBraceSupportKind SupportKind, decimal ActivatedAtSeconds, NativeEffectBoundary Deadline,
    bool FirstAttackSpent = false);

public sealed record NativeBraceState(string EncounterId, string ActorId, long Revision,
    NativeBraceOccurrence? Occurrence = null);

public sealed record NativeBraceActivation(string SupportId, NativeBraceSupportKind SupportKind,
    decimal ApplicableSpeed, decimal MovementLimit, decimal ActivatedAtSeconds,
    NativeEffectBoundary Deadline, string? ActorSizeId = null, string? SupportSizeId = null,
    bool VerifiedSizeException = false);

public sealed record NativeBraceCommand(string EventId, long ExpectedRevision,
    long ExpectedActivityRevision, string SourceId, NativeBraceOperation Operation,
    NativeBraceActivation? Activation = null, NativeEffectTimingObservation? Observation = null,
    string? AttackEventId = null, string? AttackTargetId = null);

public interface INativeBraceAuthority : INativeCombatActivityAuthority, INativeEffectTimingAuthority
{
    /// <summary>Verify suitable nearby support, actual sizes and speed,
    /// exact next start deadline, current posture, effect evidence, source,
    /// first eligible attack and its settlement, and non-replay. Commit
    /// posture, resource, attack/effect receipts and position atomically.</summary>
    bool Authorizes(NativeBraceState state, NativeCombatActivityState activity, NativeBraceCommand command);
}

public sealed record NativeBraceEffects(bool SpeedZero, bool InvoluntaryMovementAdvantage,
    string? FirstAttackAdvantageTargetId);
public sealed record NativeBracePlan(string Status, NativeBraceState? State = null,
    NativeCombatActivityState? ActivityState = null, NativeBraceEffects? Effects = null,
    bool AttackAdvantageGranted = false, string? Reason = null);

public static class NativeBraceResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeBracePlan Fail(string status, string reason) => new(status, Reason: reason);
    public static NativeBraceState Initialize(string encounterId, string actorId) =>
        Id(encounterId) && Id(actorId) ? new(encounterId, actorId, 0) :
        throw new ArgumentException("Encounter and actor identity required.");

    private static bool DeadlineValid(NativeEffectBoundary? deadline, string actorId) =>
        deadline is not null && deadline.ActorId == actorId &&
        Id(deadline.OccurrenceId) && deadline.Phase == NativeEffectBoundaryPhase.Start;

    internal static bool Valid(NativeBraceState s) =>
        Id(s.EncounterId) && Id(s.ActorId) && s.Revision is >= 0 and < long.MaxValue &&
        (s.Occurrence is not { } o || Id(o.Id) && Id(o.SourceId) && Id(o.SupportId) &&
            Enum.IsDefined(o.SupportKind) && o.ActivatedAtSeconds >= 0 &&
            DeadlineValid(o.Deadline, s.ActorId) &&
            (o.SupportKind != NativeBraceSupportKind.Creature || o.SupportId != s.ActorId) &&
            (!o.FirstAttackSpent || o.SupportKind == NativeBraceSupportKind.Creature));

    public static NativeBraceEffects Effects(NativeBraceState state) =>
        state.Occurrence is { } o
            ? new(true, true, o.SupportKind == NativeBraceSupportKind.Creature && !o.FirstAttackSpent
                ? o.SupportId : null)
            : new(false, false, null);

    private static NativeEffectTimingOccurrence Timing(NativeBraceState state, NativeBraceOccurrence o) =>
        new(o.Id, state.EncounterId, o.SourceId, o.Id, state.ActorId, o.Id, o.ActivatedAtSeconds,
            [new("brace-next-start", NativeEffectCriterionKind.TurnBoundary, Boundary: o.Deadline),
             new("brace-left-support", NativeEffectCriterionKind.Condition, RequirementId: "left-support"),
             new("brace-incapacitated", NativeEffectCriterionKind.Condition, RequirementId: "incapacitated")]);

    public static NativeBracePlan Plan(NativeBraceState state, NativeCombatActivityState activity,
        NativeBraceCommand c, INativeBraceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(authority);
        bool activate = c.Operation == NativeBraceOperation.Activate;
        bool consume = c.Operation == NativeBraceOperation.ConsumeFirstAttack;
        if (!Valid(state) || !Id(c.EventId) || !Id(c.SourceId) || !Enum.IsDefined(c.Operation) ||
            activity.EncounterId != state.EncounterId || activity.ActorId != state.ActorId ||
            (activate != (c.Activation is not null)) || (activate == (c.Observation is not null)) ||
            (consume ? !Id(c.AttackEventId) || !Id(c.AttackTargetId) :
                c.AttackEventId is not null || c.AttackTargetId is not null))
            return Fail("invalid-input", "Invalid bracing operation or associated evidence.");
        if (state.Revision != c.ExpectedRevision || activity.Revision != c.ExpectedActivityRevision)
            return Fail("stale-revision", "Bracing or activity state changed.");
        if (!authority.Authorizes(state, activity, c))
            return Fail("unauthorized", "The exact bracing procedure and current evidence were not verified.");

        NativeBracePlan Commit(NativeBraceOccurrence? occurrence, NativeCombatActivityState next,
            bool advantage = false)
        {
            var updated = state with { Revision = state.Revision + 1, Occurrence = occurrence };
            return new("resolved", updated, next, Effects(updated), advantage);
        }

        if (activate)
        {
            var a = c.Activation!;
            if (state.Occurrence is not null)
                return Fail("unavailable", "An existing bracing occurrence must be settled first.");
            if (!Id(a.SupportId) || !Enum.IsDefined(a.SupportKind) ||
                a.ApplicableSpeed is <= 0 or > 1_000_000m ||
                a.MovementLimit is < 0 or > 1_000_000m || a.ActivatedAtSeconds < 0 ||
                !DeadlineValid(a.Deadline, state.ActorId) || a.Deadline.OccurrenceId == activity.TurnId)
                return Fail("invalid-input", "Verified support, speed and next logical turn boundary required.");
            if (a.SupportKind == NativeBraceSupportKind.Creature)
            {
                if (a.SupportId == state.ActorId ||
                    NativeCombatSize.Difference(a.SupportSizeId, a.ActorSizeId) is not int difference)
                    return Fail("invalid-input", "Exact bracing creature size and identity required.");
                if (difference < 2 && !a.VerifiedSizeException)
                    return Fail("ineligible", "Creature support is not sufficiently larger.");
            }
            else if (a.ActorSizeId is not null || a.SupportSizeId is not null || a.VerifiedSizeException)
                return Fail("invalid-input", "Creature-size exception is not applicable to this support.");
            var paid = NativeCombatActivityResolution.Plan(activity,
                new(c.EventId, activity.Revision, state.EncounterId, state.ActorId, activity.TurnId,
                    c.SourceId, NativeCombatActivityKind.Move, MovementCost: a.ApplicableSpeed / 2,
                    MovementLimit: a.MovementLimit), authority);
            if (paid.Status != "resolved" || paid.State is not { } next)
                return Fail(paid.Status, paid.Reason ?? "Bracing movement payment rejected.");
            return Commit(new(c.EventId, c.SourceId, a.SupportId, a.SupportKind, a.ActivatedAtSeconds, a.Deadline), next);
        }

        if (state.Occurrence is not { } o || o.SourceId != c.SourceId)
            return Fail("unavailable", "Exact live bracing occurrence required.");
        var timing = NativeEffectTiming.Evaluate(Timing(state, o), c.Observation!, authority);
        if (timing.Status == "terminate")
            return consume
                ? Fail("expired", "Bracing has ended; settle expiration before the attack.")
                : Commit(null, activity);
        if (timing.Status != "retain")
            return Fail(timing.Status, timing.Reason ?? "Bracing termination evidence is incomplete.");
        if (!consume)
            return Commit(o, activity);
        if (o.SupportKind != NativeBraceSupportKind.Creature || o.FirstAttackSpent ||
            c.AttackTargetId != o.SupportId)
            return Fail("unavailable", "No applicable first-attack Advantage grant for that target.");
        return Commit(o with { FirstAttackSpent = true }, activity, true);
    }
}
