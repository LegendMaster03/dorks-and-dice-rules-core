# Generalized Trait System — controlling design, scope and acceptance

Status: all 27 approved dispositions reconciled and validated; trait-specific completion and consumer cutover pending. General cleanup is separately tracked, not a prerequisite. This document supersedes the former incremental execution acceptance plan. Draft PR #306; integration branch `feature/generalized-trait-system`. No main modification or deployment without explicit authorization.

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

All 27 entries are **USER-APPROVED DISPOSITIONS** (user approved the central proposal on 2026-12-11). Implementation reconciliation is not complete. Decisions concern additional executable functionality, not deletion or alteration of original written rules, canonical mechanical definitions, configured provenance or previously supported behavior. Reconcile mixed groups by retaining genuinely equivalent baseline processing and removing newly introduced unsupported receiving; defer new execution and remove exclusively supporting contracts/fixtures; retain A10 only within verified existing Origin parameter ownership and ordinary grouped damage receiving. No final acceptance follows from approval of this proposal.

| ID | Disputed additional behavior | Disposition |
|---|---|---|
| A01 | Creature Climb and Swim Speed receiving | Reconcile |
| A02 | Creature Low-Light Vision evaluation and capability gates | Reconcile |
| A03 | Creature Poison Resilience damage and saving-throw receiving | Reconcile |
| A04 | Companion class and feat passive trait acquisition | Defer added execution |
| A05 | Personal class and feat passive trait acquisition and associated receiving | Reconcile |
| A06 | Equipment-granted Low-Light Vision receiving | Reconcile |
| A07 | Personal non-Origin Cavernous Sight acquisition and level-gated receiving | Reconcile |
| A08 | Generic typed creature and personal damage-defense receiving | Reconcile |
| A09 | Personal non-Origin Born of Flame and Born of Ice receiving | Defer added execution |
| A10 | Direct, mixed, recombined and inherited configured resistance receiving | Retain with limits |
| B01 | Non-equipment Slow and Hamstring receiving | Reconcile |
| B02 | Non-equipment Sap, Vex, Concussive Blow and Focused Strike receiving | Reconcile |
| B03 | Non-equipment roll-effect receiving in specialized Disarm and Sunder | Reconcile |
| C01 | Paid Dragonborn Breath Weapon execution and multiple-target settlement | Defer added execution |
| C02 | Independent creature Breath Weapon execution | Defer added execution |
| C03 | Automatic creature d6 recharge processing | Defer added execution |
| C04 | Activated trait advancement, companion acquisition and roster transitions | Defer added execution |
| D01 | Temporary Damage Immunity execution | Defer added execution |
| D02 | Potent Venom execution | Defer added execution |
| D03 | Chthonic Life Siphon execution | Defer added execution |
| D04 | Flames of Phlegethos spell damage rerolls | Defer added execution |
| D05 | Flames of Phlegethos protective flame activation, timing and illumination | Defer added execution |
| D06 | Flames of Phlegethos melee-hit retaliation | Defer added execution |
| E01 | Temporary magical trait defense receiving | Defer added execution |
| E02 | New GrantTrait component and nativeTraitDelivery contract including paid local casting | Defer added execution |
| E03 | Held/Ready temporary trait delivery | Defer added execution |
| E04 | Cooperative cross-recipient temporary trait delivery | Defer added execution |

Approved interpretation: generic identity and structural graph ordering are source-independent; actual acquisition, applicability, parameter configuration, and effect receiving remain with the relevant owner. Remove the provisional Origin-usage exclusion and hard-coded Low-Light Vision exception in a coordinated owner-qualified cutover, not by blindly broadening existing runtime admission. Do not promote synthetic grants, add mechanics or force differently costed or timed effects into one identical trait. Preserve compound traits.

## Acceptance and current status

