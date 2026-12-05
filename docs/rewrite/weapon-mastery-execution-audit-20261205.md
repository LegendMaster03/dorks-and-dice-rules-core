# Weapon and shield mastery execution audit — December 5, 2026

Current validated source revision: `ec55612e47486942c444e9399c554dbf640052a3` (original inventory at `99f7c0d5d7d2897fc078690ceb8620fc9484935c`) on the combined combat branch. This audit covers all 49 mastery IDs in the combined coverage register and reconciles the cited mechanics entry points and named tests against that revision. It does not change definitions, ranks, or weapon families. The full source definitions and derived unlocks remain in [the coverage register](weapon-mastery-coverage-20261204.md). Historical per-increment CI annotations there do not describe current execution status.

## Classification

- B — bounded composed receiving with a directly relevant focused regression: 46.
- P — applicable composed/profile path exists, but a trait-specific direct activation-to-consumption or ordered execution regression was not identified: 0.
- S — staging only for the relevant operation: 2.
- C — intentionally conditional with no currently approved native construction prerequisite: 1.

These are source/test coverage classifications, not claims of complete encounter execution. B does not imply both action budgets, both initiative models, all source types, parent closure, current CI success or production ownership. P does not prove absence of a regression elsewhere. The evidence column names actual tests in NativeEquipmentProfileTests.cs; some exercise the common consuming path using a fixture occurrence rather than actual trait activation. Existing ordinary combat receivers do not automatically complete an equipment-specific path. All 49 remain subject to the actual persistent owner, exact-revision atomic receiving and public ingress restrictions.

Validated baseline `ec55612e47486942c444e9399c554dbf640052a3`: all three workflows succeeded (220 host, 2,930 mechanics, 825 Python; Release build, structure, catalogs and Docker). All seven former P rows have actual named direct regressions at this revision. This supersedes the historical CI-pending and P-classification annotations below, not the production receiving boundaries. The original audit's intermediate mounted/Whirling Strike fixture failures were corrected before this baseline.

## Per-trait reconciliation

