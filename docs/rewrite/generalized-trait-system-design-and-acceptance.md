# Generalized Trait System — controlling design, scope and acceptance

Status: scope reconciliation; implementation acceptance suspended. This document supersedes the former incremental execution acceptance plan. Draft PR #306; integration branch `feature/generalized-trait-system`. No main modification or deployment without explicit authorization.

- Authorized comparison baseline: `89bf1a29a845716083851c45c2c72401cc76c557`.
- Audited implementation and initial coordination code checkpoint: `8537c591986bc5b27386c24730d90a40887cc711` (53 commits, 236 changed files, +9,544/-657).
- [Historical design, increment reports and CI references at the audited HEAD](https://github.com/LegendMaster03/dorks-and-dice-rules-core/blob/8537c591986bc5b27386c24730d90a40887cc711/docs/rewrite/generalized-trait-system-design-and-acceptance.md). Retained as evidence, not as authority or acceptance criteria. Passing tests do not authorize additional behavior.

## Purpose and scope

Internal consolidation of existing mechanically equivalent content, data representations and processing. Preserve original written rules and existing supported behavior; neither a written rule nor a successful new fixture authorizes implementing an unsupported mechanic. Do not add gameplay content, granting sources, execution paths or generic engines to demonstrate architectural breadth. Remove redundant representations, code and obsolete internal compatibility. Do not convert ordinary statistics, properties, skills, conditions, resources or capabilities into traits.

Sources/consumers: Biological Origination, Construct Origination, inherent creature traits, classes, feats, Equipment Mastery, magical items and spells. Ordinary nonmagical equipment has stats, modifiers and properties, not inherent traits; its group/type/properties may determine which traits a trained individual can use. Magical items may grant traits. Spells use existing effect mechanisms; no Magic redesign. Companion, Sidekick and Pact of the Chain remain suspended; maintain existing baseline functionality only. Retained 5e/5.5e SRD Bestiary corpus is test material: no conversion, completion or rewrite. Preserve deliberate external 3.x/5.x interoperability.

Generic definitions are internal infrastructure, not standalone Wiki content or search results. Render populated traits only in their real source contexts. Site changes only if a concrete regression establishes a need.

## Coordination contract C0 — pinned to audited code checkpoint

This is a controlling architectural boundary and inspection starting point, not a claim of completed source-neutral wire schema. The actual checkout remains provisional; disputed behavior at this checkpoint is not approved. Consumers may independently inventory, compare baseline, and refactor unambiguously equivalent behavior now. Central owns shared schema and publishes a subsequent exact-SHA executable contract before consumer cutover. No independent invention of alternative schema or grant engines.

### Three distinct concepts

1. Canonical definition: stable catalog ID, mechanical definition, configurable mechanical parameters, and existing classification where relevant. One category `trait`; no obsolete `origin-trait` alias or parallel registry. Source eligibility, ancestry lookup, acquisition timing and training conditions belong to source-specific placement/configuration rather than the reusable mechanical rule. Generic parameters are not independent grants; compound traits retain their established meaning.
2. Configured granting occurrence: existing owner-verified source, recipient/occurrence, definition ID, parameter values and provenance, resource/activation ownership and existing applicability requirements. Reuse native Origin, feature and Mastery contracts rather than require a new persisted occurrence or universal acquisition model. A reference is not authorization to acquire, activate or execute. Keep unsupported/manual states distinct.
3. Applicable mechanical contribution: owner-qualified, populated component or existing typed fact submitted only to an existing supported mechanical receiver. A shared decoder/calculation must not create a new receiving path, authorize effects or assign a new grant. Use existing owner composition, timing, resource and execution rules.

Multiple routes to the same trait retain their distinct provenance; alternative routes to the same nonrepeatable contribution are not extra copies under the existing rule. Losing one route must not remove another applicable route. Do not collapse differing configured values, independent resource pools, recipients or repeatable grants solely by trait ID. Preserve existing conflicts/adjudication instead of inventing universal stacking. Deduplicate repeated traversal of the same edge/occurrence while retaining genuinely different routes. Validate cycles and unresolved references; no global acquisition traversal is assumed necessary.

### Existing code and limits verified by inspection

- `src/RulesCore.Content/NativeTraitDefinitionCatalog.cs`: current canonical category, explicit Origin family, nested trait payload; recognizes a particular Low-Light Vision ID as a direct-grant target. Category unification is legitimate; the special cross-domain exception is disputed A06-related behavior, not the target general contract. Review family/payload placement so generic identity is not coupled to acquisition. Do not broaden eligibility or remove disputed behavior without disposition.
- `NativeTraitGrantCatalog.cs` in Content: existing grant reference reader, required training/fact gates and acyclic graph validation. Baseline already supports this. Keep existing grant semantics in their owner context; do not make training an obligatory field for biological or spell grants.
- `src/RulesCore.Mechanics/NativeTraitInheritance.cs` at baseline: pure transitive traversal with verified source and occurrence IDs, alternate routes, conjunctive gates and cycle rejection; routes deduplicated by source, occurrence, root, level and facts. Its result groups by trait ID; that grouping is valid for established Mastery qualification, not a universal identity for configured occurrences. Reuse graph operations only where genuinely equivalent.
- `NativeEquipmentQualifications.Traits.cs`: baseline resolves equipment-group closure and training, sources and verified applicability facts. Keep this authority with Mastery and distinguish the equipment's properties from the individual's entitlements.
- `NativeOriginSourceDeconstructor.cs`, `NativeOriginBiologicalTransmissionEvaluator.cs`, `NativeOriginBiologicalTraitShape.cs`: baseline has source deconstruction, native and authenticated descendant offers, recognized payloads and transmission eligibility. Existing Origin contracts already preserve occurrence/parameter evidence; evaluate whether adaptation suffices before proposing any gene subsystem.
- `data/rulesets/first-party-001/native/origination/biological/genes/trait.damage-type-resistance.json`: current generic category still contains `damageTypeFrom: selected-dragonborn-leaf` and `originBindings`. A reusable damage-resistance parameter should not imply a particular ancestry; Origin retains lookup and proof of the value. Define equivalent payload/placement cutover with workstream 2 using actual existing parameter contracts, not new resistance receiving.
- `NativeRecipientFeatureGrants.cs` at baseline: separate earned acquisition identity, grant identity, applicability binding, recipient/executor/provider, repeatability and contribution provenance. Reuse existing recipient composition; do not implement new class/feat/companion grant kinds during consolidation.
- `NativePassiveMovementTrait.cs` and `NativeTraitRollMode.cs` at audited HEAD illustrate mixed refactoring and new receiving. Separate pure equivalent decoding/matching from new creature contribution/active non-equipment authority. ID-specialized matching and added typed fields must be reviewed against existing policy, not generalized by manufacturing new consumers.
- `NativeConfiguredOriginTrait.cs`, `NativeConfiguredResistanceTrait.cs`, `NativeAcquiredPassiveTraits.cs` are provisional mixed/disputed implementation surfaces, not a new contract to depend on.

Do not add public endpoints, persistence, authorization handshakes, compatibility adapters or source-specific DTO mirrors absent a concrete requirement. Preserve current owner and exact-state checks where needed by existing behavior. Development-only saved records do not justify migration; coordinate destructive resets explicitly.

## Parallel file ownership and integration

Each Core stream uses its own branch based on the pinned integration checkpoint or its documented successor; open its PR against `feature/generalized-trait-system`, not main. Consumer repos use their own branches. Ownership includes associated tests; for shared files submit proposed changes to the owning stream rather than concurrent edits. Branch names below are coordination suggestions, not claims of created branches.

| Stream | Primary owned surfaces | Independent work now |
|---|---|---|
| 1 Central architecture / integration | Content/NativeTraitDefinitionCatalog.cs, NativeTraitGrantCatalog.cs, NativeCatalogLoader.cs; Mechanics/NativeTraitInheritance.cs and shared NativeTrait*/NativePassive* component kernels; NativeMechanicsContracts.cs, shared receiving/Host endpoint intersections; controlling document and PR #306 | Separate baseline-equivalent refactors from disputed receiving; establish common mechanical schema and parameter boundary; integrate and test workstream PRs |
| 2 Biological and Construct (`feature/trait-origination-adaptation`) | Mechanics/NativeOrigin*, NativeConstructOrigin*; data/native/origination/**; tools/native_origin_trait_projection.py, character_origins_power_evaluation.py, character_origins_source_inventory.py; corresponding tests | Inventory existing payload, binding and gene/construct eligibility; prepare equivalent source placement and minimal adaptation; coordinate NativeConfiguredOriginTrait/Resistance with central; do not expand Origin mechanics |
| 3 Mastery, classes, feats, remaining consumers (`feature/trait-consumer-adaptation`) | Mechanics/NativeEquipment*, NativeRecipientFeatureGrants.cs, NativeRecipientFeatAcquisition, NativeCharacterProjector.cs, NativeCreature* and NativeMagic* owner adapters; data/native/equipment-traits.json and actual source references; corresponding tests | Inventory direct/indirect baseline grants, qualification, applicable terms and equivalent Mastery processing; no SRD creature data changes, magic redesign or unfinished companion work; disputed A–E changes coordinated centrally |
| 4 Core legacy cleanup (`feature/core-legacy-cleanup`) | Independent superseded Core contracts, tools and tests identified by its own audit, excluding above active surfaces until owner coordination | Distinguish obsolete development support from intentional external interoperability and current contracts; report overlap before changing shared files |
| 5 Wiki/Character Sheet | Consumer repos only; existing category filtering, routing, contextual rendering, catalog/options and API contract consumption | Inventory actual references, including existing Character Sheet PR #138 identified by earlier audit (reverify). Do not introduce standalone trait pages/search or redesign Site. Pin subsequent Core contract before exact-pair acceptance |

Paths under data/native in the table refer to `data/rulesets/first-party-001/native/`. Shared regression files and intersections (combat, movement, magic, resource, companion, Host endpoints and catalog tests) are serialized by central. Workstreams report branch/PR/SHA, changed surfaces, baseline behavior, removed duplication, remaining disputed dependencies and test evidence. Do not treat parallel PR merging as authority to accept disputed mechanics. No direct changes to main.

## Unauthorized implementation disposition register

All 27 entries are **PENDING USER DECISION**. Do not extend, accept, or delete disputed functionality before explicit disposition. The user's decisions concern added execution, not deletion or alteration of original written rules. Preserve original production content. Keep disputed surfaces isolated from new dependencies; currently they remain in the audited branch. After disposition, map each group to actual file/hunk/test/contract; for rejected groups remove new receivers and exclusively supporting infrastructure/fixtures while retaining equivalent baseline refactors. Approved groups require explicit scope and corrected architecture review; do not accept them unchanged because CI passed.

| ID | Disputed additional behavior | Disposition |
|---|---|---|
| A01 | Creature Climb and Swim Speed receiving | Pending |
| A02 | Creature Low-Light Vision evaluation and capability gates | Pending |
| A03 | Creature Poison Resilience damage and saving-throw receiving | Pending |
| A04 | Companion class and feat passive trait acquisition | Pending |
| A05 | Personal class and feat passive trait acquisition and associated receiving | Pending |
| A06 | Equipment-granted Low-Light Vision receiving | Pending |
| A07 | Personal non-Origin Cavernous Sight acquisition and level-gated receiving | Pending |
| A08 | Generic typed creature and personal damage-defense receiving | Pending |
| A09 | Personal non-Origin Born of Flame and Born of Ice receiving | Pending |
| A10 | Direct, mixed, recombined and inherited configured resistance receiving | Pending |
| B01 | Non-equipment Slow and Hamstring receiving | Pending |
| B02 | Non-equipment Sap, Vex, Concussive Blow and Focused Strike receiving | Pending |
| B03 | Non-equipment roll-effect receiving in specialized Disarm and Sunder | Pending |
| C01 | Paid Dragonborn Breath Weapon execution and multiple-target settlement | Pending |
| C02 | Independent creature Breath Weapon execution | Pending |
| C03 | Automatic creature d6 recharge processing | Pending |
| C04 | Activated trait advancement, companion acquisition and roster transitions | Pending |
| D01 | Temporary Damage Immunity execution | Pending |
| D02 | Potent Venom execution | Pending |
| D03 | Chthonic Life Siphon execution | Pending |
| D04 | Flames of Phlegethos spell damage rerolls | Pending |
| D05 | Flames of Phlegethos protective flame activation, timing and illumination | Pending |
| D06 | Flames of Phlegethos melee-hit retaliation | Pending |
| E01 | Temporary magical trait defense receiving | Pending |
| E02 | New GrantTrait component and nativeTraitDelivery contract including paid local casting | Pending |
| E03 | Held/Ready temporary trait delivery | Pending |
| E04 | Cooperative cross-recipient temporary trait delivery | Pending |

Recommendation, not disposition: reject additional execution introduced solely to prove genericity; retain authored rules and any behavior demonstrably supported at baseline. For A08/A10 and other mixed groups establish exact baseline boundary before removal; user may explicitly approve an exception or defer it to a separate mechanical project. No prior increment report can substitute for a decision.

## Acceptance and current status

1. Compare baseline and current implementation; inventory mechanically equivalent authored definitions, schema fields, source adapters and processing; justify retained differences.
2. Publish exact-SHA shared contract and align source-specific binding and eligibility to it. No new execution requirement follows from generic representation. Replace superseded internal schemas directly.
3. Reconcile all 27 decisions and mixed changes; remove rejected new functionality and unnecessary contracts/fixtures; maintain written rules and baseline supported behavior. No Bestiary corpus conversion.
4. Verify multiple direct/indirect routes, configurations, independent ownership, source loss, cycle detection and existing composition using actual baseline-supported behavior. Use focused structural tests as needed without adding execution paths.
5. Integrate workstreams, inspect final net diff for actual consolidation/removal, and run current-contract Core and consumer tests against exact revisions. Document any unsupported/manual behavior and actual test results.
6. Final review and explicit approval before main merge/deployment.

Do not use test counts, breadth of receiving, or supported ability counts as progress metrics. Report consolidated definitions and equivalent logic, removed duplication and why remaining infrastructure is required. No final acceptance or completed executable shared contract at C0. No runtime code changed by the scope-reconciliation document update; no new test run claimed. Previous CI evidence remains historical only.
