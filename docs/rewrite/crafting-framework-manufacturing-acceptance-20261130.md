# Manufacturing acceptance matrix — Workstream D

## Candidate and evidence

The original assignment requires actual Manufacturing execution through Foundation, not isolated arithmetic or demonstration handlers. The implementation at `35a80b84ac47558e027669fe77d5d821db308fa0` passed both complete repository workflows:
- [Structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46549602388)
- [Complete native API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46549602439)

The tests below register the real NativeManufacturingProcedure and execute through NativeCraftingFramework, with an independently supplied fixture authority. Persistent tests simulate the consumer atomically committing the returned ledger, evidence receipts and activity revision. They do not certify a production storage adapter. A further alternate-material/duplicate-use test at `786e2ef4d87e477d98e2235bb92f81a3cde6257c` needs exact-head CI.

P = NativeManufacturingProcedureTests; A = NativeManufacturingActivityTests; I = NativeCraftingDestinationEligibilityTests. Passed refers to the exact validated candidate above, not all subsequent commits.

| Assignment scenario | Evidence | Status |
|---|---|---|
| 1. Ordinary checkless production | P.ChecklessBatchUsesExactAllocationAndNoActivityOrQuirk | Passed |
| 2. Authoritative capabilities | P.ActualCheckedProductionUsesNativeLevelAndEveryGraduatedBoundary; NativeRollModesAndIndependentModifierAreApplied; ManualDiceMustBeAuthorizedAndCannotReplaceNativeAbility; ActivityAbilityOverrideRequiresExplicitRecipeAuthorization | Passed |
| 3. Alternative and combined Competencies | P.CombinedCompetencyRequirementsUseEffectiveLevels; AlternativeCompetencyChoiceIsExplicit | Passed |
| 4. Independently qualified participants | P.MultipleParticipantsAreIndependentlyQualified; MappedCollaborativeChecksUseSeparateVerifiedPerformersAndQualifications | Passed |
| 5. Every graduated outcome boundary | P.ActualCheckedProductionUsesNativeLevelAndEveryGraduatedBoundary (parameterized) | Passed |
| 6. Functional products carrying flaws | P.ActualCheckedProductionUsesNativeLevelAndEveryGraduatedBoundary; A.CheckedStageWaitsForFlawEvidenceAndPublishesFunctionalProduct | Passed |
| 7. Catastrophic resource consequences | P.CatastropheAbortsWholeExplicitCheckedBatch; A.CatastropheTerminatesWithoutProductAndConsumesDueMaterials; AuthoredRestartConsumesFailedAttemptAndRequiresNewWorkAndEvidence; CatastrophicTerminalStageAccountsForUnrelatedIntermediateStock | Passed |
| 8. Multistage refining and assembly | A.StagedProductionResumesAndPublishesOnlyAtAuthorizedBoundaries; CanonicalAlchemicalActuatorRecipeTopologyConservesIntermediateAndRetainedMaterial | Passed |
| 9. Concurrent production | A.IndependentStagesCanOverlapWithDisjointCohortsButNotDuplicateLabor | Passed within Manufacturing |
| 10. Interrupted/resumed production | A.StagedProductionResumesAndPublishesOnlyAtAuthorizedBoundaries; UnattendedElapsedRequiresExplicitPolicyAndGrantsNoLabor; ResumptionRejectsOverlappingWindowAndInsufficientPoolWithoutEffects | Passed |
| 11. Recurring fuel/resource expenditure | A.RecurringFuelTracksOperatingPeriodsNotSessionCount (started/completed); P.ImmediateAbstractCostUsesExactVerifiedPoolWithoutAnActivity | Passed |
| 12. Batch resource accounting | P.ChecklessBatchUsesExactAllocationAndNoActivityOrQuirk; ExplicitMappedChecksProduceDistinctOccurrencesWithoutDuplicatingMaterialCosts; A.PersistentMappedChecksPublishIndividuallyQualifiedBatchAtStageCompletion | Passed |
| 13. Inherent magical material properties without Enchanting | P.ActualManufacturingSeparatesApplicabilityTransferPermissionAndDestinationEligibility; A.ActualAssemblyTransfersIntactIntermediateQuirkAndInherentPropertyOnlyWithHistory | Passed for exact authored properties |
| 14. Qualification and destination eligibility | P.RecordedPropertyQualificationDoesNotAuthorizeImplicitLoss; HarvestIdentityAloneDoesNotProveOccurrenceProvenance; CheckedInheritedPropertyIsRevalidatedAgainstGeneratedQuality; I.OrdinaryTransferSeparatesQualificationAuthorizationAndDestination | Passed |
| 15. Authorized quirk propagation without duplication | A.ActualAssemblyTransfersIntactIntermediateQuirkAndInherentPropertyOnlyWithHistory; I.IntactTransferUsesRecipeAndQuirkValidationWithinFoundation | Passed on v7; Q-01 combined validation outstanding |
| 16. Creator-derived properties | P.RetainedCompositionAndCapturedDynamicCreatorValuesUseExistingProperties; OutcomeDerivedPropertyUsesActualCheckMargin | Passed for exercised derivations |
| 17. Matching relic provenance and conditional retries | P.OrdinaryRelicUsesVerifiedHistoryAndAuthoredFailureDisposition; FailedRelicAttemptCannotRetryWithOnlyOldFragments; WrongRelicOriginCannotQualifyEvenWhenDefinitionMatches; MagicalRelicUsesExplicitRarityAndMatchingFragmentsWithoutHistoryRoll | Passed |
| 18. Reworking preserves unrelated quirks | P.ActualReworkingMayWorsenQualityWithoutAccumulatingOrReplacingEnchantments; ReworkingCatastropheDestroysTargetOnlyWhenAuthored; ReworkingRejectsStaleRevisionBeforeCheck | Passed |
| 19. Abandonment preserves authorized completed work | A.AbandonmentRequiresExplicitDispositionAndDoesNotRepublishCompletedAwards | Passed |
| 20. Composed child provisional consequences | P.RealManufacturingChildReturnsProvisionalIntermediateToParent; ParentFacingAssociatedAbilityUsesSameAuthoredSelectionPolicy; A.PersistentChildResumesFromParentProgressAndPublishesOnlyThroughRoot; CheckedPersistentChildKeepsPhysicalQualityAndCommitsOnlyThroughParent | Passed with synthetic parent and real Manufacturing; actual D/E composition remains separate |
| 21. Duplicate evidence/resource/completion rejection | P.PriorExclusiveEventAndUnverifiedSelectionFailClosed; WrongQuantityHasNoCommittableConsequences; A.StagedProductionResumesAndPublishesOnlyAtAuthorizedBoundaries; IndependentStagesCanOverlapWithDisjointCohortsButNotDuplicateLabor | Passed for those cases; new duplicate-use/alternate-material test awaits CI |
| 22. Unsupported mechanics have no committable consequences | P.UnsupportedAuthoredMechanicAndActivityDoNotFallBackToCheckless; MissingQuirkPolicyDoesNotTurnFlawedProductionIntoOrdinarySuccess; CheckedBatchCannotInferDestinationMapping; A.PartialBatchCannotPublishWithoutAuthorization; ComposedStateCannotBeInjectedThroughRootConfiguration | Passed |
| 23. Canonical inventory/item compatibility | P.CanonicalInventoryDefinitionsSurviveActualManufacturingAndProjection; A.CanonicalAlchemicalActuatorRecipeTopologyConservesIntermediateAndRetainedMaterial | Passed (compatibility fixtures, not gameplay recipe approval) |

