# Combat completion D — physical and spatial handoff

Date: 2026-12-05. **Partial implementation; not acceptance-ready.** Do not merge before exact-head validation and the remaining receiving work.

## Branch and revision

- Baseline: `ba185d759295e98edfe863efbd0900998f3ffaa9`.
- Assigned branch: `feature/combat-completion-d-physical-spatial`.
- Integration target: `feature/combat-foundation-resume-20261203`, PR #278.
- Draft workstream PR: #281.
- Exact final implementation revision before this documentation-only commit: `88c26b910c050141d0b42e9ab54dbba563d38ae2`. The handoff commit cannot contain its own SHA; the exact documentation-inclusive head is the branch ref / PR head.
- No main, integration, consumer repository or other workstream branch mutation. No design register changes.

## Implementation increments

| Revision | Candidate receiving |
| --- | --- |
| `c6f6abaf74b4234d81cef89fd7160670ce0860eb` | Receive ordinary Pin expiry at verified non-boundary clock observations |
| `d2beac187309f57e59c1630a13bbf2fbf1d6b5c4` | Resolve source-specific Pin speech and stage casting restrictions |
| `8e64ff79f8ef8a3f46f6d8d35b1895148e3bab02` | Receive verified physical eligibility changes against independent Grapple holds |
| `7de2d66fe36485a2a21aaa13a13efd00f628e0d4` | Receive cancelled paid Overrun passage and exact bypass invalidation |
| `b347c5ac05b8aa6c55282b3b303b48fce55aaa0e` | Expose verified jump hazard consequence handoff without inventing falling rules |
| `eab3a411e08207ebf3df5fb181c1b93008d5b0a1` | Receive post-Shake Off brace departure against staged save revision |
| `eeb98f10ee545aaa5f159be4139f758e724195a2` | Compose actual movement terrain and carried rider paths with timed commitment and hold receiving |
| `d97241759d83a8dcaf23630a88d019c09735ea13` | Exercise mixed terrain, nested carriers and independent holds under both action policies |
| `6d6535037c821bc6be9afd8b2a00874706b2c097` | Project verified attack geometry and receive paid incorrect-location misses |
| `f74b1c330637a00fe60f9c7bf3f1a179af18bd2c` | Test position projection and actual paid guessed-location misses |
| `f59230ca5143de905f372df4e0c98d2b9a950e68` | Enforce acquired maneuver grants and remove standalone Drag execution |
| `791501bcdc070929db283433681300f3b66678cf` | Require exact acquired Feint and Throw capability occurrences |
| `3ebb872c8ebd6f8ac2c0c58b393e9c4987540ca3` | Resolve source-scoped effective Speed with timed mastery and native condition factors |
| `dc0e9fefc9190eb31f0c6353830b5484d122b451` | Exercise Speed modifier order, nonstacking mastery, exhaustion and hard caps |
| `9d4b223c76ab44f83992f0f4eb5cec1639ed49f2` | Reconcile existing precision Trip fixture and harden new spatial observation guards |
| `af48095e9b72f22ecfbf53f667dfad2ba6915918` | Receive actual mounted support loss and source-authorized landing handoffs |
| `88c26b910c050141d0b42e9ab54dbba563d38ae2` | Exercise actual support loss, retained riders, dependent brace and fall handoff |

These are bounded mechanics and receiving candidates, not proof of persistence or runtime integration.

### Existing baseline inspected, retained rather than reimplemented

Paid ordinary Trip Reaction receiving, historical contact and contest evidence, scoped pending/completed Overrun bypass and split commitment, independently eligible Opportunity Attacks, interrupted path reevaluation, ordinary and extended Disengage, source-relative Grapple attack effects, ordinary Pin boundary expiry, compatible independent holds, forced displacement receiving, stable jump receiving and fractional standing distances, Pole Vaulter long-jump-only extension, mounted relationship procedures, cover/flanking modifiers. No new universal maneuver grants or refunds were added. A complete access and geometry audit remains outstanding; existing tests inspected are not newly executed tests.

## Changed files

