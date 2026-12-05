namespace RulesCore.Mechanics;

public enum NativeDelayInitiativeMode { Standard, Block }
public enum NativeDelayOperation { Declare, OriginalStart, OriginalEnd, DestinationStart, DestinationEnd }

/// <summary>Scheduler-owned position and logical turn identity. Order is the
/// position in the verified circular initiative schedule, not an initiative roll.</summary>
public sealed record NativeDelayPosition(string PositionId, string TurnId, int Round, int Order,
    string? CombatGroupId = null);

public sealed record NativeDelayDeclaration(NativeDelayInitiativeMode Mode,
    NativeDelayPosition Original, NativeDelayPosition Destination,
    bool DestinationMergesWithOriginal = false);

/// <summary>Retain original effect occurrences independently of destination
/// resource boundaries. Receipt identities certify already staged/committed
/// mandatory effect processing, not a new permission to execute effects.</summary>
public sealed record NativeDelayOccurrence(string Id, NativeDelayDeclaration Declaration,
    string? OriginalStartReceipt = null, string? OriginalEndReceipt = null,
    bool DestinationStarted = false, bool DestinationEnded = false);

public sealed record NativeDelayState(string EncounterId, string ActorId, long Revision,
    NativeDelayOccurrence? Occurrence = null);

public sealed record NativeDelayCommand(string EventId, long ExpectedRevision,
    long ExpectedActivityRevision, NativeDelayOperation Operation,
    NativeDelayDeclaration? Declaration = null, NativeEffectBoundary? Boundary = null,
    string? EffectReceiptId = null);

public interface INativeDelayAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify exact current initiative schedule, actor membership,
    /// actual group identity, circular order and pending merges, eligibility of
    /// destination, original turn not begun or consumed, no active interruption,
    /// round participation and non-replay. Verify the exact original boundary
    /// effect processing receipts (all due expiration and mandatory recurrence,
    /// including Ready). At destination revalidate membership and applicable
    /// boundary, exclude previously processed occurrences, and verify no duplicate
    /// turn or refresh. Commit initiative relocation, receipts, effect processing
    /// and resource state atomically at the owning host.</summary>
    bool Authorizes(NativeDelayState state, NativeCombatActivityState activity, NativeDelayCommand command);
}

/// <summary>Relocation proposal for the owning initiative scheduler, not a
/// replacement grouping algorithm. Persist Destination.PositionId for subsequent
/// rounds. If the destination later becomes invalid, obtain adjudication;
/// do not silently issue another ordinary turn.</summary>
public sealed record NativeDelayRelocation(NativeDelayPosition Original,
    NativeDelayPosition Destination, bool ForfeitsOriginalRoundTurn);

public sealed record NativeDelayPlan(string Status, NativeDelayState? State = null,
    NativeCombatActivityState? ActivityState = null, NativeDelayRelocation? Relocation = null,
    string? Reason = null);