1. Compare baseline and current implementation; inventory mechanically equivalent authored definitions, schema fields, source adapters and processing; justify retained differences.
2. Publish exact-SHA shared contract and align source-specific binding and eligibility to it. No new execution requirement follows from generic representation. Replace superseded internal schemas directly.
3. Reconcile all 27 decisions and mixed changes; remove rejected new functionality and unnecessary contracts/fixtures; maintain written rules and baseline supported behavior. No Bestiary corpus conversion.
4. Verify multiple direct/indirect routes, configurations, independent ownership, source loss, cycle detection and existing composition using actual baseline-supported behavior. Use focused structural tests as needed without adding execution paths.
5. Integrate workstreams, inspect final net diff for actual consolidation/removal, and run current-contract Core and consumer tests against exact revisions. Document any unsupported/manual behavior and actual test results.
6. Final review and explicit approval before main merge/deployment.

Do not use test counts, breadth of receiving, or supported ability counts as progress metrics. Report consolidated definitions and equivalent logic, removed duplication and why remaining infrastructure is required. No final acceptance or completed executable shared contract at C0. No runtime code changed by the scope-reconciliation document update; no new test run claimed. Previous CI evidence remains historical only.


## C1 — source-neutral authoring decision and presentation checkpoint

The following authoring target is now controlling for coordinated implementation. The search boundary is executable at `a43c9734278ce40d21de62ef17d7737721dd13ac`; the authoring cutover is **not** yet executable. Prepare the data/reader changes together and publish a tested exact-SHA contract before consumers adopt new raw data shapes. Do not maintain old and new schema aliases after cutover.

### Definition and source placement

- Use the existing flat native entity envelope (`id`, `name`, `kind: "trait"`, description and existing typed mechanical fields) as the sole canonical authored representation. The 62 equipment trait records already use it. The 105 Origin definitions currently repeat identity and presentation inside nested `trait` objects; flatten these only in a coordinated cutover. Keep stable canonical IDs and complete mechanics, statuses and written restrictions. Do not normalize IDs just to remove their historical prefixes, or unify whole traits that have different mechanics.
- Remove mandatory exclusive `originFamily` from canonical definitions. A biological gene is an Origin-owned usage of a generic trait; a Construct operational reference is a separate Origin-owned usage. A definition may be used by more than one authorized source without changing its identity. Directory location and ID prefix confer no eligibility. Preserve current candidate/retired/approved dispositions.
- Reuse the existing `rule.creature-origination` biological transmission policy for shared per-gene metadata keyed by canonical trait ID (proposed location `biologicalTransmission.genes`). Store only the existing local characteristic identity, transmission/composition/binding metadata where it is shared by the current biological usages. Put source-specific binding rules and contextual names/descriptions with the actual source occurrence where needed. Do not create another generic catalog entity per gene, another gene engine, or a parallel mechanical definition. Workstream 2 owns the exact metadata inventory and final map, including any local IDs that differ from the generic definition. Shared values must not be duplicated across many placements when the current Origin policy already governs them uniformly.
- Construct components already use explicit `operationalOriginTraitIds` references. Retain existing inherent/operational distinctions, component requirements and offer evidence at the actual component/design source. The generic movement, sense or other mechanical definition does not contain a Construct acquisition gate. Do not infer that any same-category trait is an available component or gene.
- Existing parameter dictionaries (`Parameters`, `ParameterSources`, offered parameters, and the existing typed mechanical field) suffice for configuration. A configurable component refers to a named parameter instead of a particular ancestral source. For example `damageResistance.damageTypeFrom: "damageType"` replaces the lineage-specific literal in the canonical resistance definition; the source owner's binding retains `lookup: "nearest", sourceField: "damageType"`. Breath Weapon's damage type and area follow the same separation while its distinct action, save, progression and resource rules stay intact. Parameter names/value shape are defined by the existing component/owner, not a new universal expression or parameter engine. Workstream 2 inventories other existing source-bound fields before converting them. Preserve each selected value, matching contributor evidence, recombination permission and inherited configuration.
- Contextual populated projections may retain their existing source-local identity, presentation and typed fields where required by Origin mechanics or UI. Construct an owner view from the generic definition and that owner's usage metadata; do not store a second authored mechanical copy. Audit source-specific full-payload comparisons and exact fingerprints rather than stripping evidence or treating any trait as a grant. New cross-domain acquisition/receiving is not authorized by this authoring change.
- `NativeTraitDefinitionCatalog` remains the shared identity/definition boundary; source adapters supply actual eligibility. Replace the exclusive Origin/direct-grant category checks with owner-qualified references at cutover, preserving baseline authorization. Do not broaden the current Low-Light Vision exception or accept any disputed receiver as part of this change. The old exception and provisional receiver contracts require disposition/hunk reconciliation.

