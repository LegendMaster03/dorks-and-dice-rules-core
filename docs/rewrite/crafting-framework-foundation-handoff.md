# Foundation reconciliation and parallel integration handoff

Code and fixture contract revision: `f8e8813ca5f3e4c68c9f1be1211595c203a25fd7`. Base: `44412f35ce5782607271656fc4257f4a4b946a12`. Initial code revision; integrated candidate: `9149d617b372899641a2043da1ce1e1d65a30daa`, incorporating `main` at `abf1debd62dea5cc6cbab034f2df42d654175d95` (PR #236, generalized Emphasis). The final documentation-only revision is the PR head.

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

## Validation

Fixtures cover immediate resolution, additional interaction, explicit manual/native roll input, recipe-defined requirements, permitted substitutions, cross-subsystem invocation, cycle rejection, duplicate invocation/use and overdraw, stale fingerprint/recipe/state, known receipt replay, declared persistent transition and deferred/mismatched routing. They do not establish production authorization or atomic persistence. Local clone and .NET SDK unavailable; GitHub PR CI is the build/test gate. The foundation remains a candidate until passing and reviewed. No merge/deployment.
