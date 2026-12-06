# Combat completion D — physical and spatial handoff

Date: 2026-12-05. **Partial implementation; not acceptance-ready.** Do not merge before exact-head validation and the remaining receiving work.

## Branch and revision

- Baseline: `ba185d759295e98edfe863efbd0900998f3ffaa9`.
- Assigned branch: `feature/combat-completion-d-physical-spatial`.
- Integration target: `feature/combat-foundation-resume-20261203`, PR #278.
- Draft workstream PR: #281.
- Exact final implementation revision before this documentation-only commit: `b347c5ac05b8aa6c55282b3b303b48fce55aaa0e`. The handoff commit cannot contain its own SHA; the exact documentation-inclusive head is the branch ref / PR head.
- No main, integration, consumer repository or other workstream branch mutation. No design register changes.

## Implementation increments

| Revision | Candidate receiving |
| --- | --- |
| `c6f6abaf74b4234d81cef89fd7160670ce0860eb` | Non-boundary ordinary Pin expiry shares boundary lifecycle logic; exact live activation, roots, clock, revisions, observation receipt and atomic owner gate. |
| `d2beac187309f57e59c1630a13bbf2fbf1d6b5c4` | Source-specific Pin speech elections and casting prerequisite adapter. |
| `8e64ff79f8ef8a3f46f6d8d35b1895148e3bab02` | Verified physical eligibility changes settle affected independent holds and linked roots; casting handoff tests. |
| `7de2d66fe36485a2a21aaa13a13efd00f628e0d4` | Cancel live paid Overrun movement child and stage exact pending bypass invalidation together. |
| `b347c5ac05b8aa6c55282b3b303b48fce55aaa0e` | Exact owner-verified jump hazard/fall consequence handoff; no universal falling formula. |

These are bounded mechanics and receiving candidates, not proof of persistence or runtime integration.

### Existing baseline inspected, retained rather than reimplemented

Paid ordinary Trip Reaction receiving, historical contact and contest evidence, scoped pending/completed Overrun bypass and split commitment, independently eligible Opportunity Attacks, interrupted path reevaluation, ordinary and extended Disengage, source-relative Grapple attack effects, ordinary Pin boundary expiry, compatible independent holds, forced displacement receiving, stable jump receiving and fractional standing distances, Pole Vaulter long-jump-only extension, mounted relationship procedures, cover/flanking modifiers. No new universal maneuver grants or refunds were added. A complete access and geometry audit remains outstanding; existing tests inspected are not newly executed tests.

## Changed files

Mechanics:
- `src/RulesCore.Mechanics/NativeGrapplePinLifecycle.cs`
- `src/RulesCore.Mechanics/NativeGrapplePinObservation.cs`
- `src/RulesCore.Mechanics/NativeGrapplePinSpeech.cs`
- `src/RulesCore.Mechanics/NativeGrappleEligibilitySettlement.cs`
- `src/RulesCore.Mechanics/NativePhysicalOverrunCancellation.cs`
- `src/RulesCore.Mechanics/NativeJumpResolution.cs`

Tests (all under `tests/RulesCore.Mechanics.Tests/`):
- `NativeGrapplePinObservationTests.cs`
- `NativeGrapplePinSpeechTests.cs`
- `NativeGrappleEligibilitySettlementTests.cs`
- `NativePhysicalManeuverResolutionTests.cs`
- `NativeEquipmentProfileTests.cs` (only existing Jump test extended; coordinate shared test-file merge with C/E).

No independent edits to shared attack, boundary or equipment technique files.

## Validation

Baseline GitHub workflows reported success: Validate Rules Core Rewrite Structure (47604059982), SRD Edition Review Catalogs (47604059977), Rules Core Phase 3B Public Native API CI (47604060001).

Added regressions for independent Pin roots and non-boundary timing, exact speech source and casting prerequisites, multiple simultaneous holds and physical eligibility changes, actual paid Overrun with competing Opportunity Attack and interrupted cancellation (existing composed fixture), exact jump hazard handoff (existing composed movement fixture), stale revisions, source/path mismatch and atomic refusal. Existing theory policies retained where fixtures already parameterize them. No claim of complete initiative-mode coverage.

**New tests not run.** Local environment had no .NET SDK and direct repository network access failed. GitHub API comparison confirms the five implementation commits and changed files. At implementation head `b347c5ac05b8aa6c55282b3b303b48fce55aaa0e`, Actions returned zero workflow runs. Existing workflows automatically trigger on main, not this integration-target PR. Manual workflow dispatch exists in YAML but is not exposed by the available connector. No CI configuration or PR target was changed to circumvent this. Compilation and full validation are pending; static inspection does not establish passing tests. Required-reading files were fetched with targeted excerpts and source inspection; exhaustive design/access audit was not completed.

From an authorized environment with GitHub CLI, dispatch the existing workflows on the assigned branch and inspect results for the exact documentation-inclusive head:

```sh
for workflow in validate.yml srd-edition-review.yml phase3b-native-public-api-ci.yml; do
  gh workflow run "$workflow" --repo LegendMaster03/dorks-and-dice-rules-core --ref feature/combat-completion-d-physical-spatial
done
```

Run complete repository validation according to the existing workflows; correct introduced defects before readiness. Do not merge on the basis of baseline success.

## Exact interface and patch requests for E

### B — shared timed activity / movement / event ownership

