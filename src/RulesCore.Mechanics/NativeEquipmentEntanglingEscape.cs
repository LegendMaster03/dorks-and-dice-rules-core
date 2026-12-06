using RulesCore.Content;

namespace RulesCore.Mechanics;

internal enum NativeEntanglingEscapeMethod { Strength, EscapeArtist }

// The existing check owner verifies the actual ordinary check, including
// condition-adjusted ability, training, roll selection and applicable effects.
// Unlike Grapple escape this is a fixed DC, not an opposed contest.
internal sealed record NativeEntanglingEscapeCheck(string EventId, string ActorId,
    NativeEntanglingEscapeMethod Method, int Total);
internal sealed record NativeEntanglingEscapeRequest(NativeEntanglingBinding Binding,
    long ExpectedConditionRevision, long ExpectedEquipmentRevision,
    NativeCombatActivityCommand Commitment, NativeCombatEventCommand Resolution,
    NativeEntanglingEscapeCheck Check, string? ConditionEventId = null);

// The actual equipment owner changes custody from bound to recoverable
// at the verified position. This is not a pickup, transfer or destruction.
internal sealed record NativeEntanglingRecoveryHandoff(string EncounterId, string EscapeEventId,
    string AttackEventId, string TargetId, string ReleasedOccurrenceId,
    Guid ReleaseOperationId, long ExpectedEquipmentRevision);
internal sealed record NativeEntanglingEscapePlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    bool? Succeeded = null, NativeConditionOccurrencePlan? Conditions = null,
    NativeEntanglingRecoveryHandoff? Recovery = null, string? Reason = null);

internal interface INativeEntanglingEscapeAuthority : INativeCombatActivityAuthority,
    INativeCombatEventAuthority, INativeConditionOccurrenceAuthority
{
    // Verify the live binding from the committed control outcome, its
    // original DC, actual current custody/revision, exact eligible check
    // and all timing, restrictions, resource and consequence receipts.
    // On success verify the actual recovery position. Commit all candidate
    // changes and the exact binding removal atomically; on failure retain
    // the binding and condition, but spend the Action.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeConditionOccurrenceSnapshot conditions,
        NativeEntanglingEscapeRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEntanglingEscapePlan PlanEntanglingEscape(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeConditionOccurrenceSnapshot conditions,
        NativeEntanglingEscapeRequest request, INativeEntanglingEscapeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEntanglingEscapePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Roots is null ||
            conditions.Revision is < 0 or long.MaxValue || r.ExpectedEquipmentRevision < 0 ||
            r.Binding is not { } binding || binding.EncounterId != actor.EncounterId ||
            binding.TargetId != actor.ActorId || !ValidId(binding.WielderId) || binding.WielderId == actor.ActorId ||
            !ValidId(binding.AttackEventId) || !ValidId(binding.ReleasedOccurrenceId) ||
            binding.ReleaseOperationId == Guid.Empty || binding.EscapeDc < 10 ||
            r.Commitment is not { Kind: NativeCombatActivityKind.Action, Payment: NativeCombatPayment.PrimaryAction } pay ||
            pay.EncounterId != actor.EncounterId || pay.ActorId != actor.ActorId || pay.TurnId != actor.TurnId ||
            pay.SourceId != "trait.equipment.entangling" || !ValidId(pay.EventId) ||
            pay.AttackSequenceId is not null || pay.GrantedActionId is not null ||
            pay.OffensiveProcedureId is not null || pay.OffensiveTargetId is not null ||
            r.Check is not { } check || check.ActorId != actor.ActorId || !ValidId(check.EventId) ||
            !Enum.IsDefined(check.Method) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != pay.EventId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId))
            return Fail("invalid-input", "Exact live bound equipment, escape check and ordinary Action required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != checkpoint.ExpectedRevision ||
            conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Activity, event or condition state changed.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Settle only the exact unresolved escape activity.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted escape first.");
        var root = new NativeConditionOccurrence(actor.ActorId, "condition.entangled", binding.AttackEventId);
        if (!conditions.Roots.Contains(root))
            return Fail("ineligible", "The exact independent Entangled application is not active.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { binding.AttackEventId, pay.EventId, check.EventId, checkpoint.CommandId, checkpoint.EvidenceId }
            .Any(x => !ids.Add(x)) ||
            r.ConditionEventId is not null && (!ValidId(r.ConditionEventId) || !ids.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Distinct source, escape, check, outcome and condition receipts required.");
        bool success = check.Total >= binding.EscapeDc;
        if (success != (r.ConditionEventId is not null))
            return Fail("invalid-input", "Only successful escape removes the exact condition.");
        if (!authority.Authorizes(catalog, actor, events, conditions, r))
            return Fail("unauthorized", "Actual live binding, escape check and recovery facts not verified.");
        NativeConditionOccurrencePlan? received = null;
        NativeEntanglingRecoveryHandoff? recovery = null;
        if (success)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision, [new(root, false)]), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Exact condition removal rejected.");
            recovery = new(actor.EncounterId, pay.EventId, binding.AttackEventId, actor.ActorId,
                binding.ReleasedOccurrenceId, binding.ReleaseOperationId, r.ExpectedEquipmentRevision);
        }
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Escape Action commitment rejected.");
        return new("resolved", committed.Activity, committed.Events, success, received, recovery);
    }
}
