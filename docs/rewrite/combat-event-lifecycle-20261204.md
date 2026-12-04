# Shared combat event and Reaction lifecycle

Status: authorized planning primitive on combat development branch. Implements the December 3 timing and interruption framework without creating new Reaction grants or selecting a resource policy.

## Interface

`NativeCombatEventResolution.Initialize(encounterId)` and `Plan(state, command, authority)` use one encounter-scoped, revisioned event stack for Standard and Block Initiative and all combatant models. The owning host verifies current state, event identities, non-replay and authored source permissions. Each accepted command proposes a replacement; the host commits it atomically with event receipts, any due `NativeCombatActivityResolution` resource plan, and associated effects/state changes. No persistence, public execution route or permissive production authority is introduced.

Open an ordinary root activity, a verified discretionary Reaction at an eligible timing point, or a child response to the current top event. Before, provisional During (one or more exact checkpoints), and After windows are explicit. Event-triggered Reactions require the actual parent, exact window, trigger evidence and resource authorization; discretionary activation requires authored permission, never an implicit interrupt. Triggered effects are distinct from Reactions and do not inherently consume a Reaction. Default after timing, individual before/during exceptions and priority are verified from source and actual evidence by the host; the kernel does not invent trigger geometry or a priority rule.

Nested responses settle inside out. Closing a child of an unresolved parent requires explicit reevaluation before the parent progresses or another response opens. The verified reevaluation can continue, modify, delay, fail or cancel. Delay/fail/cancel are recorded as distinct outcomes, never a successful completion. A later resumed delayed activity requires a separately authorized occurrence referencing the prior activity; the host verifies its prior disposition and prevents duplicate payment/effects. After-resolution responses cannot reopen completed consequences. An authorized Close certifies that the applicable response window is settled; the returned closed frame is evidence for the host's event ledger, not a persistent Rules Core write.

A Reaction requires resource authorization independent of its trigger. The host verifies ordinary allowance through the shared activity evaluator or exact independently granted entitlement, including Full-Turn restrictions and any feature-specific timing. Opening a window or child is not itself a universal spend/refund point; the authority must verify the procedure's commitment point and atomically settle the applicable resource command at that point. No automatic spend, refund, additional Reaction or forced movement consequence is inferred.

## Boundaries

This is event sequencing and settlement, not authored trigger resolution. Ordinary opportunity attacks, Disengage, independent movement reactions, Ready, Delay initiative relocation, duration and individual effect execution are separate procedures. No universal before/during priority, geometry, refund or persistence policy is introduced. The depth bound is technical, not a gameplay limit. Host adapters must enforce source-specific facts, replay prevention, chosen encounter policy, exact resource receipts, and ordering of competing triggers; a matching ID is not authority.

Focused tests exercise nested before/during responses, reevaluation outcomes, after-resolution non-reopening, discretionary authorization, non-Reaction triggered effects and rejected stale or invalid events.