| Trait ID suffix | Class | Execution evidence | Regression evidence | Remaining boundary |
|---|---|---|---|---|
| quick-draw | B | PlanQuickDraw | QuickDrawCommitsExactAccessibleHoldingOnceWithoutOrdinaryInteraction | Durable custody. |
| cleave | B | PlanTechniqueCommitment; PlanTechniqueAttack | CleaveConstituentBindsOriginalHitAndHeavyCleaveTransfersOnlyActualExcess | Exceptional critical and parent completion. |
| hamstring | B | PlanTimedTechnique; PlanTechniqueAttack; PlanProjectileHit; NativeEquipmentTimedUse.Plan | TimedTechniqueReceivesCommittedChildAndExpiresAtWielderNextStart | Long-range policy and complete movement-owner enforcement. |
| flex | B | ResolveVerifiedItemAttackProfile; PlanMeleeCommitment | FlexSelectedOneHandProfileReceivesPaidOrdinaryDamage | Actual source/profile continuity and durable owner receiving. |
| heavy-cleave | B | PlanTechniqueCommitment; PlanTechniqueAttack | CleaveConstituentBindsOriginalHitAndHeavyCleaveTransfersOnlyActualExcess | Ordinary excess only; exceptional critical and parent completion. |
| push | B | PlanRiderContest | FoundationalRiderReceivesExactCompletedDamageAndCommitsUseOnContestFailure | Historical timed contest composition and full position owner. |
| shockwave | B | PlanTechniqueCommitment; PlanTechniqueContest | TechniqueContestReceivesExactContactAndConsequenceWithoutAnotherPayment | Whole multi-target parent and interruption disposition. |
| constant-vigilance | B | PlanConstantVigilance; PlanConstantVigilanceAttack | ConstantVigilanceBindsActualEntryToOnePaidMeleeAttack | Complete current movement owner and exceptional attacks. |
| whirling-strike | B | PlanTechniqueCommitment; PlanTechniqueAttack | WhirlingStrikeResolvesOrderedDistinctTargetsWithoutAnotherPayment | Both-policy fully settled parent completion; interrupted/unused constituent disposition and durable owner receiving. |
| disarming-strike | B | PlanDisarmingStrike | DisarmingStrikeReusesCommittedAttackTotalAndDropsExactHeldOccurrenceWithoutAdditionalCost | Compose actual custody loss and dependent weapon-hold break with rider; ordinary Disarm receiver is not that integration. |
| slow | B | PlanTimedMastery; NativeEquipmentTimedUse.Plan; NativeCombatTimedActivity | FoundationalTimedRiderReceivesActualPaidHitAndSubsequentUse | Actual live movement-owner enforcement and complete historical owner receiving. |
| long-tether | B | PlanPrecisionCommitment | PrecisionDeclarationsBindExactAttackBeforeRollWithoutChangingPersistentReachOrBetterThreshold; LongTetherManeuverUsesExactSelectedProcedureWithoutFabricatingAttackIdentity | Exact committed grant consumption through actual attack/physical procedure, not remote tether. |
| topple | B | PlanRiderContest | FoundationalRiderReceivesExactCompletedDamageAndCommitsUseOnContestFailure | Historical timed contest composition and unresolved Trip tie. |
| sweeping-trip | B | PlanTechniqueCommitment; PlanTechniqueContest | TechniqueContestReceivesExactContactAndConsequenceWithoutAnotherPayment | Whole multi-target parent; exact contact/contest history; ties. |
| weak-spot | B | PlanWeakSpot | WeakSpotIgnoresOnlyEligibleFlatReductionWithoutChangingPercentOrHitDamage | Interaction with separate defensive mitigation grant remains gated. |
| reeling-blow | B | PlanTimedTechnique; PlanTechniqueAttack; PlanProjectileHit; NativeEquipmentTimedUse.Plan | TimedTechniqueReceivesCommittedChildAndExpiresAtWielderNextStart; TimedMovementReactionRechecksReelingBlowBeforePayment | Long-range and complete nonmovement Reaction receiving. |
| focused-strike | B | PlanTimedMastery; NativeEquipmentTimedUse.Plan | FocusedStrikePaysBonusActionAndConsumesOnlyExactWeaponBeforeLogicalEnd | Owner complete live effect scope and paid attack receiving. |
| distant-striker | B | ResolveVerifiedItemAttackProfile; PlanProjectileRelease; PlanThrownRelease | DistantStrikerExtendedNormalRangeReceivesOneProjectile | Ordinary long-range policy and durable inventory/attack receiving. |
| vex | B | PlanTimedMastery; NativeEquipmentTimedUse.Plan; NativeCombatTimedRoll | FoundationalTimedRiderReceivesActualPaidHitAndSubsequentUse | Actual complete attack/effect scope and durable owner receiving. |
| deadeye | B | PlanPrecisionCommitment | PrecisionDeclarationsBindExactAttackBeforeRollWithoutChangingPersistentReachOrBetterThreshold | Exact historical critical declaration consumption; additional critical-range policy. |
| hail-of-ammunition | B | PlanTechniqueCommitment; PlanProjectileRelease; PlanProjectileContinuation; PlanProjectileHit | ProjectileTechniquesSettleOrderedTargetsWithIndependentOrSharedPhysicalExpenditure | Whole parent completion, interrupted expenditure and exceptional ammunition. |
| piercing-shot | B | PlanTechniqueCommitment; PlanProjectileRelease; PlanProjectileContinuation; PlanProjectileHit | ProjectileTechniquesSettleOrderedTargetsWithIndependentOrSharedPhysicalExpenditure | Whole parent completion, interrupted expenditure and exact line geometry. |
| sap | B | PlanTimedMastery; NativeEquipmentTimedUse.Plan; NativeCombatTimedRoll | FoundationalTimedRiderReceivesActualPaidHitAndSubsequentUse | Actual complete attack/effect scope and durable owner receiving. |
| quick-parry | B | Equipment response begin/settle; NativeVerifiedCombatAttack | EquipmentResponsePaysOnceAndDerivesActualScopedGrant | Actual reaction/attack owner; preserve existing scoped AC. |
| concussive-blow | B | PlanTimedMastery; NativeEquipmentTimedUse.Plan; NativeCombatTimedContest; NativeCombatTimedAbilityCheck | FoundationalTimedRiderReceivesActualPaidHitAndSubsequentUse | Actual complete ability-check/contest scope and durable owner receiving. |
| shattered-steel | B | PlanEquipmentSunder; PlanSunderExecution | SunderReceivesExactObjectDamageWithShatteredSteelAndImpactOnce | Actual object durability receiver; critical supplemental die composition. |
| speed-loader | B | PlanProjectileRelease; StageAmmunition | SpeedLoaderCommitsReloadWithinOneProjectileReleaseWithoutAnotherPayment | Durable ammunition/custody, exact integrated expenditure. |
| close-quarters-combat | S | StageOperationalMastery | OperationalMasteryRespectsTimingAndExistingStateOwners | Ordinary ranged close-range penalty policy and verified roll receiver; no independently approved penalty. |
| steady-loader | C | StageAmmunition; PlanReload; PlanProjectileRelease | SteadyLoaderRequiresExplicitConstructionExceptionAndRetainsReloadCost; SpeedLoaderCommitsReloadWithinOneProjectileReleaseWithoutAnotherPayment | No approved native construction fact; do not activate by default. |
| flurry | B | PlanTechniqueCommitment; PlanTechniqueAttack | TechniqueChildUsesPaidPlanAndSettlesExactAttackWithoutExtraSlot | Whole two-child completion/interruption disposition. |
| graze | B | PlanGraze | GrazeReceivesOnlyOrdinaryMissDamageWithoutHitOrAdditionalPayment | Full health consequence owner and exceptional miss policy. |
| vicious-strike | B | PlanViciousStrike | ViciousStrikeAddsExactlyOneIndependentBaseSizeDieBeforeMitigation | Exceptional direct-zero/critical consequence gates. |
| nimble-duelist | B | PlanPassiveEquipmentDefense; NativeVerifiedCombatAttack | PassiveEquipmentDefenseUsesExactLivePostureAndExistingAcCategories | Actual exact attack-scoped passive coverage. |
| skewer | B | PlanTechniqueAttack; PlanSkewer | SkewerReceivesCommittedPiercingChildAndEstablishesExactWeaponHoldWithoutSecondAttack | Historical check receiving and weapon-mediated Pin/Throw. |
| flexible-weaponry | B | PlanFlexibleWeaponry | FlexibleWeaponryIncorporatesExactSuccessorConfigurationIntoPaidAttack | Ranged configuration transition integration not established. |
| pull | B | PlanRiderContest | FoundationalRiderReceivesExactCompletedDamageAndCommitsUseOnContestFailure | Historical timed contest composition and full position owner. |
| wrap | B | PlanTechniqueCommitment; PlanTechniqueContest; NativeGrappleEquipmentSettlement | WrapOccupiesActualWeaponAndHandsAndUsesOrdinaryHoldLifecycle | Historical contact/contest receiving; weapon-mediated Pin/Throw. |
| pole-vaulter | S | StageOperationalMastery | OperationalMasteryRespectsTimingAndExistingStateOwners | Ordinary jump execution/clearance and expenditure; no automatic movement grant. |
| fortified-position | B | PlanPassiveEquipmentDefense; NativeVerifiedCombatAttack | PassiveEquipmentDefenseUsesExactLivePostureAndExistingAcCategories | Exact live brace and melee coverage at owner. |
| pike-wall | B | PlanPikeWall; NativeEquipmentTimedUse.Plan | ConstantVigilanceBindsActualEntryToOnePaidMeleeAttack; TimedMovementCommitsEffectiveSpeedAndActualDepartureWithoutExtraCost | Other authorized entry attack sources and complete movement enforcement. |
| battery-strike | B | PlanTechniqueCommitment; PlanTechniqueAttack; PlanBatteryStrike | PushTechniquesReceiveCommittedHitsAndConsequencesWithoutAnotherPayment | Whole two-child completion and historical contest receiving. |
| rapid-reload | B | PlanReload; StageAmmunition | ReloadCommitsAuthoredPaymentAndExactSupplyTransfer | Extended/special reload procedure and durable supply transfer. |
| redirect-strike | B | PlanRedirectStrike | RedirectStrikeRequiresActualOwnBlockToBeNecessaryForZeroDamage | Historical contest, complete position owner and unresolved Reposition size. |
| interception | B | Equipment response begin/settle; verified damage mitigation | EquipmentResponsePaysOnceAndDerivesActualScopedGrant | Actual scoped ally protection and durable damage transaction. |
| shield-slam | B | PlanTechniqueCommitment; PlanTechniqueAttack; PlanBatteryStrike / shield Push follow-up | PushTechniquesReceiveCommittedHitsAndConsequencesWithoutAnotherPayment; OrdinaryShieldBashUsesShieldTrainingAndOneAttackSlot | Historical contest and complete position owner. |
| bulwark | B | Equipment response begin/settle; verified damage mitigation | EquipmentResponsePaysOnceAndDerivesActualScopedGrant | Actual Block reduction and durable receiving. |
| shield-wall | B | PlanPassiveEquipmentDefense; NativeVerifiedCombatAttack | PassiveEquipmentDefenseUsesExactLivePostureAndExistingAcCategories | Actual nonstacking formation coverage. |
| concentrated-shot | B | PlanTechniqueCommitment; PlanProjectileRelease; PlanProjectileHit | ProjectileMasteriesCommitExactOrdinaryOpportunitiesAtomically; ConcentratedProjectileReceivesOneReleaseAndOneUnescalatedDiceSet | Provisional progression; exact owner and whole parent completion. |
| suppressive-shot | B | PlanTechniqueCommitment; PlanProjectileRelease; PlanProjectileHit; PlanSuppression; NativeEquipmentTimedUse.Plan | ProjectileMasteriesCommitExactOrdinaryOpportunitiesAtomically; SuppressionReceivesOrdinaryHitOrMissAndConsumesOnlyAtExactDepartureAttackOrExpiry | Provisional progression; exact departure/attack/expiry owner and whole parent completion. |