- `docs/rewrite/combat-completion-d-handoff-20261205.md` (added)
- `src/RulesCore.Mechanics/NativeFeintExecution.cs` (modified)
- `src/RulesCore.Mechanics/NativeFeintResolution.cs` (modified)
- `src/RulesCore.Mechanics/NativeGrappleEligibilitySettlement.cs` (added)
- `src/RulesCore.Mechanics/NativeGrapplePinLifecycle.cs` (modified)
- `src/RulesCore.Mechanics/NativeGrapplePinObservation.cs` (added)
- `src/RulesCore.Mechanics/NativeGrapplePinSpeech.cs` (added)
- `src/RulesCore.Mechanics/NativeGrappleResolution.cs` (modified)
- `src/RulesCore.Mechanics/NativeJumpResolution.cs` (modified)
- `src/RulesCore.Mechanics/NativeMountedExecution.cs` (modified)
- `src/RulesCore.Mechanics/NativeMountedSupportLoss.cs` (added)
- `src/RulesCore.Mechanics/NativeMovementSpatialExecution.cs` (added)
- `src/RulesCore.Mechanics/NativeMovementSpeedResolution.cs` (added)
- `src/RulesCore.Mechanics/NativePhysicalManeuverResolution.cs` (modified)
- `src/RulesCore.Mechanics/NativePhysicalOverrunCancellation.cs` (added)
- `src/RulesCore.Mechanics/NativePositionAttackReceiving.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativeEquipmentProfileTests.cs` (modified)
- `tests/RulesCore.Mechanics.Tests/NativeFeintResolutionTests.cs` (modified)
- `tests/RulesCore.Mechanics.Tests/NativeGrappleEligibilitySettlementTests.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativeGrapplePinObservationTests.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativeGrapplePinSpeechTests.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativeGrappleResolutionTests.cs` (modified)
- `tests/RulesCore.Mechanics.Tests/NativeMountedResolutionTests.cs` (modified)
- `tests/RulesCore.Mechanics.Tests/NativeMountedSupportLossTests.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativeMovementSpatialExecutionTests.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativeMovementSpeedResolutionTests.cs` (added)
- `tests/RulesCore.Mechanics.Tests/NativePhysicalManeuverResolutionTests.cs` (modified)
- `tests/RulesCore.Mechanics.Tests/NativePositionAttackReceivingTests.cs` (added)

The shared `NativeEquipmentProfileTests.cs` changes are limited to the Jump consequence and explicit precision Trip grant fixtures; coordinate C/E reconciliation. No independent changes to shared attack, boundary, timed activity or equipment technique files.

## Validation

Baseline GitHub workflows reported success: Validate Rules Core Rewrite Structure (47604059982), SRD Edition Review Catalogs (47604059977), Rules Core Phase 3B Public Native API CI (47604060001).

Added regressions for independent Pin roots and non-boundary timing, exact speech source and casting prerequisites, multiple simultaneous holds and physical eligibility changes, actual paid Overrun with competing Opportunity Attack and interrupted cancellation (existing composed fixture), exact jump hazard handoff (existing composed movement fixture), stale revisions, source/path mismatch and atomic refusal. Existing theory policies retained where fixtures already parameterize them. No claim of complete initiative-mode coverage.

Additional regressions exercise staged post-Shake Off brace departure, ordinary movement across mixed terrain and carried riders (including nested carriers), exact hold breaks, verified geometry and paid incorrect-location misses, rejection of missing acquired maneuver grants, absence of standalone Drag execution, structured Speed factors, nonstacking Slow/Hamstring, exhaustion and hard caps, and actual mounted support loss/authorized fall handoff. Both action-resource policies are represented in the added theory fixtures. Initiative-mode coverage and full execution are not established.

**New tests not run.** Local environment had no .NET SDK and direct repository network access failed. GitHub API comparison confirms the implementation and test commits and changed files. At implementation head `88c26b910c050141d0b42e9ab54dbba563d38ae2`, Actions returned zero workflow runs. Existing workflows automatically trigger on main, not this integration-target PR. Manual workflow dispatch exists in YAML but is not exposed by the available connector. No CI configuration or PR target was changed to circumvent this. Compilation and full validation are pending; static inspection does not establish passing tests. Required-reading files were fetched with targeted excerpts and source inspection; exhaustive design/access audit was not completed.

