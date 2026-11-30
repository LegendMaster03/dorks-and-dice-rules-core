# Foundation reconciliation and parallel integration handoff

Stabilized in-process contract v5. Implementation and fixture revision: `2aa4fffbcd73a46a9ce9bf35ce313dd945aa4732`. Reviewed v4 baseline: `3385f5a83925c9fdf70080aa4accc3ebcfbc776b`. Main remains `f6981fdc402e4638a5a1da5b3538abee5c25d0a0`. PR #237 includes the documentation-only follow-up.

## Source review

The original Foundation audit matched its then-current main. For v4, main advanced to f6981fdc402e4638a5a1da5b3538abee5c25d0a0 (training simplification); the branch integrates that revision, retaining native level-only Competency prerequisites and resolving the overlapping API documentation. Character Sheet main advanced from audit revision 2319705bb63536bb1ae8ded6d5d06e9d1d386f58 to 2ef8c68aaea663e5c5614cebdd31563c0ee9d0d8. Site main aa15e85c5edf032275320b20442fe6c09501be5f was identified for reference only.

| Existing implementation | Reconciliation |
| --- | --- |
| src/RulesCore.Mechanics/NativeCraftingResolution.cs | Retain manual Manufacturing. Binary outcome and null flaw count confirmed. Qualified wrapper still invokes manual resolver; Host exposes manual route. Future handler integrates verified character/check facts. |
| NativeCraftingQualification.cs | Retain existing rarity, knowledge/material eligibility, professional training and rank names. No universal rarity rule. |
| NativeCompetencyTraining.cs, NativeMechanicsContracts.cs, NativeCharacterProjector.cs, NativeScopedSkillCheckResolver.cs | Reuse native training/check mechanics. Shared framework calls competency prerequisite; other native mechanics are handler responsibilities. |
| NativeCraftingProcess.cs | Read-only readiness and dependency planner, not executor. Retain. |
| NativeCraftingResourceQuoter.cs | Retain catalog-backed Construct quotation, intermediate offsets, retained mass and partial accounting; defer generalization/migration until real recipe execution exists. |
| data/rulesets/first-party-001/native/origination/construct-assembly/crafting-recipes.json and crafting-ingredients.json | Existing candidate stage, slot, material and retention definitions are evidence for Recipe, not migrated or published here. |
| NativeCraftingRecovery.cs | Retain eligibility-only helper, not completed recovery procedures. |
| NativeRecipeLearning.cs | Retain learning eligibility; does not persist or authorize a recipe. |
| NativeRelicReconstruction.cs | Retain fragment eligibility; does not award outputs. |
| NativeHarvestingResolution.cs | Retain independent acquisition procedure. |
| src/RulesCore.Host/NativeMechanicsEndpoints.cs | Manual-competency-subset capability confirmed; unchanged. |
| Character Sheet: src/CharacterSheet.Application/Characters/Crafting/CharacterCraftingService.cs and RulesCore/RulesCoreCraftingContracts.cs | Manual-only native manufacturing; campaign-effective manufacturing unavailable; enchanting uses older gateway. Retain until replacement. |
| Character Sheet: src/CharacterSheet.Web/Client/src/features/harvesting/harvesting-workspace.ts and harvesting-workflow-core.ts | UI stages and completion interpret selected input expenditure/output and construct inventory transaction payloads. Later replace interpretation with Core consequence plans. |
| Character Sheet: src/CharacterSheet.Infrastructure/Persistence/Migrations/20261128170100_AddInventoryTransactionReceipts.cs | New durable receipt table keyed by CharacterId and OperationId, with PayloadHash. Reuse existing transaction pattern. Concurrency integration not independently verified. |

Complete DM recipe-authoring persistence, spellcasting and general item/effect integration, and complete inventory transaction implementation were not exhaustively verified. Site integration was not inspected beyond revision/tree identification. Research sources are reference material; no protected catalog or prose reproduced.

## File and contract ownership

