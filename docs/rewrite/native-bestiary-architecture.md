# Native Bestiary — architecture and authoring design

Status: design work in progress; no native corpus conversion authorized by this document.
Base Core: 83be696d8633f21daa0aaa8f10919abf18b0f9e9. Composition infrastructure: draft PR #310.
This is a consolidated working design record. Explicitly proposed sections are not approved mechanics or a final serialization contract.

## Established scope

- The imported 5.x SRD corpus is temporary test content. Its generic roster is a useful inventory for constructing a replacement native Bestiary. Source statistics, schema, feature suites and CRs are not native design constraints. Keep historical source evidence and license obligations separate.
- External 3.x and 5.x statblocks remain usable for combat indefinitely, including partial native adaptation and DM adjudication. These are integration degrees, not separate rules engines. Remove superseded internal representations when replacing them; preserve intentional external compatibility.
- Statblocks define mechanical capabilities and limitations for efficient DM operation, not individual personality, history, lineage, narrative identity or mandatory advancement histories.
- Standard and Complex share the same definition. Complex is an optional combat-procedure classification independent of size, power, type, role and character complexity. Additional fields are optional and inactive for Standard use. Populate the Standard corpus; full Complex procedure implementation and corpus-wide Complex data are out of scope.
- Meaningful mechanical variants can have separate definitions; tactics alone do not justify duplicates. Families consolidate common mechanical characteristics, not biological lineage or mandatory browsing hierarchies.
- Use existing mechanical owners, Generalized Traits and Generalized Creature Advancement. No new generic effect engine, separate progression, parallel persistence, security handshake or independent combat engine.

## Established Type and Family composition

Classification is mixed and applies to playable species as well as NPCs; NPC statistical defaults do not automatically become PC grants. Retain 16 Types: Outsider, Celestial, Fiend, Elemental, Fey, Beast, Vermin, Humanoid, Giant, Monstrosity, Aberration, Construct, Dragon, Ooze, Plant, Undead. Remove Magical Beast and individually review its references. Outsider is inherently extraplanar, not a consequence of travel or an automatic parent of Celestial, Fiend, Elemental, Fey. Vermin does not inherit Beast by default. Giant is a specialization of Humanoid without required statistical inheritance or size classification. Monstrosity and Aberration remain distinct. Reduce Type statistical defaults, retaining genuinely justified optional mechanical inheritance.

Families are optional, partial, may inherit from other Families, may be disconnected and uneven in depth. Multiple parents are supported; ordinary authoring need not use them. No artificial common root. Type-to-Type, Family-to-Type/Family, concrete-to-Type/Family are the permitted inheritance directions.

Resolve effective classification before selecting Type-derived defaults; removed classifications must not retain their mechanical grants. Then compose the schema-owned characteristic identities. Actual Family definitions take precedence over direct Type defaults, and explicit local definitions over inherited terms. Parent branches of the same layer are peers, even if a retained value originated at an earlier layer. Branch-local removals/replacements affect only that path; different retained values require an explicit downstream resolution. Equivalent values deduplicate with provenance; distinct occurrence identities remain distinct. No arbitrary parent ordering, recursive JSON merge, implicit statistical addition or automatic effect stacking. Omission inherits, explicit null is unknown, zero is real, empty replacement means none, empty extension is a no-op, and explicit removal/clear affects inherited entries. Cycles, invalid references, unresolved peer conflicts and invalid mechanical dependencies require validation.

The current shared resolver is intentionally limited to static characteristic composition. Classification selection, field mapping, category completeness and full mechanical validation remain caller responsibilities. Its branch correction is 082a25b. Do not claim that this makes native creature inheritance executable.

## Proposed shared authoring contract

One authoritative native definition uses existing typed input semantics, with a common resolved representation consumed by existing mechanics. The DM-facing statblock is a projection, not a duplicate authority. Separate definition, resolved/effective characteristics and current individual state. Explicitly distinguish authorship, acquisition, possession, availability, execution eligibility and actual settlement. Optional narrative material remains separate.