From an authorized environment with GitHub CLI, dispatch the existing workflows on the assigned branch and inspect results for the exact documentation-inclusive head:

```sh
for workflow in validate.yml srd-edition-review.yml phase3b-native-public-api-ci.yml; do
  gh workflow run "$workflow" --repo LegendMaster03/dorks-and-dice-rules-core --ref feature/combat-completion-d-physical-spatial
done
```

Run complete repository validation according to the existing workflows; correct introduced defects before readiness. Do not merge on the basis of baseline success.

## Exact interface and patch requests for E

### B — shared timed activity / movement / event ownership

- Integrate `NativeMovementSpatialExecution` at actual ordinary movement commitment: load owner-verified subdivided paths, terrain classifications, squeeze, occupied passage/end eligibility, actual carried rider movement and all affected hold dependencies; receive the timed movement, dependent relationship/condition updates and position changes as one owner transaction. Only the mover pays for carried movement. Do not create a second position store or infer geometry from adjacency.
- Receive `NativeMovementSpeedResolution` in shared `NativeCombatTimedActivity.PlanMovement`, which still consumes a precomputed effective Speed. Supply exact applicable source modifiers and canonical condition occurrences, exhaustion level, and retained timed mastery effects; use the structured result without applying Slow/Hamstring twice. Preserve additive-before-multiplicative order, independent terrain costs, hard caps, and fractions. No change to the B-owned shared file was made here.

- In `NativeCombatTimedActivity.cs`, inspect `NativeCombatTimedActivityPlan` and `PlanMovementReaction`. The existing `NativeMovementInterruptionResolution.Begin` returns a paid `Trip` grant, but the timed activity plan projects only `OrdinaryAttack`. Append an optional `NativeMovementTripGrant? Trip` and propagate the exact committed grant alongside the existing ordinary attack. Retain receipt identities, committed costs, timed effects and owner atomic gate; do not convert Trip to an ordinary attack or debit the Reaction twice.
- Route actual non-boundary clock observations through `NativeGrapplePinObservation.Plan` using current relationship/condition revisions, actual clock and activation evidence, and atomic observation/root replacement. Existing ordinary boundary receiving stays unchanged.
- Route cancellation of a live paid Overrun passage through `NativePhysicalOverrunCancellation.Plan` and implement `INativeOverrunCancellationAuthority.LoadPendingOverrun` / `CanReceiveCancellationAtomically`. Verify the current owner-retained historical contest and passage receipt, actual previous movement and all already settled consequences. Claim the cancellation command and invalidate precisely the pending bypass together with event state. Do not issue a completed bypass, refund the Action, replay rolls, or erase a paid opposing Reaction. Use existing After window and parent close/reevaluation flow. A child already terminal through another path must be reconciled by its actual receipt owner; the new adapter intentionally rejects already terminal events.
- Keep both resource experiments and both initiative modes. Complete additional composed testing of actual resumed, modified, failed and cancelled movement in the host; do not infer stop/refund from interruption.

### Casting / condition execution ownership

- `NativeGrapplePinSpeech.Resolve` takes current exact roots, active Pin activation, pinner-specific silence elections and activity identity. Bind ordinary speech activity to this output and actual owner verification; silence if any applicable active source elects to silence. No global silence flag independent of the hold.
- `NativeCastingLifecycle.Resolve` currently uses `NativeConditionEffects.CastingRestrictions` for condition gate. Receive `NativeGrapplePinCasting.Plan` at verified component preflight; actual method, components after approved waivers, held material/focus evidence and governing spell level must come from the existing casting owner. If allowed by the adapter, receive its `NativePinCastingCheckHandoff` at DC 20 + verified spell level. Bind the real applicable concentration check receipt to caster, spell, event, source Pin IDs and revisions. No invented governing check/save or tier mapping. Keep other condition restrictions and existing casting phase, cost, interruption and component settlement. Do not globally skip `condition.pinned` or treat an adapter result as cast permission. No integrated casting lifecycle change was made here.

### C — equipment / physical relationship owner