### Presentation contract (implemented first increment)

First-party Wiki private browse `GET /api/private/rulesets/{rulesetId}/rules`: exclude internal kind `trait` before counting and pagination; facets and first-party list entityCount reflect the same visible population. Explicit trait-category searches return zero. Other rulesets, raw internal catalog, public/authenticated consumer catalogs and exact-ID private lookup remain unchanged. Exact-ID lookup is still needed for contextual references; the Wiki must not expose a standalone trait route or global search entry from it. This is not a data-access or distribution policy change.

The existing Origin source/lineage occurrence and reverse source relationships remain the presentation boundary. After source usage cutover, derive characteristicFamily/usage and populated occurrences from actual Origin-owned metadata and reference occurrences, not category, path or exclusive generic family. Preserve canonicalTraitId, sourceId, occurrence path, selected configuration and provenance; distinguish source-level authored offers from character-level acquisition. Keep established contextual Mastery pages by following actual type/group/grant relationships and resolving referenced definitions; do not enumerate all generic definitions as standalone Wiki content. Coordinate any concrete deficiency in the existing contextual API before inventing a new endpoint. Character Sheet internal option discovery is not the Wiki browse API; retain correct source-qualified option projections.

Regression added in `a43c9734278ce40d21de62ef17d7737721dd13ac` exercises real first-party catalog count, facets, page across hidden traits, explicit category and ID searches, and retained internal/exact-ID access. Workflow runs 48916832255, 48916832296 and 48916832362 were in progress when checked. No local .NET SDK or executed local regression.

### Actual workstream ownership (supersedes suggested branch names)

- Biological/Construct: `feature/generalized-trait-biological-construct`, draft #309, independent refactor checkpoint `fd1edea0589805deb50306fb9fecb159413d5236`. Owns Origin metadata inventory, canonical Origin data migration, source-specific readers/projectors and focused tests. Central owns shared loader/definition catalog cutover; coordinate exact migration together.
- Other consumers: `feature/generalized-trait-consumers`, draft #308, checkpoint `4d662561d51f804dc127ab39580123c6e19b6878`. Its submitted shared attack/spatial refactors are authorized for review, not automatic acceptance. Continue existing Mastery-owned processing work; central owns common passive/combat intersections and no disputed receiving expansion.
- Legacy cleanup: `workstream/legacy-development-compatibility-cleanup`, draft #307, checkpoint `f6bef1e87043139cd2b12883e1dbffc234e7e46f`. Reserve retired migration-only ledger sections and migration paragraphs in both native READMEs to this stream. Cross-stream retired training/Origin and Life Experiences consumers require coordinated direct cutover; no deletion of live consumer evidence on the basis of naming alone.
- Wiki draft #65 and Character Sheet draft #138 are active; use the new search checkpoint for private reference browse and preserve contextual occurrence links. No final source usage schema yet; don't treat C1 authoring design as an already deployed API. No Site work absent demonstrated need.

No workstream PR is accepted or merged by this checkpoint.

## Disputed implementation history index

This maps all 27 pending dispositions to the primary introducing commits in the actual PR commit history. It is a review starting point, not an exhaustive hunk/removal list; mixed commits must be split by behavior rather than reverted indiscriminately. Later dependent files/tests may also change.