| Domain | Authoritative inputs / owners | Open design or integration |
| --- | --- | --- |
| Classification | Type/Family references, size | Mixed Types, taxonomy and consumer audit |
| Basic statistics | Six ability scores, BAB, PM, independent saves | Reuse arithmetic; normalization is provisional |
| Vitality | Explicit die pools, faces, count, base gains, additional HP contributions | Authoring convention; no HD-to-level or CR conversion |
| Defenses | Typed AC contributions, applicable equipment, damage defense occurrences, condition immunities | Normal/Touch/Flat-Footed/etc derived; conditional defenses and magical resistance review |
| Movement and senses | Keyed modes, ranges, native dependencies | No mandatory walking; conditional and unbounded sense representation review |
| Training | Canonical Skill proficiency/enhancements, Competency level, equipment training | No Skill ranks or Competency proficiency; direct definition receiving and normalized replacement coverage |
| Anatomy/physiology | Mechanical structures, functions, requirements, adaptations | Locate authoritative organ/Phion design; no automatic targetability |
| Traits | Canonical definitions and applicable configured grants | Reuse existing receiving; extend bounded configuration only when actual creature use requires it |
| Attacks | Native natural profiles, equipment references, governing abilities, associated riders | Anatomy and actual equipment requirements; attack sequence definition |
| Magic | Innate access, spells, casting sources and applicable resource entitlements | Preserve existing NPC slot/point policy; no CR-derived slots |
| Actions and reactions | Explicit capability grants, timing, cost, triggers, targets, sequences | Existing activity/effect owners; no new universal action grants |
| Resources | Stable pool IDs, capacities and recovery rules | Current balances belong to existing state owner |
| Other interactions | Communication, harvesting eligibility and materials | Audit current owners rather than invent data requirements |
| Complex | Optional typed configuration | No detailed new serialization or procedure imposed here |
| Difficulty | Versioned diagnostic assessment of resolved capabilities | No final CR or encounter formula |

Existing field-level composition uses scalars, maps keyed by canonical characteristic, and stable occurrence identities for independently authored grants. Ordered sequences and structured records are atomic unless a specific existing owner defines a legitimate subfield operation. References must resolve after composition. Do not treat ordinary statistics, organs, resources or equipment properties as Traits merely for reuse.

### Proposed completeness and validation

A partial Family is not an assertion that other characteristics are absent. Presence, known absence and unresolved are distinct. A concrete fully native Standard definition must establish all applicable core combat information, and relevant extended-mechanics coverage, without filling irrelevant Complex fields. An external definition can retain unknown native categories and participate wherever its available facts suffice.

Carry category coverage separately from values through composition. An explicit complete declaration or explicit empty replacement may establish coverage; inherited partial declarations or a count of known entries alone can not establish completeness. Validate coverage against the resolved result and applicable owners; an unresolved entry or dependency is not an executable grant. Exact rules for inheriting category-complete declarations need review before schema integration. Do not silently fall back to source defaults for native gaps.

Check canonical references, identities, numerical domains, composition conflicts and dependent capabilities. A natural attack needs an appropriate functional anatomy capability and a valid profile; an innate spell needs actual grant/access and applicable costs; an attack sequence needs resolvable activities and the proper budget. Missing optional information limits the relevant operation, not all combat. Distinguish authoring validation, static projection, executable capability and live state authorization.

### Proposed normalized foundations

Normalization is a reusable starting point, not equal power, universal creature level, maturity tier, compulsory advancement or companion-only mechanic. Ordinary representative statblocks may be authored directly. Optional normalized foundations reuse inherent definitions and replace only explicitly selected development terms for authorized governed establishment. Share such foundations through Families where appropriate. Preserve existing individuals when binding; no reverse engineering level from HD/CR or silent reset.

NativeCreatureFoundation already supports replacement of pools, abilities, BAB, PM, defense contributions, base saves and save proficiency. Generalized Creature Advancement supports subsequent typed magnitude/gate changes and additive development. Investigate how to receive creature-specific starting foundations and remove representative acquired training/capabilities without copying creature statistics into every NPC class. Existing bounded foundation replacement does not cover all training/capability fields. Do not add a second progression engine. Biological maturity and inherent potency are independent of formal advancement.

Use the shared ability modifier, HP, attack, training, save and defense arithmetic. Current Bard/Warlock authored BAB and PM are reference data only; combined proficiency conversion remains an explicit playtest, not final balance. Competencies are independent levels 0–6; Skill ranks are retired. Consider average-based fixed die gains for representative creatures, with explicit exceptions. No universal starting HD, BAB, PM, scores, save strengths or ability cap is established. Inapplicable ability semantics require review.

## Adjustable balance and mechanical identity

Established objective: distinctive capabilities that change how an encounter is fought, not only larger numbers. Keep Standard creatures capable of meaningful conditional abilities, reactions, cooperation, regeneration, unusual attacks and defenses. Complexity of running a creature is distinct from its power or depth. Do not add a unique mechanic to every creature solely for uniqueness, or impose universal immunity/extra turns.