| Files | Owner |
| --- | --- |
| src/RulesCore.Mechanics/NativeCraftingFrameworkContracts.cs, NativeCraftingFramework.cs | Foundation; shared versioned contracts. Neither parallel workstream should directly edit. |
| tests/RulesCore.Mechanics.Tests/NativeCraftingFrameworkTests.cs | Foundation; orchestration invariants. |
| NativeRecipeLearning.cs and new recipe-specific definition/validation/discovery and learning tests | Recipe; additive changes only. |
| New quirk definition, occurrence resolution, property/effect and essence helpers/tests | Quirk. |
| NativeCraftingProcess.cs and NativeCraftingResourceQuoter.cs | Preserve during parallel work; Recipe may propose additive generalization, not Construct migration. |
| NativeCraftingResolution.cs, NativeCraftingQualification.cs, NativeMechanicsEndpoints.cs and consumer repositories | Preserve until coordinated procedure/host integration. |
| Recipe and Quirk handoff docs | Respective owner for follow-on edits; architecture and API docs coordinated. |

If a shared contract cannot represent a concrete requirement, send a minimal example and proposed additive change to Foundation before altering shared files. Do not create competing item/effect/inventory types as a workaround.

## Stabilization correction matrix

| Finding | Correction | Acceptance coverage |
| --- | --- | --- |
| F-01 | NativeCraftingSelection, nullable scope.Recipe, exact reference lookup and contradictory-route guard | Direct Wild Cooking, technique selection, stale/foreign definitions, deferred/mismatched routes |
| F-02 | SupportedExecutions + DetermineExecution; activity ID must match derived mode | Same Manufacturing handler resolves immediately and persists production; omitted mandatory activity fails |
| F-03 | Revisioned activity snapshot and separate lifecycle/update; bounded progress, committed IDs, producer-pinned intermediate ledger and child progress | Pending input, verified stage evidence, labor/duration and recurring period state, resume/replay and stale revision; persistent composition |
| F-04 | Unique participants, many-to-many roles, expected revisions, contributor evidence, quantifiers/counts | Variable team size, same person in two roles, explicit stage assignment, stale collaborator, Any/All and collective evaluation |
| F-05 | Ordinary authorized alternatives, combined requirements, parent-scoped substitutions, mandatory descriptor requirements | Discover options, select Tinkering, combined positive/negative, Forging substitution, omission/override rejection |
| F-06 | Existing-item change envelope, NativeResourceResolution cumulative spending, verified spell events, root-owned intermediate use and activity updates | Preserve item property and add another, stale item, resource overdraw, spell evidence and replay, intermediate reuse and duplicate rejection |

| F-07 | Authority-bound per-invocation role scopes, effective participation, actual contributor filtering and performer-bound evidence | Separate same-named roles, unauthorized/stale scope, unassigned performer/check, authorized/denied inheritance, collective and default activity roles |
| F-08 | Initiation gates plus explicitly supported timed phases; typed outcomes and occurrence identity | Gate denial, execution/stage/completion failure consequences, unresolved/omitted/duplicate evaluation, mandatory gate reclassification rejection; existing alternative/substitution fixtures |
| F-09 | Read-only provisional balances and ordered expenditure recording shared with returned steps | Prior root and child deductions, alternative selection, cumulative pool spends, overdraw, duplicate and pending rollback; requirement checks against remaining fuel |
| F-10 | Proposed stable subsystem IDs and source-authorized registry, including supported handler mapping and reserved route protection; no implementation | Existing registry tests retained; proposal awaits explicit approval |
| F-11 | Input occurrence ID + canonical event ID, expected binding, metadata discovery, outstanding requests, local and host-loaded prior event-use records | Variable check counts, actor attribution, duplicate occurrences/events, authorized reusable evidence, pending inputs, resumption and cross-operation exclusivity |
| F-12 | Requirement evaluator receives exact occurrence, contributions and associated verified inputs | Three working-day occurrences, missing evidence vs confirmed unmet, exact event attribution |
| F-13 | Explicit procedure applicability plan expanded to every matching requirement, completion guard, committed receipts | Missing checkpoint/evaluation rejected, future stage permitted, prior satisfied receipt reused without new evaluation |
| F-14 | Early intermediate uses through existing ordered expenditure path | Later child sees partial quantity and provenance, overdraw/duplicate/pending suppressed, committed use rejected on resume |

