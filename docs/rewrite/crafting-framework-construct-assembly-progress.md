# Construct Assembly — initial Manufacturing integration increment

Baseline: merged PR #251, `f8a7630bd2c866c473e095b909a265c762c582bc`, reviewed dependency `262fc4fd6865f753e40ba9ad05210610d6683801`. Foundation v7.

**Incomplete development candidate, not merge-ready.** This increment compiles canonical single-stage component definitions into the existing native Manufacturing procedure. It does not implement the acquisition-to-installation boundary or persistent multistage execution.

## Compatibility findings

The current native Construct recipe corpus contains 90 recipes and 91 stages. Every recipe identifies the produced definition; all stages contain step identity, competency, minimum ranks, dependencies, inputs and outputs. There is one multistage recipe: the alchemical actuator. Designs, enhancements and power mechanisms have their own source recipes and are not silently included in base component output.

The current creature-origination rule authors the 200-point initial allowance and recipe-inputs unit-cost schedule. The initial construction service and existing Origin/operating-state implementation are unchanged. A quotation is not a debit, production receipt, or installation event.

| Canonical recipe | Compatibility |
| --- | --- |
| External casing, default and size variants | Single-stage woodworking; explicit material slot, retained quantity; tested default candidate and selected small recipe identity. |
| Manipulator | Single-stage tinkering; selected grip and fine mechanisms retained. Compiler shape supported; independent execution fixture still required. |
| Alchemical actuator | Two stages; alchemical reagent -> activated medium, then three retained actuator units, one medium and one additional reagent. Preserve producer-pinned intermediate consumption, not a free external replacement. Explicitly unresolved here. |
| Structural frame and other smithing recipes | No automatic identification of smithing with Manufacturing or Forging. Exact independently authorized procedure required. |
| Designs, enhancements, power mechanisms | Separate component-option production/acquisition mapping remains unresolved. |
| Other single-stage component recipes | No corpus-wide gameplay readiness assertion. Policy and every applicable restriction require verification. |

Native recipe source definitions are not duplicated. The compiler reuses the existing variant resolver and quote's dependency-validated stage presentation; quote pricing issues do not authorize or prevent material expenditure. It generates exact native references from the catalog's ruleset ID, source path and immutable fingerprint. This reference convention is proposed for this adapter; consumer coordination is needed before adopting it outside the workstream.

The compiler requires an independently authorized exact recipe policy with an explicit checkless determination and, when applicable, retained-composition property reference. Current authored Construct quotation records do not supply universal gameplay DCs, time, facility or checks. The initial tests use a clearly identified verified policy fixture, not a claim of general approved gameplay balance. Actual tools, facilities, checks and knowledge restrictions must be independently authorized for any gameplay recipe; do not use the checkless adapter where they apply. New unsupported authored fields fail closed.

The actual Manufacturing handler resolves exact material holdings, competency qualification, independently bound allocation event, debits, retained composition and production receipt. No starting allowance is read as a gameplay balance. No new subsystem or shared Foundation change is introduced.

## Remaining installation and persistence boundary

Production evidence is not installation authority. The next increment must obtain exact, independently verified committed acquisition/product occurrence, source recipe and component revisions, variant and slot composition, character/Origin/operating-state/inventory/resource revisions, one-use acquisition identity and separately authorized installation event. It must compare changed/new installed hardware against that evidence and delegate to NativeConstructModificationPlanner, not grant traits from the crafting result. Attachments, enhancement and source identities are independent. Reject stale state, duplicate occurrence and initial allowance reuse. The existing planner assumes trusted completed installation facts; do not expose it directly as a gameplay authorization endpoint.

Persist the expenditure, production/acquisition record, intermediate ledger and committed operation/event IDs atomically. For installation, persist exact consumption/transfer of acquired occurrence, new assembly and Origin profile, migrated source ledger and operating state atomically with optimistic revision checks. Durable inventory/consumer persistence remains external.

For the multistage actuator, a selector restricted only by definition can accept an external holding. A Construct-specific verified allocation boundary or a coordinated producer-bound selector amendment is needed to ensure the medium was produced by this exact activity and consumed exactly once. Pin material slot configuration and exact recipe policy throughout resumption. Do not alter Foundation or Manufacturing independently; do not implement Forging here.

## Acceptance matrix (initial increment, not an acceptance sign-off)

| Scenarios from assignment | Disposition |
| --- | --- |
| 1–2 | Existing paths unchanged; current allowance inspected; regression execution pending. |
| 3–6, 9–12 | Initial canonical casing execution and source/variant/material-policy rejection fixtures authored; execution/CI not yet confirmed. Insufficient holdings and actor negative cases still need targeted tests. |
| 7–8 | Not implemented; stage provenance restriction identified. |
| 13 | Compiler and production handler do not issue installation or Origin effects; independent integration acceptance pending. |
| 14–21 | Production-to-installation and operating/source migration boundary not implemented. |
| 22 | Compiler uses no gameplay allowance; dedicated regression remains required. |
| 23 | Unavailable procedure and multistage execution rejected in initial fixtures. |
| 24 | Initial pending plan assertions authored; broader failure matrix pending. |
| 25 | Full regression/structure and native API CI results required. |

Reference review is incomplete: the requested Heliana v2.02 Drive PDF metadata was verified, but its applicable text was not independently recovered in this increment. No new source-specific checks or conversion rules are claimed. No merge or deployment.