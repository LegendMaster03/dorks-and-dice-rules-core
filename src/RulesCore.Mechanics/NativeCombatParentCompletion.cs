namespace RulesCore.Mechanics;

/// <summary>Historical disposition, not an attack result or permission.
/// Failed is an actual failed activity, not an ordinary resolved miss.</summary>
public enum NativeCombatConstituentDisposition
{
    Completed, Failed, Cancelled, Delayed, Unused, IneligibleAfterCommitment
}

/// <summary>One actual disposition can cover several reserved opportunities
/// (for example a source-defined replacement costing two attack slots).
/// CommitmentReceiptId references the original commitment, not a new spend.
/// A child that opened must have its actual closed frame and closure receipt.
/// An opportunity that never opened has only its owner-recorded disposition.
/// DispositionReceiptId may equal the child's resolution evidence when that
/// receipt actually records this disposition. A delayed child does not
/// authorize resumption or manufacture another opportunity.</summary>
public sealed record NativeCombatConstituentHistory(
    IReadOnlyList<string> OpportunityIds,
    NativeCombatConstituentDisposition Disposition,
    string DispositionReceiptId,
    string? CommitmentReceiptId = null,
    NativeCombatEventFrame? ClosedEvent = null,
    string? ClosureReceiptId = null);

public sealed record NativeCombatParentCompletionRequest(string ActorId, string SourceId,
    IReadOnlyList<string> ExpectedOpportunityIds,
    IReadOnlyList<NativeCombatConstituentHistory> Constituents,
    NativeCombatEventCommand Checkpoint);

public sealed record NativeCombatParentCompletionPlan(string Status,
    NativeCombatEventState? Events = null, NativeCombatEventFrame? ClosedEvent = null,
    IReadOnlyList<string>? ReceiptIds = null, string? Reason = null);

public interface INativeCombatParentCompletionAuthority : INativeCombatEventAuthority
{
    /// <summary>Load the actual paid parent, exact opportunity membership,
    /// source-specific prerequisites/order/substitution rules, commitment and
    /// disposition receipts (including those with no child event), closed
    /// history, all dependent consequences and non-replay. Verify that this
    /// parent outcome is permitted by its actual source. The supplied list
    /// is not independently an entitlement or proof of ledger completeness.</summary>
    bool AuthorizesParentCompletion(NativeCombatEventState events,
        NativeCombatParentCompletionRequest request);

    /// <summary>Receive only the new parent checkpoint receipts together
    /// with the candidate and all owning snapshot read/write dependencies.
    /// Never receive historical payment or child effects a second time.</summary>
    bool CanReceiveParentCompletionAtomically(NativeCombatEventState events,
        NativeCombatParentCompletionRequest request, NativeCombatParentCompletionPlan candidate);
}

