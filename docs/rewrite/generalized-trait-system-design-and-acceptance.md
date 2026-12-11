# Generalized Trait System — design and acceptance

Baseline: `89bf1a29a845716083851c45c2c72401cc76c557`. Development branch: `feature/generalized-trait-system`.
Status: initial cross-system reconciliation; terminology agreed with owner. The proposed catalog cutover and integration sequence below are not evidence of completed implementation or new gameplay approval. This is the single living workstream document, to be updated with implementation and acceptance evidence.

## Purpose and non-goals

Share exact reusable trait definitions and genuinely equivalent mechanical components across Origins, creatures, classes, feats, equipment and magic while keeping their granting, progression, qualification and receiving authorities. A trait may be passive, activated, triggered, conditional or compound. An ability is a capability exercised by a creature; not all traits require activation. Features may grant traits or other existing entitlements. Not every statistic or intrinsic capability needs a trait wrapper. No new combat, casting, progression, effect, resource, authentication or persistence engine. No full Bestiary conversion, class redesign, NPC class progression, Chain, Trainer or Sidekick numerical design.

## Verified existing contracts

| Area | Existing implementation / content | Reconciliation |
|---|---|---|
| Catalog | NativeCatalogLoader.ResolveOriginTraitReferences; NativeCatalogSnapshot.OriginTraitDefinitionId; NativeTraitGrantCatalog | Separate origin-trait and trait categories; references, identity, graph validation already exist. |
| Origins | NativeOriginContracts, NativeOriginSourceDeconstructor, NativeOriginReconciler, NativeOriginBiologicalTraitShape, NativeOriginBiologicalTransmissionEvaluator, specialized Origin projectors | Definition, offer, occurrence, manifestation, parameter and resource provenance exist; keep inheritance, pricing, recombination, form and grant eligibility with Origin. |
| Equipment | NativeTraitInheritance, NativeEquipmentQualifications.Traits and existing equipment execution | Direct/transitive grants, alternate qualification routes, training and verified handling facts. No blanket applicability across sources. |
| Character features and feats | NativeRecipientFeatureGrants, NativeRecipientFeatAcquisition, NativeCharacterProjector, NativeBardSharedFeatures | Existing acquisition receipts, recipient/executor/provider and effect contributions. Feat opt-in and some grants principally fixture-covered. |
| Creature development | NativeCreatureCapabilities, NativeEffectiveCreature, NativeCreatureAdvancement, NativeCreatureStatblockReader | Existing typed profiles and possession/availability/parameter gates; a gate never grants a missing capability. |
| Damage / health / events | NativeCombatDamageResolver, NativeCreatureDamageDefenses, NativeCreatureRegeneration, NativeCombatHealthExecution and owner contract | Reuse arithmetic and verified receiving; no universal stacking or generic state patch executor. |
| Magic | NativeCastingLifecycle, NativeMagicEffectContracts, NativeMagicEffectResolution, NativeMagicEffectCandidates | Bounded scaling and effect components exist, but are cast-specific; source-pinned review candidates are not an authoritative production effect catalog. |
| Training | NativeSkillProficiencyContribution, NativeCharacterTrainingComposer | Reuse existing skill, Expertise and competency contracts rather than represent skills as traits. |

The current catalog contains actual shared Origin definitions: Orc and Goliath reference trait.powerful-build (both carrying/lifting and Grappled escape benefits); Low-Light Vision and Natural Climber have shared mechanical definitions. Earlier provisional identity research does not override later selected content. Construct origin-trait records also exist and some require operational components; retain their actual provisional or starting-playtest status. Equipment traits are independently authored in equipment-traits.json; a stale status label does not override actual execution acceptance. Existing monster.orc has SRD Darkvision and Aggressive, unlike the native Orc; do not normalize this in this workstream.

## Proposed canonical contract

Use one ordinary native catalog category `trait` and stable existing IDs; no parallel persisted registry or permanent second category solely for development compatibility. Keep exact mechanical definitions, optional concept metadata, classification where applicable, allowed parameters and typed mechanical components. A concept is not an executable identity, equivalence or stacking policy. A component is not automatically independently inheritable.