- `NativeGrappleEligibilitySettlement.Plan` receives owner-authorized actual transitions (source event and evidence, affected actors, per-hold before/after anatomy, functional limb, size, contact and reach facts). Settle only ineligible holds through existing Break and exact condition occurrence changes. Receive all related state atomically. Weapon-bound grip loss is explicitly deferred to `NativeGrappleEquipmentSettlement.PlanLoss`; compose exact equipment loss/custody and linked roots without duplicating removal. Preserve existing weapon-specific size exceptions and do not grant weapon-mediated Pin universally.
- Supply owner-retained acquired grants through `INativePhysicalManeuverAuthority.LoadCapability`, and the new exact Feint and Grapple Throw capability loaders. Grant identity, source, actor, target or hold, operation and current revisions must agree. Default absence fails closed. Reposition, Bull Rush, Overrun and explicit attack-replacement Trip are gated; ordinary movement Trip remains distinct. Standalone Drag execution is rejected; shared arithmetic remains for compatibility. Do not restore generic access. Coordinate Disarm/Sunder and Charge grant verification in the respective C/B/A-owned execution paths. Dirty Trick remains individually authored. No universal weapon-mediated Pin/Throw permission was added.
- Coordinate shared equipment test-file merge for Jump and precision Trip fixture additions.

### A — verified attack / damage delivery

- `NativePositionAttackReceiving` now projects verified exact attack geometry into existing defense facts, and stages paid incorrect-location misses using actual selected location, occupancy, position revision, paid entitlement and terminal event. Wire A-owned attack delivery and applicable save geometry through the actual owner; `NativeVerifiedCombatAttack` remains unchanged. Receive the incorrect-location terminal candidate without damage, preserving committed costs and prior consequences. Preserve source-specific independent miss chances, total-cover direct-delivery restrictions and scoped authored exceptions. Do not make a guessed-location miss into a pre-payment rejection.
- Load actual reach, ranged distance, hostile melee reach, perception, cover and qualifying ally/opposite-side threat evidence through authorized position owners; use existing modifiers (+2/+5 cover, +2 melee flank once). The adapter and regression fixtures exist; production delivery/save integration and actual geometry ownership remain outstanding.

## External consequences and persistent dependencies

- `NativeJumpConsequenceHandoff` contains encounter, actor, actual Jump event, source rule, position owner and revision, activity/event/grapple/effect revisions, exact external procedure and source occurrence, verified path evidence, actual jump distance, actual movement cost and stable-landing status. It returns `receiver-required` without a movement or execution envelope. The receiving owner must verify all evidence, receive completed path/expenditure, applicable hazard/fall and resulting effects atomically. Do not charge the movement twice, invent falling damage, or award extra jump distance. No external environmental procedure was authored.
- Mounted and bracing: `NativeMountedExecution` receives post-Shake Off brace departure against staged pre-save brace revision, preserving the original save entitlement. `NativeMountedSupportLoss` receives verified actual source-authorized loss of support, retained unaffected relationships, completed landing evidence, dependent brace and hold transitions, and exact position dependencies. Its `NativeMountedFallHandoff` returns an explicit pending external consequence when the actual fall or hazard is not settled. Do not infer universal falling or automatically add Prone/damage. The existing source/position/relationship owners must verify and settle the actual path and all dependent consequences atomically; no falling/environmental formula or persistent store added.
- Persist exact source elections, observation receipts, pending Overrun invalidation, completed movement and independent relationship roots via existing authorized owners; no new persistent stores were introduced.
- Ordinary mixed-terrain and carried movement, structured Speed, geometry and paid guessed-location receiving, acquired maneuver gates and mounted support-loss receiving now have bounded implementation and regression fixtures. Remaining gaps include shared owner integration described above, independently authored special maneuver/source permissions, actual spellcasting check settlement, complete access and geometry audit, exact-head compilation and validation, and actual host/initiative/event sequences. These adapters are not evidence of live persistent receiving. Do not label D complete.

## Acceptance disposition

Partial draft. No design changes, new general permissions, or main/integration modifications. Verify exact branch head, compile and run all workflows, resolve remaining gaps and integrate with A/B/C/E before merge or playtest-readiness claim.
