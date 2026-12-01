# Construct Assembly — Crafting Framework integration

> Integrated status: [consolidated acceptance report](crafting-framework-fgh-integration-acceptance-20261201.md) supersedes historical implementation-candidate and pending-CI statements for PR #257. The original workstream snapshot below is retained for provenance.

Baseline: merged PR #251, `f8a7630bd2c866c473e095b909a265c762c582bc`, reviewed dependency `262fc4fd6865f753e40ba9ad05210610d6683801`. Foundation v7. Branch `feature/crafting-framework-construct-assembly-integration`, draft PR #253.

## Boundaries

The existing creature-origination method authors an initial 200-point allowance, `recipe-inputs` cost model and starting-resource unit costs. Initial construction remains the original authorized Origin service: no replay of historical crafting, no gameplay replenishment. NativeCraftingResourceQuoter and NativeCraftingProcess remain read-only quotation and dependency-validation mechanisms. Neither debits stock nor establishes production or installation.

NativeConstructManufacturingRecipeCompiler maps the exact canonical definition/variant/slot selection to the existing Manufacturing recipe contract. NativeConstructManufacturingExecutor obtains authority-verified policy, context, resource holdings, qualifications and input events, then resolves through Foundation v7. It returns the exact compilation identity for each resolved operation; persist this with product acquisition evidence and any activity state. Resume only using the persisted compilation identity, not a recomputed substitute based on client changes. Activated medium must be verified stock from the same root activity and recipe, not a matching external holding. No shared Foundation, Manufacturing or Origin contract changes.

NativeConstructInstallationPlanner requires a separately approved request, exact current character/Origin/operating-state/inventory/resource revisions, distinct uninstalled item occurrence, holding revision, definition/variant/slot composition, and independently verified committed acquisition. The acquisition record must come from the original committed transaction. For Manufacturing, verify the independently stored exact compilation identity, receipt and canonical composition; for a separately verified external acquisition, check exact product, source and retained composition without inventing a production receipt or claiming the procedure was Manufacturing. External purchase/transfer logic and authority are not implemented here. Base component, design, enhancement and power-source slots are separate acquired occurrences. The adapter will not permit one product, holding or acquisition to cover two slots.

Retirement requires independently verified installed occurrence, exact source and disposition evidence for each removed component or option. Retirement makes no salvage credit, destroys no item by inference, and does not make the occurrence available for reacquisition. A base-hardware replacement must use a distinct component instance. Source-option replacement still requires existing source migration validation. Reuse the existing NativeConstructModificationPlanner, NativeConstructOriginConstructionService and operating-session/source-ledger mechanics; do not grant traits directly from crafting.

## Catalog compatibility

90 recipes / 91 stages: 52 component recipes (including variants), 12 design recipes, 22 enhancement recipes, four power-source recipes. None explicitly authors a procedure ID; source text describes provisional mechanics/balance. The only multistage recipe is the alchemical actuator. Option recipes use fixed material IDs, not component slots. No standalone raw-to-processed material conversion recipe is authored in this corpus; actuator medium preparation exercises processing within a recipe. Do not invent a conversion or treat activated medium as general stock.

| Recipe | Integration |
| --- | --- |
| External casing (default and size variants) | Canonical selected slot; actual verified woodworking/material debit and retention; exact variant identity. |
| Manipulator | Ordinary tinkering, grip and fine mechanisms; shape compatible, not independently execution-tested here. |
| Alchemical actuator | Actual two-stage execution; two reagent units consumed across stages, one internally produced/consumed medium, three actuator material units retained. Verified stage windows; instantaneous/checkless execution only when independently authorized. |
| Structural frame / smithing | No inference that Smithing determines procedure. Do not replace required Forging with Manufacturing. |
| Designs, enhancements, power sources | Independent option production and installation identity; examples compiled; reinforced frame representative execution and installation fixture. |
| Other single-stage recipes | Compatible structural shape is not blanket gameplay approval; verify exact source policy and every applicable restriction. |

The adapter generates native references from ruleset ID, source path and immutable catalog fingerprint; this is a proposed consumer reference convention, not a global catalog contract. Recipe-specific gameplay DC, work duration, facility, tools and checks are not universally authored. Checkless execution and instantaneous stage policy must be independently approved. An exact authorized tool/equipment/facility/verified-fact requirement can be mapped through existing Manufacturing evidence gates. No general check or duration is invented; unsupported authoring or execution policy fails closed. Retained-composition property reference is supplied by trusted policy; tests use explicitly synthetic property definitions and authority fixtures against real canonical recipes. Physical mass accounting remains in existing quotation/evaluator logic, with uncertified mass unresolved; retained quantity is a subset of consumed quantity, not a second debit. No raw-material unit conversion added.

## Acceptance matrix

These are the intended acceptance checks and their coverage at the final development increment, not a certification of uncompleted CI. Use the exact PR head and workflow conclusions to confirm execution.