## Mechanical reference review

- Heliana's Guide to Monster Hunting v2.02, printed pp. 106–107, 113–115: material, equipment, task ability and time are distinct inputs; work can be interrupted; Forging's physical ability is reused for its paired magical check; physical and magical quality remain independent; the graduated margin table and replacement of prior quality during reworking agree with the approved provisional policy. The Core design takes precedence: no automatic tool proficiency bonus/disadvantage, universal purchase-price fraction, mandatory check, weighted averaging of contributor rolls, universal workday/exhaustion or price modifier is adopted.
- Bombuku's Notebook of Knowhow v1.00, printed pp. 51–53: manufacturing tables illustrate distinct authored material costs, alternative tool choices, batch quantities, task DCs, time and product weight. The Core supports these dimensions independently, but imports no item tables, costs, times, DCs or mechanics specific to the book's equipment.
- World of Warcraft — Professions and Crafting: the exact linked 5e.tools chapter returned HTTP 403. The accessible official overview, https://www.dndbeyond.com/posts/2257-starting-a-life-in-azeroth-with-professions-and , supports progression-based production capabilities and profession prerequisites, but is not sufficient to independently verify the detailed fragment retry rule. The merged NativeRelicAssembly and approved assignment remain the source of truth for that rule. Exact chapter review is outstanding; no claim of full third-party reference acceptance.

## Parallel validation and external dependencies

Validation-only [PR #250](https://github.com/LegendMaster03/dorks-and-dice-rules-core/pull/250), `validation/crafting-deg-manufacturing-20261130`, exact initial combined commit `9926283f0fad4b60a91f1d0b5756149186d214cd`, includes D `35a80b84ac47558e027669fe77d5d821db308fa0`, E `25e2751d9187b7d57403b8c5b8494c4e6028b89d`, and G `6f33e0398f3bb55fd64014efabbaa52bc7ea4e8a`. Changed paths are disjoint relative to the common baseline. The combined branch is not a merge candidate. It is intended to identify compatibility defects with Q-01's new shared production receipts and all three actual handlers. Both full workflows have been requested; no combined acceptance claim before verified results. A green combined suite alone is not proof of actual cross-procedure transfer or concurrency.

Manufacturing owns I-02, E owns Q-01, and G owns meal representation. Preserve exact producer receipts, occurrence attribution and separately applicable allowance IDs in the combined implementation; no manufactured history from current quirks or current potency. A real consumer must atomically persist exact character/item revisions, all allocations and consequences, prior exclusive event uses, activity/child state, relic attempt/acquisition history, and production/allowance provenance. No production registration or consumer migration was performed.

The existing 26 Construct material and ingredient identities cover the inspected canonical recipe inputs. A separate inventory item identity/mapping may be required if an origin component is intended for standalone inventory rather than composed provisional stock. Raw harvest/refined/Construct unit conversion and material acquisition recipes require actual authored definitions. No aliases added. Construct recipe quotation does not authorize execution. Forging and Construct migration remain out of scope.

Remaining limitations: explicit independently costed partial success within a single atomic checked batch, split property-bearing stock, finer overlapping attendance, quirk-free redo and persistent restoration/rework variants are not implicitly supported; they resolve only where implemented, otherwise fail closed. Checked composition with the actual Enchanting handler and combined I-02/Q-01 evidence still require targeted acceptance. The complete in-process v7 procedure is distinct from cross-workstream and production acceptance. No merge or deployment authorized.


## Consolidated acceptance supersession

The final [D/E/G consolidated acceptance report](crafting-framework-deg-integration-acceptance-20261130.md) supersedes the interim revision-specific status in this workstream record, including Q-01 combined evidence and duplicate-use validation. D13 is partially supported at the consolidated boundary: exact inherent authored property transfer without Enchanting is supported; general magical classification and effects remain external. D15 is passed for authorized intact transfer and shared conservation, not generalized unique occurrence splitting. No production registration or merge authorization is implied.
