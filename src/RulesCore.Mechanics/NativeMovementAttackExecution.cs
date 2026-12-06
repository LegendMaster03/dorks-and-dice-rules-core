using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeMovementAttackExecutionRequest(NativeCombatTargetContext Target,
    long ExpectedMappingRevision, NativeMovementAttackSettlementRequest Attack,
    string RollReceiptId, NativeConditionRelationshipRequest? Consequences = null);

public sealed record NativeMovementAttackExecutionPlan(string Status,
    NativeCombatHealthExecutionPlan? Health = null, NativeMovementAttackGrant? ConsumedGrant = null,
    NativeVerifiedCombatAttackResult? Attack = null, string? Reason = null);

public interface INativeMovementAttackExecutionAuthority : INativeMovementAttackSettlementAuthority,
    INativeCombatTargetExecutionAuthority
{
    // Verify exact historically committed roll receipt, including independent
    // timed grants and their already-committed consumption, and exact issued,
    // unconsumed movement attack grant. Final receiving must atomically claim
    // the grant and all health/event/condition/relationship/magic receipts.
    // The receipt is a reference; do not consume timed effects or pay again.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeMovementAttackExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeMovementAttackExecutionRequest request, NativeMovementAttackExecutionPlan candidate);
}

/// <summary>Compose the existing source-specific movement attack gate with
/// mixed-combatant ordinary hit receiving. No second resource payment or
/// repeated health settlement. Misses retain the existing source-specific
/// no-damage receiver. Specialized vitality remains separately authored.</summary>
public static class NativeMovementAttackExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeMovementAttackExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeMovementAttackExecutionPlan PlanHit(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, long mappingRevision,
        NativeMovementAttackExecutionRequest request, INativeMovementAttackExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        if (current is not { Health: { } health, Magic: { } magic, Events: { } events,
                Conditions: { } conditions, Grapples: { } grapples, Activities: { } activities } ||
            request.Target is not { Target: { } target } context ||
            request.Attack is not { Grant: { } grant, Attack: { } attack, Resolution: { } checkpoint,
                Damage: { Damage: { } damage } damageRequest } settlement ||
            context.TargetCombatant?.CombatantId != grant.TargetId || context.Actor?.CombatantId != grant.ReactorId ||
            target.TargetId != grant.TargetId || !Id(request.RollReceiptId) ||
            request.RollReceiptId == damage.EventId || request.RollReceiptId == checkpoint.CommandId ||
            request.RollReceiptId == attack.EventId || request.RollReceiptId == grant.ReactionEventId ||
            request.RollReceiptId == grant.MovementEventId ||
            activities.Any(x => x is null) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.SingleOrDefault(x => x.ActorId == grant.ReactorId) is not { } reactor ||
            activities.SingleOrDefault(x => x.ActorId == grant.TargetId) is not { } mover)
            return Fail("invalid-input", "Exact committed roll, paid movement attack and actual target snapshots required.");
        if (mappingRevision != request.ExpectedMappingRevision || mappingRevision != context.ExpectedMappingRevision)
            return Fail("stale-revision", "Target mapping changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.ProvisionalEvidenceId != request.RollReceiptId)
            return Fail("invalid-timing", "The current attack must retain its exact committed roll checkpoint.");
        if (!authority.Authorizes(catalog, current, request))
            return Fail("unauthorized", "Historical roll and paid attack evidence not verified.");
        var verified = NativeMovementAttackSettlement.Verify(catalog, reactor, mover, events, health, magic,
            settlement, authority);
        if (verified.Status != "verified" || verified.Attack?.Attack?.Hit != true || verified.ConsumedGrant != grant)
            return Fail(verified.Status == "verified" ? "invalid-input" : verified.Status,
                verified.Reason ?? "Exact granted hit required.");
        var execution = new NativeCombatHealthExecutionRequest(checkpoint, magic.ScopeId, magic.Revision,
            conditions.Revision, grapples.Revision, Damage: damageRequest, Consequences: request.Consequences);
        var staged = NativeCombatTargetExecution.PlanOrdinary(catalog, context, mappingRevision, current, execution, authority);
        if (staged.Status != "ready-for-owner-commit" || staged.Ordinary is not { Envelope: { } envelope } ordinary)
            return Fail(staged.Status, staged.Reason ?? "Complete mapped health settlement rejected.");
        // Prior roll/grant/payment identities must not be claimed anew by a
        // dependent condition, magic, zero-HP or event receipt.
        if (envelope.NewReceiptIds.Any(id => id == request.RollReceiptId || id == grant.ReactionEventId ||
            id == grant.MovementEventId || id == grant.CheckpointId))
            return Fail("invalid-input", "New receipt collides with a prior attack/grant reference.");
        var candidate = new NativeMovementAttackExecutionPlan("ready-for-owner-commit", ordinary, grant, verified.Attack);
        return authority.CanReceiveAtomically(catalog, current, request, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Paid grant, hit and all consequences require atomic receiving.");
    }
}
