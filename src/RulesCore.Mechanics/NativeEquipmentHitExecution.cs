using RulesCore.Content;

namespace RulesCore.Mechanics;

// This is a typed outcome request, not a new equipment or health owner.
// Exactly one previously committed delivery is required.
internal sealed record NativeEquipmentHitExecutionRequest(NativeCombatTargetContext Target,
    long ExpectedMappingRevision, string RollReceiptId,
    NativeMeleeOutcomeRequest? Melee = null, NativeProjectileHitRequest? Projectile = null,
    NativeConditionRelationshipRequest? Consequences = null);

internal sealed record NativeEquipmentHitExecutionPlan(string Status,
    NativeCombatHealthExecutionPlan? Health = null, NativeVerifiedCombatAttackResult? Attack = null,
    string? ConsumedMeleeCommitmentId = null, Guid? ConsumedReleaseOperationId = null,
    NativeEquipmentTechniqueChild? ConsumedChild = null, string? Reason = null);

internal interface INativeEquipmentHitExecutionAuthority : INativeEquipmentMeleeAuthority,
    INativeEquipmentProjectileAuthority, INativeCombatTargetExecutionAuthority
{
    // Verify exact historically committed roll (including timed effects),
    // actual committed and unconsumed source/release/child receipt, current
    // target mapping and all relevant persistent owner revisions. For melee
    // also verify the current source/holding snapshot at the source gate.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeEquipmentHitExecutionRequest request);

    // Commit exact consumed commitment/release/child and all ordinary health,
    // magical, condition, relationship and event consequences together.
    // Recheck all source, inventory, mapping and receipt claims at receiving.
    // No repeated slot, projectile release or timed effect consumption.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeEquipmentHitExecutionRequest request, NativeEquipmentHitExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentHitExecutionPlan PlanHitExecution(NativeCombatHealthExecutionState current,
        long mappingRevision, NativeEquipmentHitExecutionRequest request,
        INativeEquipmentHitExecutionAuthority authority,
        NativeEquipmentQualificationProjection? projection = null, NativeVerifiedEquipmentItem? item = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentHitExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (current is not { Health: { } health, Magic: { } magic, Conditions: { } conditions,
                Grapples: { } grapples, Events: { } events, Activities: { } activities } ||
            (r.Melee is null) == (r.Projectile is null) ||
            r.Target is not { Target: { } target, Actor: { } binding } context ||
            (r.Melee is not null ? projection is null || item is null : projection is not null || item is not null) ||
            !ValidId(r.RollReceiptId) ||
            activities.Any(x => x is null) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.SingleOrDefault(x => x.ActorId == binding.CombatantId) is not { } actor)
            return Fail("invalid-input", "Exact one committed delivery and current actor/target owners required.");
        var attack = r.Melee?.Attack ?? r.Projectile?.Attack;
        var damageRequest = r.Melee?.Damage ?? r.Projectile?.Damage;
        var checkpoint = r.Melee?.Resolution ?? r.Projectile?.Resolution;
        if (attack is null || damageRequest?.Damage is not { } damage || checkpoint is null ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != target.TargetId ||
            damage.Attack != attack || !ValidId(damage.EventId) ||
            (r.Melee is not null && r.Melee.Receipt is null) ||
            (r.Melee?.Receipt?.Precision is not null && r.Melee.HistoricalPrecisionRollReceiptId != r.RollReceiptId) ||
            (r.Projectile?.Release?.Precision is not null && r.Projectile.HistoricalPrecisionRollReceiptId != r.RollReceiptId) ||
            (r.Projectile?.HistoricalRangedRollReceiptId is { } rangedReceipt && rangedReceipt != r.RollReceiptId) ||
            (r.Projectile is not null && r.Projectile.Release is null))
            return Fail("invalid-input", "Exact committed hit and damage evidence required.");
        if (mappingRevision != r.ExpectedMappingRevision || mappingRevision != context.ExpectedMappingRevision)
            return Fail("stale-revision", "Target mapping changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.ProvisionalEvidenceId != r.RollReceiptId)
            return Fail("invalid-timing", "Current attack must retain its exact historical roll checkpoint.");

        string[] prior = r.Melee is { Receipt: { } melee }
            ? [attack.EventId, melee.CommandId, melee.EvidenceId, r.RollReceiptId]
            : [attack.EventId, r.Projectile!.Release.ReleaseCommandId, r.Projectile.Release.ReleaseEvidenceId, r.RollReceiptId];
        if (prior.Any(id => !ValidId(id)) || prior.Distinct(StringComparer.Ordinal).Count() != prior.Length ||
            prior.Contains(damage.EventId, StringComparer.Ordinal) || prior.Contains(checkpoint.CommandId, StringComparer.Ordinal))
            return Fail("invalid-input", "New receipt cannot alias a previous delivery or roll.");
        if (!authority.Authorizes(catalog, current, r))
            return Fail("unauthorized", "Historical roll and committed delivery not verified.");

        NativeVerifiedCombatAttackResult? rolled;
        string? meleeId = null;
        Guid? releaseId = null;
        NativeEquipmentTechniqueChild? child = null;
        if (r.Melee is { } m)
        {
            var verified = VerifyMeleeOutcome(actor, events, projection!, item!, grapples, health, magic, m, authority);
            if (verified.Status != "verified" || verified.ConsumedCommitmentId != m.Receipt.CommandId)
                return Fail(verified.Status, verified.Reason ?? "Exact melee commitment not verified.");
            rolled = verified.Attack;
            meleeId = verified.ConsumedCommitmentId;
        }
        else
        {
            var verified = VerifyProjectileHit(actor, events, health, magic, r.Projectile!, authority);
            if (verified.Status != "verified" || verified.ConsumedReleaseOperationId is null)
                return Fail(verified.Status, verified.Reason ?? "Exact release not verified.");
            rolled = verified.Attack;
            releaseId = verified.ConsumedReleaseOperationId;
            child = verified.ConsumedChild;
        }
        if (rolled?.Attack?.Hit != true)
            return Fail("invalid-input", "A hit is required; ordinary misses use the existing outcome receiver.");
        var execution = new NativeCombatHealthExecutionRequest(checkpoint, magic.ScopeId, magic.Revision,
            conditions.Revision, grapples.Revision, Damage: damageRequest, Consequences: r.Consequences);
        var staged = NativeCombatTargetExecution.PlanOrdinary(catalog, context, mappingRevision, current, execution, authority);
        if (staged.Status != "ready-for-owner-commit" || staged.Ordinary is not { Envelope: { } envelope } ordinary)
            return Fail(staged.Status, staged.Reason ?? "Complete mapped health settlement rejected.");
        if (envelope.NewReceiptIds.Any(id => prior.Contains(id, StringComparer.Ordinal)))
            return Fail("invalid-input", "Dependent receipt collides with prior delivery or roll evidence.");
        if (item is not null)
        {
            // Existing item revision is read-only at ordinary melee outcome.
            // The actual equipment owner must verify the complete source set.
            ordinary = ordinary with { Envelope = envelope with { Revisions =
                Array.AsReadOnly(envelope.Revisions.Append(new NativeCombatExecutionRevision(
                    "equipment-holding", item.HoldingId, item.Revision, item.Revision)).ToArray()) } };
        }
        var candidate = new NativeEquipmentHitExecutionPlan("ready-for-owner-commit", ordinary,
            rolled, meleeId, releaseId, child);
        return authority.CanReceiveAtomically(catalog, current, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Delivery receipt and all hit consequences require atomic receiving.");
    }
}