Balance remains provisional throughout class development and playtesting. Adjust numerical terms at their legitimate owning scope: system calculation/progression, canonical Trait procedure or supported parameters, Family defaults, creature-specific terms. Avoid a second global balance override engine or indiscriminate parameterization. Derived results recompute through existing owners. Keep canonical mechanics and configured occurrences distinct; an inherited configured occurrence is not another automatic grant. Actual adjustable parameters require existing typed support or deliberate owner-specific extension; no arbitrary expression evaluator.

Proposed diagnostic dimensions: offense (accuracy, sustained/burst/area damage), durability (actual defense profiles, damage reduction, resistance, recovery), control, mobility, action economy, and synergy. Measure against explicit builds, resource states, encounter compositions and terrain. Do not confuse aggregate HP with effective durability under flat mitigation; distinguish total damage, hit frequency and damage components according to the real settlement procedure. Record assumptions, exact content revisions, observed outputs and failure reasons. Track balance changes separately from mechanical correctness. No universal rounds, DPR target, point cost, cap, final CR formula or CR-derived stats approved. External CR remains source metadata.

## Proposed representative validation before corpus construction

| Representative | Main coverage |
| --- | --- |
| Owl | Optional movement, flight, senses, low-power native attack and anatomy |
| Wolf | Shared predatory foundation, distinct attack/positioning/cooperation capability |
| Goblin variants | Equipment and training, explicit variant differences, inherited values and overrides |
| Imp | Inherent magic, mobility, unusual defenses, normalized foundation eligibility |
| Troll or bounded regenerating fixture | Recurrence, suppression, recovery and actual mitigation interplay |
| Construct | Nonbiological requirements and functional anatomy |
| Dragon variant | High inherent potency, multiple capabilities and shared Family inheritance |

These are candidate test subjects, not roster changes or authored mechanics. Select a small slice sufficient to expose gaps, not full content for every listed creature. Use synthetic regression fixtures where useful. A Complex fixture may be added only to test the shared architecture; it is not required for Standard authoring.

Test structural composition and order independence, coverage/unknown handling, actual owner calculations, optional advancement, action/resource payment, and ordinary combat with external and native participants. Tune a shared numerical characteristic and demonstrate propagation to descendants, explicit overrides and derived statistics. Test representative character builds against matched benchmark scenarios (including durable and burst-capable Warlock and cooperative Bard). Record both balance observations and unsupported operations; no claim that Core tests alone prove consumer readiness or encounter balance.

## Next implementation boundaries

1. Review/approve the concrete authoring and coverage contract, including anatomy dependency boundaries.
2. Resolve mixed-Type classification and Type consumer references before connecting the resolver to native definitions.
3. Integrate typed common statblock inputs and resolved coverage, using the existing owners and native schema. Keep obsolete testing corpus readers separate from new native authority; remove superseded internal paths during the actual cutover, not external support.
4. Address bounded trait, anatomy, equipment, action and normalized-foundation integration gaps demonstrated by representatives.
5. Author and test representative native Standard definitions. Establish repeatable balance diagnostics. Expand the native corpus only after validated design and representative coverage; tune iteratively.
6. Coordinate consumers and retire the temporary native import when replacement is ready.

Open blockers: comprehensive organ/Phion design not located in reviewed Core, Sheet, Wiki, Site or Block Initiative repositories; no final native schema, mixed-Type receiving, completeness rules, full action/trait coverage, foundation training replacement, numerical balancing or end-to-end consumer acceptance. The draft PR retains only shared composition infrastructure. No main change, deployment or corpus conversion.

## Mixed-Type classification first pass — implementation increment

The existing `NativeCreatureClassification` pass reuses the static Family graph and its keyed composition semantics. It receives a caller-supplied canonical taxonomy and Family/Creature fragments with Family parent edges only. Positive membership is keyed by canonical Type ID; removal and clear are branch-local; an explicit concrete classification is not inferred from a Type's mechanical parent. The output carries resolved membership and provenance. An empty result is not automatically a valid complete native creature classification; final authoring validation must enforce applicable coverage. External missing classification is not evidence of absence. This is internal composition infrastructure, not a serialized schema or a change to the current source reader.

The next mechanical pass must exclude nonmember Type-default contributions before composing Families and creatures. The classification helper does not implement this filtering, nor does it alter the live Type catalog. Preserve the current testing corpus until its replacement. Remove Magical Beast and reconcile the approved taxonomy during catalog integration, not by silently rewriting source content.