| F-15 | Explicit operation/stage/batch/invocation/activity boundaries; boundary-matched completion checkpoints, terminal lifecycle consistency and item/output guards | Immediate product/item, persistent ambiguous/contradictory completion, permitted and unauthorized batch, child completion/failure, wrong checkpoint |
| F-16 | Initiation receipts bound to exact invocation/source/parent/option/choice/substitution; fresh unkeyed execution occurrence | Ritual once, first child initiation, wrong source/invocation/missing receipt, fresh ongoing qualification and expenditure replay |
| F-17 | Restricted handler context, planning-only InspectInput, execution-only claims, phase-guarded composition and expenditure | Planning inspection without consumption, resolution claims, prohibited phase operations, unresolved suppression and preserved event replay |

## Contract changes relative to v4

Plan ContractVersion is 5. NativeCraftingStep.CompletesActivity is replaced by optional Completion (NativeCraftingCompletionKind); invocation evidence and returned child results include validated completion. Persistent material results and child progress must explicitly declare completion; terminal root state requires Activity, partial batch requires descriptor AllowsPartialBatchOutputs, and Completion checkpoints specify CompletionBoundary. NativeCraftingRequirement adds optional CompletionBoundary; default covers material completion boundaries. Explicit Operation requirements are due every resolved operation. Requirement outcomes/occurrence context include completion boundary. Existing immediate procedures without Completion requirements keep default material-result behavior. Scope.Context now exposes NativeCraftingScopeContext rather than raw NativeCraftingVerifiedContext; use ParticipantsForRole, Contributors, InputOccurrences, InspectInput during planning and GetInput during Resolve. Requirement evaluation uses associated evidence in occurrence context, not arbitrary GetInput calls. InitiationOutcomes identifies new and previously committed initiation gates; the existing RequirementReceipts record now binds parent invocation and qualification choice/substitution. Initiation is once per invocation, unkeyed Execution is fresh each operation, completion is fresh per committed attempt. Stage/keyed periodic receipt reuse remains supported. No production state exists; migrate legacy synthetic receipts only with verified source/parent/choice/boundary and initiation evidence, or reject continuation. Product/property/quirk contracts and procedure/authority interface signatures remain unchanged. Existing constructors with trailing optional fields remain compatible except the removed CompletesActivity flag; positional deconstruction/version assertions must adapt.

Coordination: the branch and main were checked; no visible independent Recipe/Quirk branch or PR or other native handler was identified beyond the synthetic fixtures and published handoffs. No dependent implementation changed. F-10 remains unimplemented pending separate approval. Recipe definition work and Quirk may proceed; execution integration awaits independent acceptance.

## Contract changes relative to v3

Plan ContractVersion is 4. INativeCraftingProcedure adds PlanRequirements and the EvaluateRequirement signature adds NativeCraftingRequirementOccurrenceContext. Handlers without timed requirements still implement PlanRequirements (it is not called). Handlers with timed requirements must return an authoritative applicability plan, evaluate every due occurrence, and declare completion lifecycle states when applicable. Descriptor adds ReusableEvidenceInputKeys and CompletionLifecycleStates. VerifiedInput and input requests gain occurrence and binding/context fields; GetInput(key) still selects the default occurrence, GetInput(key, occurrenceId, binding) claims exact evidence, InputOccurrences discovers metadata, IsInputOccurrenceCommitted supports resume. Resolved plans expose consumed input evidence and canonical event-use claims; the authority supplies prior event-use records. Activity snapshot gains optional RequirementReceipts. Scope.RecordExpenditures also accepts intermediateUses. Steps gain CompletesActivity. Positional constructors with trailing optional fields remain source-compatible, but deconstruction and hardcoded versions must adapt. The legacy v3 progress schema does not contain v4 receipts; no production activities were created by this Foundation. Do not resume migrated data without verified prior evidence. Procedure-specific progress and prior event-use checks remain host/integration responsibilities. Product, property, quirk definition and occurrence records are unchanged. The closed subsystem enum is intentionally unchanged.