| ID | Primary commit(s), short SHA | Main review surface |
|---|---|---|
| A01 | 74357e0, 4026292 | NativePassiveMovementTrait, NativeCreaturePassiveTraits, NativeEffectiveCreature |
| A02 | d189063, 2d41764 | NativePassiveLightTrait, creature capability and perception receiving |
| A03 | 3745bd9, e0391d9 | NativePassiveResistanceTrait, NativePassiveTraitSavingThrows, creature defense/save receiving |
| A04 | deca8d7, 032e1cf | NativeAcquiredPassiveTraits, NativeRecipientFeatureGrants, companion binding |
| A05 | 032e1cf, 187dc41, 38f5ee9, 9ee56dd, 59fde83 | acquired personal projection, speed, damage, light and spatial receiving |
| A06 | d8241a8 | direct-grant Low-Light Vision exception, actual equipment qualification/vision |
| A07 | 3b40d7f | NativePassiveDarkvisionTrait, acquired personal level gate |
| A08 | 7f8c104 | NativePassiveTypedDefenseTrait and creature/personal receiving |
| A09 | 7f8c104 | level-gated Born of Flame/Ice personal receiving |
| A10 | 0f48667, b5e7c83 | NativeConfiguredResistanceTrait, NativeConfiguredOriginTrait, grouped damage |
| B01 | 108a5e9, 83725e6 | NativeMovementSpeedTrait, movement/settlement authority |
| B02 | 9d139cb | NativeTraitRollMode non-equipment authority, timed roll/contest |
| B03 | 79db7fc | NativeDisarmExecution, NativeSunderExecution, shared active roll receiving |
| C01 | 6c429b1, a143ad8, 6782562 | NativeBreathWeaponExecution, NativeSaveDamageReceiving, paid area and mixed-origin execution |
| C02 | bb50294 | NativeCreatureBreathExecution, independent activation |
| C03 | bb50294 | NativeCombatBoundaryExecution, creature recharge |
| C04 | 13b57d3, febe2ce, 80ea312 | NativeCreatureActivatedTraits, advancement, companion roster/lifecycle |
| D01 | 70da80d | NativeTemporaryDamageImmunity, configured/timed damage receiving |
| D02 | 0afa8ad | NativeOutgoingTraitDamageReceiving, grouped defense resolution |
| D03 | 1b5ea43 | NativeLifeSiphonExecution, recovery/event integration |
| D04 | 6f8ff5f | NativeSpellTraitRerolls, spell-effect and delivery integration |
| D05 | f6a31ec | NativeProtectiveFlames, timed activity/light receiving |
| D06 | 5649782 | NativeFlamesRetaliation, verified melee-hit and damage receiving |
| E01 | 1a3abd1 | NativeMagicTraitDamageReceiving, timed magic defense evidence |
| E02 | 27c797f, 7f00679 | NativeLocalMagicTraitDelivery, NativeMagicEffectContracts, ongoing binding |
| E03 | 65d2404 | NativeHeldReadyPayloadExecution, NativeReadyExecutionReceiving |
| E04 | c12eaf9, 8537c59 | NativeCompanionCooperativeMagicExecution, dependency merge |

The preparatory catalog commits 1eb6f04, b674f1b, 3aa1aac, 1b4eca5, 261244e and 3f75d2e are primarily consolidation/category work, but final source eligibility and presentation must be reconciled. Mastery component extraction commits 2fde149, d7e76cd, 4f5c5a6, 920fc68, ff72cd1 and ab26a9d are candidates for baseline-equivalent retention, subject to actual semantic diff and tests; the presence of fixture cross-source behavior is not proof of authorization. Do not revert these solely because neighboring commits exceeded scope.

All dispositions remain pending. A request to continue independent work is not an approval or rejection of any listed execution group.


## C1a — common graph implementation and atomic schema cutover coordination

At `d9cd91d2ebcca151d97c53fb32fefe2c0edb5a9e`, the two existing topological traversals in NativeTraitGrantCatalog and NativeTraitInheritance use the same `NativeTraitGrantCatalog.TryOrder` implementation. This is structural ordering/cycle validation only. The caller still validates actual references and granting context, and Mastery still owns training gates, facts, alternate routes and availability. The prior deterministic runtime order is preserved; repeated edges participate in validation and equivalent routes still deduplicate in the owner. Existing cycle/diamond tests are retained; added regression verifies duplicate versus independently gated edges and loss of either acquisition route. No gameplay execution path added or removed.

The earlier search implementation at a43c973 passed exact-head Core CI (48916832296), rewrite structure (48916832255) and SRD validation (48916832362). Graph increment CI 48917446202, 48917446280, 48917446241 was pending at inspection; do not claim success before results.

### Atomic authoring cutover instructions

Workstream 2's actual inventory: 35 of 97 biological definitions have 36 originBindings entries (19 spellcastingAbility, 9 giantAncestryAbility, 4 subTrait, 3 damageType, 1 area). Breath Weapon alone declares top-level originComposition.recombinableParameters. Retain all existing source lookup distinctions (leaf/nearest, manifested-intrinsic/source or descendant, manifested-trait-choice/contributor) and complete parameter values, inherited provenance and resource dependencies. No separate gene system.

