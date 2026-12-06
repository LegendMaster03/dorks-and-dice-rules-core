namespace RulesCore.Mechanics;

public sealed record NativeCombatAttackActionCompletionRequest(long ExpectedActivityRevision,
    NativeCombatParentCompletionRequest History);

public sealed record NativeCombatAttackActionCompletionPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeCombatEventFrame? ClosedEvent = null, IReadOnlyList<string>? ReceiptIds = null,
    string? Reason = null);

public interface INativeCombatAttackActionCompletionAuthority : INativeCombatEventAuthority
{
    /// <summary>Verify the original paid Attack Action, exact originally
    /// authorized opportunities and capacity grants, each ordinary attack or
    /// explicitly authorized replacement commitment, every historical
    /// disposition and dependent consequence. No fixed target or weapon
    /// declaration is implied. Verify receipts, source and non-replay.</summary>
    bool AuthorizesAttackActionCompletion(NativeCombatActivityState activity,
        NativeCombatEventState events, NativeCombatAttackActionCompletionRequest request);

    bool CanReceiveAttackActionCompletionAtomically(NativeCombatActivityState activity,
        NativeCombatEventState events, NativeCombatAttackActionCompletionRequest request,
        NativeCombatAttackActionCompletionPlan candidate);
}

/// <summary>Finish an actual paid ordinary Attack Action. Unused capacity
/// remains unspent in the turn snapshot, but a terminal parent cannot allocate
/// it. No automatic refund, resumption, extra Action, or replacement attack.
/// The owner must retain these receipts before the ordinary turn resets.</summary>
public static class NativeCombatAttackActionCompletion
{
    public static NativeCombatAttackActionCompletionPlan Plan(NativeCombatActivityState activity,
        NativeCombatEventState events, NativeCombatAttackActionCompletionRequest request,
        INativeCombatAttackActionCompletionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeCombatAttackActionCompletionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!NativeCombatActivityResolution.Valid(activity) || !activity.Budget.OnTurn ||
            activity.EncounterId != events.EncounterId || request.History is not { } history ||
            history.ActorId != activity.ActorId || history.Checkpoint is not { } cp ||
            activity.AttackSequences.SingleOrDefault(s => s.Id == cp.ActivityId) is not { } sequence)
            return Fail("invalid-input", "An exact paid ordinary Attack Action in the current turn is required.");
        if (activity.Revision != request.ExpectedActivityRevision || events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Activity or event revision changed.");
        if (sequence.Resolved != (cp.Operation == NativeCombatEventOperation.Close))
            return Fail("invalid-timing", "Resolve the ordinary parent once before closing its After window.");
        var error = NativeCombatParentCompletion.Validate(events, history);
        if (error is not null)
            return Fail("invalid-input", error);
        int capacity = history.ExpectedOpportunityIds.Count;
        if (capacity == 0 || sequence.InitialCapacity is { } initial && capacity != initial ||
            history.Constituents.Any(h => h.OpportunityIds.Count > 2))
            return Fail("invalid-input", "The exact original Attack Action capacity and authorized replacements are required.");
        int committed = history.Constituents.Where(h => h.CommitmentReceiptId is not null)
            .Sum(h => h.OpportunityIds.Count);
        if (capacity - committed != sequence.Remaining || (committed > 0) != sequence.Attempted)
            return Fail("invalid-input", "Historical committed opportunities must equal the actual expenditure, with no charge for unused opportunities.");
        if (!authority.AuthorizesAttackActionCompletion(activity, events, request))
            return Fail("unauthorized", "Paid Attack Action, complete historical evidence or exact terminal disposition not verified.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } nextEvents)
            return Fail(advanced.Status, advanced.Reason ?? "Parent checkpoint rejected.");
        var nextActivity = sequence.Resolved ? activity : activity with
        {
            Revision = activity.Revision + 1,
            AttackSequences = Array.AsReadOnly(activity.AttackSequences.Select(s =>
                s.Id == sequence.Id ? s with { Resolved = true } : s).ToArray())
        };
        var candidate = new NativeCombatAttackActionCompletionPlan("ready-for-owner-commit",
            nextActivity, nextEvents, advanced.ClosedEvent,
            Array.AsReadOnly(new[] { cp.CommandId, cp.EvidenceId! }));
        return authority.CanReceiveAttackActionCompletionAtomically(activity, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Attack Action resolution and closure require atomic receiving.");
    }
}
