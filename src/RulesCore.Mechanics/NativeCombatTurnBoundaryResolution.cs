namespace RulesCore.Mechanics;

public sealed record NativeTurnBoundaryEffect(NativeEffectTimingOccurrence Occurrence,
    IReadOnlyList<NativeEffectCriterionFact> Facts);
public sealed record NativeTurnBoundaryCommand(string EventId, string EncounterId, string SourceId,
    NativeEffectBoundary Boundary, decimal ElapsedWorldSeconds, long ExpectedActivityRevision,
    long ExpectedReadyRevision, long ExpectedDelayRevision, IReadOnlyList<NativeTurnBoundaryEffect> Effects,
    NativeDelayOperation? DelayOperation = null);
public sealed record NativeTurnBoundaryEffectResult(NativeEffectTimingOccurrence Occurrence, NativeEffectTimingResult Timing);

public interface INativeCombatTurnBoundaryAuthority : INativeReadyAuthority, INativeDelayAuthority
{
    /// <summary>Verify exact scheduler boundary, live snapshots, complete due
    /// occurrence coverage, clock, recurrence processing, root/child receipt
    /// uniqueness and no active interruption. Commit all actual receiving
    /// transitions and candidate receipts atomically in the existing owners.</summary>
    bool Authorizes(NativeCombatActivityState activity, NativeReadyState ready,
        NativeDelayState delay, NativeTurnBoundaryCommand command);
}

public sealed record NativeTurnBoundaryPlan(string Status, NativeCombatActivityState? Activity = null,
    NativeReadyState? Ready = null, NativeDelayState? Delay = null,
    IReadOnlyList<NativeTurnBoundaryEffectResult>? Effects = null,
    NativeReadyMagicHandoff? MagicHandoff = null, string? EffectReceiptId = null, string? Reason = null);

