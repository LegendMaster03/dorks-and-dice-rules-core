namespace RulesCore.Mechanics;

public enum NativeCombatEventKind { Activity, Reaction, TriggeredEffect }
public enum NativeCombatEventPhase { Before, During, After }
public enum NativeCombatTriggerKind { Event, Discretionary }
public enum NativeCombatEventOperation { Open, Provisional, Resolve, Reevaluate, Close }
public enum NativeCombatEventOutcome { Completed, Delayed, Failed, Cancelled }
public enum NativeCombatReevaluation { Continue, Modify, Delay, Fail, Cancel }

/// <summary>Exact source and event occurrence, not an entitlement. Timing is
/// the parent's current window; null timing is only valid for a root event.
/// A discretionary activation may be a root or an explicitly authorized
/// interruption. Triggered effects do not imply Reaction expenditure.</summary>
public sealed record NativeCombatEventOpening(string ActivityId, string ActorId,
    string SourceId, NativeCombatEventKind Kind, string EvidenceId,
    NativeCombatTriggerKind? Trigger = null, string? ParentId = null,
    NativeCombatEventPhase? Timing = null, string? TriggerEvidenceId = null,
    string? ResourceAuthorizationId = null, string? ResumesActivityId = null);

public sealed record NativeCombatEventFrame(NativeCombatEventOpening Opening,
    NativeCombatEventPhase Phase, bool NeedsReevaluation = false,
    string? ProvisionalEvidenceId = null, NativeCombatEventOutcome? Outcome = null,
    string? ResolutionEvidenceId = null, string? ReevaluationEvidenceId = null);

/// <summary>Encounter-scoped stack, shared across participants and initiative
/// modes. All open events and their interruptions are ordered by the host.</summary>
public sealed record NativeCombatEventState(string EncounterId, long Revision,
    IReadOnlyList<NativeCombatEventFrame> Stack);

public sealed record NativeCombatEventCommand(string CommandId, long ExpectedRevision,
    string EncounterId, NativeCombatEventOperation Operation, string ActivityId,
    NativeCombatEventOpening? Opening = null, string? EvidenceId = null,
    NativeCombatEventOutcome? Outcome = null, NativeCombatReevaluation? Reevaluation = null);

public interface INativeCombatEventAuthority
{
    /// <summary>Verify current encounter, revision, command identity and
    /// non-replay, actor, actual event/trigger evidence, source occurrence,
    /// priority/order, eligible timing, restrictions and resource commitment.
    /// Verify exact outcome, reevaluation, modification or settlement
    /// evidence, including whether an activity may resume after delay.
    /// For a Reaction verify availability and the applicable ordinary or
    /// explicitly granted resource; commit all due activity/resource plans
    /// and effect changes atomically with this replacement and receipt.
    /// This contract neither selects a resource policy nor decides refunds.</summary>
    bool Authorizes(NativeCombatEventState state, NativeCombatEventCommand command);
}

public sealed record NativeCombatEventPlan(string Status, NativeCombatEventState? State = null,
    NativeCombatEventFrame? ClosedEvent = null, string? Reason = null);

/// <summary>Shared ordered event windows and interruption settlement.
/// No invented triggers, feature grants, precedence, resource refresh,
/// damage, refund, or automatic resumption after an interruption.</summary>
public static class NativeCombatEventResolution
{
    private const int MaxDepth = 128; // technical bound, not a game rule
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static bool OptionalId(string? s) => s is null || Id(s);
    private static NativeCombatEventPlan Fail(string status, string reason) => new(status, Reason: reason);

