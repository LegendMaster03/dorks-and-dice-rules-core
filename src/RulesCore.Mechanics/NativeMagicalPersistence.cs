using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

public enum NativeMagicEffectPhase { Pending, Active, Suppressed, Terminated }
public enum NativeMagicMaintenanceKind { Concentration, Activity, ActionSustain, ReservedCapacity, Anchor }
public enum NativeMagicLifecycleEventKind
{
    Establish, AdvanceTime, AdvanceTurn, Rest, Damage, Condition, ActivityLost,
    AnchorLost, Sustain, VoluntaryEnd, Expire, Dispel, Suppress, Resume, Oppose, Trigger, InterferenceNoEffect
}
public enum NativeMagicDisposition { Preserve, Terminate, Suppress, Unsupported }
public enum NativeMagicCoexistence { Independent, ReplaceExactSource, RejectExactSource }

public sealed record NativeMagicMaintenance(string Id, NativeMagicMaintenanceKind Kind,
    string ResponsibleActorId, string PolicyId, long? Deadline = null,
    string? ActionType = null, NativeMagicDisposition? MissedDeadline = null);
public sealed record NativeMagicCapacity(string PoolId, int Amount);
public sealed record NativeMagicCapacityBudget(string PoolId, int Maximum);
public sealed record NativeMagicSuppression(string Id, long? ExpiresAt);
public sealed record NativeMagicActivationTrigger(string ObservableKind, string EligibleActorId, string PayloadId,
    string? RequiredActionType = null);
public sealed record NativeMagicEffectOccurrence(string Id, string EffectId, string SourceId,
    string SourceOccurrenceId, string CreationEventId, string CasterId,
    IReadOnlyList<string> RecipientIds, int? PaidTier, int EffectiveMagicalLevel,
    NativeMagicEffectPhase Phase, long CreatedAt, long? ExpiresAt,
    IReadOnlyList<NativeMagicMaintenance> Maintenance, NativeMagicCapacity? Reservation,
    string? ReplacementKey, IReadOnlyList<NativeMagicSuppression> Suppressions,
    NativeMagicActivationTrigger? Trigger = null, string? CarrierId = null, string? EndReason = null);
public sealed record NativeMagicEventReceipt(string EventId, string Digest, string? ConsumedActionId);
public sealed record NativeMagicLifecycleSnapshot(string RulesetId, string Fingerprint,
    string ScopeId, long Revision, long Tick, IReadOnlyList<NativeMagicEffectOccurrence> Occurrences,
    IReadOnlyList<NativeMagicCapacityBudget> CapacityBudgets, IReadOnlyList<NativeMagicEventReceipt> Receipts);

/// <summary>All policy decisions and event facts are independently verified by the
/// owning authority. Unsupported policy is not a default. Clock ticks are scoped
/// authoritative game time, never wall time. An action receipt is not a budget.</summary>
public sealed record NativeMagicLifecycleEvent(string EventId, long ExpectedRevision,
    NativeMagicLifecycleEventKind Kind, long Tick, string ActorId, string PolicyId,
    string? TargetId = null, NativeMagicEffectOccurrence? Establishment = null,
    NativeMagicCoexistence? Coexistence = null,
    IReadOnlyList<string>? ReplaceOccurrenceIds = null,
    NativeMagicDisposition? Disposition = null, string? MaintenanceId = null,
    string? ActionReceiptId = null, string? ActionType = null, long? NextDeadline = null,
    string? SuppressionId = null, long? SuppressionExpiresAt = null,
    string? ObservableKind = null, int? OpposingEffectiveLevel = null,
    string? EvidenceId = null);

/// <summary>Verify current root/catalog, actual event/actor, effect and source policy,
/// source access, role, receipt, target, maintenance and opposition decisions,
/// including concentration concurrency and all replacements. Retry authorization
/// must allow reading the receipt of an already committed identical event.
/// No permissive implementation is installed by Rules Core.</summary>
public interface INativeMagicalLifecycleAuthority
{
    bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicLifecycleEvent command);
}

public sealed record NativeMagicActivation(string OccurrenceId, string PayloadId,
    string OriginalCasterId, string ActivatorId, int? PaidTier, int EffectiveMagicalLevel,
    string TriggerEventId);
public sealed record NativeMagicLifecycleResult(string Status, NativeMagicLifecycleSnapshot? Snapshot = null,
    NativeMagicActivation? Activation = null, string? Reason = null);