/// <summary>Stages a logical boundary, not a persistent write, initiative
/// scheduler, new effect store or recurrence policy.</summary>
public static class NativeCombatTurnBoundaryResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeTurnBoundaryPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeTurnBoundaryPlan Plan(NativeCombatActivityState activity, NativeReadyState ready,
        NativeDelayState delay, NativeTurnBoundaryCommand command, INativeCombatTurnBoundaryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentNullException.ThrowIfNull(delay);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        var c = command;
        if (!Id(c.EventId) || c.EventId.Length > 230 || !Id(c.EncounterId) || !Id(c.SourceId) ||
            c.Boundary is not { } b || !Id(b.ActorId) || !Id(b.OccurrenceId) || !Enum.IsDefined(b.Phase) ||
            activity.EncounterId != c.EncounterId || ready.EncounterId != c.EncounterId ||
            delay.EncounterId != c.EncounterId || activity.ActorId != b.ActorId ||
            ready.ActorId != b.ActorId || delay.ActorId != b.ActorId ||
            !NativeCombatActivityResolution.Valid(activity) ||
            ready.Revision is < 0 or long.MaxValue || delay.Revision is < 0 or long.MaxValue ||
            (ready.Preparation is { } p && !NativeReadyResolution.ValidPreparation(p, b.ActorId)) ||
            c.ElapsedWorldSeconds < 0 || c.Effects is null || c.Effects.Count > 4096 ||
            (c.DelayOperation is { } operation && operation is not (NativeDelayOperation.OriginalStart or
                NativeDelayOperation.OriginalEnd or NativeDelayOperation.DestinationStart or NativeDelayOperation.DestinationEnd)))
            return Fail("invalid-input", "Exact scope, actor, boundary and valid snapshots required.");
        if (activity.Revision != c.ExpectedActivityRevision || ready.Revision != c.ExpectedReadyRevision ||
            delay.Revision != c.ExpectedDelayRevision)
            return Fail("stale-revision", "Boundary snapshots changed.");
        if (c.DelayOperation is null && delay.Occurrence is { DestinationEnded: false })
            return Fail("invalid-timing", "Pending Delay requires its original and destination boundaries.");
        if (c.DelayOperation is { } op &&
            ((op is NativeDelayOperation.OriginalStart or NativeDelayOperation.DestinationStart) !=
                (b.Phase == NativeEffectBoundaryPhase.Start)))
            return Fail("invalid-timing", "Wrong Delay boundary phase.");
        if (!authority.Authorizes(activity, ready, delay, c))
            return Fail("unauthorized", "Exact boundary, coverage and receipts not verified.");

        var effects = new List<NativeTurnBoundaryEffectResult>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in c.Effects)
        {
            if (item is null || item.Occurrence is not { } occurrence || !Id(occurrence.Id) ||
                occurrence.ScopeId != c.EncounterId || !ids.Add(occurrence.Id) ||
                item.Facts is null || occurrence.Criteria is null)
                return Fail("invalid-input", "Distinct scoped effect occurrences required.");
            if (occurrence.Criteria.Any(x => x is not null &&
                x.Kind == NativeEffectCriterionKind.TurnBoundary && x.Boundary == b &&
                !item.Facts.Any(f => f is not null && f.CriterionId == x.Id &&
                    f.Boundary == b && f.State == NativeEffectCriterionState.Satisfied)))
                return Fail("evidence-required", "Exact due boundary requires satisfied evidence.");
            var timing = NativeEffectTiming.Evaluate(occurrence,
                new(c.EncounterId, c.EventId, c.ElapsedWorldSeconds, item.Facts), authority);
            if (timing.Status is not ("retain" or "terminate"))
                return Fail(timing.Status, timing.Reason ?? "Effect timing unresolved.");
            effects.Add(new(occurrence, timing));
        }

        var a = activity;
        var readyNext = ready;
        NativeReadyMagicHandoff? magic = null;
        if (ready.Preparation is { } prepared && prepared.Deadline == b)
        {
            var id = c.EventId + ":ready";
            var result = NativeReadyResolution.Plan(ready, a,
                new(id, ready.Revision, a.Revision, NativeReadyOperation.Expire,
                    Timing: new(c.EncounterId, id, c.ElapsedWorldSeconds,
                        [new(NativeReadyResolution.DeadlineCriterion, NativeEffectCriterionState.Satisfied, c.EventId, b)])), authority);
            if (result.Status != "resolved" || result.State is not { } resolvedReady ||
                result.ActivityState is not { } resolvedActivity)
                return Fail(result.Status, result.Reason ?? "Ready expiry rejected.");
            readyNext = resolvedReady;
            a = resolvedActivity;
            magic = result.MagicHandoff;
        }
        if (a.DefensePosture is { } posture && posture.Deadline == b)
        {
            var result = NativeCombatActivityResolution.Plan(a,
                new(c.EventId + ":posture", a.Revision, c.EncounterId, b.ActorId, a.TurnId,
                    posture.SourceId, NativeCombatActivityKind.ExpireDefense, DefenseDeadline: b), authority);
            if (result.Status != "resolved" || result.State is not { } resolved)
                return Fail(result.Status, result.Reason ?? "Posture expiry rejected.");
            a = resolved;
        }
        if (a.ChargeExposure is { } exposure && exposure.Deadline == b)
        {
            var result = NativeCombatActivityResolution.Plan(a,
                new(c.EventId + ":charge", a.Revision, c.EncounterId, b.ActorId, a.TurnId,
                    exposure.SourceId, NativeCombatActivityKind.ExpireChargeExposure, ChargeExposureDeadline: b), authority);
            if (result.Status != "resolved" || result.State is not { } resolved)
                return Fail(result.Status, result.Reason ?? "Charge expiry rejected.");
            a = resolved;
        }

        // Candidate only; becomes a receipt on atomic owner settlement.
        var receipt = c.EventId + ":effects";
        var delayNext = delay;
        if (c.DelayOperation is { } delayOperation)
        {
            var original = delayOperation is NativeDelayOperation.OriginalStart or NativeDelayOperation.OriginalEnd;
            var result = NativeDelayResolution.Plan(delay, a,
                new(c.EventId, delay.Revision, a.Revision, delayOperation,
                    Boundary: b, EffectReceiptId: original ? receipt : null), authority);
            if (result.Status != "resolved" || result.State is not { } resolvedDelay ||
                result.ActivityState is not { } resolvedActivity)
                return Fail(result.Status, result.Reason ?? "Delayed boundary rejected.");
            delayNext = resolvedDelay;
            a = resolvedActivity;
        }
        else
        {
            var result = NativeCombatActivityResolution.Plan(a,
                new(c.EventId, a.Revision, c.EncounterId, b.ActorId, b.OccurrenceId, c.SourceId,
                    b.Phase == NativeEffectBoundaryPhase.Start ? NativeCombatActivityKind.StartTurn :
                    NativeCombatActivityKind.EndTurn), authority);
            if (result.Status != "resolved" || result.State is not { } resolved)
                return Fail(result.Status, result.Reason ?? "Ordinary boundary rejected.");
            a = resolved;
        }
        return new("resolved", a, readyNext, delayNext, Array.AsReadOnly(effects.ToArray()), magic, receipt);
    }
}
