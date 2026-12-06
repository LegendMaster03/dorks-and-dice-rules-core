using RulesCore.Content;

namespace RulesCore.Mechanics;

// Noncompleted terminal disposition settles the paid passage child, not the
// original contest. The receipt owner invalidates its pending bypass in the
// same commit. A delayed continuation needs independent historical receiving.
internal sealed record NativeOverrunCancellationRequest(string BypassReceiptId,
    long ExpectedMoverRevision, long ExpectedTargetRevision, NativeCombatEventCommand Cancellation);
internal sealed record NativeOverrunCancellationPlan(string Status,
    NativeCombatEventState? Events = null, string? InvalidatedBypassReceiptId = null,
    string? ParentEventId = null, string? Reason = null, NativeCombatEventOutcome? Outcome = null);

internal interface INativeOverrunCancellationAuthority : INativeCombatEventAuthority
{
    NativeOverrunCommitment? LoadPendingOverrun(NativeCatalogSnapshot catalog,
        NativeCombatActivityState mover, NativeCombatActivityState target,
        NativeCombatEventState events, string receiptId);

    // Verify all committed movement and consequences remain intact, the actual
    // reason for the terminal disposition, and the exact live paid passage entitlement.
    // Receive event replacement and bypass invalidation atomically; do not
    // close the after window or refund the already committed action.
    bool CanReceiveCancellationAtomically(NativeCatalogSnapshot catalog,
        NativeCombatActivityState mover, NativeCombatActivityState target,
        NativeCombatEventState events, NativeOverrunCancellationRequest request,
        NativeOverrunCancellationPlan candidate);
}

internal static class NativePhysicalOverrunCancellation
{
    private static NativeOverrunCancellationPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeOverrunCancellationPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState mover, NativeCombatActivityState target,
        NativeCombatEventState events, NativeOverrunCancellationRequest request,
        INativeOverrunCancellationAuthority authority)
    {
        var cp = request.Cancellation;
        if (cp.ExpectedRevision != events.Revision || request.ExpectedMoverRevision != mover.Revision ||
            request.ExpectedTargetRevision != target.Revision)
            return Fail("stale-revision", "Current passage receiving state changed.");
        if (!NativeCombatActivityResolution.Valid(mover) || !NativeCombatActivityResolution.Valid(target) ||
            mover.ActorId == target.ActorId || mover.EncounterId != events.EncounterId ||
            target.EncounterId != events.EncounterId || mover.Budget.PolicyId != target.Budget.PolicyId ||
            cp.EncounterId != events.EncounterId || string.IsNullOrWhiteSpace(request.BypassReceiptId) ||
            events.Stack is not { Count: >= 2 } || events.Stack[^2].Phase != NativeCombatEventPhase.During ||
            events.Stack[^1].Phase == NativeCombatEventPhase.After)
            return Fail("invalid-input", "Exact live paid passage and participant states required.");
        var parent = events.Stack[^2];
        var child = events.Stack[^1];
        NativeCombatEventOutcome? disposition = child.NeedsReevaluation
            ? cp.Operation == NativeCombatEventOperation.Reevaluate ? cp.Reevaluation switch
            {
                NativeCombatReevaluation.Cancel => NativeCombatEventOutcome.Cancelled,
                NativeCombatReevaluation.Fail => NativeCombatEventOutcome.Failed,
                NativeCombatReevaluation.Delay => NativeCombatEventOutcome.Delayed,
                _ => null
            } : null
            : cp.Operation == NativeCombatEventOperation.Resolve &&
                cp.Outcome is NativeCombatEventOutcome.Cancelled or NativeCombatEventOutcome.Failed or NativeCombatEventOutcome.Delayed
                ? cp.Outcome : null;
        if (cp.ActivityId != child.Opening.ActivityId || disposition is null)
            return Fail("invalid-timing", "Use the actual noncompleted passage checkpoint, reevaluating an interrupted passage first.");
        var paid = authority.LoadPendingOverrun(catalog, mover, target, events, request.BypassReceiptId);
        if (paid?.Bypass is not { PendingPassage: true } b || b.ReceiptId != request.BypassReceiptId ||
            b.EncounterId != events.EncounterId || b.MoverId != mover.ActorId || b.ReactorId != target.ActorId ||
            b.TurnId != mover.TurnId || b.PaidActivityRevision <= 0 || b.PaidActivityRevision > mover.Revision ||
            parent.Opening != paid.Parent || parent.Opening.ActivityId != b.OverrunEventId ||
            parent.Opening.ActorId != mover.ActorId || parent.Opening.Kind != NativeCombatEventKind.Activity ||
            parent.ProvisionalEvidenceId != paid.HistoricalRollReceiptId ||
            child.Opening.Kind != NativeCombatEventKind.Activity || child.Opening.ActorId != mover.ActorId ||
            child.Opening.SourceId != paid.Parent.SourceId || child.Opening.ParentId != b.OverrunEventId ||
            child.Opening.ActivityId != b.PassageEventId || child.Opening.EvidenceId != b.PathEvidenceId)
            return Fail("unauthorized", "Actual matching pending Overrun receipt required.");
        if (new[] { b.ReceiptId, b.OverrunEventId, b.PassageEventId, paid.HistoricalRollReceiptId }.Contains(cp.CommandId))
            return Fail("invalid-input", "Cancellation requires its own command identity.");
        var result = NativeCombatEventResolution.Plan(events, cp, authority);
        if (result.Status != "resolved" || result.State is not { } next)
            return Fail(result.Status, result.Reason ?? "Cancellation checkpoint rejected.");
        if (next.Stack[^1].Phase != NativeCombatEventPhase.After || next.Stack[^1].Outcome != disposition)
            return Fail("invalid-input", "Terminal passage disposition must agree with the shared event result.");
        var candidate = new NativeOverrunCancellationPlan("ready-for-owner-commit", next,
            b.ReceiptId, b.OverrunEventId, Outcome: disposition);
        return authority.CanReceiveCancellationAtomically(catalog, mover, target, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Passage cancellation and bypass invalidation must receive atomically.");
    }
}