Coordination: no active Recipe/Quirk pull request or matching feature branch was visible at review; no other repository or dependent workstream was changed. Recipe may continue independent definition work, research and validation; integrate execution against v5 after independent acceptance. Quirk is already authorized to proceed against unchanged shared product/property/quirk contracts. No competing models are needed.

## Contract changes relative to v2

Plan ContractVersion is 3. All v2 constructor call sites remain source-compatible through optional trailing fields; callers that deconstruct positional records or hardcode contract version must adapt. New fields: invocation scopes and inheritance permission, contribution-filtered requirement options, optional performer metadata on verified inputs, requirement phase/key and allowed phases, resolved effective role and outcome evidence. Scope adds Requirements, EvaluateRequirement, RemainingHoldingQuantity, RemainingResource and RecordExpenditures. Default activity role and initiation gate behavior is preserved. Contribution validation now occurs against invocation membership. Timed requirements must be expressly supported, and unresolved evaluated evidence cannot produce effects. Stage/period/completion scheduling remains procedure-owned. Record early expenditures only once, before later operations that depend on them. Quirk/property/product records, authority and procedure interface signatures, resource arithmetic and existing HTTP paths remain unchanged. No new subsystem policy is adopted; see architecture F-10.

## Breaking changes relative to v1

- Request and invocation replace separate mandatory recipe ID/revision with NativeCraftingSelection; GetRecipe now receives an exact NativeCraftingReference, including source. Scope.Recipe may be null.
- Descriptor Execution becomes SupportedExecutions; handlers implement DetermineExecution. EvaluateRequirement receives the applicable participant collection. Added descriptor mandatory requirements and contribution keys.
- Participant map is keyed by character identity, not role; roles, contributor assignments, evidence and expected collaborator revisions are separate. Plan participant revisions are unique per character.
- ActivityState/NextState strings become NativeCraftingActivityState/NativeCraftingActivityUpdate and NextActivity; expected activity revision is explicit. Persistent child progress is passed to the root, not committed independently.
- Ordinary Alternatives no longer authorize contextual substitution. ContextualSubstitutions requires parent identity and descriptor permission. Verified qualification choices and choice discovery are separate.
- Steps and plans add general resource, spell-event, item-change and intermediate-use consequences. Existing product/property/quirk records remain unchanged. Plans were contract version 2 at the reviewed baseline; v3 is described above. This is an in-process draft contract; no existing production HTTP path changes.

## Remaining dependencies and validation

Production authority must independently load exact source revisions, actor capabilities, contributor/check/spell evidence, inventory/pool/item and activity state. General item/effect semantics and specialized spell ledgers remain separate; native general resource arithmetic is reused. Activity schemas, conditional invariants, detailed recipe validation, actual procedure resolution and quirk/essence mechanics belong to their respective workstreams. No production persistence adapter exists, so the replay fixture is not a concurrency acceptance test. Current authoring environment lacks .NET SDK; repository CI is the executable validation gate. Review the final PR head and both workflows, not prior passing v1 runs. Recipe execution depends on the stabilized F-11 through F-17 contracts and requires independent acceptance of this candidate; independent definition work, research and validation can proceed. Quirk may proceed against unchanged product/property/quirk contracts under the assignment's standing authorization; no dependent implementation has been initiated here. F-10 has a concrete proposed registry design in the architecture document; implementation is explicitly gated on approval and does not block either workstream.
