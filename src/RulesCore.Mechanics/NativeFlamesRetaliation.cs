using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Actual hit receipt and its geometry at the hit, not the
/// attacker’s position after an unrelated movement. The existing effect
/// owner supplies the occurrence and its applicability at that hit.</summary>
public sealed record NativeFlamesRetaliationBasis(NativeTriggeredDamageHistory Hit,
    NativeVerifiedCombatAttackRequest Attack, NativeProtectiveFlamesRead Flames,
    decimal DistanceAtHitFeet, string PositionOwnerId, long PositionRevision,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public sealed record NativeFlamesRetaliationRequest(string HitEventId, string FlameOccurrenceId,
    string RollReceiptId, int FireDie, NativeCombatTargetContext Target,
    long MappingRevision, NativeCombatHealthExecutionRequest Damage);

public interface INativeFlamesRetaliationAuthority : INativeCombatTargetExecutionAuthority,
    INativeProtectiveFlamesReadAuthority
{
    // Verify the actual committed successful hit (including zero damage),
    // original measured distance, current live flame source at the hit,
    // complete applicable trigger coverage, actual d4 and non-replay of
    // the occurrence/hit pair, independently of submitted receipt IDs.
    NativeFlamesRetaliationBasis? LoadFlamesRetaliation(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeFlamesRetaliationRequest request);
    bool AuthorizesFlamesRetaliation(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeFlamesRetaliationRequest request, NativeFlamesRetaliationBasis basis);
    // Receive exact damage, consequences, roll and trigger receipts with
    // existing owners, or none. Never consume an Action, Reaction or use.
    bool CanReceiveFlamesRetaliationAtomically(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeFlamesRetaliationRequest request,
        NativeCombatHealthExecutionPlan candidate);
}

public static class NativeFlamesRetaliation
{
    private static bool Id(string? s) => NativeCreatureAdvancement.Id(s);

    public static NativeCombatTargetExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeFlamesRetaliationRequest request,
        INativeFlamesRetaliationAuthority authority)
    {
        NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request is not { Damage: { Recovery: null, Damage: { Damage: { } damage },
                Checkpoint: { Operation: NativeCombatEventOperation.Resolve,
                    Outcome: NativeCombatEventOutcome.Completed } cp } } ||
            !Id(request.HitEventId) || !Id(request.FlameOccurrenceId) || !Id(request.RollReceiptId) ||
            request.FireDie is < 1 or > 4 ||
            current.Events.Stack is not { Count: >= 2 } stack ||
            stack[^1] is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false,
                Opening: { Kind: NativeCombatEventKind.TriggeredEffect, Trigger: NativeCombatTriggerKind.Event } child } ||
            stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            child.ParentId != parent.Opening.ActivityId || child.Timing != NativeCombatEventPhase.After ||
            child.TriggerEvidenceId != request.HitEventId || child.ActorId == parent.Opening.ActorId ||
            child.ActivityId != cp.ActivityId || child.ActivityId != damage.EventId ||
            child.SourceId != damage.SourceId || child.ActorId == damage.TargetId ||
            damage.Origin != NativeDamageOriginKind.Other ||
            damage.IncomingDamage != request.FireDie ||
            damage.DamageGroups is not { Count: 1 } groups ||
            groups[0] is not { DamageTypeId: "fire", Contributions: { Count: 1 } contributions } ||
            contributions[0] != request.FireDie ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(current.Events,
                request.RollReceiptId, cp.CommandId, cp.EvidenceId!) ||
            request.RollReceiptId == child.ActivityId || request.RollReceiptId == request.HitEventId ||
            request.RollReceiptId == request.FlameOccurrenceId)
            return Fail("invalid-input", "Exact no-cost triggered Fire damage child and actual d4 required.");
        if (authority.LoadFlamesRetaliation(catalog, current, request) is not { } basis ||
            basis.Hit is not { Mapping: { } hitMapping, Settlement: { Status: "ready-for-owner-commit",
                Envelope: { } hit, DamageTriggers: { SuccessfulHit: true }, Events: { } hitEvents } } ||
            basis.Attack is not { AttackKind: "melee" } attack ||
            hit.RulesetId != catalog.RulesetId || hit.Fingerprint != catalog.Fingerprint ||
            hit.EncounterId != current.Events.EncounterId || hit.OperationId != request.HitEventId ||
            !hit.NewReceiptIds.Contains(request.HitEventId, StringComparer.Ordinal) ||
            hit.ActivityId != parent.Opening.ActivityId || attack.EventId != hit.ActivityId ||
            attack.EncounterId != hit.EncounterId || attack.RulesetId != hit.RulesetId ||
            attack.Fingerprint != hit.Fingerprint || attack.SourceId != hit.SourceId ||
            attack.AttackerId != hit.ActorId || attack.DefenderId != hit.TargetId ||
            hit.ActorId != parent.Opening.ActorId || hit.TargetId != child.ActorId ||
            hitEvents.EncounterId != current.Events.EncounterId || hitEvents.Revision >= current.Events.Revision ||
            hitEvents.Stack?.LastOrDefault() != parent ||
            hitMapping.EncounterId != hit.EncounterId || hitMapping.RulesetId != hit.RulesetId ||
            hitMapping.Fingerprint != hit.Fingerprint || hitMapping.Actor.CombatantId != hit.ActorId ||
            hitMapping.Target.Kind != NativeCombatTargetKind.Creature ||
            hitMapping.Target.TargetId != hit.TargetId || hitMapping.TargetCombatant.CombatantId != child.ActorId ||
            hitMapping.Target.CombatantId != child.ActorId ||
            request.Target is not { Target: { Kind: NativeCombatTargetKind.Creature,
                ReceiverKind: NativeCombatDamageReceiverKind.OrdinaryHealth } target } ||
            request.Target.Actor.CombatantId != child.ActorId ||
            request.Target.TargetCombatant.CombatantId != hit.ActorId || target.TargetId != hit.ActorId ||
            target.CombatantId != hit.ActorId || damage.TargetId != target.TargetId ||
            basis.Flames is not { Occurrence: { Timing: { } timing } occurrence } ||
            timing.TargetId != child.ActorId || occurrence.GrantId != child.SourceId ||
            NativeSpatialResolution.WithinReach(basis.DistanceAtHitFeet, 5).Eligible != true ||
            !Id(basis.PositionOwnerId) ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(occurrence.CharacterId,
                basis.Flames.CharacterRevision, basis.ReadRevisions) ||
            !basis.ReadRevisions.Any(r => r.Domain == "position" && r.OwnerId == basis.PositionOwnerId &&
                r.ExpectedRevision == basis.PositionRevision) ||
            !authority.AuthorizesFlamesRetaliation(catalog, current, request, basis))
            return Fail("unauthorized", "Verified successful melee hit, exact reverse creature mapping, active source and five-foot geometry required.");

        var active = NativeProtectiveFlames.EvaluateOccurrence(catalog, hit.EncounterId,
            request.FlameOccurrenceId, request.HitEventId, basis.Flames, authority);
        if (active.Status != "retain")
            return Fail("flames-inactive", active.Reason ?? "Protective flames must apply at the actual hit.");
        var settled = NativeCombatTargetExecution.PlanOrdinary(catalog, request.Target,
            request.MappingRevision, current, request.Damage, authority);
        if (settled.Status != "ready-for-owner-commit" || settled.Ordinary is not { Envelope: { } envelope } ordinary)
            return Fail(settled.Status, settled.Reason ?? "Ordinary retaliatory damage rejected.");
        var receipts = envelope.NewReceiptIds.Append(request.RollReceiptId).ToArray();
        if (receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Length ||
            receipts.Any(id => hit.NewReceiptIds.Contains(id, StringComparer.Ordinal) ||
                id == hit.ActivityId || id == timing.Id || id == timing.ActivationEventId))
            return Fail("duplicate-event", "Retaliation receipts cannot alias the triggering hit or effect.");
        var revisions = envelope.Revisions.ToList();
        foreach (var read in basis.ReadRevisions.Concat(basis.Flames.ReadRevisions))
        {
            var prior = revisions.SingleOrDefault(r => r.Domain == read.Domain && r.OwnerId == read.OwnerId);
            if (prior is null) revisions.Add(read);
            else if (prior.ExpectedRevision != read.ExpectedRevision ||
                read.CandidateRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Retaliation source, effect or geometry dependency conflicts.");
        }
        var candidate = ordinary with { Envelope = envelope with {
            NewReceiptIds = Array.AsReadOnly(receipts), Revisions = revisions.AsReadOnly() } };
        return authority.CanReceiveAtomically(catalog, current, request.Damage, candidate) &&
            authority.CanReceiveAtomically(catalog, request.Target, current, request.Damage, candidate) &&
            authority.CanReceiveFlamesRetaliationAtomically(catalog, current, request, candidate)
            ? new("ready-for-owner-commit", candidate)
            : Fail("owner-transaction-unavailable", "Exact hit trigger, d4 and ordinary damage must receive atomically.");
    }
}