public static class NativeDelayResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeDelayPlan Fail(string status, string reason) => new(status, Reason: reason);
    public static NativeDelayPlan Initialize(string encounterId, string actorId) =>
        Id(encounterId) && Id(actorId) ? new("resolved", new(encounterId, actorId, 0)) :
        Fail("invalid-input", "Encounter and actor identity required.");

    private static bool ValidPosition(NativeDelayPosition p) =>
        Id(p.PositionId) && Id(p.TurnId) && p.Round >= 1 && p.Order >= 0 &&
        (p.CombatGroupId is null || Id(p.CombatGroupId));

    private static bool ValidDeclaration(NativeDelayDeclaration d) =>
        Enum.IsDefined(d.Mode) && d.Original is { } o && d.Destination is { } n &&
        ValidPosition(o) && ValidPosition(n) && o.TurnId != n.TurnId &&
        (d.Mode == NativeDelayInitiativeMode.Standard
            ? o.CombatGroupId is null && n.CombatGroupId is null && !d.DestinationMergesWithOriginal
            : Id(o.CombatGroupId) && Id(n.CombatGroupId));

    private static bool ValidOccurrence(NativeDelayOccurrence o) =>
        Id(o.Id) && o.Declaration is { } d && ValidDeclaration(d) && EligibleDestination(d) &&
        (o.OriginalStartReceipt is null || Id(o.OriginalStartReceipt)) &&
        (o.OriginalEndReceipt is null || Id(o.OriginalEndReceipt) &&
            o.OriginalStartReceipt is not null && o.OriginalEndReceipt != o.OriginalStartReceipt) &&
        (!o.DestinationStarted || o.OriginalEndReceipt is not null) &&
        (!o.DestinationEnded || o.DestinationStarted);

    private static bool EligibleDestination(NativeDelayDeclaration d)
    {
        var o = d.Original; var n = d.Destination;
        if (o.PositionId == n.PositionId ||
            !(n.Round == o.Round && n.Order > o.Order || (long)n.Round == (long)o.Round + 1))
            return false;
        return d.Mode == NativeDelayInitiativeMode.Standard ||
            o.CombatGroupId == n.CombatGroupId && !d.DestinationMergesWithOriginal;
    }

    public static NativeDelayPlan Plan(NativeDelayState state, NativeCombatActivityState activity,
        NativeDelayCommand command, INativeDelayAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        var c = command;
        bool declare = c.Operation == NativeDelayOperation.Declare;
        bool original = c.Operation is NativeDelayOperation.OriginalStart or NativeDelayOperation.OriginalEnd;
        if (!Id(state.EncounterId) || !Id(state.ActorId) || !Id(c.EventId) ||
            state.Revision is < 0 or long.MaxValue || activity.Revision < 0 ||
            activity.EncounterId != state.EncounterId || activity.ActorId != state.ActorId ||
            activity.Budget is null || !Enum.IsDefined(c.Operation) ||
            (state.Occurrence is { } prior && !ValidOccurrence(prior)) ||
            (declare != (c.Declaration is not null)) ||
            (declare == (c.Boundary is not null)) ||
            (original ? !Id(c.EffectReceiptId) : c.EffectReceiptId is not null))
            return Fail("invalid-input", "Invalid Delay state or command.");
        if (state.Revision != c.ExpectedRevision || activity.Revision != c.ExpectedActivityRevision)
            return Fail("stale-revision", "Delay or activity state changed.");

        NativeDelayPlan Commit(NativeDelayOccurrence occurrence, NativeCombatActivityState next,
            NativeDelayRelocation? relocation = null) =>
            new("resolved", state with { Revision = state.Revision + 1, Occurrence = occurrence },
                next, relocation);

        if (declare)
        {
            var d = c.Declaration!;
            if (!ValidDeclaration(d))
                return Fail("invalid-input", "Exact original and destination identities required.");
            if (!EligibleDestination(d))
                return Fail("ineligible-destination", "Delay requires a distinct eligible later position in the applicable Combat Group.");
            if (activity.Budget.OnTurn || activity.TurnId is not null)
                return Fail("invalid-timing", "Declare Delay before original turn resource refresh.");
            if (state.Occurrence is { } previous &&
                (!previous.DestinationEnded || d.Original.Round <= previous.Declaration.Destination.Round))
                return Fail("invalid-timing", "A prior Delay is pending or this round's turn has already been settled.");
            if (!authority.Authorizes(state, activity, c))
                return Fail("unauthorized", "Original initiative participation or destination not verified.");
            return Commit(new(c.EventId, d), activity,
                new(d.Original, d.Destination, d.Destination.Round > d.Original.Round));
        }

        if (state.Occurrence is not { } occurrence || occurrence.DestinationEnded)
            return Fail("unavailable", "No live delayed turn.");
        var position = original ? occurrence.Declaration.Original : occurrence.Declaration.Destination;
        var phase = c.Operation is NativeDelayOperation.OriginalStart or NativeDelayOperation.DestinationStart
            ? NativeEffectBoundaryPhase.Start : NativeEffectBoundaryPhase.End;
        if (c.Boundary != new NativeEffectBoundary(state.ActorId, position.TurnId, phase))
            return Fail("invalid-timing", "Wrong logical turn boundary.");

        if (!authority.Authorizes(state, activity, c))
            return Fail("unauthorized", "Exact boundary, effect receipts or current destination not verified.");

        if (original)
        {
            if (activity.Budget.OnTurn || occurrence.DestinationStarted)
                return Fail("invalid-timing", "Original boundaries must not start or end a resource turn.");
            if (c.Operation == NativeDelayOperation.OriginalStart)
                return occurrence.OriginalStartReceipt is null
                    ? Commit(occurrence with { OriginalStartReceipt = c.EffectReceiptId }, activity)
                    : Fail("invalid-timing", "Original start already processed.");
            return occurrence.OriginalStartReceipt is not null && occurrence.OriginalEndReceipt is null &&
                occurrence.OriginalStartReceipt != c.EffectReceiptId
                ? Commit(occurrence with { OriginalEndReceipt = c.EffectReceiptId }, activity)
                : Fail("invalid-timing", "Original end requires distinct receipt after original start.");
        }

        if (occurrence.OriginalEndReceipt is null)
            return Fail("effects-pending", "Original mandatory boundaries must be settled before destination resource refresh.");

        bool start = c.Operation == NativeDelayOperation.DestinationStart;
        if (start == occurrence.DestinationStarted)
            return Fail("invalid-timing", "Destination boundary is out of sequence or already processed.");

        var payment = NativeCombatActivityResolution.Plan(activity,
            new(c.EventId, activity.Revision, state.EncounterId, state.ActorId,
                position.TurnId, occurrence.Id,
                start ? NativeCombatActivityKind.StartTurn : NativeCombatActivityKind.EndTurn), authority);
        if (payment.Status != "resolved" || payment.State is not { } next)
            return Fail(payment.Status, payment.Reason ?? "Destination resource boundary rejected.");
        return Commit(start ? occurrence with { DestinationStarted = true } :
            occurrence with { DestinationEnded = true }, next);
    }
}
