namespace RulesCore.Mechanics;

public enum NativeDefensiveEffectKind { AttackArmorClass, FlatDamageReduction }

/// <summary>Source-resolved entitlement to a response at one exact incoming
/// attack window. The equipment/class owner resolves acquisition, eligibility,
/// effective parameters, actual equipment and target geometry. No new trait
/// registry or implicit access from owning an item.</summary>
public sealed record NativeDefensiveResponseRequest(string EncounterId, string ResponseEventId,
    string OpenCommandId, long ExpectedEventRevision, long ExpectedActivityRevision,
    string ReactorId, string AttackerId, string ProtectedTargetId, string AttackEventId,
    string SourceId, string GrantOccurrenceId, string TriggerEvidenceId,
    NativeDefensiveEffectKind Kind, string? DamageEventId = null,
    string? EquipmentOccurrenceId = null);

public sealed record NativePendingDefensiveResponse(NativeDefensiveResponseRequest Request,
    NativeCombatEventPhase ParentPhase);

/// <summary>The verified final magnitude is resolved from the actual
/// authored source (and roll evidence where applicable), not selected by
/// the combat kernel. A grant is usable only on the identified parent
/// attack or grouped damage occurrence.</summary>
public sealed record NativeDefensiveEffectGrant(string EncounterId, string ResponseEventId,
    string ReactorId, string AttackerId, string ProtectedTargetId, string AttackEventId,
    string SourceId, string GrantOccurrenceId, NativeDefensiveEffectKind Kind, int Amount,
    string SettlementEvidenceId, string? DamageEventId = null, string? EquipmentOccurrenceId = null);

public sealed record NativeDefensiveResponseSettlement(string CommandId, long ExpectedEventRevision,
    string EvidenceId, int Amount);

public interface INativeDefensiveResponseAuthority : INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    /// <summary>Verify exact actual incoming attack, phase/trigger evidence
    /// (including a hit for DR), source entitlement, equipment/training,
    /// physical eligibility, conditions, resource, response scope and prior
    /// response history. No universal access, additional Reaction or stacking
    /// policy. Check event receipts, current states and non-replay.</summary>
    bool Authorizes(NativeCombatEventState events, NativeCombatActivityState activity,
        NativeDefensiveResponseRequest request);

    /// <summary>Verify the stored pending response and paid resource receipt,
    /// current parent and child, actual source-resolved magnitude, dice and
    /// effect eligibility following interruptions. Check non-replay. Commit
    /// event/resource/pending/grant receipts in the authoritative host.</summary>
    bool Authorizes(NativeCombatEventState events, NativePendingDefensiveResponse pending,
        NativeDefensiveResponseSettlement settlement);
}

public sealed record NativeDefensiveResponsePlan(string Status, NativeCombatEventState? Events = null,
    NativeCombatActivityState? Activity = null, NativePendingDefensiveResponse? Pending = null,
    NativeDefensiveEffectGrant? Grant = null, string? Reason = null);

public static class NativeDefensiveResponseResolution
{
    private const int MaxAmount = 1_000_000;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeDefensiveResponsePlan Fail(string status, string reason) => new(status, Reason: reason);
    private static bool Valid(NativeDefensiveResponseRequest? r) => r is not null &&
        Id(r.EncounterId) && Id(r.ResponseEventId) && Id(r.OpenCommandId) && Id(r.ReactorId) &&
        Id(r.AttackerId) && Id(r.ProtectedTargetId) && Id(r.AttackEventId) && Id(r.SourceId) &&
        Id(r.GrantOccurrenceId) && Id(r.TriggerEvidenceId) && Enum.IsDefined(r.Kind) &&
        r.ResponseEventId != r.AttackEventId && r.OpenCommandId != r.ResponseEventId &&
        r.OpenCommandId != r.AttackEventId &&
        (r.Kind == NativeDefensiveEffectKind.FlatDamageReduction
            ? Id(r.DamageEventId) && r.DamageEventId != r.ResponseEventId &&
                r.DamageEventId != r.AttackEventId && r.DamageEventId != r.OpenCommandId
            : r.DamageEventId is null) &&
        (r.EquipmentOccurrenceId is null || Id(r.EquipmentOccurrenceId));

    internal static bool ValidGrant(NativeDefensiveEffectGrant? g) => g is not null &&
        Id(g.EncounterId) && Id(g.ResponseEventId) && Id(g.ReactorId) && Id(g.AttackerId) &&
        Id(g.ProtectedTargetId) && Id(g.AttackEventId) && Id(g.SourceId) && Id(g.GrantOccurrenceId) &&
        Id(g.SettlementEvidenceId) && Enum.IsDefined(g.Kind) && g.Amount is >= 0 and <= MaxAmount &&
        g.ResponseEventId != g.AttackEventId &&
        (g.Kind == NativeDefensiveEffectKind.FlatDamageReduction
            ? Id(g.DamageEventId) && g.DamageEventId != g.ResponseEventId && g.DamageEventId != g.AttackEventId
            : g.DamageEventId is null) &&
        (g.EquipmentOccurrenceId is null || Id(g.EquipmentOccurrenceId));

