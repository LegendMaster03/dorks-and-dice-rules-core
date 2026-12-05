# Shared effect timing and expiration

Status: shared deterministic timing evaluator; no new persistent-effect store or public mutation endpoint. Implements the approved December 3 duration semantics in native/rules/action-economy.json.

## Contract

- NativeEffectTiming.Evaluate accepts a verified live occurrence, canonical scope-wide elapsed game-world seconds and exact criterion evidence. The activation timestamp and source/target occurrence identities are preserved. FixedTime uses elapsed seconds; FixedRounds multiplies a whole positive round count by six seconds and adds it to activation. The clock must represent the equivalent point of activation; there is no automatic round-counter expiration, time-per-combatant assumption or wall-clock expiration. Adapters must supply canonical equivalent-position timestamps; the exact initiative-to-clock scheduler remains pending.
- TurnBoundary criteria bind a stable logical actor, occurrence and Start/End phase. Voluntary Delay retains the original deadline occurrence rather than rebinding to the destination; automatic restructuring preserves the logical deadline while its scheduling follows the resulting boundary. Exact current or historical boundary evidence must be verified. Missing evidence is not a guessed non-expiration. Ready uses its next-start occurrence through this contract.
- Conditional, maintenance-failure and explicit termination criteria reference authored requirements. Concentration is a maintenance requirement, not a duration unit. Any criterion suffices by default; explicit All requires all criteria. Missing relevant evidence returns evidence-required rather than claiming that the effect expired or remains valid. The owning procedure determines whether historical satisfaction or current simultaneous facts are relevant; the evaluator does not universally latch them. An empty criterion set has no automatic expiration. Instantaneous resolution does not create a timed effect by implication.
- The evaluator returns a proposal to retain or terminate, with per-criterion evidence; the owner verifies identity, exact live state and clock, applies termination atomically, and retains receipts. Termination does not inherently undo completed consequences. No universal death, rest, encounter-change or suppression reset.
- Recurrence remains an authored schedule and requires separate verified occurrence receipts. No universal recurring timing/frequency, no independent refresh for Delay or automatic restructuring, no recurrence inferred from a deadline.

## Existing lifecycle integration

NativeMagicalPersistence already owns magical occurrence state, scoped monotonic ticks, maintenance, expiry, receipts and suppression. Do not replace that state or create a second store. Its adapter must use a consistent clock conversion from the shared elapsed-world-time representation, map exact turn-relative criteria to its authorized lifecycle transition, and commit the resulting transition with the relevant host transaction. Conditions, features and equipment likewise retain their owning state. This commit is a common duration evaluator, not a completed scheduler, magic adapter, persistence integration or universal effect termination API.

## Next dependency

Ready needs the original next-turn start binding and a verified preparation/trigger/execution record; Delay needs a scheduler-backed boundary disposition, original recurring-effect occurrence receipts and destination resource refresh. Keep both separate from initiative grouping algorithms. Encounter-transition adjudication for unresolved turn-relative boundaries and exact equivalent-point scheduler are still pending.