- In `NativeCombatTimedActivity.cs`, inspect `NativeCombatTimedActivityPlan` and `PlanMovementReaction`. The existing `NativeMovementInterruptionResolution.Begin` returns a paid `Trip` grant, but the timed activity plan projects only `OrdinaryAttack`. Append an optional `NativeMovementTripGrant? Trip` and propagate the exact committed grant alongside the existing ordinary attack. Retain receipt identities, committed costs, timed effects and owner atomic gate; do not convert Trip to an ordinary attack or debit the Reaction twice.
- Route actual non-boundary clock observations through `NativeGrapplePinObservation.Plan` using current relationship/condition revisions, actual clock and activation evidence, and atomic observation/root replacement. Existing ordinary boundary receiving stays unchanged.
- Route cancellation of a live paid Overrun passage through `NativePhysicalOverrunCancellation.Plan` and implement `INativeOverrunCancellationAuthority.LoadPendingOverrun` / `CanReceiveCancellationAtomically`. Verify the current owner-retained historical contest and passage receipt, actual previous movement and all already settled consequences. Claim the cancellation command and invalidate precisely the pending bypass together with event state. Do not issue a completed bypass, refund the Action, replay rolls, or erase a paid opposing Reaction. Use existing After window and parent close/reevaluation flow. A child already terminal through another path must be reconciled by its actual receipt owner; the new adapter intentionally rejects already terminal events.
- Keep both resource experiments and both initiative modes. Complete additional composed testing of actual resumed, modified, failed and cancelled movement in the host; do not infer stop/refund from interruption.

### Casting / condition execution ownership

- `NativeGrapplePinSpeech.Resolve` takes current exact roots, active Pin activation, pinner-specific silence elections and activity identity. Bind ordinary speech activity to this output and actual owner verification; silence if any applicable active source elects to silence. No global silence flag independent of the hold.
- `NativeCastingLifecycle.Resolve` currently uses `NativeConditionEffects.CastingRestrictions` for condition gate. Receive `NativeGrapplePinCasting.Plan` at verified component preflight; actual method, components after approved waivers, held material/focus evidence and governing spell level must come from the existing casting owner. If allowed by the adapter, receive its `NativePinCastingCheckHandoff` at DC 20 + verified spell level. Bind the real applicable concentration check receipt to caster, spell, event, source Pin IDs and revisions. No invented governing check/save or tier mapping. Keep other condition restrictions and existing casting phase, cost, interruption and component settlement. Do not globally skip `condition.pinned` or treat an adapter result as cast permission. No integrated casting lifecycle change was made here.

### C — equipment / physical relationship owner

- `NativeGrappleEligibilitySettlement.Plan` receives owner-authorized actual transitions (source event and evidence, affected actors, per-hold before/after anatomy, functional limb, size, contact and reach facts). Settle only ineligible holds through existing Break and exact condition occurrence changes. Receive all related state atomically. Weapon-bound grip loss is explicitly deferred to `NativeGrappleEquipmentSettlement.PlanLoss`; compose exact equipment loss/custody and linked roots without duplicating removal. Preserve existing weapon-specific size exceptions and do not grant weapon-mediated Pin universally.
- Coordinate shared equipment test-file merge for Jump fixture additions.

### A — verified attack / damage delivery

- `NativePositionDefense.Resolve` already applies cover/flanking/perception modifiers. `NativeVerifiedCombatAttack` remains unchanged. Add exact verified selected guessed-location identity and actual target occupancy/path evidence at delivery, after appropriate commitment; a wrong location must miss regardless of roll, with no damage, while retaining committed costs and other actual consequences. Preserve source-specific independent miss chances, total-cover direct-delivery restrictions and scoped authored exceptions. Do not make a guessed-location miss into a pre-payment rejection or infer position from adjacency.
- Require complete current geometry and position revisions for attack reach, ranged distance, hostile melee reach, and qualifying ally/opposite-side threat. Verify actual occupancy and perception; use existing modifiers (+2/+5 cover, +2 melee flank once). This delivery adapter and comprehensive tests remain unimplemented.

## External consequences and persistent dependencies

- `NativeJumpConsequenceHandoff` contains encounter, actor, actual Jump event, source rule, position owner and revision, activity/event/grapple/effect revisions, exact external procedure and source occurrence, verified path evidence, actual jump distance, actual movement cost and stable-landing status. It returns `receiver-required` without a movement or execution envelope. The receiving owner must verify all evidence, receive completed path/expenditure, applicable hazard/fall and resulting effects atomically. Do not charge the movement twice, invent falling damage, or award extra jump distance. No external environmental procedure was authored.
- Mounted and bracing: existing mounted procedures and support observations inspected; complete actual mounted displacement/dismount, support departure, falling source and dependent relationship settlement still require implementation. Use actual rider/mount relationship, support and source occurrence identities, position/relationship/condition/effect revisions, exact paths and relevant authorized fall procedure. This is a remaining interface requirement, not a completed typed mounted receiver.
- Persist exact source elections, observation receipts, pending Overrun invalidation, completed movement and independent relationship roots via existing authorized owners; no new persistent stores were introduced.
- Actual movement cost/effective Speed composition (all independent terrain, squeeze, additive/multiplicative modifiers), complete geometry/perception, guessed-location delivery, ordinary flanking receiving, full maneuver access audit, and broader mounted/brace receiving remain outstanding or baseline-only. Do not label D complete. Remaining independently implementable portions must be completed after build/test access is available; owner-dependent portions need explicit integration and acceptance.

## Acceptance disposition

Partial draft. No design changes, new general permissions, or main/integration modifications. Verify exact branch head, compile and run all workflows, resolve remaining gaps and integrate with A/B/C/E before merge or playtest-readiness claim.