    private static bool ParentMatches(NativeCombatEventFrame parent, NativeDefensiveResponseRequest r) =>
        parent.Opening.ActivityId == r.AttackEventId && parent.Opening.ActorId == r.AttackerId &&
        parent.Phase != NativeCombatEventPhase.After && !parent.NeedsReevaluation &&
        (r.Kind != NativeDefensiveEffectKind.FlatDamageReduction ||
            parent.Phase == NativeCombatEventPhase.During &&
            parent.ProvisionalEvidenceId == r.TriggerEvidenceId);

    public static NativeDefensiveResponsePlan Begin(NativeCombatEventState events,
        NativeCombatActivityState activity, NativeDefensiveResponseRequest r,
        INativeDefensiveResponseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Valid(r) || events.EncounterId != r.EncounterId || activity.EncounterId != r.EncounterId ||
            activity.ActorId != r.ReactorId)
            return Fail("invalid-input", "Exact response, encounter and reactor required.");
        if (events.Revision != r.ExpectedEventRevision || activity.Revision != r.ExpectedActivityRevision)
            return Fail("stale-revision", "Current event or activity state changed.");
        if (events.Stack?.LastOrDefault() is not { } parent || !ParentMatches(parent, r))
            return Fail("invalid-timing", "Response requires its exact unresolved incoming attack window.");
        if (!authority.Authorizes(events, activity, r))
            return Fail("unauthorized", "Exact defensive entitlement, trigger and resource not verified.");
        var paid = NativeCombatActivityResolution.Plan(activity,
            new(r.ResponseEventId, activity.Revision, r.EncounterId, r.ReactorId, activity.TurnId,
                r.SourceId, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction), authority);
        if (paid.Status != "resolved" || paid.State is not { } nextActivity)
            return Fail(paid.Status, paid.Reason ?? "Reaction payment rejected.");
        var opened = NativeCombatEventResolution.Plan(events,
            new(r.OpenCommandId, events.Revision, r.EncounterId, NativeCombatEventOperation.Open, r.ResponseEventId,
                Opening: new(r.ResponseEventId, r.ReactorId, r.SourceId, NativeCombatEventKind.Reaction,
                    r.TriggerEvidenceId, NativeCombatTriggerKind.Event, r.AttackEventId, parent.Phase,
                    r.TriggerEvidenceId, r.GrantOccurrenceId)), authority);
        if (opened.Status != "resolved" || opened.State is not { } nextEvents)
            return Fail(opened.Status, opened.Reason ?? "Response event opening rejected.");
        return new("resolved", nextEvents, nextActivity, new(r, parent.Phase));
    }

    public static NativeDefensiveResponsePlan Settle(NativeCombatEventState events,
        NativePendingDefensiveResponse pending, NativeDefensiveResponseSettlement s,
        INativeDefensiveResponseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(authority);
        var r = pending.Request;
        if (!Valid(r) || events.EncounterId != r.EncounterId || !Id(s.CommandId) || !Id(s.EvidenceId) ||
            s.CommandId == r.OpenCommandId || s.CommandId == r.ResponseEventId || s.CommandId == r.AttackEventId ||
            s.Amount is < 0 or > MaxAmount)
            return Fail("invalid-input", "Exact pending response and verified magnitude required.");
        if (events.Revision != s.ExpectedEventRevision)
            return Fail("stale-revision", "Current event state changed.");
        if (events.Stack is not { Count: >= 2 } || events.Stack[^1] is not { } child ||
            events.Stack[^2] is not { } parent || !ParentMatches(parent, r) ||
            parent.Phase != pending.ParentPhase || child.Phase == NativeCombatEventPhase.After ||
            child.NeedsReevaluation || child.Opening.ActivityId != r.ResponseEventId ||
            child.Opening.ActorId != r.ReactorId || child.Opening.Kind != NativeCombatEventKind.Reaction ||
            child.Opening.ParentId != r.AttackEventId || child.Opening.Timing != pending.ParentPhase ||
            child.Opening.SourceId != r.SourceId || child.Opening.ResourceAuthorizationId != r.GrantOccurrenceId ||
            child.Opening.TriggerEvidenceId != r.TriggerEvidenceId)
            return Fail("invalid-timing", "Only the exact open response can settle after nested interruptions.");
        if (!authority.Authorizes(events, pending, s))
            return Fail("unauthorized", "Response settlement and paid receipt not verified.");
        var resolved = NativeCombatEventResolution.Plan(events,
            new(s.CommandId, events.Revision, r.EncounterId, NativeCombatEventOperation.Resolve,
                r.ResponseEventId, EvidenceId: s.EvidenceId, Outcome: NativeCombatEventOutcome.Completed), authority);
        if (resolved.Status != "resolved" || resolved.State is not { } next)
            return Fail(resolved.Status, resolved.Reason ?? "Response settlement rejected.");
        return new("resolved", next, Grant: new(r.EncounterId, r.ResponseEventId,
            r.ReactorId, r.AttackerId, r.ProtectedTargetId, r.AttackEventId, r.SourceId,
            r.GrantOccurrenceId, r.Kind, s.Amount, s.EvidenceId, r.DamageEventId, r.EquipmentOccurrenceId));
    }
}
