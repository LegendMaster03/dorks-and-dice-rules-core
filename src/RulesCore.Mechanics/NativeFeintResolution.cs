namespace RulesCore.Mechanics;

public enum NativeFeintOperation { Attempt, Consume, Expire }

public sealed record NativeFeintOccurrence(string Id, string SourceId, string TargetId,
    decimal ActivatedAtSeconds, NativeEffectBoundary Deadline);
public sealed record NativeFeintState(string EncounterId, string ActorId, long Revision,
    IReadOnlyList<NativeFeintOccurrence> Occurrences);

/// <summary>Verified ordinary skill totals and exact next logical turn end.</summary>
public sealed record NativeFeintAttempt(string DeceptionEventId, int DeceptionTotal,
    string InsightEventId, int InsightTotal, string AttackSequenceId,
    decimal ActivatedAtSeconds, NativeEffectBoundary Deadline);
public sealed record NativeFeintAttackGrant(string OccurrenceId, string EncounterId,
    string ActorId, string TargetId, string AttackEventId);
public sealed record NativeFeintCommand(string EventId, long ExpectedRevision,
    long ExpectedActivityRevision, string SourceId, string TargetId, NativeFeintOperation Operation,
    NativeFeintAttempt? Attempt = null, string? OccurrenceId = null,
    NativeEffectTimingObservation? Timing = null, string? AttackEventId = null,
    string? AttackKind = null);

public sealed record NativeFeintCapabilityGrant(string GrantId, string EncounterId,
    string ActorId, string TargetId, string SourceId, string EventId,
    long ExpectedFeintRevision, long ExpectedActivityRevision);

public interface INativeFeintAuthority : INativeCombatActivityAuthority, INativeEffectTimingAuthority
{
    // An ordinary Deception modifier is not a Feint entitlement.
    NativeFeintCapabilityGrant? LoadCapability(NativeFeintState state,
        NativeCombatActivityState activity, NativeFeintCommand command) => null;

    /// <summary>Verify actor/target and source, ability to perceive/react,
    /// actual skill checks, next logical end deadline, effect observation,
    /// first eligible melee attempt, exact attack event and non-replay.
    /// Commit resource, effect, attack and event receipts together.</summary>
    bool Authorizes(NativeFeintState state, NativeCombatActivityState activity, NativeFeintCommand command);
}

public sealed record NativeFeintPlan(string Status, NativeFeintState? State = null,
    NativeCombatActivityState? ActivityState = null, bool? Succeeded = null,
    NativeFeintAttackGrant? AttackGrant = null, string? Reason = null);