| # | Scenario | Evidence / scope |
| --- | --- | --- |
| 1 | Initial configuration | Existing NativeBasicConstructStartingTests and Origin regressions. |
| 2 | Allowance / quote | Existing 163-point basic-body quote, 200-point limit, recipe-input and intermediate accounting regressions. |
| 3 | Quote not expenditure | No transaction or product returned from quote; existing unauthorized modification preview tests; pending casing plan. |
| 4 | Canonical actual manufacture | Casing and actuator integration tests; reinforced-frame production fixture. |
| 5 | Exact variant | Small casing compiles exact recipe; medium mismatch rejected. |
| 6 | Selected materials | Actual wood/steel holdings and retention; wrong category and absent slots rejected. |
| 7 | Dependency sequence | Actual actuator staged activity; existing shared Manufacturing stage tests reject out-of-order windows. |
| 8 | Conservation | Actual actuator intermediate consumed from same root; external substitute rejected. |
| 9 | Retained composition | Casing, actuator and design fixture; installation rejects missing composition. |
| 10 | Qualifications | Casing rank-negative test; staged alchemy gate; independently authorized facility fixture and existing Manufacturing qualification suite. |
| 11 | Insufficient/unauthorized stock | Insufficient wood fixture; verified allocations and shared material tests. |
| 12 | Production provenance | Actual recipe/operation/product receipt checks, compilation identity, exact activity provenance. |
| 13 | Separate production and installation | Production plan has no Origin mutation; independently approved installation tested. |
| 14 | Exact acquisition | Manufactured casing and external purchase fixture; separate option slot. |
| 15 | Unauthorized installation | Missing authority, receipt, composition, compilation identity, stale revision and external evidence mismatch rejected. |
| 16 | Duplicate evidence | Consumed acquisition, installed product and committed event rejected; uniqueness per selection; verified retirement does not reissue stock. |
| 17 | Incompatible installation | Missing parent target fixture and existing native evaluator compatibility tests. |
| 18 | Unrelated state preserved | Casing addition/removal and design modification reuse existing Origin grant IDs. |
| 19 | Power / dependency reevaluation | Existing operating/evaluator tests; install delegates to existing native modifier; no independent full source-replacement fixture. |
| 20 | Operational suppression | Existing powered/unpowered Origin applicability tests unchanged. |
| 21 | Source migration | Retained mechanical deprivation history fixture, rejection of erased history; source replacement remains contingent on verified native migration. |
| 22 | No allowance reuse | Explicit non-initial/no-allowance guard, allowance-reuse fixture, existing over-200 post-creation preview. |
| 23 | Unavailable procedure | Explicit Forging policy returns unresolved; no substitution. |
| 24 | Noncommittable failures | Pending, negative, incompatible, stale and duplicate tests check no products, debits or modification. |
| 25 | Regressions | Both complete workflows required at exact final PR head. |

## Consumer and parallel-workstream handoff

Production: authenticate actor(s), route and exact recipe-specific policy, verify resource and item revisions, input event and availability; call the executor. Atomically persist Foundation resource and pool debits, committed operation/event IDs, intermediate stock and next activity, exact compilation identity, product receipts and committed acquired product/holding records. A pending/unresolved/ineligible plan is not a commit. The authority must bind each acquired product to the compiled source configuration and original receipt/operation, including immediate production where no activity exists.

Installation: authenticate current character, all optimistic revisions, actual acquired holdings and original source evidence, independent installation permission, retirement disposition and applicable source migration snapshots. The request's source migration and retirement data are not authority until independently verified. Reserve/check globally unique acquisition and product occurrence IDs and existing installed-occurrence bindings. Call NativeConstructInstallationPlanner; on CanApply, atomically consume the named holdings, record exact per-slot installation occurrences and retired occurrences, persist new assembly and Origin profile, source migration and operating state, preserve historical resource/retirement/acquisition/event identities, and advance all applicable revisions. Recheck every revision and exclusive occurrence at commit; do not persist an authorization result computed for a different revision. Retirement never credits inventory; returning a retired item to commerce requires an external authorized transfer/reacquisition policy. General inventory persistence and Character Sheet migration remain external.

Forging: if a source recipe requires Forging, obtain its exact approved procedure policy, preserve recipe and selected materials/variant, and supply an independently verified completed acquisition with correct product/retained-composition facts to the installation boundary. The external acquisition boundary does not execute Forging or pretend a Forging receipt is a Manufacturing receipt. Coordinate the exact native-reference and retained-composition contract before consumer integration. No required shared contract amendments identified; no changes to Forging, Wild Cooking, shared Foundation or existing Origin authorization.

Remaining: source-specific approved check/time/knowledge/physical property policy and general durable inventory, item-state acquisition and installation authority; unsupported temporary forms/source custody and incomplete mass/load authoring remain unresolved. Reference review: Heliana's Guide to Monster Hunting v2.02, chapter 5, pp. 102–108, 112, 114–116. Manufacturing uses materials, appropriate tools, possible auxiliary equipment, noncontinuous work time and a finishing check; the tool/ability and DC/time depend on item type and adjudication. Graduated quality and catastrophic failure belong to the existing Manufacturing/Quirk engine. Forging combines simultaneous physical manufacture and enchantment rather than being synonymous with Smithing. The reference distinguishes raw and refined units and machinery, but its conversion/value schedule does not establish equivalence to the Construct catalog's independent units. No new universal DC, time, proficiency disadvantage, price or conversion is adopted; the current checkless/instant adapter is permitted only by exact independently approved policy, and checked or timed Construct policies not mapped here remain explicitly unresolved. This matches the merged Manufacturing contract's distinction between checkless recipes and authored checked or persistent recipes. Independent final acceptance and exact-candidate CI required before merge. No merge or deployment.