- The canonical flat `trait` record stores existing mechanical fields and generic identity. For a bound mechanical value, use the existing component's parameter name instead of a source-specific token. Keep source-specific acquisition and binding metadata out of that record. Preserve existing written text in the actual populated usage if it is source-specific.
- Biological usage metadata in `rule.creature-origination.biologicalTransmission.genes`: an object keyed by canonical trait ID. Each value carries the existing source-local characteristic `id`, plus `originBindings`, `originComposition` and contextual presentation overrides only where applicable. Entry presence is the existing candidate gene classification, not automatic manifestation or eligibility; existing native/authenticated contributor checks continue. Do not store a second copy of mechanical fields. Source-local exceptions, if genuinely needed by existing rules, belong to their actual source reference, not generic mechanics. Do not invent exceptions.
- Construct usage is established by the existing explicit installed/operational component/design references. Retain local identity and any contextual metadata at the Origin usage boundary; keep operational conditions and dependencies in the component/offer owner. Where metadata is shared, do not duplicate across components. No blanket gene eligibility from Construct usage or vice versa.
- Existing source payload projection is a contextual view for the actual Origin owner and may preserve current source-local fields consumed by that owner. Use a single placement-aware reader to assemble it from flat canonical mechanics and explicit usage. Replace repeated direct nested `Definition["trait"]` accesses at affected owner boundaries; the reader must not grant acquisition or manufacture an effect. Preserve existing source path, index, canonical identity, parameter evidence and validation. No permanent legacy inline or nested authored aliases after migration; update fixtures/consumers together.
- Temporarily assign the atomic authoring-cutover implementation proposal to draft #309 (including necessary Content loader/catalog and shared reader edits normally centrally owned), with central architecture review and integration retained here. This avoids simultaneous incompatible edits across the 105 definitions and shared reader. Central will not independently modify those shared schema files while #309 is preparing the coordinated proposal. #309 must identify any non-Origin receivers that depend on the nested payload and coordinate those edits with central rather than change disputed behavior. Do not require #309 to modify, approve, or delete the disputed receiving paths independently. No parallel schema on integration.
- Consumer #308 may continue Mastery-owned equivalent processing, but no independent generic schema or granting-source edits until this proposal is pinned. Wiki/Sheet can consume the validated search checkpoint now and must wait for exact source-usage projection shape before migrating raw family filters. Legacy #307 owns the reserved migration-only sections; coordinate active training contract retirement directly with consumer owners.

Initial #309 review: repeated predicate substitutions are semantically equivalent to the existing helper, but skill proficiency, tremorsense and innate spell progression still read the raw nested field after the check. Eliminate these repeated lookups in the atomic migration and use the verified contextual payload already read; preserve the exact saved/authored equality checks. No acceptance yet; current #309 is an independent draft. Do not merge workstream branches solely on a static review; verify actual head/base and runtime regression.

All 27 execution dispositions remain pending. C1a is not an executable flat-authoring cutover; that remains an integration blocker until the coordinated proposal and its current-contract tests are available.


## C1b — coordination decisions and parameterized descriptions

This checkpoint resolves outstanding coordination requests; it is not final acceptance. The Origin authoring candidate is still staged separately and not an executable contract. The user-approved direct effective field-path syntax was reported in #306 comment 7642581756, superseding the earlier mechanics/parameters namespaces. Adopt the same contract across the existing unified trait corpus.

### #309 — atomic authoring migration and description rendering

Continue the atomic authoring cutover on the current staged candidate branch. The shared Content renderer uses direct field paths such as `{damageResistance.percent}` and `{damageResistance.damageType}` in a single owner-populated effective trait object. Render only at contextual presentation boundaries; use existing configuration/modifier outputs, not new calculations. Keep descriptions separate from saved mechanical evidence and exact authored/effective equality checks. Unbound fields must remain explicitly unresolved; do not show raw parameter names as values or guess defaults. No expressions, arithmetic, recursive substitution or separate template parameter namespace. Literal descriptive text remains valid when not describing a configurable mechanical value. Preserve restrictions, timing, activation, and actual wording meaning. Do not add mechanical fields merely to make a description easier to render.

