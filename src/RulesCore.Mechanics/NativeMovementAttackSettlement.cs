using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One ordinary movement attack under the paid Reaction's child
/// activity. The owner verifies actual grant consumption and attack/damage
/// receipts; no Attack Action or second resource payment is inferred.</summary>
public sealed record NativeMovementAttackSettlementRequest(NativeMovementAttackGrant Grant,
    long ExpectedReactorRevision, long ExpectedMoverRevision,
    NativeVerifiedCombatAttackRequest Attack, NativeCombatEventCommand Resolution,
    NativeCombatHealthSettlementRequest? Damage = null);
public interface INativeMovementAttackSettlementAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatEventAuthority
{
    /// <summary>Verify exact paid and unconsumed grant, attack entitlement,
    /// current reactor/mover, positions, all source and critical evidence,
    /// complete attack consequences (including other owners), and distinct
    /// event and resource receipts. Commit the consumed grant, event and
    /// all effect candidates together. No duplicate attack on retry.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState reactor,
        NativeCombatActivityState mover, NativeCombatEventState events, NativeHealthState health,
        NativeMagicLifecycleSnapshot magic, NativeMovementAttackSettlementRequest request);
}
public sealed record NativeMovementAttackSettlementPlan(string Status,
    NativeVerifiedCombatAttackResult? Attack = null, NativeCombatEventState? Events = null,
    NativeCombatHealthSettlementPlan? Damage = null, NativeMovementAttackGrant? ConsumedGrant = null,
    string? Reason = null);

public static class NativeMovementAttackSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeMovementAttackSettlementPlan Fail(string status, string reason) => new(status, Reason: reason);

    // Shared exact source/grant and historical roll verification; no writes
    // and no event advancement. Both receiving paths use this same gate.
    internal static NativeMovementAttackSettlementPlan Verify(NativeCatalogSnapshot catalog,
        NativeCombatActivityState reactor, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeMovementAttackSettlementRequest request, INativeMovementAttackSettlementAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(reactor);
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.Grant is not { } g || r.Attack is not { } attack || r.Resolution is not { } resolve ||
            !NativeCombatActivityResolution.Valid(reactor) || !NativeCombatActivityResolution.Valid(mover) ||
            !NativeHealthResolution.Valid(health) || !NativeMagicalPersistence.Valid(magic) ||
            !Id(g.MovementEventId) || !Id(g.ReactionEventId) || !Id(g.CheckpointId) || !Id(g.SourceId) ||
            events.Stack is null || events.Stack.Count < 3 ||
            g.EncounterId != events.EncounterId || g.EncounterId != reactor.EncounterId ||
            g.EncounterId != mover.EncounterId || g.EncounterId != attack.EncounterId ||
            reactor.ActorId != g.ReactorId || mover.ActorId != g.TargetId || g.ReactorId == g.TargetId ||
            reactor.Budget.PolicyId != mover.Budget.PolicyId ||
            attack.AttackerId != g.ReactorId || attack.DefenderId != g.TargetId ||
            attack.SourceId != g.SourceId || attack.AttackKind != "melee" || attack.OffensiveGrant is not null ||
            !Id(attack.EventId) || attack.EventId == g.ReactionEventId || attack.EventId == g.MovementEventId ||
            attack.EventId == g.CheckpointId ||
            resolve.EncounterId != g.EncounterId || resolve.ActivityId != attack.EventId ||
            resolve.Operation != NativeCombatEventOperation.Resolve ||
            resolve.Outcome != NativeCombatEventOutcome.Completed ||
            resolve.CommandId == attack.EventId || resolve.CommandId == g.ReactionEventId ||
            resolve.CommandId == g.MovementEventId || resolve.CommandId == g.CheckpointId)
            return Fail("invalid-input", "Exact granted melee attack and distinct completion checkpoint required.");
        if (r.ExpectedReactorRevision != reactor.Revision || r.ExpectedMoverRevision != mover.Revision ||
            resolve.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Combatant or event state changed.");
        var movement = events.Stack[^3];
        var reaction = events.Stack[^2];
        var child = events.Stack[^1];
        if (movement.Opening.ActivityId != g.MovementEventId || movement.Opening.ActorId != g.TargetId ||
            movement.Phase != NativeCombatEventPhase.Before ||
            reaction.Opening.ActivityId != g.ReactionEventId || reaction.Opening.ActorId != g.ReactorId ||
            reaction.Opening.Kind != NativeCombatEventKind.Reaction || reaction.Opening.SourceId != g.SourceId ||
            reaction.Opening.EvidenceId != g.CheckpointId || reaction.Opening.ParentId != g.MovementEventId ||
            reaction.Phase != NativeCombatEventPhase.During ||
            child.Opening.ActivityId != attack.EventId || child.Opening.ActorId != g.ReactorId ||
            child.Opening.SourceId != g.SourceId || child.Opening.Kind != NativeCombatEventKind.Activity ||
            child.Opening.ParentId != g.ReactionEventId || child.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact constituent attack must be the current unresolved event.");
        if (child.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted attack first.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current magical catalog required.");
        if (!authority.Authorizes(catalog, reactor, mover, events, health, magic, r))
            return Fail("unauthorized", "Exact unconsumed movement attack and consequences not verified.");

        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required") ||
            rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Attack not settled.");
        if (hit)
        {
            if (r.Damage is not { Damage: { } d })
                return Fail("damage-required", "Supply the exact verified hit damage and consequences.");
            if (d.Origin != NativeDamageOriginKind.Attack || d.Attack != attack ||
                d.EventId == g.MovementEventId || d.EventId == g.ReactionEventId ||
                d.EventId == attack.EventId || d.EventId == resolve.CommandId || d.EventId == g.CheckpointId)
                return Fail("invalid-input", "Damage must refer to the exact granted attack and a separate event.");
         }
        else
        {
            if (rolled.Status != "resolved")
                return Fail("critical-resolution-required", "Settle critical failure and its specific consequences separately.");
            if (r.Damage is not null)
                return Fail("invalid-input", "Ordinary miss does not authorize hit damage.");
        }

        return new("verified", rolled, ConsumedGrant: g);
    }

    public static NativeMovementAttackSettlementPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState reactor, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeMovementAttackSettlementRequest request, INativeMovementAttackSettlementAuthority authority)
    {
        var verified = Verify(catalog, reactor, mover, events, health, magic, request, authority);
        if (verified.Status != "verified") return verified;
        NativeCombatHealthSettlementPlan? damage = null;
        if (request.Damage is { } dr)
        {
            damage = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, dr, authority);
            if (damage.Status != "resolved" || damage.Health is null || damage.Magic is null)
                return Fail(damage.Status, damage.Reason ?? "Hit consequences unresolved.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, request.Resolution, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Attack completion rejected.");
        return new("resolved", verified.Attack, advanced.State, damage, verified.ConsumedGrant);
    }
}