/// <summary>Pure atomic transition planner. The host commits the replacement snapshot,
/// all correlated receipts and any activation payload outcomes together or none.
/// No spell acquisition, payment, health mutation or pending-cast execution.</summary>
public static class NativeMagicalPersistence
{
    private const int Limit = 100_000;
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
    private static bool OptionalId(string? value) => value is null || Id(value);
    private static bool Unique(IEnumerable<string> ids) => ids.Distinct(StringComparer.Ordinal).Count() == ids.Count();
    private static bool Live(NativeMagicEffectOccurrence x) => x.Phase != NativeMagicEffectPhase.Terminated;
    private static NativeMagicEffectOccurrence End(NativeMagicEffectOccurrence x, string reason) =>
        x with { Phase = NativeMagicEffectPhase.Terminated, Suppressions = [], EndReason = reason };
    private static NativeMagicEffectOccurrence RemoveSuppression(NativeMagicEffectOccurrence x, string id)
    {
        var remaining = x.Suppressions.Where(s => s.Id != id).ToArray();
        return x with { Suppressions = remaining,
            Phase = remaining.Length > 0 ? NativeMagicEffectPhase.Suppressed : NativeMagicEffectPhase.Active };
    }

    private static bool ValidOccurrence(NativeMagicEffectOccurrence x, long tick)
    {
        if (x is null || !Id(x.Id) || !Id(x.EffectId) || !Id(x.SourceId) ||
            !Id(x.SourceOccurrenceId) || !Id(x.CreationEventId) || !Id(x.CasterId) ||
            x.RecipientIds is null || x.RecipientIds.Count > 1000 ||
            x.RecipientIds.Any(r => !Id(r)) || !Unique(x.RecipientIds) ||
            x.PaidTier is < 0 or > 9 || x.EffectiveMagicalLevel is < 0 or > 9 ||
            !Enum.IsDefined(x.Phase) || x.CreatedAt < 0 || x.CreatedAt > tick ||
            x.ExpiresAt is long expiry && expiry <= x.CreatedAt ||
            x.Maintenance is null || x.Maintenance.Count > 100 ||
            x.Maintenance.Any(m => m is null || !Id(m.Id) || !Id(m.ResponsibleActorId) ||
                !Id(m.PolicyId) || !Enum.IsDefined(m.Kind) ||
                (m.Kind == NativeMagicMaintenanceKind.ActionSustain
                    ? m.Deadline is null || m.Deadline <= x.CreatedAt || !Id(m.ActionType) ||
                      m.MissedDeadline != NativeMagicDisposition.Terminate
                    : m.Deadline is not null || m.ActionType is not null || m.MissedDeadline is not null)) ||
            !Unique(x.Maintenance.Select(m => m.Id)) ||
            x.Reservation is { } r && (!Id(r.PoolId) || r.Amount is < 1 or > Limit) ||
            (x.Reservation is not null) != x.Maintenance.Any(m => m.Kind == NativeMagicMaintenanceKind.ReservedCapacity) ||
            !OptionalId(x.ReplacementKey) || !OptionalId(x.CarrierId) ||
            x.Suppressions is null || x.Suppressions.Count > 100 ||
            x.Suppressions.Any(s => s is null || !Id(s.Id) || s.ExpiresAt is long e && e <= tick) ||
            !Unique(x.Suppressions.Select(s => s.Id)) ||
            (x.Phase == NativeMagicEffectPhase.Suppressed) != (x.Suppressions.Count > 0) ||
            (x.Phase == NativeMagicEffectPhase.Terminated) != Id(x.EndReason) ||
            x.Trigger is { } t && (!Id(t.ObservableKind) || !Id(t.EligibleActorId) || !Id(t.PayloadId) || !OptionalId(t.RequiredActionType)) ||
            x.Phase == NativeMagicEffectPhase.Pending && (x.Trigger is null || !Id(x.CarrierId)) ||
            x.Phase is NativeMagicEffectPhase.Active or NativeMagicEffectPhase.Suppressed && x.Trigger is not null)
            return false;
        if (Live(x) && (x.ExpiresAt is long end && end <= tick ||
            x.Maintenance.Any(m => m.Deadline is long d && d <= tick))) return false;
        return true;
    }

    private static bool CapacityValid(IEnumerable<NativeMagicEffectOccurrence> effects,
        IReadOnlyList<NativeMagicCapacityBudget> budgets)
    {
        foreach (var g in effects.Where(x => Live(x) && x.Reservation is not null)
            .GroupBy(x => x.Reservation!.PoolId, StringComparer.Ordinal))
        {
            var budget = budgets.SingleOrDefault(b => b.PoolId == g.Key);
            if (budget is null || g.Sum(x => (long)x.Reservation!.Amount) > budget.Maximum) return false;
        }
        return true;
    }

