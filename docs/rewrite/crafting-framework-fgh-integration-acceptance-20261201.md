# Crafting Framework — Forging, Construct Assembly and Wild Cooking integrated acceptance

PR #257, branch `feature/crafting-framework-fgh-integrated-stabilization`. Native in-process Foundation v7; no production registration, deployment or main merge authorized.

## Baseline reconciliation

Main baseline `f8a7630bd2c866c473e095b909a265c762c582bc` (merged PR #251). Sources:

| PR | Workstream | Exact head |
| --- | --- | --- |
| #252 | Forging | `101a4210d2c23056c492b8a80fffe17c98aec262` |
| #253 | Construct Assembly integration | `98d53c72192068233be3f4682e6682d56ef08932` |
| #254 | Wild Cooking | `b4737fd26e840137243767ad23b1b6aa3df50046` |

PR #256's combined validation `4bea9f4840492e6015df204cca3190ef7dc4a4f5` included an older #254 revision. The dedicated integration branch retains that commit and merges the final Wild Cooking revision in `2fa641a759d0ef0ed72693f3d9afa76da440f43b`. Exact 27-file union, no overlapping paths, all 27 source blobs checked against the consolidated tree, all three source heads verified ancestors, zero behind the selected main baseline. Unrelated #255 excluded. Neither main nor any workstream branch changed.

Source reports: [Forging](crafting-framework-forging-coordination.md), [Construct Assembly](crafting-framework-construct-assembly-progress.md), [Wild Cooking](crafting-framework-wild-cooking-progress.md). Their earlier pending CI and coordination statements are historical; this report and PR #257 supersede them for the integrated candidate.

## Integrated review and remediation

The integration owner inspected the actual Foundation, Enchanting, Forging, Construct compilation/execution/installation, Harvesting, Wild Cooking and shared check/meal helper paths; checked scenario coverage against actual assertions in the new tests; compared shared-code changes against PR #251; and checked native catalog extensions. This is a native acceptance review with integration-owner corrections, not a second independent review of those new corrections, a production-host test or an independent rereading of every source publication. Mechanical source decisions were reconciled from approved workstream decisions and the source reports. Do not treat a synthetic authority or numerical fixture as an approved published recipe.

### Confirmed technical gaps corrected

1. **Verified sparse Competency state.** Foundation qualification and Manufacturing interpret an omitted entry in an independently verified Competency map as level zero. The newly shared Cooking check arithmetic returned unresolved for the identical valid state. Commit `57130f16617bdfa1b343b992cce4dd62bc697b3d` uses the existing zero-level default only for an absent entry in a verified map, retains exact native definition, rank and projection checks, and does not treat a missing map as proof. `VerifiedSparseCompetencyMapUsesZeroLevelInWildAndRecipeCooking` exercises native qualification, Recipe Cooking arithmetic and actual Wild Cooking through Foundation with exact verified roll and resource accounting. Skill qualification and Enchanting's explicit-training rule are unchanged.
2. **Duplicated Beast meal-benefit count.** Native creature type metadata already authors the count and source Hit Die and Constitution requirements. The previous resolver hard-coded the count separately and could silently treat a partial source-dependent descriptor as reference-only. Commit `cf203981f3f0ed27da3d14f885ab13164aa503dc` resolves the supported source-dependent dice count from the exact authorized canonical type policy, rejects malformed/partial dynamic policies, and preserves the independently verified source facts. `SourceDependentBenefitUsesExactAuthoredDicePolicy` uses synthetic count and malformed-policy variants; no first-party numbers or other benefit policies were changed. This is production metadata only, not a general effect interpreter.

### Shared contracts and procedure boundaries

- **Foundation and Forging:** retain v7; new optional `IntermediateChanges` / `IntermediateTransformations` fields are additive. GetChildRecipe is a read-only exact authorized lookup restricted to declared child routes. Actual invocation independently enforces authorization. The only intermediate mutation introduced is Enchanting's singular additive transformation under Forging: exact producer-pinned before projection, original product identity/definition/quantity and immutable history, exact added receipt/allowance and quirk occurrences; exclusive transformation ledger marker; no fabricated holding, no generic replacement/split mutation. The root publishes through existing whole-stock transfer with distinct final occurrence ID. Pending, ineligible and unresolved plans return no committable effects. Existing item rework and staging remain separate. Concurrent children use independently verified windows, common start and independently persisted progress; no summed or fabricated duration. Existing legacy Enchanting identities remain unchanged.
- **Construct Assembly:** independent, no fourth subsystem. The compiler uses the canonical recipe variant, slots and verified policy; quotation is not execution or expenditure. The executor uses actual Manufacturing and requires pinned compilation identity on resumption. Same-root activity intermediate receipt must match recipe and product. Installation verifies exact independently committed acquisition, distinct holding/product/slot/installation identity, revisions, retained composition and retirement evidence before calling the existing Origin modification service. No automatic inventory return or Origin grant from production. Initial 200-point allowance is unchanged; gameplay installation cannot use it. Source migration stays with existing native Origin/operating mechanics.
- **Wild Cooking:** recipe-free direct selection; verified uninterrupted one-hour window, three exact check occurrences, one to three participants; individual mechanic repetition and performer-assistance exclusion enforced. Harvesting independently owns ten-minute cut preparation, provenance and size-based portion entitlement; Wild Cooking consumes exactly one verified cut, not any matching component name. The actual native taxonomy is reused. All fourteen supported reference type policies are attached to canonical creature types, not a duplicate taxonomy. Characteristic snapshots must be independently verified effective occurrence facts, not partial bestiary/Origin projections. Production stores typed outcome, source and benefit descriptors, no active effect award. Exact zero-quirk Q-01 receipt with null recipe. No Recipe Cooking/Enchanting invocation, no Competition dependence.
- **Shared Cooking:** common arithmetic/evidence helpers preserve caller-specific qualification, projection flags, and authorized modifiers; material disposition preserves ordinary history without weakening unique-quality consumption; common I-02 derivation isolates individual portion data from shared source and destination applicability. Recipe Cooking keeps its own authored check, stage and quirk policies. Wild Cooking keeps distinct outcomes. Existing immutable batch identity, range accounting and visibility remain common. A projection is not a grant or consumed-range ledger.
- **Architecture:** no F-10 registry change, new universal subsystem, second material ledger, duplicate characteristic resolver, or new effect engine. Current Construct reference convention includes source path; Wild Cooking uses ruleset ID plus snapshot fingerprint. Each is exact within its authority boundary; do not assume these conventions are interchangeable or introduce automatic normalization. General source-reference unification requires a real consumer contract, not a speculative migration.

## Acceptance dispositions

P = passed at the supported native boundary in actual reviewed paths/fixtures, contingent on exact final complete CI. A = partially supported: specified non-generalized configuration/coverage gap remains. U = unresolved design policy, not a technical failure. E = external owner, no claim of live completion. The scenario numbering refers to the original 22/25/29 workstream assignments. Equivalent scenarios share evidence; earlier matrix details remain in the linked reports. Actual fixture tests are executed by the complete CI; external state is simulated, not production persistence.

### Forging (22)

Primary actual handler fixture: `NativeForgingIntermediateAuthorityTests.NativeForgingAddsMagicWithoutInventingHolding`. Existing shared Foundation and D/E tests are retained.

| # | Scenario | Disposition and evidence |
| ---: | --- | --- |
| 1 | Reserved route | P — real Forging root and both real leaves. |
| 2 | Qualified participation | P — F-01 remediation: mandatory authored resulting rarity and exact Manufacturing Competency gate; boundary, untrained, missing/unsupported rarity, omitted/mismatched gate, child-role and magic-first tests passed on the corrected runtime candidate. |
| 3 | Unauthorized substitution | P — denied capability/knowledge, direct and injected provisional targets. |
| 4 | Physical ability association | P — actual associated Strength, wrong ability unresolved. |
| 5 | Independent checks | P — distinct actor/context, reused event rejected. |
| 6 | D-to-E composition | P — same internal product, exact before/after, actual leaves. |
| 7 | Inherent properties | P — preserved property projection; duplicate property rejected. |
| 8 | Physical quirks | P — exact physical occurrence preserved. |
| 9 | Magical quirks | P — independent magical generation. |
| 10 | Both histories | P — exact original receipt and new magical receipt. |
| 11 | Essence and allowance | P — verified potency and one applicable new allowance. |
| 12 | Zero/checkless | A — checkless magic records receipt; physical checkless without associated ability remains unresolved. |
| 13 | Destination eligibility | P — conflicting magic and required physical property/quirk tests. |
| 14 | Duplicate propagation | P — duplicate/stale/lost-quirk fault injection rejects whole operation. |
| 15 | Resource conservation | P — leaf debits, recurring pools and one whole stock transfer. |
| 16 | Provisional effects | P — no child publication; root owns final award. |
| 17 | Resume | P — mixed and both concurrent duration orderings, interrupted windows and saved state round trip; single checked physical stage supported. |
| 18 | Replay/completion | P — committed operation and closed activity rejected. |
| 19 | Failure/retry/abandon | P — F-02 remediation: ordinary terminal destruction, actual child debits, prior committed work preserved, explicit preserve/destroy, abandonment and stage retries verified on the corrected runtime candidate. |
| 20 | Independent rework | P — actual final award, physical/magical rework, wrong essence and cross-category denial. |
| 21 | Unsupported | P — explicit unresolved on unsupported target, ability, start, topology or disposition. |
| 22 | No unauthorized consequence | P — negative cases assert empty resources/products/item changes/intermediate uses/transformations and no activity update. |

No new general Forging recipe catalog, effect/Attunement rules, item rarity upgrades or numerical balance. Multi-stage physical topology, provisional replacement, unsupported target shapes, ambiguous multi-performer rarity qualification (Any gate over multiple possible check performers), missing explicit resulting rarity and unsupported alternative failure configurations remain outside the supported slice.

### Construct Assembly (25)

Primary fixtures: `NativeConstructManufacturingIntegrationTests` casing, actuator, independent option, facility, acquisition/installation/retirement and source-ledger cases. Existing native Construct and Origin regressions run in full.

| # | Scenario | Disposition and evidence |
| ---: | --- | --- |
| 1 | Initial configuration | P — existing Origin evaluator and starting fixture; unchanged. |
| 2 | Allowance/quote | P — current 200-point policy and existing quote tests. |
| 3 | Quote not expenditure | P — pending actual production has no debits/products. |
| 4 | Canonical execution | P — casing, actuator, reinforced-frame manufacturing, approved fixture policy. |
| 5 | Variant | P — exact source/variant and mismatch tests. |
| 6 | Material slots | P — exact verified wood/steel, invalid slot/category rejection. |
| 7 | Stages | P — actual two-stage actuator, verified prerequisites/windows. |
| 8 | Conservation | P — same-root intermediate use, external substitute rejected. |
| 9 | Retained composition | P — exact quantities, installation rejects mismatch. |
| 10 | Qualifications | P — rank and separately authorized facility gate, existing Manufacturing policy. |
| 11 | Insufficient resources | P — no products/debits. |
| 12 | Provenance | P — exact recipe, producing occurrence, receipt and compilation. |
| 13 | Production vs installation | P — separate plans; production no Origin mutation. |
| 14 | Verified acquisition | P — actual manufactured casing and independently verified external purchase and design slots. |
| 15 | Unauthorized installation | P — authority, revision, receipt, composition and compilation negatives. |
| 16 | Duplicate installation | P — consumed acquisition/installed product/event/slot identity rejection. |
| 17 | Incompatible installation | P — invalid dependency target and existing evaluator. |
| 18 | Unrelated state | P — addition/removal/design retain unrelated Origin grants. |
| 19 | Power/dependency | P — planner delegates to existing authoritative evaluator; native operating tests retained. |
| 20 | Operational suppression | P — existing native entitlement/applicability boundaries retained, no duplicate projection. |
| 21 | Source migration | A — retains deprivation history, denies erased history; actual replacement of a power-source occurrence is not independently exercised end-to-end by the new installation fixture. Existing verified migration owner remains authoritative. |
| 22 | No allowance reuse | P — non-initial/no-allowance guard and negative fixture. |
| 23 | Unavailable procedure | P — required Forging is not silently substituted; no currently authored canonical recipe requires Forging. |
| 24 | Noncommittable failures | P — stale, negative, incompatible and pending fixtures. |
| 25 | Regressions | P subject to complete exact-candidate CI. |

Catalog reports 90 canonical recipes/91 stages; representative native execution is not a blanket certification of all recipes. Checkless/instant policy is exact-authority-only; authored checked/timed Construct policies, unit conversion, broader stage topology and source-specific balancing remain unresolved rather than inferred. Forged components can later arrive via independently verified acquisition with retained composition; no invented Manufacturing receipt and no claim of an implemented native Forging-to-Construct recipe adapter.

### Wild Cooking (29)

Primary fixtures: `NativeWildCookingTests` through actual Harvesting cut preparation and Foundation. Separate source-derived benefit, scoped-property, visibility and range tests run in the same suite.

| # | Scenario | Disposition and evidence |
| ---: | --- | --- |
| 1 | Direct route | P — actual handler, reserved route. |
| 2 | Recipe-free | P — no recipe reads, null recipe receipt. |
| 3 | Competency | P — shared check arithmetic, verified sparse zero-level regression. |
| 4 | Ability | P — task-specific Skill/Competency ability, no forced Constitution. |
| 5 | Participant | P — exact revision/role/contribution binding. |
| 6 | Collaboration | P — distinct performers, exact assistant authorization. |
| 7 | Duplicate contribution | P — mechanic repetition, performer assisting, wrong actor and reused event denied. |
| 8 | Ingredient identity | P — exact singular holding and committed cut projection. |
| 9 | Creature provenance | P — actual native cut preparation; modified/incorrect receipt and reused harvest event denied. Effective facts require verified host source. |
| 10 | Ingredient eligibility | P — insufficient, stacked and ineligible cut denied. |
| 11 | Quantity | P — one cut debit, separately certified portion entitlement. |
| 12 | Checks | P — exact context, native projection and selected die/cumulative successes. |
| 13 | Quality | A — 0–1 classification, 2 standard, 3+ enhanced; unsuccessful resource disposition unresolved. |
| 14 | Meal yield | P — actual size-derived entitlement for supported space; unusual geometry unresolved. |
| 15 | Derived properties | A — I-02, 14 canonical type descriptors, verified damage/CR/characteristic values; ambiguous CR endpoints and additional native types unresolved. |
| 16 | Quality occurrences | P — typed native outcome, no unapproved quirk generation. Source-dependent dice count now reads canonical policy. |
| 17 | Portion scope | P — shared vs individual, destination/source scope isolation. |
| 18 | Provenance | P — exact null-recipe Q-01 receipt plus Harvesting source. |
| 19 | No quirks | P — no generation or essence allowance. |
| 20 | Splitting | P — real produced batch split without new receipt/quality. |
| 21 | Overlap | P — invalid overlapping selected ranges rejected. |
| 22 | Visibility | P — concealed and selective views retain authoritative properties. |
| 23 | Preparation/resume | P for approved completed uninterrupted window and cut preparation; interrupted/resumed procedure not approved. |
| 24 | Failure/retry | U — no approved expenditure, spoilage, retention or retry policy; unresolved noncommittable result. |
| 25 | Replay | P — repeated/prior events and committed operation denied; global persistence E. |
| 26 | Independent Cooking | P — no Recipe Cooking/Enchanting handler invoked. |
| 27 | Competition | P — independent procedure; future Competition consumes exact results. |
| 28 | External physiology/effects | P for production metadata and fail-closed unsupported source facts; actual consumer evaluation E. |
| 29 | No unauthorized consequence | P — negative plans no products/debits/next activity. |

Do not choose a default failed-attempt cut disposition, interrupted activity rule, CR 11/20/25 die, or Outsider/Magical Beast/Vermin mapping to make the matrix appear complete. No native effect grant or source inheritance inference. Ordinary Harvesting versus cut extraction on the same corpse still requires an authorized policy; current authority verifies exact occurrence and event availability, not a blanket ban on both.

## Validation and handoffs

- Exact union `2fa641a759d0ef0ed72693f3d9afa76da440f43b`: structure [46584368576](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46584368576) and native API [46584368141](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46584368141) both passed.
- Sparse-state correction `57130f16617bdfa1b343b992cce4dd62bc697b3d`: structure [46584799656](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46584799656) and native API [46584799640](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46584799640) both passed. Actual logs: 2,059 Mechanics tests, 202 Host tests, 810 Python tests, 0 failed/skipped C# tests; Release build, authoritative/working split, Docker layering and ingress/readiness smoke all passed.
- Runtime revision `cf203981f3f0ed27da3d14f885ab13164aa503dc`: [structure 46585247627](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46585247627), [native API 46585247624](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46585247624). Both passed; actual native API logs: 2,062 Mechanics tests, 202 Host tests, 810 Python tests (3,074 total; 0 failed/skipped C#). Exact report-bearing candidate must also pass both complete workflows. Final run IDs, actual counts and conclusions belong in PR #257's updated description; do not infer success from an earlier candidate.

Host: register actual Forging + Manufacturing + Enchanting and Wild Cooking with exact trusted authorities; Construct adapters remain explicit application entrypoints. Revalidate source, participant, holdings, item/activity/Origin/operating/resource revisions, check/choice/attendance and event-use evidence; re-resolve plans or validate exact committed payloads. Atomically persist resource/pool debits, root stock transformation/publication and receipts, saved activities, Construct compilation/acquisition/installation/retirement and Origin/operating updates, cut occurrence/consumption and immutable meal range partition plus exclusive events. Never treat a plan, preview, recipe quote, visibility projection or candidate cut receipt as authority. General item effects, Attunement, item rarity, spell persistence, digestion, meal consumption and physiological eligibility, storage/spoilage, Competition and Character Sheet migration remain external. Existing native source-specific unresolved policies are not blanket production support.

## Targeted independent-review findings F-01 and F-02

Reviewed starting revision `d73fe8c58accfe6f39300b15e53e5292d516d56d`. Both complete baseline workflows succeeded ([structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46585731152), [native API](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46585731123)). Those results do not validate this remediation.

- **F-01 root cause:** the Forging root accepted Manufacturing without an explicit rarity gate, and concurrent magical-first work could precede Manufacturing initiation. The exact authorized physical recipe must now declare the intended resulting magical-item rarity and an unconditional initiation `magical-rarity` gate on the Competency and role of the physical check. Missing, unsupported or mismatched authoring is unresolved. The shared read-only child-role projection reuses Foundation's actual invocation role resolution. Forging applies the existing Manufacturing rarity evaluator before unfinished physical work or concurrent magic-first expenditures; Manufacturing independently enforces its authored requirements. An Any gate over multiple potential physical check performers is unsupported because it does not establish qualification of the actual performer; an All gate can establish the entire cohort. Explicit prior completed physical stock and abandonment remain governed by their existing progress contracts. No new rarity or potency mapping, new progression, Enchanting Competency or spellcasting gate.
- **F-02 root cause:** optional root disposition switches and the Enchanting catastrophe-consumption flag could leave ordinary catastrophe unresolved, including physical terminal failure after committed magical work. The default root now closes failed with no forged product, consuming actual child-authorized due inputs, and destroys the exact provisional physical intermediate on magical catastrophe. The authorized provisional-target path permits magical catastrophe expenditure; ordinary Enchanting still requires its own explicit policy. Explicit preserve-physical and destroy-physical remain supported; the historical physical-commit boolean has been removed from the current profile schema because it did not affect execution. Earlier committed work and costs remain historical, including recurring magical costs. Do not invoke an unstarted child, debit a future allocation that has not been validated by its child, or refund a previously committed cost. Retry and abandonment remain distinct. Other unsupported disposition/property histories fail closed.
- **Evidence added:** `NativeForgingIntermediateAuthorityTests.NativeForgingRarityBoundary` (all six minimum-level boundaries, below-boundary levels, verified sparse and explicit level zero) and the existing parameterized actual-handler fixture (missing/unsupported rarity, omitted/wrong gate, stricter additional gate, child-specific role, magic-first insufficient qualification, ordinary Enchanting catastrophe isolation, default immediate and timed physical/magical catastrophes, concurrent physical catastrophe after magical costs, existing explicit policies and existing retry/abandonment). Assertions cover no consequences from rejection, exact due inputs, provisional stock identity, no duplicate expenditure or publication, persisted prior pool spends and closed/replayed activity.
- No Construct Assembly or Wild Cooking source/catalog changes. Foundation's role projection is a refactoring of the same verified invocation rules; their existing regression suites passed as part of complete runtime CI.
- The original workstream report is a historical snapshot. This section supersedes its older optional default-failure statements. Reference: Heliana's Guide v2.02, printed pp. 112–115; Dorks & Dice's approved rarity policy and consequence boundaries take precedence.

## Readiness assessment

The initial remediation `902a188b8ec03ced977229b909305866d6b8497d` passed structure ([46590468413](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46590468413)) but failed native API Release compilation ([46590468333](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46590468333)) because invocation provenance still referenced a relocated role-scope local. The corrected runtime candidate `36fd753779d5a1f17eebbf87eb3f73d6909c80eb` passed both complete workflows: [structure 46590653469](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46590653469) and [native API 46590653465](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46590653465). Actual native API job logs (142447392159): 2,087 Mechanics, 202 Host and 810 Python tests (3,099 total; 25 additional Mechanics cases; zero failed/skipped C#). Release build, authoritative/working separation, Docker layering, ingress and readiness passed. Validation was performed in GitHub Actions, not a local .NET environment.

F-01 and F-02 are remediated within the supported native contracts. No remaining known technical blocker in the targeted scope on the validated runtime candidate. Existing unsupported cases and external integration dependencies remain unchanged; a policy requiring expenditure of future unvalidated child allocations would need additional explicit authority. This report-only follow-up does not alter runtime or tests, but both complete workflows must still pass on the exact report-bearing head; record that head and its actual results in PR #257. Subject to that validation, the candidate is ready for independent acceptance/merge approval, not independently approved by this implementation review. No general stabilization, main merge or deployment. Not production deployment or human playtesting ready.