    /// <summary>Reject fresh receipt claims that alias a still-visible event
    /// occurrence, trigger, payment authorization or recorded checkpoint.
    /// Historical receipts that are no longer in the active stack remain
    /// an exact non-replay obligation of the existing owner.</summary>
    internal static bool FreshCheckpointReceipts(NativeCombatEventState events, params string[] ids)
    {
        if (events.Stack is null || ids.Any(id => !Id(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            return false;
        foreach (var f in events.Stack)
        {
            if (f is not { Opening: { } o }) return false;
            var prior = new[] { o.ActivityId, o.EvidenceId, o.TriggerEvidenceId,
                o.ResourceAuthorizationId, o.ResumesActivityId, f.ProvisionalEvidenceId,
                f.ResolutionEvidenceId, f.ReevaluationEvidenceId };
            if (ids.Any(id => prior.Contains(id, StringComparer.Ordinal))) return false;
        }
        return true;
    }

    public static NativeCombatEventPlan Initialize(string encounterId) =>
        Id(encounterId)
            ? new("resolved", new(encounterId, 0, Array.Empty<NativeCombatEventFrame>()))
            : Fail("invalid-input", "Encounter identity required.");

    private static bool ValidOpening(NativeCombatEventOpening o)
    {
        if (!Id(o.ActivityId) || !Id(o.ActorId) || !Id(o.SourceId) || !Id(o.EvidenceId) ||
            !Enum.IsDefined(o.Kind) || !OptionalId(o.ParentId) || !OptionalId(o.TriggerEvidenceId) ||
            !OptionalId(o.ResourceAuthorizationId) || !OptionalId(o.ResumesActivityId) ||
            o.ResumesActivityId == o.ActivityId ||
            (o.Trigger is { } trigger && !Enum.IsDefined(trigger)) ||
            (o.Timing is { } timing && !Enum.IsDefined(timing)) ||
            ((o.ParentId is null) != (o.Timing is null))) return false;

        return o.Kind switch
        {
            // A constituent activity can have its own event windows without
            // claiming a Reaction or becoming an independent root action.
            NativeCombatEventKind.Activity => o.Trigger is null &&
                o.TriggerEvidenceId is null && o.ResourceAuthorizationId is null &&
                (o.ParentId is null || o.Timing == NativeCombatEventPhase.During),
            NativeCombatEventKind.Reaction => o.Trigger is not null &&
                Id(o.TriggerEvidenceId) && Id(o.ResourceAuthorizationId) &&
                (o.Trigger != NativeCombatTriggerKind.Event || o.ParentId is not null),
            NativeCombatEventKind.TriggeredEffect => o.Trigger == NativeCombatTriggerKind.Event &&
                o.ParentId is not null && Id(o.TriggerEvidenceId) && o.ResourceAuthorizationId is null,
            _ => false
        };
    }

    private static bool Valid(NativeCombatEventState s)
    {
        if (!Id(s.EncounterId) || s.Revision < 0 || s.Revision == long.MaxValue ||
            s.Stack is null || s.Stack.Count > MaxDepth) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < s.Stack.Count; i++)
        {
            var f = s.Stack[i];
            if (f is null || f.Opening is not { } o || !ValidOpening(o) ||
                !ids.Add(o.ActivityId) || !Enum.IsDefined(f.Phase) ||
                !OptionalId(f.ProvisionalEvidenceId) || !OptionalId(f.ResolutionEvidenceId) ||
                !OptionalId(f.ReevaluationEvidenceId) ||
                (f.Outcome is { } outcome && !Enum.IsDefined(outcome)) ||
                (f.Phase == NativeCombatEventPhase.Before && f.ProvisionalEvidenceId is not null) ||
                (f.Phase == NativeCombatEventPhase.During && !Id(f.ProvisionalEvidenceId)) ||
                (f.Phase == NativeCombatEventPhase.After
                    ? f.Outcome is null || !Id(f.ResolutionEvidenceId) || f.NeedsReevaluation
                    : f.Outcome is not null || f.ResolutionEvidenceId is not null))
                return false;
            if (i == 0)
            {
                if (o.ParentId is not null) return false;
            }
            else
            {
                var parent = s.Stack[i - 1];
                if (o.ParentId != parent.Opening.ActivityId || o.Timing != parent.Phase ||
                    parent.NeedsReevaluation) return false;
            }
        }
        return true;
    }

    public static NativeCombatEventPlan Plan(NativeCombatEventState state,
        NativeCombatEventCommand command, INativeCombatEventAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        var c = command;
        if (!Valid(state) || !Id(c.CommandId) || !Id(c.ActivityId) ||
            c.EncounterId != state.EncounterId || !Enum.IsDefined(c.Operation) ||
            !OptionalId(c.EvidenceId) ||
            (c.Outcome is { } outcome && !Enum.IsDefined(outcome)) ||
            (c.Reevaluation is { } reevaluation && !Enum.IsDefined(reevaluation)) ||
            ((c.Operation == NativeCombatEventOperation.Open) != (c.Opening is not null)) ||
            ((c.Operation == NativeCombatEventOperation.Resolve) != (c.Outcome is not null)) ||
            ((c.Operation == NativeCombatEventOperation.Reevaluate) != (c.Reevaluation is not null)) ||
            (c.Operation == NativeCombatEventOperation.Open ? c.EvidenceId is not null : !Id(c.EvidenceId)))
            return Fail("invalid-input", "Invalid event envelope or state.");
        if (c.ExpectedRevision != state.Revision)
            return Fail("stale-revision", "Encounter event state changed.");
        if (!authority.Authorizes(state, c))
            return Fail("unauthorized", "The exact event, source, timing or settlement was not verified.");

        NativeCombatEventPlan Commit(IEnumerable<NativeCombatEventFrame> stack,
            NativeCombatEventFrame? closed = null) =>
            new("resolved", state with { Revision = state.Revision + 1,
                Stack = Array.AsReadOnly(stack.ToArray()) }, closed);

        var top = state.Stack.LastOrDefault();
        if (c.Operation == NativeCombatEventOperation.Open)
        {
            var o = c.Opening!;
            if (!ValidOpening(o) || o.ActivityId != c.ActivityId ||
                state.Stack.Any(f => f.Opening.ActivityId == o.ActivityId) ||
                state.Stack.Count >= MaxDepth)
                return Fail("invalid-input", "Invalid or duplicate activity opening, or event depth limit.");
            if (top is null ? o.ParentId is not null :
                o.ParentId != top.Opening.ActivityId || o.Timing != top.Phase || top.NeedsReevaluation)
                return Fail("invalid-timing", "Only the current eligible event window can be interrupted.");
            return Commit(state.Stack.Append(new NativeCombatEventFrame(o, NativeCombatEventPhase.Before)));
        }

        if (top is null || top.Opening.ActivityId != c.ActivityId)
            return Fail("invalid-timing", "Only the top event can advance or settle.");

        NativeCombatEventPlan Replace(NativeCombatEventFrame next) =>
            Commit(state.Stack.Take(state.Stack.Count - 1).Append(next));

        if (top.NeedsReevaluation && c.Operation != NativeCombatEventOperation.Reevaluate)
            return Fail("reevaluation-required", "Reevaluate the interrupted activity before continuing.");

        switch (c.Operation)
        {
            case NativeCombatEventOperation.Provisional:
                if (top.Phase == NativeCombatEventPhase.After)
                    return Fail("invalid-timing", "A settled outcome cannot reopen.");
                // Multiple distinct, authorized provisional checkpoints may occur.
                return Replace(top with { Phase = NativeCombatEventPhase.During,
                    ProvisionalEvidenceId = c.EvidenceId });
            case NativeCombatEventOperation.Resolve:
                if (top.Phase == NativeCombatEventPhase.After)
                    return Fail("invalid-timing", "The event is already settled.");
                return Replace(top with { Phase = NativeCombatEventPhase.After,
                    Outcome = c.Outcome, ResolutionEvidenceId = c.EvidenceId });
            case NativeCombatEventOperation.Reevaluate:
                if (!top.NeedsReevaluation || top.Phase == NativeCombatEventPhase.After)
                    return Fail("invalid-timing", "No suspended unresolved activity requires reevaluation.");
                var result = c.Reevaluation switch
                {
                    NativeCombatReevaluation.Delay => NativeCombatEventOutcome.Delayed,
                    NativeCombatReevaluation.Fail => NativeCombatEventOutcome.Failed,
                    NativeCombatReevaluation.Cancel => NativeCombatEventOutcome.Cancelled,
                    _ => (NativeCombatEventOutcome?)null
                };
                // An authorized modification is recorded, not interpreted as
                // permission to reuse invalid prior facts or replay a cost.
                return Replace(top with { NeedsReevaluation = false,
                    ReevaluationEvidenceId = c.EvidenceId,
                    Phase = result is null ? top.Phase : NativeCombatEventPhase.After,
                    Outcome = result, ResolutionEvidenceId = result is null ? null : c.EvidenceId });
            case NativeCombatEventOperation.Close:
                if (top.Phase != NativeCombatEventPhase.After)
                    return Fail("invalid-timing", "Resolve the event before closing its after window.");
                var remaining = state.Stack.Take(state.Stack.Count - 1).ToArray();
                if (remaining.Length > 0 && remaining[^1].Phase != NativeCombatEventPhase.After)
                    remaining[^1] = remaining[^1] with { NeedsReevaluation = true };
                // An after-resolution response cannot reopen completed effects.
                return Commit(remaining, top);
            default:
                return Fail("invalid-input", "Unsupported event operation.");
        }
    }
}