public static class NativeFeintResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeFeintPlan Fail(string status, string reason) => new(status, Reason: reason);
    public static NativeFeintState Initialize(string encounterId, string actorId) =>
        Id(encounterId) && Id(actorId) ? new(encounterId, actorId, 0, []) :
        throw new ArgumentException("Encounter and actor identity required.");
    private static bool DeadlineValid(NativeEffectBoundary? d, string actor) =>
        d is not null && d.ActorId == actor && Id(d.OccurrenceId) && d.Phase == NativeEffectBoundaryPhase.End;
    private static bool Valid(NativeFeintState s) =>
        Id(s.EncounterId) && Id(s.ActorId) && s.Revision is >= 0 and < long.MaxValue &&
        s.Occurrences is not null && s.Occurrences.Count <= 10000 &&
        s.Occurrences.All(o => o is not null && Id(o.Id) && Id(o.SourceId) && Id(o.TargetId) &&
            o.TargetId != s.ActorId && o.ActivatedAtSeconds >= 0 && DeadlineValid(o.Deadline, s.ActorId)) &&
        s.Occurrences.Select(o => o.Id).Distinct(StringComparer.Ordinal).Count() == s.Occurrences.Count &&
        s.Occurrences.Select(o => o.TargetId).Distinct(StringComparer.Ordinal).Count() == s.Occurrences.Count;

    internal static string? CapabilityFailure(NativeFeintState state, NativeCombatActivityState activity,
        NativeFeintCommand c, INativeFeintAuthority authority)
    {
        if (c.Operation != NativeFeintOperation.Attempt) return null;
        var grant = authority.LoadCapability(state, activity, c);
        if (grant is null) return "ineligible";
        return Id(grant.GrantId) && grant.EncounterId == state.EncounterId &&
            grant.ActorId == activity.ActorId && grant.TargetId == c.TargetId &&
            grant.SourceId == c.SourceId && grant.EventId == c.EventId &&
            grant.ExpectedFeintRevision == state.Revision && grant.ExpectedActivityRevision == activity.Revision
            ? null : "invalid-input";
    }

    public static NativeFeintPlan Plan(NativeFeintState state, NativeCombatActivityState activity,
        NativeFeintCommand c, INativeFeintAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(authority);
        bool attempt = c.Operation == NativeFeintOperation.Attempt;
        bool consume = c.Operation == NativeFeintOperation.Consume;
        if (!Valid(state) || !Enum.IsDefined(c.Operation) || !Id(c.EventId) || !Id(c.SourceId) ||
            !Id(c.TargetId) || c.TargetId == state.ActorId || activity.ActorId != state.ActorId ||
            activity.EncounterId != state.EncounterId ||
            (attempt ? c.Attempt is null || c.OccurrenceId is not null || c.Timing is not null :
                c.Attempt is not null || !Id(c.OccurrenceId) || c.Timing is null) ||
            (consume ? !Id(c.AttackEventId) || c.AttackEventId == c.EventId || c.AttackKind != "melee" :
                c.AttackEventId is not null || c.AttackKind is not null))
            return Fail("invalid-input", "Exact Feint procedure and evidence required.");
        if (state.Revision != c.ExpectedRevision || activity.Revision != c.ExpectedActivityRevision)
            return Fail("stale-revision", "Feint or activity state changed.");
        if (CapabilityFailure(state, activity, c, authority) is { } access)
            return Fail(access, "Exact acquired Feint capability required.");
        if (!authority.Authorizes(state, activity, c))
            return Fail("unauthorized", "Exact Feint and current evidence not verified.");
        var occurrences = state.Occurrences.ToList();
        NativeFeintPlan Commit(NativeCombatActivityState a, bool? success = null, NativeFeintAttackGrant? grant = null) =>
            new("resolved", state with { Revision = state.Revision + 1,
                Occurrences = Array.AsReadOnly(occurrences.ToArray()) }, a, success, grant);

        if (attempt)
        {
            var a = c.Attempt!;
            if (!Id(a.DeceptionEventId) || !Id(a.InsightEventId) || a.DeceptionEventId == a.InsightEventId ||
                a.DeceptionEventId == c.EventId || a.InsightEventId == c.EventId ||
                !Id(a.AttackSequenceId) || a.ActivatedAtSeconds < 0 || !DeadlineValid(a.Deadline, state.ActorId) ||
                a.Deadline.OccurrenceId == activity.TurnId ||
                occurrences.Any(o => o.Id == c.EventId) || occurrences.Count == 10000)
                return Fail("invalid-input", "Exact skill checks and future turn end required.");
            if (a.DeceptionTotal == a.InsightTotal)
                return Fail("adjudication-required", "Feint tie policy is not finalized.");
            bool success = a.DeceptionTotal > a.InsightTotal;
            if (success && occurrences.Any(o => o.TargetId == c.TargetId))
                return Fail("adjudication-required", "Repeated Feint stacking and replacement are not finalized.");
            var paid = NativeCombatActivityResolution.Plan(activity,
                new(c.EventId, activity.Revision, state.EncounterId, state.ActorId, activity.TurnId,
                    c.SourceId, NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot,
                    AttackSequenceId: a.AttackSequenceId), authority);
            if (paid.Status != "resolved" || paid.State is not { } next)
                return Fail(paid.Status, paid.Reason ?? "Feint payment rejected.");
            if (success) occurrences.Add(new(c.EventId, c.SourceId, c.TargetId, a.ActivatedAtSeconds, a.Deadline));
            return Commit(next, success);
        }
        var o = occurrences.SingleOrDefault(o => o.Id == c.OccurrenceId && o.SourceId == c.SourceId && o.TargetId == c.TargetId);
        if (o is null) return Fail("unavailable", "Exact live Feint occurrence required.");
        var timing = NativeEffectTiming.Evaluate(
            new(o.Id, state.EncounterId, o.SourceId, o.Id, o.TargetId, o.Id, o.ActivatedAtSeconds,
                [new("feint-next-end", NativeEffectCriterionKind.TurnBoundary, Boundary: o.Deadline)]),
            c.Timing!, authority);
        if (consume)
        {
            if (timing.Status != "retain")
                return Fail(timing.Status == "terminate" ? "expired" : timing.Status,
                    timing.Reason ?? "Feint eligibility requires current deadline evidence.");
            occurrences.Remove(o);
            return Commit(activity, grant: new(o.Id, state.EncounterId, state.ActorId, o.TargetId, c.AttackEventId!));
        }
        if (timing.Status != "terminate")
            return Fail(timing.Status == "retain" ? "not-expired" : timing.Status, timing.Reason ?? "Exact deadline not reached.");
        occurrences.Remove(o);
        return Commit(activity);
    }
}