## Prioritized remaining independent work

1. Direct timed-rider activation/consumption and profile-to-paid-attack evidence gaps are closed at the validated baseline. Do not repeat those regressions as missing work.
2. Finish verifying fully settled projectile and contest parent receiving using actual typed terminal child and closure evidence. Commit `29783e5c2d6215e4efa721962393c323247f080c` extends existing Hail of Ammunition/Piercing Shot and Shockwave/Sweeping Trip sequences through separate parent Resolve and Close under both budgets, including incomplete/reordered/missing evidence, receipt alias and late refusal. Exact-head CI for that increment is separate. Interrupted, cancelled and unused constituents retain their existing adjudication boundary.
3. Reconcile existing equipment-specific contest and hit-rider receivers with the shared historical roll and atomic consequence paths, particularly Disarming Strike's dependent equipment loss, Push/Pull/Topple and weapon-mediated holds. Shared ordinary Disarm, Trip and Grapple receiving is not itself proof that equipment riders use them. Audit current ordinary range and configuration gates before broadening.
4. Preserve existing decisions: Close-Quarters Combat needs the ordinary close-range penalty policy before consumption; Pole Vaulter needs the jump procedure and exact geometry/expenditure; Steady Loader requires its authored construction prerequisite. Do not fill these with guessed rules. Verify whether applicable source definitions or other branch decisions already resolve each.
5. Reconcile all source-specific atomic owner contracts, including the existing limited hit execution receiver, against consumer contracts. No live authority is supplied by this audit.