Consumer audit (Core main 83be696): `NativeCreatureStatblockReader` and `NativeEffectiveCreature` use one Type ID; `NativeCompanionRecipientBinding` supplies it to the singular Type eligibility fact in `NativeCompanionRelationships`, also used by advancement. Convert effective classification and applicable predicates together. `NativeOriginMethodAvailabilityEvaluator` reads nearest authored default on a single Type chain; `NativeOriginConstructionEngine` verifies a selected process Type, which is not necessarily effective membership. Preserve explicit process authority and separately review how mixed membership relates to available methods. Construct and biological origin readers also require audit. `NativeHarvestingCuts` currently requires one or two Types; `NativeWildCookingBenefits` likewise caps selected Types at two and requires all source Types for Prime, one for ordinary. Removing the source classification cap is distinct from choosing meal benefit counts; review the latter explicitly. Native Origin discovery/API and consumer projections must be reconciled during cutover. No universal two-Type limit or automatic duplicate effects.

This increment does not introduce a new runtime classification grant or alter production APIs, Type defaults, source statistics, or meal rules. Tests exercise multiple memberships, graph semantics, provenance, unknown references, and no inferred parent Type.

## Representative authoring increment — narrowed scope

Do not extend hypothetical mixed-Type combinations or integrate all their consumers before actual native authoring requires them. Retain the tested static infrastructure. Prefer direct definitions and straightforward inheritance in early examples. The existing typed reader already supports ordinary direct definitions without an imported foundation ID or a nested effective overlay.

`NativeBestiaryRepresentativeTests` authors provisional Owl and Wolf records solely inside a test package. They are not selected Bestiary content, source conversions, or final balance. They exercise the existing direct reader and projector: six ability scores, die pools and HP, BAB/PM, typed defenses, all nine saves, initiative, movement, Skill training, natural damage and independently verified attack anatomy. Explicit empty supported capability collections establish only the represented scope. Missing sense data is left unknown rather than treating low-light vision, ordinary sensory functions or scent as absent. No CR is needed for these calculations. A fixture-only Constitution change exercises recalculation without a balance engine.

The fixtures deliberately do not invent organ definitions or import source abilities as native grants. Their functional anatomy is supplied by test evidence, not a native anatomy owner. Distinctive Owl flight/observation and Wolf pursuit/cooperation abilities remain authoring work; low-light and qualitative senses, physiology, condition immunities, full trait/action grants, and actual equipment and activity receiving remain gaps. The projector still reports partial coverage. Do not claim a complete playable native statblock or end-to-end combat acceptance from these tests. Next prioritize the concrete gaps revealed by these representatives over theoretical classification or inheritance extensions.

All five AC outputs are required in native Standard statblock presentation and representative coverage: Base, Normal, Touch, Flat-Footed, and Exposed Touch (Touch Flat-Footed). Use the existing `NativeDefenses` and condition-aware projector; do not store separate authored AC totals. These are attack-independent projected values until the shared combat procedure applies actual opponent-relative Size and other contextual adjustments. Regression fixtures assert every profile against the shared calculator and exercise negative Dexterity and unchanged defenses under Constitution tuning.

## Owl and Wolf — first mechanical identity designs (provisional)

The five-AC representative tests passed all three CI workflows at 1c3ed43. Existing direct typed fields cover the first ordinary statistics without a new reader. Use actual capabilities to drive the next work, not a comprehensive hypothetical trait or anatomy framework.

| Characteristic | Owl | Wolf |
| --- | --- | --- |
| Ordinary mechanics | Flight and split movement, observation and quiet movement training, talons | Ground pursuit, tracking and hearing training, bite, useful Fortitude/Reflex |
| Inherent vision | Canonical Low-Light Vision | Canonical Low-Light Vision |
| Distinctive capability candidate | Silent aerial approach and fly-past attack | Cooperative pursuit and bite-related knockdown |
| Native dependencies | Actual flight and perception; applicable opportunity-attack eligibility and explicit exception | Actual ally threat/positioning; applicable save and Prone condition lifetime |
| Tuning | Flight speed, skill terms, attack damage, exact scope of any flight exception | Speed, attack accuracy/damage, save DC, eligibility of any cooperative benefit |

The fixture records now reference `trait.low-light-vision` through the existing catalog grant reader. This is authored reference validation only. The canonical rule changes dim to bright perception without a numeric range and does not grant vision through Darkness. The actual passive light calculator is already factored in `NativePassiveLightTrait`; Origin receiving is not creature receiving. Do not encode the trait as numeric darkvision, a fabricated range, or a false claim of resolved perception. Other sensory facts remain unknown. Establish only the necessary creature grant receiving when implementing actual perception.

Proposed Owl capability: an explicit flight-only exception to ordinary opportunity attack eligibility when leaving a threatened reach while flying, rather than an extra action or a second flight system. Ordinary split movement already supports flying before and after an attack where allowed. Evaluate if the exception and training suffice to make the creature distinct; no general immunity to all Reactions. Keep the scope provisional until the ordinary opportunity procedure and its exception boundary are verified. Use existing Listen, Spot and Move Silently training for initial sensory/stealth competence rather than immediately inventing another Skill system.