/// <summary>Common historical disposition validation and event settlement.
/// Does not prescribe refunds, replacement attacks, scheduling, priority,
/// source-specific completion criteria or persistent receipt storage.</summary>
public static class NativeCombatParentCompletion
{
    private const int Bound = 1_000_000;
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 256;
    private static NativeCombatParentCompletionPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCombatParentCompletionPlan Plan(NativeCombatEventState events,
        NativeCombatParentCompletionRequest request, INativeCombatParentCompletionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var reason = Validate(events, request);
        if (reason is not null)
            return Fail("invalid-input", reason);
        if (events.Revision != request.Checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Current event revision required.");
        if (!authority.AuthorizesParentCompletion(events, request))
            return Fail("unauthorized", "Exact paid parent, historical dispositions and source-specific completion not verified.");
        var advanced = NativeCombatEventResolution.Plan(events, request.Checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Parent checkpoint rejected.");
        var candidate = new NativeCombatParentCompletionPlan("ready-for-owner-commit", next,
            advanced.ClosedEvent, Array.AsReadOnly(new[] { request.Checkpoint.CommandId, request.Checkpoint.EvidenceId! }));
        return authority.CanReceiveParentCompletionAtomically(events, request, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Parent completion requires atomic receiving.");
    }

    /// <summary>Structural validation shared by source-specific atomic
    /// receivers which already have their own historical authority and gate.
    /// No successful structural validation establishes actual receipt history.</summary>
    public static string? Validate(NativeCombatEventState events, NativeCombatParentCompletionRequest r)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(r);
        if (r.Checkpoint is not { } cp || !Id(r.ActorId) || !Id(r.SourceId) ||
            cp.EncounterId != events.EncounterId || !Id(cp.ActivityId) ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) || cp.CommandId == cp.EvidenceId ||
            r.ExpectedOpportunityIds is not { Count: <= Bound } expected ||
            expected.Any(id => !Id(id) || id == cp.ActivityId) ||
            expected.Distinct(StringComparer.Ordinal).Count() != expected.Count ||
            r.Constituents is not { Count: <= Bound } histories ||
            histories.Count > expected.Count ||
            events.Stack?.LastOrDefault() is not { Opening: { } parent } frame ||
            parent.ActivityId != cp.ActivityId || parent.ActorId != r.ActorId ||
            parent.SourceId != r.SourceId || parent.Kind != NativeCombatEventKind.Activity)
            return "Exact parent, opportunity identities and checkpoint are required.";

        // Terminal reevaluation is itself a resolution checkpoint. Close is
        // deliberately separate so After responses can finish first.
        if (!(cp.Operation == NativeCombatEventOperation.Resolve &&
                frame.Phase != NativeCombatEventPhase.After && !frame.NeedsReevaluation ||
              cp.Operation == NativeCombatEventOperation.Reevaluate &&
                frame.Phase != NativeCombatEventPhase.After && frame.NeedsReevaluation &&
                cp.Reevaluation is NativeCombatReevaluation.Delay or NativeCombatReevaluation.Fail or NativeCombatReevaluation.Cancel ||
              cp.Operation == NativeCombatEventOperation.Close &&
                frame.Phase == NativeCombatEventPhase.After && !frame.NeedsReevaluation))
            return "The parent requires an eligible terminal resolution, reevaluation or final closure.";

        return ValidateHistory(events, frame, expected, histories, cp);
    }

    // Reuse the same disposition/receipt rules while a subsequent child is
    // current. The source-specific receiver validates parent/child timing,
    // ordered membership and the actual owner ledger independently.
    internal static string? ValidateHistory(NativeCombatEventState events, NativeCombatEventFrame frame,
        IReadOnlyList<string> expected, IReadOnlyList<NativeCombatConstituentHistory> histories,
        NativeCombatEventCommand cp)
    {
        var parent = frame.Opening;
        var remaining = new HashSet<string>(expected, StringComparer.Ordinal);
        var historical = new HashSet<string>(expected, StringComparer.Ordinal);
        var exclusive = new HashSet<string>(StringComparer.Ordinal) { parent.ActivityId };
        foreach (var id in new[] { parent.EvidenceId, frame.ProvisionalEvidenceId,
            frame.ResolutionEvidenceId, frame.ReevaluationEvidenceId })
            if (id is not null) exclusive.Add(id);
        var childReferences = new HashSet<string>(StringComparer.Ordinal);
        foreach (var h in histories)
        {
            if (h is null || h.OpportunityIds is not { Count: > 0 } covered ||
                !Enum.IsDefined(h.Disposition) || !Id(h.DispositionReceiptId) ||
                covered.Any(id => !Id(id) || !remaining.Remove(id)) ||
                (h.CommitmentReceiptId is not null && !Id(h.CommitmentReceiptId)))
                return "Every opportunity requires exactly one historical disposition.";
            bool committed = h.CommitmentReceiptId is not null;
            if (h.Disposition == NativeCombatConstituentDisposition.Unused &&
                (committed || h.ClosedEvent is not null) ||
                (h.Disposition is NativeCombatConstituentDisposition.Completed or
                    NativeCombatConstituentDisposition.IneligibleAfterCommitment) && !committed ||
                committed && h.ClosedEvent is null ||
                (h.ClosedEvent is null) != (h.ClosureReceiptId is null))
                return "An unused opportunity is not a paid attempt; committed attempts need their actual closed event.";

            // A source may identify a reserved opportunity by its eventual
            // child activity ID. No other opportunity may alias that child.
            var claims = new HashSet<string>(StringComparer.Ordinal) { h.DispositionReceiptId };
            if (h.ClosedEvent is { Opening: { } child } closed)
            {
                var matches = h.Disposition switch
                {
                    NativeCombatConstituentDisposition.Completed => closed.Outcome == NativeCombatEventOutcome.Completed,
                    NativeCombatConstituentDisposition.Failed => closed.Outcome == NativeCombatEventOutcome.Failed,
                    NativeCombatConstituentDisposition.Cancelled => closed.Outcome == NativeCombatEventOutcome.Cancelled,
                    NativeCombatConstituentDisposition.Delayed => closed.Outcome == NativeCombatEventOutcome.Delayed,
                    NativeCombatConstituentDisposition.IneligibleAfterCommitment =>
                        closed.Outcome is NativeCombatEventOutcome.Failed or NativeCombatEventOutcome.Cancelled,
                    _ => false
                };
                if (!matches || child.Kind != NativeCombatEventKind.Activity ||
                    child.ParentId != parent.ActivityId || child.Timing != NativeCombatEventPhase.During ||
                    child.ActorId != parent.ActorId || !Id(child.SourceId) || !Id(child.EvidenceId) ||
                    !Id(child.ActivityId) || closed.Phase != NativeCombatEventPhase.After ||
                    closed.NeedsReevaluation || !Id(closed.ResolutionEvidenceId) || !Id(h.ClosureReceiptId) ||
                    !claims.Add(child.ActivityId) || !claims.Add(h.ClosureReceiptId!) ||
                    (closed.ResolutionEvidenceId != h.DispositionReceiptId && !claims.Add(closed.ResolutionEvidenceId!)) ||
                    expected.Contains(child.ActivityId, StringComparer.Ordinal) &&
                        !covered.Contains(child.ActivityId, StringComparer.Ordinal))
                    return "Exact distinct child resolution and closure evidence must match the historical disposition.";
                if (h.CommitmentReceiptId is { } payment &&
                    (payment == h.DispositionReceiptId || payment == closed.ResolutionEvidenceId ||
                        payment == h.ClosureReceiptId ||
                        payment != child.ActivityId && !claims.Add(payment)))
                    return "Commitment evidence must not alias a terminal or closure receipt.";
                if (h.ClosureReceiptId == child.EvidenceId || h.ClosureReceiptId == closed.ProvisionalEvidenceId ||
                    h.ClosureReceiptId == closed.ReevaluationEvidenceId)
                    return "Closure receipt must be distinct from prior child checkpoints.";
                foreach (var id in new[] { closed.ProvisionalEvidenceId, closed.ReevaluationEvidenceId })
                    if (id is not null && id != h.CommitmentReceiptId && id != closed.ResolutionEvidenceId && !claims.Add(id))
                        return "Child checkpoints must have distinct historical receipt identities.";
                foreach (var id in new[] { child.EvidenceId, closed.ProvisionalEvidenceId, closed.ReevaluationEvidenceId })
                    if (id is not null) childReferences.Add(id);
            }
            else if (h.ClosedEvent is not null)
                return "A supplied child must have its exact opening.";

            foreach (var id in claims)
            {
                if (!exclusive.Add(id) ||
                    expected.Contains(id, StringComparer.Ordinal) && id != h.ClosedEvent?.Opening.ActivityId)
                    return "Constituent receipt identities may not alias another opportunity, parent or constituent.";
            }
        }
        if (remaining.Count != 0)
            return "Every expected opportunity requires an actual disposition; omissions are not unused opportunities.";
        historical.UnionWith(exclusive);
        historical.UnionWith(childReferences);
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, cp.CommandId, cp.EvidenceId!) ||
            historical.Contains(cp.CommandId) || historical.Contains(cp.EvidenceId!))
            return "Parent resolution and closure require fresh receipts, not historical evidence.";
        return null;
    }
}