    internal static bool Valid(NativeMagicLifecycleSnapshot s) =>
        Id(s.RulesetId) && Id(s.Fingerprint) && Id(s.ScopeId) &&
        s.Revision >= 0 && s.Revision < long.MaxValue && s.Tick >= 0 &&
        s.Occurrences is not null && s.Occurrences.Count <= Limit &&
        s.Occurrences.All(x => ValidOccurrence(x, s.Tick)) && Unique(s.Occurrences.Select(x => x.Id)) &&
        s.CapacityBudgets is not null && s.CapacityBudgets.Count <= Limit &&
        s.CapacityBudgets.All(b => b is not null && Id(b.PoolId) && b.Maximum is >= 0 and <= Limit) &&
        Unique(s.CapacityBudgets.Select(b => b.PoolId)) && CapacityValid(s.Occurrences, s.CapacityBudgets) &&
        s.Receipts is not null && s.Receipts.Count <= Limit &&
        s.Receipts.All(r => r is not null && Id(r.EventId) && r.Digest is { Length: 64 } &&
            OptionalId(r.ConsumedActionId)) && Unique(s.Receipts.Select(r => r.EventId)) &&
        Unique(s.Receipts.Where(r => r.ConsumedActionId is not null).Select(r => r.ConsumedActionId!));