Proposed Wolf capability: a successful bite may impose Prone after an applicable failed save (candidate Reflex, exact DC and size eligibility provisional); use the established Prone movement, AC and attack consequences. Current `NativeCreatureAttackConditionRider` requires a positive round duration; `condition.prone` ends when the creature stands. Do not invent automatic timed standing or encode the candidate in an inappropriate fixed-duration rider. Reuse condition ownership and the existing ending procedure when implementing this ability. Ordinary flanking already grants +2 once for qualifying melee positioning; do not automatically import 5.x Pack Tactics advantage, duplicate ordinary flanking, or create a new bonus-action/Reaction budget. Test whether knockdown plus ordinary flanking gives sufficiently distinctive pack behavior before adding another special cooperation bonus.

No candidate ability here is a finalized rule or an implemented grant. No production corpus changes, generic trait engine, new condition procedure, or numerical commitment. The next practical step is to select the exact Owl/Wolf capability rules, then integrate the existing relevant mechanical owners only to the extent needed to exercise them.

## Band 1 Dragon implementation and statblock recipes

The Dragon progression catalogs share one growth definition at levels 1–20.
Type, Family and creature fragments select their own level-dependent terms
before the existing composition resolver applies precedence. An authored
characteristic key is the unit of composition, including individual parameters
of the same Breath Weapon. A second breath has its own ability identity and
can reference the same usage group. Neither biological age labels nor CR
supplies an input. The egg is outside creature progression. Legacy statblocks
remain on the static source path.

A curated preset is an editable recipe, not a second creature definition.
The current creature-only recipe has a creature ID and suggested total level.
The class-bearing recipe will allocate explicit NPC class (or separately
approved progression-track) levels from total level and resolve the remaining
levels through the base creature. For example, total 10 with Warrior 3 means
creature 7 and Warrior 3. Do not implement that allocation as Dragon data or
infer class prerequisites from a preset name. Class-bearing recipes are
outside this Dragon branch.

Base AC uses the default constant, Size and applicable Deflection. Natural
Armor is one mechanical category in Standard and Flat-Footed only.
Dexterity remains outside Base. Existing API clients retain the compatibility
key `ac.normal` for Standard AC.

### Acceptance boundaries

- The catalog preview has no live occurrence or action authority. It can
  calculate natural attacks from the authored default anatomy; a live creature
  still needs independently verified function state.
- The Core breath planner reuses verified saves, grouped damage and forced
  displacement. The encounter host must still supply verified placement,
  receipts and settlement. The planner does not create persistent hazards or
  automatic recharge. The Advanced wing example is an explicit movement
  preview, not a new component HP or falling procedure.
- The three-case viability gate remains: all ten Dragons at all twenty
  levels and representative encounter checks, basic native Owl and Wolf
  growth, and an Origins-built NPC advanced through a generic NPC class.
  Passing the Dragon projection tests does not authorize a merge or prove
  the other two paths.

### Origins-derived creature baseline

The Origin owner resolves the underlying body first. The numerical chassis
then provides creature-level HP dice, ability scores, attack and training
bases. Those facts feed the same read-only effective creature projection as
authored Dragon progression. The explicit `creature-origin-foundation.reference-npc`
catalog entry is a test chassis, not a universal Origin or class progression.

- Direct or verified mixed Biological Origination supplies Type, Size, movement,
  exact trait occurrences and parameters, known senses, existing skill
  proficiency grants, and level-dependent Origin HP. A supported direct
  configured resistance uses its native verification adapter. Mixed resistance
  that requires a saved owner is left unresolved; it does not become immunity
  or a guessed numeric score.
- Construct Assembly uses its existing construction and prospective operating
  state: installed but inactive components can not grant speed or an active
  presentation trait. An unresolved protective surface withholds AC without
  discarding separately established HP and movement.
- Dragonborn provides the strongest isolation check: native Type Dragon does
  not put that Origin on the true-dragon growth path. The Origin-owned breath
  keeps its own damage-type binding, geometry, activation, and rest policy.
  Trait bindings are source evidence in the preview, not a second action
  entitlement or a new breath execution engine.
- This path is a Core definition preview. It does not introduce a saved NPC,
  supply a public Origins-to-NPC endpoint, allocate total level between creature
  and NPC class, or give a selected ancestry level from CR, age or Hit Dice.
  The Warrior-style guard remains the next proof of the class-bearing recipe.