#309 retains ownership of the shared renderer, Origin authoring/template migration, populated Origin presentation, Content catalog/loader, source usage and related fixture/Python cutover. Review all 105 Origin definitions and the current source-dependent fields. Canonical Low-Light Vision identity should replace the historical suffix alias in NativeOriginVisionProjector while preserving source/occurrence proof and the exact rule check.

For identified disputed intersections (NativeConfiguredOriginTrait, NativeConfiguredResistanceTrait, NativeAcquiredPassiveTraits, NativeCreatureActivatedTraits, NativeBreathWeaponExecution, NativeTemporaryDamageImmunity), #309 may propose the strictly necessary representation-only edits on the atomic candidate: change raw nested reads to verified appropriate payload reads and old parameter-reference literals to the approved names. Preserve every existing admission gate, validation, scope, rule, receipt and outcome. Do not authorize any new source or receiving behavior, add an execution path, relax shape checks or resolve the disputed dispositions. If a mechanical decision is required, isolate and return it to central; identify these files/hunks explicitly for central review. This delegation avoids a broken intermediate branch and does not constitute approval of the underlying added functionality. No merge before exact candidate CI and central review.

### #308 — resume only bounded equipment description authoring

Independent Mastery processing at 4777594a17591083fe1ea019f18ea26d6e27a87c is checkpointed; isolated validation run 48919225984 completed successfully. Resume for the newly approved parameterized description work only, owning equipment-traits.json and directly necessary description tests. Review all 62 existing records (49 Mastery, 13 equipment properties); preserve the property-versus-Mastery distinction and mechanics. Replace duplicated configurable values with direct effective field paths, for example Slow `{speedEffect.value}`, Push `{spatialEffect.feet}`, Parry `{defenseEffect.amount}`, Weak Spot `{attackEffect.maximum}`. For factors use semantically equivalent wording without arithmetic (e.g. multiply Speed by `{speedEffect.value}` instead of a hard-coded half or computed percentage). Keep eligibility/activation restrictions, written design status, and existing fixed mechanics intact. Do not create unsupported parameters or turn unrelated prose into templates. Coordinate renderer-dependent tests with #309; if the shared renderer is not yet available on this branch, stage authoring independently and validate the combined candidate rather than introducing a second renderer. Return to hold after this tranche. Central retains disputed B01–B03, shared defense/attack receiver and technique kernel review.

### #307 — resume verified independent legacy removal

Reserve the two VerifiedCharacterTrainingAuthorization constructor fixture sections in tests/RulesCore.Host.Tests/NativeMechanicsApiTests.cs for #307, identified in comment 7642110790 (approximately lines 2894–2898 and 3044–3047 of audited HEAD). Allow any directly associated assertion updates for this same retired transport contract. Remove the retired Competency alternatives dictionary and duplicate-policy argument while retaining Skill alternatives, current equipment/progression parameters and genuine current training validation. Inspect each actual caller, preserve numeric competency level aggregation and existing legitimate Skill decisions. Coordinate before touching unrelated shared tests. #307's current head f49d2ea899ab2c9828d95d8b7b70df813421e9b6 isolated validation run 48919454255 completed successfully.

Continue independent confirmed retired compatibility. For the retired Origin skill-rank projection, #307 owns non-Origin Host/training transport removal and focused tests after identifying exact dependencies; #309 owns Origin projector removal during coordinated authoring migration. Preserve Adaptable Learning's unresolved replacement/load disposition, written rules, and current entitlement behavior. Coordinate actual affected paths before editing. For active shared training, equipment selection and class RequiredChoices contracts, deliver precise old-to-current input/output mapping, affected consumer call sites and test plan; do not remove actively consumed fields until the direct coordinated replacement is ready. No new compatibility aliases; no consumer branch edits by #307. Old combat capacity fallback, biological gene snapshot fallback and direct-cost Construct path require owner review of actual current behavior, not deletion based on names. Do not reopen user-facing gameplay design. No database reset or merge.

### Wiki and Character Sheet — retain user-directed hold