Authored placement, verified acquired occurrence, configured values, current applicability and actual execution remain distinct. Preserve all acquisition/source history and any per-parameter or resource-owner provenance. The owner of acquisition determines whether a trait can be granted at all. Origins determines gene/construct eligibility, allocation, biological composition and manifestation. Equipment determines qualification, current holding and facts. Features determine earned access and recipient/executor/provider binding. Creature advancement determines actual individual development; no new level track. Identical nonrepeatable contributions can compose once only under the established policy, retaining all routes; distinct configured contributions, independent pools and explicit repeatable grants must not collapse. Conflicts remain unresolved unless the applicable owner has an approved rule.

Do not require a trait entity for base statistics, ordinary movement values, Hit Dice, skills, ordinary natural attack profiles or other existing typed facts. Allow a trait to contribute to such owners. Do not recast all spells as traits.

### Catalog cutover boundary

NativeCatalogLoader currently expands Species/Ancestry reference-only entries into exact embedded legacy trait payloads and records source/index-to-definition identity. NativeTraitGrantCatalog separately validates direct traitGrants references against kind trait and rejects cycles. NativeOriginBiologicalTransmissionEvaluator and many Origin projectors require kind origin-trait. NativeOriginReferenceEndpoints and NativeMechanicsEndpoints, Python projection/validation, and catalog tests also depend on that category. Construct component traits need separate operational eligibility from biological inheritance. Simply changing kind strings would widen or break authority.

First inventory all category consumers, raw file readers, API filters, catalog fingerprints and actual Origin/Construct classification. Establish explicit applicable Origin payload/eligibility contracts; a generalized trait category alone is insufficient to be inherited, selected, equipped or executed. Preserve the exact current payload and source occurrence identities, complete gene semantics, parameter binding, shared resource dependencies, candidate/retired status and source qualification. Do not auto-expand equipment trait routes into biological grants. Preserve existing source paths unless a change is justified; a path is provenance, not runtime authority. Coordinate an actual cutover with dependent Core endpoints/tools/tests, rather than silently interpreting saved evidence from a different fingerprint. External consumers must be identified separately. No artificial legacy data migration without an actual need.

The exact schema field names and supported profile shapes are to be finalized against the inspected consumer inventory in the implementation increment. Unknown fields or unsupported mechanical components must never imply execution support.

### Classification and execution

Natural, Extraordinary, Supernatural and Spell-Like retain the definitions in monster-statblock-foundation.json. Classifications are not universal or exclusive granting-source categories and do not alone establish magical penetration, counterspell, dispel, antimagic or suppression consequences. Those require explicit approved mechanics; do not import historical 3.x defaults.

Shared effect components may include sensory modes, movement, damage defenses, roll modifiers, training, damage/healing, save delivery, condition application, triggers, timing and resource entitlements. Reuse typed mechanical owner contracts. Keep specialized rules when they genuinely differ. A nonspell breath weapon must not manufacture a NativeCompletedMagicCast, spell tier, concentration or spell access receipt to reuse damage/save arithmetic. Extract only demonstrably equivalent source-neutral operations when needed. Do not infer a native ability from prose, add a universal scripting language or duplicate owner-side storage or signatures.

## Representative integration and acceptance plan

1. Canonical identity/catalog cutover: validate real biological, Construct and equipment records, exact payload and occurrence retention, malformed/cyclic references, and rejection of grants into an inapplicable source context. Check category/API/fingerprint consequences.
2. Passive contribution integration: use real selected traits such as Low-Light Vision or a configured resistance through materially different granting paths where approved native content exists. Keep darkness vs dim-light behavior and resistance stacking rules distinct. Use explicitly labeled test fixtures only when a real second source has not yet been approved.
3. Activated integration: Dragonborn Breath Weapon retains attack replacement, Dexterity save, Constitution-based DC, level dice progression, ancestry area/type and proficiency-based long-rest pool. The SRD Adult Red Dragon Fire Breath demonstrates shared save/area/damage procedures but not an approved native conversion; its own action, DC, dice and recharge differ. No synthetic cast authorization.
4. Triggered/compound integration: existing class, equipment and creature owner adapters, with exact activation/payment, target and event evidence. Preserve conditional eligibility, source history, distinct resource providers and unrelated individual state. Bounded regeneration does not establish troll zero-HP survival or limb regrowth.
5. Advancement integration: existing typed creature capability gates and parameter contributions; no gate becomes an acquisition. Preserve unknown/absent distinction, actual owner revisions, stale and replay rejection, supported retention and removal dispositions.
6. Native authoring guidance, full regression suite, independent review and correction; record exact branch SHA, actual tests and remaining production consumer gaps.

