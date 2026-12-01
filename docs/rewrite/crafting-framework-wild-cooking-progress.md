# Wild Cooking — provisional native procedure increment

Baseline: merged integration PR #251, main revision `f8a7630bd2c866c473e095b909a265c762c582bc`, Foundation v7. Reviewed integration candidate was `262fc4fd6865f753e40ba9ad05210610d6683801`.

Status: implementation candidate for the supported production subset, not full workstream acceptance. Direct completed-window Wild Cooking, native Harvesting cut preparation, narrow native catalog identities, and source-derived production descriptors for all 14 Wild Hearth creature types are implemented. The catalog defines production metadata, not active character effects. The fixture adapters are not production authorities. Design-dependent failure/retry, overlapping CR boundaries, mappings for three additional native creature types, and consumer effect application remain unresolved.

## Mechanical reconciliation

Sources reviewed: [Cooking Trial: Amuse-Bouche, Wild Hearth playtest v0.90](https://drive.google.com/file/d/1Ct2I3WrjMYhiLmh8z44wwHZy6QBz9nt4/view), introductory Cooking, Preparing A Cut, Size & Portions, Wild Cooking and Monster Meals sections (printed pp. 1–4); [Heliana's Guide to Monster Hunting v2.02](https://drive.google.com/file/d/1sqMvy__gUR7yGHoubl_sZs1JqYC7zrCN/view), Harvesting edible-component annotations and chapter 5 Cooking (pp. 141–152).

| Topic | Governing decision and implementation boundary |
| --- | --- |
| Procedure | Approved recipe-free Wild Cooking, one hour, three checks by one to three participants. No recipe, plating, presentation or competition scoring. |
| Check choice | Approved GM-authorized applicable Skill or Competency and ability. No mandatory Constitution default, mandatory Cooking check, or separate Wild Cooking advancement. Native Cooking uses its effective existing Competency level. |
| DC | Approved base 8 + twice verified source creature proficiency bonus. Exact adjusted DC and situational modifiers must be independently verified by the check authority. Never infer proficiency from CR or a material name. |
| Collaboration | Approved distinct check occurrences; a performer may use a particular Skill/Competency only once per attempt and may not assist another check in the attempt. No numeric aggregation of participants. Helper eligibility and actual native assistance effects must be verified independently for the relevant occurrence. |
| Outcome | Approved cumulative successes: selected natural 20 counts twice; ordinary successful check once. 0–1 means no beneficial Monster Meal, 2 standard, 3+ enhanced. No Recipe Cooking margin, rarity, essence or quirk table. |
| Cut preparation | Previously approved ownership: Harvesting, not Cooking. Source model starts cut preparation within ten minutes of death, takes ten minutes, uses a creature-type Skill with a GM-authorized applicable ability, and uses the base creature proficiency DC. Successful preparation produces a Prime Cut, otherwise a Basic Cut. Use the exact resulting cut, not an arbitrary raw component. No competing harvesting workflow added. |
| Yield | Harvesting certifies the cut's portion entitlement. Wild Hearth's provisional size table is Tiny 0, Small 1, Medium 2, Large 3, Huge 4, Gargantuan 5 with an increment for additional occupied-space dimensions. Rectangular/irregular large-space interpretation and authoritative native source-size mapping are not invented here. Cooking uses the exact verified entitlement; zero is ineligible. |
| Cut/creature properties | Wild Hearth proposes Prime Cut bonuses from actual creature movement, resistance/immunity or senses; one creature-type effect for Basic Cut and both for a dual-type Prime Cut; enhanced meal restores source CR in HP upon consumption; Digestive Die depends on source damage types and CR. The supported subset now resolves explicit verified source characteristics, selected type definitions, unambiguous CR/damage-derived dice, and enhanced healing magnitude into one authoritative shared property. All 14 reference-type production descriptors are now authored. Outsider, Magical Beast, and Vermin are additional native types with no reference-specific benefit; do not assign inherited parent benefits or invent a mapping. The source mechanics are retained as non-executable metadata where native effect conversion is not established. |
| Source ambiguity | Digestive Die table has overlapping CR endpoints (11, 20, 25); those exact CRs return unresolved rather than selecting a die. The nonoverlapping bands resolve 0–4 (including standard fractional CRs) d4, 5–10 d6, 12–16 d8, 17–19 d10, 21–24 d12, 26–30 d20. No CR-to-rarity or proficiency inference. Fractional enhanced healing retains its exact source magnitude; integer-HP application remains unresolved at consumption. Other source effect application, duration, replacement/stacking and actual consumption belong to future consumption/character effect work. |
| Heliana comparison | Its recipe-specific ingredients, mandatory essence and equipment, one Constitution-based cooking check, helper proficiency contribution, rarity and margin-based quirks are a different procedure. Edible component annotations are evidence candidates only, not proof that a particular holding is an eligible Wild Cooking cut. Its preparation and effect duration differ from Wild Hearth; do not combine them by default. |
| Failure and retry | No beneficial meal classification is approved. Whether a failed attempt consumes, spoils or retains its cut, whether an unsuccessful edible nonmagical product is produced, and whether/when retry or interruption/resumption is allowed are not established by the approved procedure. Do not fabricate debit or re-use consequences. |
| Competition | Cooking Trials' recipe steps, preparation scores, plating, presentation, time penalties, judging and prizes are not Wild Cooking. Future Competition may consume authorized production and check evidence, not infer trial points from meal quality. |

## Implementation contract

Explicitly register `new NativeWildCookingProcedure(trustedEvidence)` with `NativeCraftingFramework` and select `wild-cooking` without a recipe reference. The current handler supports a completed uninterrupted one-hour window resolved as one immediate Foundation operation. It does not create a persistent stage sequence or accept a persistent activity state. An interactive consumer can collect evidence first; pending plans commit nothing.

### Native Harvesting cut preparation

`NativeHarvestingCuts.Resolve(catalog, request, authority)` resolves a preparation plan against the existing Harvesting creature-type Skill mapping. The authority loads the independently verified creature occurrence, definition, death time, size, proficiency, permitted cut definition, character revision, work window, and unique check event. The approved window starts within ten minutes of death and lasts ten minutes. The receipt preserves independently verified effective CR, damage types, selectable movement/sense/resistance/immunity characteristics, and actual Hit Die size and Constitution modifier where needed by the Beast benefit. `NativeHarvestingCutFacts.FromNativeDefinition` reuses the exact-revision `NativeCreatureProjector` for available base CR, movement and Constitution modifier facts; it is a partial projection, not authentication of effective occurrence values or attack damage. The authority must reconcile overrides and independently verify other characteristics. The native Skill check uses the approved task ability; its result against the base DC determines Basic or Prime quality. The size policy yields Tiny 0, Small 1, Medium 2, Large 3, Huge 4, and Gargantuan 5 at a verified 20-foot square, plus one per additional five feet of side length. Other Gargantuan geometries remain unresolved. Unknown size, repeated events, unavailable cut occurrence, stale actor revision, and mismatched or ineligible Skills are rejected. Both creature types must be known for a dual-type source; either applicable mapped Skill may be authorized. Existing assessment and carving are unchanged.

A resolved `NativeHarvestingCutReceipt` proposes one cut award. The host must atomically commit that receipt, exact cut occurrence and exclusive preparation event before the result becomes an eligible ingredient. `Valid` is structural validation, not authentication. Wild Cooking reloads the authenticated receipt through its trusted adapter and rejects inconsistent quality/yield, mismatched occurrence/definition, cooking before preparation completes, and reuse of the preparation roll as a cooking event. A cut occupies one exact nonfungible holding; stacked-cut allocation requires a separately verified occurrence-selection contract.

### Native catalog and Wild Cooking

`native/items/monster-meals.json` defines the canonical cut and meal, batch quality/source/benefits property definitions, and all 14 reference creature-type benefit descriptors. These type descriptors are tied to explicit native taxonomy identities, not inherited parent-type defaults. `NativeWildCookingCatalog.Cut` and `.Meal` resolve the current exact references against the selected native catalog. Meal quantity is expressed in portions. Both items have occurrence-dependent mass; no weight, magical rarity, automatic sustenance, storage, digestion, or effect is invented. The catalog helpers do not authorize ownership or ingredient eligibility, and they are not a substitute for historical reference verification. New cut awards require the exact current canonical cut definition. New meals require the current canonical destination and quality/source property definitions. Authenticated historical cuts retain their original revision and must have the canonical cut identity and source. The real catalog is exercised by inventory projection tests. Production tests use the actual native definitions in an isolated catalog with independently controlled fixture authority. Additional synthetic derived and individual properties are test-only, not approved gameplay effects.

The independently trusted `INativeWildCookingEvidence` adapter must authorize exact:
- Selected holding, independently committed `NativeHarvestingCutReceipt`, prepared cut definition, source creature and harvest occurrence, Basic/Prime quality, creature proficiency, positive portion entitlement and ingredient eligibility. The same holding definition and provenance pass the shared material planner. Exactly one cut is debited on successful production; quantity is not multiplied by portions.
- Completed one-hour work window, actor attendance, contribution assignments and work chronology.
- Each check's independently verified event, exact actor/revision, applicable mechanic and ability, DC (including any GM-approved adjustment), roll mode, dice and additional modifiers. Additional modifiers must not repeat already projected training or ability contributions.
- Exact Monster Meal definition and authored property definitions. The native procedure itself creates typed `wild-cooking-quality`, `wild-cooking-source`, and `wild-cooking-benefits` values from the resolved check outcome, authenticated cut and trusted benefit choices. `NativeWildCookingBenefits.Resolve` requires exactly one explicit type for Basic quality or all explicitly classified source types for Prime, a source-supported damage type, and for Prime an exact verified characteristic. It preserves existing movement mode and higher-consumer-value requirements without evaluating the consumer. Missing data, unrepresented types and overlapping CR bands fail closed; no successful batch is published with invented or absent required benefits. Final destination validation rejects duplicate reserved property definitions. The adapter must independently validate both authored property applicability and destination eligibility. Other supported effect/portion metadata must be explicitly authorized; no automatic copying of all creature or material properties.
- Source applicability, derivation authorization and final destination eligibility for ordinary properties via the shared I-02 helper. Existing unique quality state requires independent exact whole-source consumption permission; it is not implicitly transferred to the meal.

Input occurrences:
- `wild-cut/default`: verified choice with exact holding ID.
- `wild-window/default`: verified event with typed start/end.
- `wild-check/check-1`, `check-2`, `check-3`: verified events bound to the corresponding cook and contribution assignment. A contributor can perform multiple distinct mechanics, but may not also assist. Optional `assist-1` etc. bind assistant-role contributors; the adapter verifies actual assistance as part of the applicable native check. All evidence claims use Foundation's exclusive event accounting.
- `NativeWildCookingRoll` uses existing native roll modes. The native projector resolves the selected Skill with its approved task ability and existing Skill training, or the actor's verified effective Competency level plus projected task ability. Composite Skill parents remain unresolved if a specific activity ability cannot be applied by the existing contract.

A successful plan publishes one immutable final `NativeCraftingProduct` whose quantity is the verified portion entitlement. It has ordinary scoped properties, no generated quirks, and one Q-01 production receipt with a null recipe and no new allowance. NativeMealPortions handles splitting and nonoverlapping selection; NativeMealVisibility can project the authoritative product separately. A successful result returns standard/enhanced status and the typed authoritative quality value. The native check events and contributor evidence remain in the Foundation plan; the host must retain them alongside the production receipt. No effect is applied by producing or splitting the batch.

A 0–1-success attempt currently returns unresolved resource disposition, no product or committable consequences. Missing cut, window, check, authorized property or destination evidence fails closed; unsupported configuration must not be considered successful. No permanent advancement award is issued simply for participation.

## Reference creature-type production coverage

All fourteen reference types have distinct exact catalog identities and are exercised through native Harvesting and Foundation execution. These are production descriptors, not claims that all corresponding native effects execute today.

| Type | Stored benefit descriptor | Consumer boundary |
| --- | --- | --- |
| Aberration | Consent-based remote observation/thought protection and disadvantage on relevant Insight checks | Information/targeting and roll context |
| Beast | Two dice of verified source Hit Die size plus source Constitution modifier | Actual roll and temporary HP application; missing source values fail closed |
| Celestial | Higher of two rolls per healing die | Healing event resolution |
| Construct | Source AC adjustment +2 | Resolve against native defense profiles rather than assume Touch/Flat-Footed scope |
| Dragon | Frightening aura with range, source DC components, repeated save and immunity | Native saving throw/condition/event mapping |
| Elemental | Reroll damage-die ones matching Digestive Die damage type | Damage event and roll handling |
| Fey | Charm save advantage and magical sleep protection | Conditional protection |
| Fiend | Burning-hazard protection and Deception/Stealth roll advantage | Native hazard and Skill mapping |
| Giant | Doubled carrying capacity and Grappled save advantage | Carrying capacity and condition save resolution |
| Humanoid | Source Heroic Inspiration and Persuasion/History roll advantage | Native resource and Skill mapping |
| Monstrosity | Involuntary transformation protection and alternative unarmed damage | Native transformation and attack option |
| Ooze | Restrained save advantage and one-size-smaller passage | Native condition and movement-space rules |
| Plant | 1d4 temporary HP at consumer turn start | Turn event and temporary HP application |
| Undead | Zero-HP protection with source DC formula and one successful use | Native health event and saving throw mapping |

Outsider, Magical Beast, and Vermin are not assigned arbitrary benefits; the native taxonomy distinguishes parent inheritance from explicit effective type. They remain unsupported until a mapping or new policy is authorized. The source saving throw abilities and other edition-specific labels above are deliberately not interpreted as native executable mechanics. No active effects or comprehensive effect catalog are introduced.

## Acceptance matrix (implementation self-review, not a completed CI report)

Tests in `NativeWildCookingTests.cs` exercise the actual Harvesting preparation and Wild Cooking Foundation handlers, the real native cut/meal metadata catalog, and the shared portion/visibility helpers. Fixture authority is not production authority. Additional arbitrary property/derivation fixture references are synthetic; the fourteen type descriptors are real native catalog references. CI on the preceding integrated candidate `38dcc21b2d8af9aeb0dfd8985c9e78e9e87791bc` passed both complete workflows ([structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46578096261), [API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46578096296)). The subsequent catalog/collaboration candidate `90967a1e3b0e4e9621ff4bdf95bfdbb917c2a9b5` passed both complete workflows ([structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46578621832), [API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46578621829)). The previous benefit candidate `103bc3a63c073e86310553d6eacde049d32c2697` passed both complete workflows ([structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46580404019), [API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46580404038)). All-type production and exact canonical-identity assertions require exact-final-candidate CI confirmation.

| # | Scenario | Candidate coverage / remaining boundary |
| ---: | --- | --- |
| 1 | Direct selection | Native Foundation fixture. |
| 2 | Recipe-free execution | Fixture asserts no recipe lookup and null receipt recipe. |
| 3 | Existing Cooking Competency | Native effective level used; no new progression. |
| 4 | Alternative abilities | Native projected ability and selected Skill task override; success and negative fixtures. |
| 5 | Individual participation | Exact actor and check contribution fixture. |
| 6 | Collaborative contribution | Two verified performers may use the same mechanic independently; positive and negative assistant authorization fixtures demonstrate exact assigned-check participation. Numerical assistance is not invented. |
| 7 | Duplicate/unauthorized contribution | Repeated actor/mechanic, wrong actor, performer assisting, extra check evidence and replay fixtures. |
| 8 | Exact monster ingredient | Selected holding and exact definition from trusted cut, shared planner. |
| 9 | Creature and material provenance | Native preparation receipt is produced and consumed through the trusted fixture handoff; mismatched, altered and replayed evidence rejected. Durable authority/persistence remains external. |
| 10 | Ineligible/insufficient ingredients | Negative fixture cases. |
| 11 | Material quantity | One cut debit checked; portion entitlement is distinct. |
| 12 | Procedure-specific checks | Native projection + native roll selection + cumulative success policy. |
| 13 | Success/failure quality | Six outcome cases; successful batch paths. Failed attempt disposition unresolved. |
| 14 | Meal quantity | Actual size-derived entitlement from the native preparation resolver; known square-space sizes tested, unknown geometry unresolved. |
| 15 | Ingredient-derived properties | Actual I-02 derivation, all fourteen native selected-source benefit descriptors, exact type matching, Beast source-die/modifier requirements, and negative authorization/unknown-source tests. |
| 16 | Quality occurrence | Typed batch quality and immutable shared benefit bundle; no Wild Cooking quirk generation authorized. All fourteen reference type descriptors authored; additional native taxonomy mappings deferred. |
| 17 | Shared/individual properties | Fixture individual portion property via shared scope representation. |
| 18 | Production provenance | Exact null-recipe Q-01 receipt and typed harvest source. |
| 19 | Zero quirks | Fixture asserts zero occurrences and no allowance. |
| 20 | Portion split conservation | Shared helper over actual produced batch. |
| 21 | Invalid overlap | Negative shared helper fixture over actual produced batch. |
| 22 | Visibility | Actual output batch projected through NativeMealVisibility with concealed and selectively visible properties; authoritative batch unchanged. |
| 23 | Preparation/interruption/resumption | Ten-minute Harvesting preparation and uninterrupted one-hour Wild Cooking verified; interruption/resumption not established by the approved procedure and not implemented. |
| 24 | Failure/retry consequences | Classification only; failure disposition and retry policy not approved. |
| 25 | Replay/double debit | Replayed operation and repeated/prior event fixture; durable atomic storage remains host-owned. |
| 26 | No Recipe Cooking/Enchanting | Only direct native Wild Cooking registered in fixture. |
| 27 | No Competition | No Competition dependency or scoring. |
| 28 | Unsupported effects/physiology | Production records source-derived descriptors, not active effects. Ambiguous die bands and missing required type/fact evidence fail closed; fractional healing retains the exact magnitude and flags unresolved consumer application. |
| 29 | No committable unresolved plans | Negative fixture asserts no products/resources/next activity. |

## Handoffs and external obligations

Harvesting: native preparation and receipt handoff implemented. Host must persist exact cut occurrence, source creature/proficiency/size/type, quality, entitlement, and consumed events. Interaction between ordinary harvest and cut extraction and exclusivity on the corpse remains a separate Harvesting decision. No arbitrary material identity grants eligibility.

Content: native Monster Cut and Monster Meal identities and their quality/source batch properties are authored. All fourteen reference type benefit policies are authored as metadata only. Native-only Outsider, Magical Beast, and Vermin mappings, applicable native saving throw/defense conversion, and consumer predicates require reconciliation; synthetic additional test properties are not gameplay content. Source creature type, actual speed/sense/resistance/damage evidence and any CR-dependent facts are needed only for selected supported property policies. Resolve ambiguous source rules explicitly.

Host: verify authority, actor and holding revisions, event chronology and native check evidence; atomically persist the cut debit, output, receipt and all exclusive event uses. Maintain original batch identity across holding-local portion ranges. The completed-window handler is not inventory persistence or a general time engine.

Consumption/digestion: independent selection of verified available ranges, physiology, duration, effect applicability, stacking and actual expenditure; use the existing meal portion/visibility contracts. The reference describes ten minutes to consume a portion, one hour of benefits and replacement by another meal; these are handoff requirements, not active effects or universal consumption rules implemented here. No speculative universal food or spoilage model.

Cooking Trials/Competition: consume attributable check/production evidence and independently authorized meal properties. Competition requires its own recipe/steps/time/scoring/decision policies and may need a separate composition boundary; no trial-specific rules added.

Remaining production design decisions: failure disposition/retry, overlapping CR bands, and additional native taxonomy mappings. The existing Recipe Cooking gate and stage policies are authored per recipe/stage; they do not establish a default Wild Cooking failed-attempt expenditure or retry policy. Fractional healing application, native effect translation, and actual consumer implementation belong to the deferred consumer workstream. No consumer or Competition implementation is required to produce supported batches. No Foundation/shared contract amendment in this increment. No main merge or deployment. Both complete exact-final-candidate workflows must pass before this increment can be considered for integration. A passing CI result is not approval of the deferred policies or production readiness.