Independent workstreams have reported passing exact-head validation at Wiki f503e16853b73d2a3a4807f514e8e83179550367 and Sheet a8584ca2693b9026109b5b545ab57218d43cfa37. Continue hold until a tested combined Core contract is pinned. The forthcoming direct-path description renderer must be used at contextual presentation, not exposed as unrendered user-facing template strings. Prefer populated descriptions from the owner-qualified Core projection; do not implement parallel mechanical interpretation in either consumer. Unconfigured options must show unresolved configuration explicitly. Final adoption includes usage-derived contextual presentation, genuine current training/class contracts, exact Core/consumer pinning, and correction of the historical literal-main SHA gate. No Site changes unless an actual dependency warrants them.

Central integration retains approval/reconciliation of all disputed groups and final combined testing. All 27 dispositions remain pending. No workstream closure, merge, deployment or final acceptance at C1b.


## C1d — approved scope reconciliation

The fully validated contextual equipment reference increment `55e8bc74c22990f40235dd55a43af9b7c9d8d5ca` is promoted to the primary integration branch (run 48927433219 successful, exact checkout confirmed). The prior combined regression at `6420a39304ee11f128809b770139f5bbee3cef2a` also passed both isolated and primary CI. The user's approval resolves the 27-group decision blocker: 10 mixed reconciliations, 16 deferred additional implementations, and A10 narrowly retained. Earlier pending-disposition statements in C0–C1c are historical checkpoints, not current authority.

Execute removal in dependency order, starting with E01–E04 (fixed temporary magical trait delivery/receiving), preserving ordinary baseline casting, Ready, cooperative casting, lifecycle, and damage. Then reconcile D/C/B/A dependent surfaces with targeted hunk review, preserving actual original content, accepted refactors, and A10. Validate each coherent tranche on a separate branch before promotion. No main merge or deployment. Wiki/Sheet remain on hold pending the tested corrected Core contract; shared active training/equipment/class compatibility requires coordinated cutover. Approval of these dispositions is not approval of final implementation or production release.


## C1f — trait-first completion

All 27 user-approved dispositions are implemented at `d3c99b954b906b4685ebce557c5bf40f3f337f51`; exact full run 48932798548 passed (3387 Mechanics, 237 Host, 824 Python, native audit and Docker). The three independent Core workstreams #307–#309 are incorporated and closed. The validated equipment-selection and suppression cleanup at `ea904fbd1af5c15041e04659a014abadbaf589c6` is already integrated (48933460983 passed). No production trait definition or written rule was changed by disposition removal.

Per the user's subsequent scope clarification, finish trait consolidation before resuming general cleanup and optimization. General cleanup may include concrete defect fixes and redundant-state removal, but not gratuitous redesign or added content/capabilities. Preserve the existing single equipment TrainingLevel: proficiency = level >= 1, Mastery = max(0, level - 1), unknown remains unknown. The separate validated Competency/Life Experience candidate `02a8710e9c84c95a76ea39cb5b504ea5f5281320` (48934324327 passed) remains on `integration/generalized-trait-c1d-dispositions`, not integrated or required for this cutover. Do not make allocated Skill/Competency input type separation, manifestation patch redesign or class RequiredChoices replacement prerequisites. Reassess their concrete benefits separately. No consumer edits for unpromoted general cleanup.

Trait-specific candidate `integration/generalized-trait-final-contract` starts from the tested primary. Retained property acquisition uses the existing positive equipment-property classification with verified current property occurrence, not a negative Origin-usage filter. A structural reference to a generic trait or Mastery is not proof of a retained property entitlement; explicit equipment group/type/item and verified source grants keep their existing rules. A structural shared-use fixture proves Origin usage does not exclude a qualified property, while unqualified retained references do not acquire themselves or descendants. Existing property route, fact, training, source-loss and stale-revision tests remain. No new field, classification, source grant or production rule authored. This is an owner-local eligibility correction, not a global trait family.

Pin exact tested trait contract, reconcile Wiki #65 and Sheet #138 against that contract, and complete integrated acceptance. Adopt only directly required consumer changes, including already integrated removed fields where actually consumed. No Site work, unrelated contract redesign, database reset, main merge or deployment. Final approval remains required.