## Acceptance boundary

This document closes the initial all-trait source/test coverage inventory, not the equipment implementation or final integrated acceptance. The remaining gameplay decisions must be consolidated, and representative execution must be retested at the final combined revision. Historical code candidates, focused fixture tests and a passing build are not durable encounter transactions.

## December 5 direct timed-rider regression increment

Eight new theory cases (Slow, Sap, Vex and Concussive Blow × both action policies) exercise actual ordinary melee commitment, timed attack roll, health settlement, nested historical-hit activation, closure and subsequent timed movement, attack or check. The exact occurrence from the activation is used instead of fixture-generated effects. Includes wrong recipient/trigger, replay, expiry, nonconsuming mental checks and owner refusal. Reclassify these four P rows only after exact-head CI; the receiver's actual owner still verifies the committed damaging-hit receipt, complete history and expiry. No change to gameplay rules.

## December 5 direct profile and Whirling Strike regressions

Six new paired cases exercise Flex one-handed selected d10 through ordinary melee payment and owner-verified damage; Distant Striker expanded normal range through actual single projectile expenditure and ordinary hit/miss; and Whirling Strike's ordered distinct targets through one Action, hit/miss, exact child settlement, reevaluation and ordinary event closure. These tests do not create a local dice-face verification model or a common authoritative parent completion receipt validator. Reclassify the remaining three P rows only after exact-head CI; actual source/profile continuity and all persistent receiving remain owner responsibilities.

## December 5 fully settled technique parent receiving

NativeEquipmentTechniqueCompletion checks the original paid declaration, exact ordered child identities, typed terminal melee/projectile/contest settlements, actual closed frames and distinct historical resolution/closure receipts. All authored constituents must have completed, including ordinary misses and unsuccessful contests. Resolve and Close remain separate, receive only new parent receipts and retain the activity read-only. Actual owner authorization verifies committed history and complete source-specific follow-ups; a fixture is not an authoritative receipt ledger. Whirling Strike's both-policy regression now uses this receiver and rejects incomplete/reordered evidence, replay aliases, stale/reevaluation states and late refusal. Projectile and contest branches still need dedicated parent-completion regressions. Interrupted, cancelled and unused child disposition remains gated. Exact-head CI required.

Validation update: the preceding foundational timed-rider revision `5ff962ce01fda60c8204629facdf4abccbc8b3bb` passed all three workflows (220 host / 2,924 mechanics). The profile/Whirling Strike revision `a65ad7f8b9031719807a7a5aecce960227b0ad4a` passed 2,928 of 2,930 mechanics tests, including both Flex and Distant Striker cases. Its two Whirling Strike failures were fixture assertions of object identity despite the existing individual-attack attempt updating the activity revision and AttackAttemptedThisTurn. The correction carries forward each actual activity candidate and checks unchanged resource budgets, no attack sequence, and recorded attempt. No gameplay changes. Revalidate the corrected combined revision including the new parent receiver.
