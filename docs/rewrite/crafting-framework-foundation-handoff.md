# Foundation reconciliation and parallel integration handoff

Stabilized in-process contract v2. Implementation and fixture revision: `140c18298366e8b605340daa0b6aa0a663318805`. The reviewed v1 baseline was `1b9ce0eb6a425b07936cd264f34a160957ee40c0`; PR #237 head includes the corresponding documentation-only commit.

## Source review

Rules Core main matched the audit. Character Sheet main advanced from audit revision 2319705bb63536bb1ae8ded6d5d06e9d1d386f58 to 2ef8c68aaea663e5c5614cebdd31563c0ee9d0d8. Site main aa15e85c5edf032275320b20442fe6c09501be5f was identified for reference only.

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

## Breaking changes relative to v1

- Request and invocation replace separate mandatory recipe ID/revision with NativeCraftingSelection; GetRecipe now receives an exact NativeCraftingReference, including source. Scope.Recipe may be null.
- Descriptor Execution becomes SupportedExecutions; handlers implement DetermineExecution. EvaluateRequirement receives the applicable participant collection. Added descriptor mandatory requirements and contribution keys.
- Participant map is keyed by character identity, not role; roles, contributor assignments, evidence and expected collaborator revisions are separate. Plan participant revisions are unique per character.
- ActivityState/NextState strings become NativeCraftingActivityState/NativeCraftingActivityUpdate and NextActivity; expected activity revision is explicit. Persistent child progress is passed to the root, not committed independently.
- Ordinary Alternatives no longer authorize contextual substitution. ContextualSubstitutions requires parent identity and descriptor permission. Verified qualification choices and choice discovery are separate.
- Steps and plans add general resource, spell-event, item-change and intermediate-use consequences. Existing product/property/quirk records remain unchanged. Plans are contract version 2. This is an in-process draft contract; no existing production HTTP path changes.

## Remaining dependencies and validation

Production authority must independently load exact source revisions, actor capabilities, contributor/check/spell evidence, inventory/pool/item and activity state. General item/effect semantics and specialized spell ledgers remain separate; native general resource arithmetic is reused. Activity schemas, conditional invariants, detailed recipe validation, actual procedure resolution and quirk/essence mechanics belong to their respective workstreams. No production persistence adapter exists, so the replay fixture is not a concurrency acceptance test. Current authoring environment lacks .NET SDK; repository CI is the executable validation gate. Review the final PR head and both workflows, not prior passing v1 runs. Workstreams may use the corrected contract only after independent acceptance; no dependent implementation has started.