    private static string Digest(NativeMagicLifecycleEvent command) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command with { ExpectedRevision = 0 })));

    public static NativeMagicLifecycleResult Plan(NativeMagicLifecycleSnapshot snapshot,
        NativeMagicLifecycleEvent command, INativeMagicalLifecycleAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeMagicLifecycleResult Fail(string status, string reason) => new(status, Reason: reason);
        if (!Valid(snapshot) || !Id(command.EventId) || !Id(command.ActorId) || !Id(command.PolicyId) ||
            !Id(command.EvidenceId) || !Enum.IsDefined(command.Kind) || command.Tick < 0 ||
            !OptionalId(command.TargetId) || !OptionalId(command.MaintenanceId) ||
            !OptionalId(command.ActionReceiptId) || !OptionalId(command.SuppressionId) ||
            !OptionalId(command.ObservableKind) || !OptionalId(command.ActionType) ||
            command.OpposingEffectiveLevel is < 0 or > 9 ||
            command.ReplaceOccurrenceIds is { } replacements &&
                (replacements.Count > 100 || replacements.Any(x => !Id(x)) || !Unique(replacements)))
            return Fail("invalid-input", "Invalid snapshot or event envelope.");
        if (!authority.Authorizes(snapshot, command)) return Fail("unauthorized", "Event or policy authority missing.");
        var digest = Digest(command);
        var receipt = snapshot.Receipts.SingleOrDefault(r => r.EventId == command.EventId);
        if (receipt is not null)
            return receipt.Digest == digest ? new("duplicate") : Fail("invalid-input", "Event identity reused for different input.");
        if (command.ExpectedRevision != snapshot.Revision) return Fail("stale-revision", "Reload the current scope.");
        if (snapshot.Receipts.Count == Limit) return Fail("unsupported-policy", "Receipt retention limit reached.");
        if (command.Tick < snapshot.Tick) return Fail("invalid-input", "Game time moved backward.");
        bool clock = command.Kind is NativeMagicLifecycleEventKind.AdvanceTime or NativeMagicLifecycleEventKind.AdvanceTurn or NativeMagicLifecycleEventKind.Rest;
        if (!clock && command.Tick != snapshot.Tick) return Fail("invalid-input", "Advance the authorized clock first.");
        if (command.Kind is not (NativeMagicLifecycleEventKind.Sustain or NativeMagicLifecycleEventKind.Trigger) &&
            (command.ActionReceiptId is not null || command.ActionType is not null))
            return Fail("invalid-input", "Action receipt used outside sustain or triggered activation.");
        if (command.Kind != NativeMagicLifecycleEventKind.Establish &&
            (command.Establishment is not null || command.Coexistence is not null || command.ReplaceOccurrenceIds is not null))
            return Fail("invalid-input", "Establishment data used outside establishment.");

        var effects = snapshot.Occurrences.ToList();
        NativeMagicActivation? activation = null;
        if (command.Kind == NativeMagicLifecycleEventKind.Establish)
        {
            if (command.Establishment is not { } next || !ValidOccurrence(next, snapshot.Tick) ||
                next.CreationEventId != command.EventId || next.CreatedAt != snapshot.Tick ||
                next.Phase is not (NativeMagicEffectPhase.Pending or NativeMagicEffectPhase.Active) ||
                effects.Any(x => x.Id == next.Id) || command.TargetId is not null ||
                command.Coexistence is not { } mode || !Enum.IsDefined(mode))
                return Fail("invalid-input", "An exact fresh occurrence and coexistence policy are required.");
            var conflicts = effects.Where(x => Live(x) && next.ReplacementKey is not null &&
                x.SourceId == next.SourceId && x.SourceOccurrenceId == next.SourceOccurrenceId &&
                x.ReplacementKey == next.ReplacementKey).Select(x => x.Id).ToArray();
            var replace = command.ReplaceOccurrenceIds ?? [];
            if (mode == NativeMagicCoexistence.RejectExactSource && conflicts.Length > 0)
                return Fail("ineligible", "Source-specific coexistence rejected.");
            if (mode == NativeMagicCoexistence.ReplaceExactSource && next.ReplacementKey is null)
                return Fail("unsupported-policy", "Replacement requires an exact source key.");
            if (mode == NativeMagicCoexistence.ReplaceExactSource && conflicts.Any(id => !replace.Contains(id)) ||
                mode != NativeMagicCoexistence.ReplaceExactSource && replace.Any(id => conflicts.Contains(id)))
                return Fail("invalid-input", "Replacement does not match source policy.");
            // Additional exact commitments may be replaced only by verified
            // source/concurrency policy; no implicit concentration exclusivity.
            if (replace.Any(id => !effects.Any(x => Live(x) && x.Id == id)))
                return Fail("ineligible", "Replacement occurrence unavailable.");
            for (int i = 0; i < effects.Count; i++)
                if (replace.Contains(effects[i].Id)) effects[i] = End(effects[i], "replaced");
            effects.Add(next);
        }
        else if (clock && command.Kind != NativeMagicLifecycleEventKind.Rest)
        {
            if (command.TargetId is not null || command.Disposition is not null)
                return Fail("invalid-input", "Clock progression is scope-wide.");
        }
        else if (command.Kind == NativeMagicLifecycleEventKind.Rest && command.TargetId is null)
        {
            if (command.Disposition != NativeMagicDisposition.Preserve)
                return Fail("unsupported-policy", "Scope-wide rest does not imply termination or capacity recovery.");
        }
        else
        {
            int index = effects.FindIndex(x => x.Id == command.TargetId && Live(x));
            if (index < 0) return Fail("ineligible", "Live target unavailable.");
            var effect = effects[index];
            switch (command.Kind)
            {
                case NativeMagicLifecycleEventKind.InterferenceNoEffect:
                    if (command.Disposition != NativeMagicDisposition.Preserve)
                        return Fail("unsupported-policy", "A no-effect interference event cannot change an occurrence.");
                    break;
                case NativeMagicLifecycleEventKind.VoluntaryEnd:
                    effect = End(effect, "voluntary"); break;
                case NativeMagicLifecycleEventKind.Expire:
                    // Exact source expiry event, independently authorized.
                    effect = End(effect, "expired"); break;
                case NativeMagicLifecycleEventKind.Dispel:
                case NativeMagicLifecycleEventKind.Oppose:
                case NativeMagicLifecycleEventKind.Damage:
                case NativeMagicLifecycleEventKind.Condition:
                case NativeMagicLifecycleEventKind.ActivityLost:
                case NativeMagicLifecycleEventKind.AnchorLost:
                case NativeMagicLifecycleEventKind.Rest:
                    if (command.Kind == NativeMagicLifecycleEventKind.ActivityLost &&
                        !effect.Maintenance.Any(m => m.Kind == NativeMagicMaintenanceKind.Activity && m.Id == command.MaintenanceId) ||
                        command.Kind == NativeMagicLifecycleEventKind.AnchorLost &&
                        !effect.Maintenance.Any(m => m.Kind == NativeMagicMaintenanceKind.Anchor && m.Id == command.MaintenanceId))
                        return Fail("ineligible", "Exact activity or anchor commitment required.");
                    if (command.Disposition == NativeMagicDisposition.Preserve) break;
                    if (command.Disposition == NativeMagicDisposition.Terminate)
                        effect = End(effect, command.Kind.ToString());
                    else if (command.Disposition == NativeMagicDisposition.Suppress)
                    {
                        if (!TrySuppress(effect, command, out effect))
                            return Fail("ineligible", "Suppression requires an established effect and fresh identity.");
                    }
                    else return Fail("unsupported-policy", "No resolved applicable disposition.");
                    break;
                case NativeMagicLifecycleEventKind.Suppress:
                    if (!TrySuppress(effect, command, out effect))
                        return Fail("ineligible", "Suppression requires an established effect and fresh identity.");
                    break;
                case NativeMagicLifecycleEventKind.Resume:
                    if (effect.Phase != NativeMagicEffectPhase.Suppressed ||
                        !effect.Suppressions.Any(s => s.Id == command.SuppressionId))
                        return Fail("ineligible", "Exact suppression occurrence unavailable.");
                    effect = RemoveSuppression(effect, command.SuppressionId!); break;
                case NativeMagicLifecycleEventKind.Sustain:
                    var commitment = effect.Maintenance.SingleOrDefault(m => m.Id == command.MaintenanceId);
                    if (commitment is not { Kind: NativeMagicMaintenanceKind.ActionSustain } ||
                        commitment.ResponsibleActorId != command.ActorId ||
                        commitment.ActionType != command.ActionType || !Id(command.ActionReceiptId) ||
                        command.NextDeadline is not long deadline || commitment.Deadline is not long oldDeadline ||
                        deadline <= oldDeadline || snapshot.Receipts.Any(r => r.ConsumedActionId == command.ActionReceiptId))
                        return Fail("ineligible", "Authorized action, responsible actor and later deadline required.");
                    effect = effect with { Maintenance = effect.Maintenance.Select(m =>
                        m.Id == commitment.Id ? m with { Deadline = deadline } : m).ToArray() };
                    break;
                case NativeMagicLifecycleEventKind.Trigger:
                    if (effect.Phase != NativeMagicEffectPhase.Pending || effect.Trigger is not { } trigger ||
                        trigger.ObservableKind != command.ObservableKind || trigger.EligibleActorId != command.ActorId ||
                        (trigger.RequiredActionType is null
                            ? command.ActionReceiptId is not null || command.ActionType is not null
                            : command.ActionType != trigger.RequiredActionType || !Id(command.ActionReceiptId) ||
                              snapshot.Receipts.Any(r => r.ConsumedActionId == command.ActionReceiptId)))
                        return Fail("ineligible", "No eligible pending payload for this observable event.");
                    activation = new(effect.Id, trigger.PayloadId, effect.CasterId, command.ActorId,
                        effect.PaidTier, effect.EffectiveMagicalLevel, command.EventId);
                    effect = End(effect, "trigger-consumed"); break;
                default:
                    return Fail("unsupported-policy", "Unsupported lifecycle operation.");
            }
            effects[index] = effect;
        }

        // Deadlines are exclusive: an event at the deadline is too late.
        // Suppression never pauses the clock or releases reservations.
        for (int i = 0; i < effects.Count; i++)
        {
            var effect = effects[i];
            if (!Live(effect)) continue;
            if (effect.ExpiresAt is long expiry && expiry <= command.Tick)
                effects[i] = End(effect, "duration-expired");
            else if (effect.Maintenance.Any(m => m.Deadline is long d && d <= command.Tick))
                effects[i] = End(effect, "maintenance-failed");
            else if (effect.Phase == NativeMagicEffectPhase.Suppressed)
            {
                foreach (var suppression in effect.Suppressions.Where(s => s.ExpiresAt is long e && e <= command.Tick).ToArray())
                    effect = RemoveSuppression(effect, suppression.Id);
                effects[i] = effect;
            }
        }
        if (!CapacityValid(effects, snapshot.CapacityBudgets))
            return Fail("ineligible", "Insufficient independently reserved capacity.");
        var result = snapshot with { Revision = snapshot.Revision + 1, Tick = command.Tick,
            Occurrences = effects.ToArray(),
            Receipts = snapshot.Receipts.Append(new(command.EventId, digest, command.ActionReceiptId)).ToArray() };
        return Valid(result) ? new("resolved", result, activation) :
            Fail("invalid-input", "Result violates lifecycle invariants.");
    }

    private static bool TrySuppress(NativeMagicEffectOccurrence effect, NativeMagicLifecycleEvent command,
        out NativeMagicEffectOccurrence result)
    {
        result = effect;
        if (effect.Phase is not (NativeMagicEffectPhase.Active or NativeMagicEffectPhase.Suppressed) ||
            !Id(command.SuppressionId) || effect.Suppressions.Any(s => s.Id == command.SuppressionId) ||
            command.SuppressionExpiresAt is long e && e <= command.Tick) return false;
        result = effect with { Phase = NativeMagicEffectPhase.Suppressed,
            Suppressions = effect.Suppressions.Append(new(command.SuppressionId!, command.SuppressionExpiresAt)).ToArray() };
        return true;
    }
}
