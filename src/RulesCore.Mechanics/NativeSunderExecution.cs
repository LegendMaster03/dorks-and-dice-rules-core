using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact authored object receiver: the owner stages its own durability and
// all consequences, not a generic HP or automatic destruction calculation.
internal sealed record NativeSunderObjectReceiving(NativeObjectDamageHandoff Damage,
    string ReceiverOwnerId, string ProcedureId, long CandidateRevision,
    NativeGrappleEquipmentLossRequest? EquipmentLoss = null);
internal sealed record NativeSunderExecutionRequest(NativeCombatTargetContext Target,
    NativeEquipmentSunderRequest Sunder, NativeCombatTimedActivityScope Effects,
    long ExpectedTargetRevision, long ExpectedConditionRevision);
internal sealed record NativeSunderExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeEquipmentSunderPlan? Sunder = null,
    NativeEquipmentTimedUsePlan? Effects = null, NativeSunderObjectReceiving? Object = null,
    NativeGrappleEquipmentLossPlan? Loss = null, string? Reason = null);

internal interface INativeSunderExecutionAuthority : INativeEquipmentSunderAuthority,
    INativeEquipmentTimedUseAuthority, INativeCombatTargetMappingAuthority
{
    // Verify exact ordinary replacement entitlement, current weapon and
    // object, actual selected dice, all independent grants and effects,
    // current source-specific receiver, roots and all applicable dependencies.
    bool AuthorizesExecution(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        long mappingRevision, long receiverRevision, long effectRevision, NativeSunderExecutionRequest request);

    // Pure staging at the actual authored receiver. Verify the exact damage
    // handoff and produce its real candidate revision and complete dependent
    // loss evidence. Null means no supported receiver, not a no-op hit.
    NativeSunderObjectReceiving? PrepareObject(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeObjectDamageHandoff damage, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions);

    // Receive the staged object procedure, actual weapon/equipment,
    // timed effects, replacement, related hold/condition changes and
    // terminal event in the same transaction; no partial mutation here.
    bool CanReceiveSunderAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        long mappingRevision, long receiverRevision, long effectRevision,
        NativeSunderExecutionRequest request, NativeSunderExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeSunderExecutionPlan PlanSunderExecution(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        long mappingRevision, long receiverRevision, long effectRevision,
        NativeSunderExecutionRequest request, INativeSunderExecutionAuthority authority)
    {
        static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
        static NativeSunderExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Target is not { Target: { Kind: NativeCombatTargetKind.Component,
                ReceiverKind: NativeCombatDamageReceiverKind.SourceSpecific } binding } ||
            r.Sunder is not { Maneuver: { Kind: NativeEquipmentManeuverKind.Sunder, Attack: { } roll } m,
                Resolution: { } cp } sunder ||
            m.TargetId != target.ActorId || m.ItemOccurrenceId != binding.TargetId ||
            m.ActorId != actor.ActorId || !Id(m.EventId) || !Id(m.SourceId) || !Id(roll.EventId) ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            r.Effects is not { Effects: { Count: <= 4096 } } scope || !Id(scope.EffectOwnerId) ||
            effectRevision is < 0 or long.MaxValue || receiverRevision is < 0 or long.MaxValue ||
            conditions.ScopeId != events.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            !NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != events.EncounterId)
            return Fail("invalid-input", "Exact object-specific mapped Sunder and current effect/relationship scopes required.");
        if (scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (scope.ExpectedEffectRevision != effectRevision || binding.ExpectedReceiverRevision != receiverRevision ||
            r.ExpectedTargetRevision != target.Revision || r.ExpectedConditionRevision != conditions.Revision ||
            m.ExpectedActivityRevision != actor.Revision || cp.ExpectedRevision != events.Revision ||
            m.ObjectDamage is { } input && input.ExpectedObjectRevision != receiverRevision)
            return Fail("stale-revision", "Current participant, object, condition, event or effect owner changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact object mapping required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != m.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != m.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Exact current unresolved Sunder required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted Sunder first.");
        var refs = new HashSet<string>(StringComparer.Ordinal) { frame.Opening.EvidenceId,
            m.AttackSequenceId, binding.TargetId, item.HoldingId };
        refs.UnionWith(grapples.Holds.Select(x => x.Id));
        if (frame.ReevaluationEvidenceId is { } reevaluation) refs.Add(reevaluation);
        var fresh = new List<string> { m.EventId, roll.EventId, cp.CommandId, cp.EvidenceId! };
        if (m.ObjectDamage is { } damage) fresh.Add(damage.EventId);
        if (fresh.Any(x => !Id(x) || refs.Contains(x)) || fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "Sunder receipts must be distinct from prior evidence.");
        if (!authority.AuthorizesExecution(catalog, actor, target, events, projection, item, grapples, conditions,
            mappingRevision, receiverRevision, effectRevision, r))
            return Fail("unauthorized", "Actual item, replacement, effects and object procedure not verified.");
        var timed = NativeActiveTraitRollReceiving.Plan(catalog, scope.EffectOwnerId, effectRevision,
            new(events.EncounterId, roll.EventId, actor.ActorId,
                NativeEquipmentTimedUseKind.Attack, scope.Effects, AttackTargetId: target.ActorId,
                HoldingId: item.HoldingId), authority);
        if (timed.Status != "resolved" || timed.ConsumedOccurrenceIds is null || timed.ExpiredOccurrenceIds is null)
            return Fail(timed.Status, timed.Reason ?? "Actual Sunder timed effects unresolved.");
        var composed = sunder with { Maneuver = m with { Attack = roll with {
            AdvantageGranted = roll.AdvantageGranted || timed.Advantage,
            DisadvantageGranted = roll.DisadvantageGranted || timed.Disadvantage } } };
        // The existing source-qualified path is authoritative for the attack
        // replacement, Shattered Steel, Impact, mitigation and event.
        var planned = PlanEquipmentSunder(actor, events, projection, item, grapples, composed, authority);
        if (planned.Status != "resolved" || planned.Activity is not { } paid || planned.Events is not { } next ||
            planned.Maneuver is not { Succeeded: bool hit } result)
            return Fail(planned.Status, planned.Reason ?? "Sunder procedure unresolved.");
        NativeSunderObjectReceiving? obj = null;
        NativeGrappleEquipmentLossPlan? loss = null;
        if (hit)
        {
            if (result.Damage is not { } handoff)
                return Fail("invalid-input", "A hit must retain the exact object damage handoff.");
            obj = authority.PrepareObject(catalog, r.Target, handoff, grapples, conditions);
            if (obj is null)
                return Fail("receiver-required", "Actual authored object receiver must stage its complete damage consequences.");
            if (obj.Damage != handoff || obj.ReceiverOwnerId != binding.ReceiverOwnerId ||
                obj.ProcedureId != binding.ProcedureId || obj.CandidateRevision < receiverRevision ||
                (handoff.FinalDamage > 0 && obj.CandidateRevision == receiverRevision))
                return Fail("invalid-input", "Exact authored object receiver and candidate revision required.");
            if (obj.EquipmentLoss is { } transition)
            {
                if (transition.EncounterId != events.EncounterId || transition.SourceId != m.SourceId ||
                    transition.Before is not { } before || transition.After is not { } after ||
                    before.HoldingId != binding.TargetId || before.HolderId != target.ActorId ||
                    after.HoldingId != before.HoldingId)
                    return Fail("invalid-input", "Dependent loss must identify the exact damaged object and holder.");
                fresh.Add(transition.EventId);
                if (transition.BreakEventId is { } br) fresh.Add(br);
                if (transition.ConditionEventId is { } cr) fresh.Add(cr);
                if (fresh.Any(x => !Id(x) || refs.Contains(x)) ||
                    fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
                    return Fail("duplicate-event", "Object loss receipts must be distinct from attack and damage.");
                loss = NativeGrappleEquipmentSettlement.PlanLoss(catalog, grapples, conditions, target, transition, authority);
                if (loss.Status != "resolved" || loss.Grapples is null)
                    return Fail(loss.Status, loss.Reason ?? "Dependent damaged holding loss rejected.");
            }
        }
        else if (result.Damage is not null)
            return Fail("invalid-input", "A missed Sunder cannot damage the object.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, paid.Revision),
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("events", events.EncounterId, events.Revision, next.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision),
            new("specialized-receiver", binding.ReceiverOwnerId, receiverRevision, obj?.CandidateRevision ?? receiverRevision),
            new("timed-effects", scope.EffectOwnerId, effectRevision,
                timed.ConsumedOccurrenceIds.Count != 0 || timed.ExpiredOccurrenceIds.Count != 0 ? effectRevision + 1 : effectRevision),
            new("grapples", grapples.EncounterId, grapples.Revision, loss?.Grapples?.Revision ?? grapples.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, loss?.Conditions?.Snapshot?.Revision ?? conditions.Revision),
            new("holding", item.HoldingId, item.Revision, item.Revision)
        };
        if (obj?.EquipmentLoss is { } equipmentLoss)
            revisions.Add(new("holding", equipmentLoss.Before.HoldingId, equipmentLoss.Before.Revision, equipmentLoss.After.Revision));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, binding.TargetId, m.SourceId, m.EventId, m.EventId, cp.CommandId,
            Array.AsReadOnly(fresh.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeSunderExecutionPlan("ready-for-owner-commit", envelope, planned, timed, obj, loss);
        return authority.CanReceiveSunderAtomically(catalog, actor, target, events, projection, item, grapples, conditions,
            mappingRevision, receiverRevision, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "All source-specific object, effect, activity and event consequences require atomic receiving.");
    }
}