Accept only actual owner-bound receiving for execution claims; distinguish preview, adjudication, unsupported, candidate and committed states. Partial/external 3.x/5.x content remains usable with manual adjudication. Native automation requires explicit supported typed mechanics.

## Baseline validation and limitations

Main push workflows 48740377299 and 48740377253 succeeded at the pinned baseline. The consolidated creature advancement report records 4,395 passing tests at its earlier mechanical checkpoint. These are existing CI evidence, not new workstream tests. The audit inspected source and representative records but has not exercised each production consumer; no new runtime functionality, mechanical equivalences, corpus changes or schema migration are claimed. Local build and regression execution are unavailable in the current environment; use the existing PR CI and inspect its actual result before claiming acceptance. Keep main unchanged until explicit merge approval.

## Implementation increment 1A — trait identity and grant-domain boundary

The Content library now centralizes the existing trait-category recognition, Origin payload lookup, direct-grant graph qualification and Origin family classification in NativeTraitDefinitionCatalog. Catalog loading, Origin mechanical projection and reconciliation, biological transmission, Construct offers, retained equipment-property grants and Origin reference presentation use that boundary. Existing kind strings and file paths are intentionally unchanged in this increment; OriginFamily still maps the established path convention pending explicit authored role metadata. No mechanical or authoring changes follow from recognizing both current categories as traits. Remaining catalog category listings, Python readers and actual native record migration belong to the coordinated cutover.

Added native catalog coverage for a biological gene, Construct optical trait and equipment Cleave, including exact payload identity and domain exclusion, and negative catalog fixtures for cross-domain references. These tests must pass CI before this increment is accepted. This is a preparatory refactor, not a completed unified catalog or cross-source execution implementation.

## Implementation increment 1B — explicit authored Origin family

All 97 biological trait records and all eight Construct trait records now declare originFamily (biological or construct) outside the mechanical payload. Their existing IDs, kinds, descriptions, mechanical payloads, source occurrences and file paths are unchanged. OriginFamily reads the explicit declaration and no longer infers eligibility from file paths. Invalid values, declarations on non-Origin records, duplicate metadata or missing payloads fail catalog load. Older isolated unclassified Origin fixtures remain usable as payloads without gaining any family from their location; the category cutover will migrate them explicitly as appropriate. The family is not a grant, biological transmission permission, or authorization to execute. Catalog fingerprint changes due to the authored metadata; do not reinterpret earlier snapshot evidence. Tests cover actual selected trait references, moved definitions, absence of implicit path classification, and invalid declarations. The category unification itself remains the next increment.

## Implementation increment 1C — canonical category cutover

The 105 formerly origin-trait definitions now use kind trait and retain their explicit originFamily metadata. The first-party loader rejects the obsolete kind. Stable definition IDs, source paths, ordered occurrence references and complete mechanical payloads are unchanged. The existing direct-grant graph remains bounded to non-Origin definitions; the Origin hierarchy selects only explicitly classified traits, and catalog/options now uses category trait. Python biological readers and the active test fixtures use the same explicit biological family declaration. No compatibility category alias, gameplay change or new execution permission is introduced.

This is catalog unification, not yet cross-domain grant integration. The current mutually exclusive Origin/direct-grant boundary deliberately preserves existing eligibility until typed receiving support is added. Consumer changes outside Core and full CI for this commit remain to be verified.
