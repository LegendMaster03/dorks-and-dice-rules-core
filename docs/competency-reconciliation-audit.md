# Competency reconciliation audit

> **Historical reference only.** This document describes the former Rules Core implementation and is retained because `data/reference/skill-reconciliation-audit.json` cites it as provenance. Its old API, database, and character contracts are **not** current native runtime requirements. See [current architecture](architecture.md) and [native mechanics](native-mechanics-api.md).


This document classifies the reviewed 3e/3.5e competency corpus for the cross-edition Character contract. It is an implementation/audit map, not a claim that similarly named rules are interchangeable.

**Native ruleset distinction:** This is a historical research/audit document describing an earlier importer and Character contract, not normative native rules or a requirement to preserve legacy identities. The developing `first-party-001/native/competencies.json` defines each competency as one learned capability with proficiency and level. Smithing replaces the provisional Blacksmithing identity; Armorsmithing, Weaponsmithing, Bowmaking, Trapmaking, and Shipmaking are retired as independent native advancement tracks. Their obsolete intermediate working definitions have been removed. Original edition materials may still be consulted for research, but they impose no native compatibility or retention obligations. Ship construction and naval design are deferred to their own subsystem review.

**Current native Profession/craft decision (November 2026):** Profession (Brewer), Profession (Cook), and Profession (Herbalist) are no longer independently advancing native Skills. Brewing, Cooking, and Herbalism are the corresponding single native learned competencies for crafting; the 5.x Brewer's Supplies, Cook's Utensils, and Herbalism Kit remain equipment. The older source-compatibility tables below preserve historical analysis and do not override these native decisions. The [subsequent approved audit](rewrite/skill-audit-approved-retirements-20261129.md) retires the entire remaining Profession family. The historical tables below are source evidence, not current native training rules.

**Current native Skill/equipment decision (November 2026):** `skill.open-lock` is the native Lockpicking Skill (formerly Open Lock; ID unchanged). Thieves' Tools remain equipment, not a native independently leveled Competency. Trap disarming is resolved by the applicable Skill, Competency, equipment, spell, or feature; no universal Trap Disarming Skill or Competency exists. Older tables below document the previous source-compatibility model and are **not** authoritative native catalog definitions. Handling 5.x tool-proficiency grants and Skill/tool check interaction remains an open mechanics task.

## Classification meanings

1. **Direct normalized identity** — the source name normalizes to the same competency identity without a separate relationship.
2. **Renamed later skill** — a reviewed direct skill-to-skill identity under a later name.
3. **Composite contributor** — the historical competency remains independent and contributes to a later umbrella competency through Rules Layer composition.
4. **Specialized competency with multiple facets** — one learned discipline has separate mechanical facets, with shared training identity but facet-specific numeric mechanics.
5. **Scoped or related competency relationship** — concepts overlap but are not the same learned competency for unrestricted proficiency.
6. **Transformed rules subsystem** — the historical function belongs to another normalized subsystem rather than a modern skill row.
7. **Preserved standalone historical competency** — no lossless reviewed convergence is currently established.
8. **Standalone universal competency** — a source-defined trainable capability establishes a universal identity even when no cross-edition counterpart exists.
9. **Unresolved / Rules Lawyer review** — plausible transformations exist, but current evidence/modeling does not justify selecting one.

`Craft`, `Perform`, and `Profession` additionally use **family taxonomy**: the parent organizes independently addressable specialties and is not a shared rank pool. `Knowledge` deliberately does not use visible family taxonomy.

## Universal identity invariant

A universal competency does not require a 3e/3.5e counterpart. A later tool proficiency, kit, musical instrument, gaming set, third-party proficiency, or manual/custom capability can establish an independently trainable universal competency on its own. If a later source supplies a reviewed equivalent, Rules Core can add that facet to the existing universal identity without rewriting source history.

Rules Core never fabricates a historical `Craft (...)`, `Profession (...)`, or other source representation to make a later proficiency fit the model. Source-native history remains truthful. Similar names are evidence to review, not sufficient proof of shared identity.

## Reviewed corpus

| Historical competency | Classification | Current reconciliation |
| --- | --- | --- |
| Alchemy (3e) | 4 | Skill facet of learned competency **Alchemy**; related later facet is Alchemist's Supplies. Ranks/class-skill mechanics stay on the skill facet. |
| Animal Empathy | 2 | Consolidated into Animal Handling by the approved animal interaction review. |
| Appraise | 7 | Retained as an Intelligence-based Skill for commercial valuation; distinct from identification, technical expertise, and negotiation. |
| Balance | 3 | Contributor to Acrobatics with Tumble; remains independently ranked. |
| Bluff | 2 | Directly normalizes to Deception. |
| Climb | 3 | Contributor to Athletics with Jump and Swim. |
| Concentration | 7 | Retired from native training; concentration checks remain casting and maintenance procedures. |
| Craft | Family taxonomy | Parent/category. Specialties remain independent. Only reviewed specialty/tool identities are linked. |
| Decipher Script | 7 | Retired; use relevant language proficiency, knowledge skills and Investigation. |
| Diplomacy | 2 | Directly normalizes to Persuasion. |
| Disable Device | 5 | Scoped relationship to Thieves' Tools with scope `disable-device`; does not grant unrestricted Thieves' Tools proficiency. |
| Disguise | 5 | Related to Disguise Kit, but does not share unrestricted training identity. The historical skill covers broader disguise use than tool proficiency alone. |
| Escape Artist | 7 | Preserved standalone. |
| Forgery | 4 | Skill facet of learned competency **Forgery**; later facet is Forgery Kit. |
| Gather Information | 7 | Retired from native training; resolve information acquisition by the chosen method. |
| Handle Animal | 2 | Directly normalizes to Animal Handling. |
| Heal | 2 | Directly normalizes to Medicine. |
| Hide | 3 | Contributor to Stealth with Move Silently. |
| Innuendo | 7 | Retired; resolve covert communication through applicable interpersonal and interpretive mechanics. |
| Intimidate | 2 | Directly normalizes to Intimidation. |
| Intuit Direction | 7 | Retired; resolve orientation using applicable existing mechanics. Further Survival and Navigation design is deferred. |
| Jump | 3 | Contributor to Athletics with Climb and Swim. |
| Knowledge (X) | 1 | Direct normalized identity `X`; no visible Knowledge family. |
| Listen | 3 | Contributor to Perception with Spot. |
| Move Silently | 3 | Contributor to Stealth with Hide. |
| Open Lock | 5 | Historical name for native Lockpicking; scoped relationship to Thieves' Tools with scope `open-lock`; no unrestricted tool proficiency. |
| Perform | Family taxonomy | Independent specialties. Not collapsed into Performance. Instrument facets require specific source-supported correspondence. |
| Pick Pocket (3e) | 2 | Directly normalizes to Sleight of Hand for 3e sources. |
| Profession | Historical family taxonomy | Retired from native training; use relevant capabilities by activity. |
| Read Lips | 7 | Retired as a Skill; specialized lip-reading capability deferred. |
| Ride | 7 | Preserved standalone. |
| Scry | 7 | Retired from native training; scrying remains a supernatural mechanic. |
| Search | 7 | Retained for systematic examination and locating evidence, provisionally distinct from Investigation (interpretation). |
| Sense Motive | 2 | Directly normalizes to Insight. |
| Speak Language | 6 | Transformed into the language-proficiency subsystem. Historical source/rank evidence is preserved for compatibility, but Speak Language is excluded from the ordinary universal competency/skill catalog and receives no fabricated governing Ability. |
| Spellcraft | 2 | Consolidated into Arcana by the 2026-11-29 skill review. |
| Spot | 3 | Contributor to Perception with Listen. |
| Swim | 3 | Contributor to Athletics with Climb and Jump. |
| Tumble | 3 | Contributor to Acrobatics with Balance. |
| Use Magic Device | 7 | Retired; use relevant capabilities and item activation rules. |
| Use Rope | 7 | Preserved standalone. |
| Wilderness Lore (3e) | 2 | Directly normalizes to Survival for 3e sources. |

## 3.5e psionic competencies

| Historical competency | Classification | Current reconciliation |
| --- | --- | --- |
| Autohypnosis | 7 | Retired from native training; mental self-regulation retained as a future feature design concept. |
| Knowledge (Psionics) | 1 | Directly normalizes to Psionics under the Knowledge (X) rule. |
| Psicraft | 2 | Consolidated into Psionics by the 2026-11-29 skill review. |
| Use Psionic Device | 7 | Retired; use relevant capabilities and item activation rules. |

## Specialized families

The Character contract has a reviewed universal family catalog independent of whether a particular serialized SRD snapshot emitted every specialty row. The parent family is taxonomy only; children remain independent learned competencies. The Rules layer owns the family defaults: Craft children are Intelligence-based ranked skills, Perform children are Charisma-based ranked skills, and Profession children are Wisdom-based trained-only ranked skills; all retain class-skill and training state and do not apply Armor Check Penalty by default. Missing source-shaped specialty rows are materialized as Rules-layer mechanics without fabricated SourceEntity provenance.

### Craft

Reviewed baseline children are:

`Alchemy`, `Armorsmithing`, `Basketweaving`, `Blacksmithing`, `Bookbinding`, `Bowmaking`, `Calligraphy`, `Carpentry`, `Cobbling`, `Gemcutting`, `Leatherworking`, `Locksmithing`, `Painting`, `Pottery`, `Sculpting`, `Shipmaking`, `Stonemasonry`, `Trapmaking`, `Weaponsmithing`, and `Weaving`.

The following Craft/tool mappings are reviewed shared identities. The Craft facet retains ranked-skill mechanics; the tool facet retains tool-proficiency mechanics:

| Universal competency | Historical facet | Later tool facet |
| --- | --- | --- |
| Alchemy | Alchemy / Craft (alchemy) | Alchemist's Supplies |
| Calligraphy | Craft (calligraphy) | Calligrapher's Supplies |
| Carpentry | Craft (carpentry) | Carpenter's Tools |
| Cobbling | Craft (cobbling) | Cobbler's Tools |
| Gemcutting | Craft (gemcutting) | Jeweler's Tools |
| Leatherworking | Craft (leatherworking) | Leatherworker's Tools |
| Painting | Craft (painting) | Painter's Supplies |
| Pottery | Craft (pottery) | Potter's Tools |
| Stonemasonry | Craft (stonemasonry) | Mason's Tools |
| Weaving | Craft (weaving) | Weaver's Tools |

These mappings are explicit reviewed policy. Rules Core does not generalize them into a rule that similarly named Craft specialties and tools are always identical.

### Later tool and kit audit

| Later source representation | Universal competency | Classification / relationship |
| --- | --- | --- |
| Brewer's Supplies | Brewing | Standalone; related to Profession (brewer), not shared training |
| Cartographer's Tools | Cartography | Standalone |
| Cook's Utensils | Cooking | Standalone; related to Profession (cook), not shared training |
| Glassblower's Tools | Glassblowing | Standalone; no fabricated Craft (glassblowing) history |
| Herbalism Kit | Herbalism | Standalone; related to Profession (herbalist) and Apothecary |
| Navigator's Tools | Navigation | Standalone; related to Guide and Sailor |
| Poisoner's Kit | Poisoning | Standalone |
| Smith's Tools | Smithing | Standalone; related to Blacksmithing, Armorsmithing, and Weaponsmithing |
| Tinker's Tools | Tinkering | Standalone; related to Locksmithing and Trapmaking |
| Woodcarver's Tools | Woodcarving | Standalone; related to Bowmaking and Carpentry |
| Disguise Kit | Disguise Kit | Standalone; related to the historical Disguise skill |
| Thieves' Tools | Thieves' Tools | Standalone; Open Lock and Disable Device retain scoped-use relationships |
| Forgery Kit | Forgery | Shared identity with the historical Forgery skill |

The twelve reviewed standalone tool identities are baseline universal-catalog members even when no source-shaped tool row is active. Forgery is also a baseline non-family universal identity because the reviewed historical Forgery skill and Forgery Kit are shared facets of the same competency; it therefore remains present even when neither implementation row is active. Musical instrument proficiencies and gaming-set proficiencies remain source-native standalone universal competencies unless a specific source-supported relationship is reviewed. Broad Perform categories are not automatically equated to particular instruments. No reviewed gaming-set historical equivalent is currently established.

The current Loot Tavern Harvesting & Crafting consumer rules select a tool through the generic Rules Core tool-competency contract. The reviewed current source model does not require a new named Loot Tavern-only tool competency here; any genuinely distinct source-defined proficiency can enter the universal catalog through the same source-driven path later.

### Perform

Reviewed baseline children are:

`Act`, `Comedy`, `Dance`, `Keyboard Instruments`, `Oratory`, `Percussion Instruments`, `Sing`, `String Instruments`, and `Wind Instruments`.

These are the independently ranked 3.5 categories. 3e performance forms belong to the older Perform rule implementation and are not promoted into additional independently ranked universal children merely because they were named forms. Instrument categories do not imply one particular later instrument-tool proficiency.

### Profession

Reviewed baseline children are:

`Apothecary`, `Boater`, `Bookkeeper`, `Brewer`, `Cook`, `Driver`, `Farmer`, `Fisher`, `Guide`, `Herbalist`, `Herder`, `Hunter`, `Innkeeper`, `Lumberjack`, `Miller`, `Miner`, `Porter`, `Rancher`, `Sailor`, `Scribe`, `Siege Engineer`, `Stablehand`, `Tanner`, `Teamster`, and `Woodcutter`.

Profession specialties remain independent and are not mapped to tools by occupational-name similarity.

### Knowledge exception

Knowledge is intentionally normalized differently:

```text
Knowledge (arcana)     -> Arcana
Knowledge (history)    -> History
Knowledge (nature)     -> Nature
Knowledge (religion)   -> Religion
Knowledge (Psionics)   -> Psionics
Knowledge (the planes) -> contextual knowledge; no independent native Skill
```

The source-native Knowledge name and older-edition profile/provenance remain available, but the Character-facing competency identity is the specialty itself.

## Character presentation classification

Rules Core supplies an open-ended `presentationCategory` on universal competencies. Ordinary and historical skill-style competencies use `skill`. Character-facing tool-backed identities, standalone tools, and other nonordinary learned capabilities use `competency`. Source/rules-layer competency identities that exist only to support reconciliation use `supporting`. Character consumers must use this semantic metadata rather than parsing names such as `Craft (...)`, `Kit`, `Supplies`, or `Tools`.

The Character Sheet therefore presents ordinary skills and composite skill relationships in **Skills**. Character-facing `competency` entries appear under **Proficiencies & Training** in a Competencies subsection. The generic Craft family and Craft-only 3.x specialties are supporting inputs rather than visible competency rows; reviewed shared Craft/tool identities such as Alchemy appear once under their normalized universal identity. `Perform` remains skill-presented pending its review; Profession is retired from native training.

## Shared identity versus numeric mechanics

A shared learned-competency identity shares only conceptual training/proficiency state. It never converts numeric systems.

For example, six ranks in `Craft (alchemy)` remain six ranks on that profile. They do not become a +6 Alchemist's Supplies bonus. A later proficiency bonus does not become 3.x ranks. Class-skill state, governing Ability, trained-only rules, and Armor Check Penalty applicability remain attached to the profile that defines them.

## Compatibility rule

Shared learned-competency identity is deliberately separate from canonical Source/Rules Layer identity. Cross-type facets retain their original skill/tool source entities and Rule Concepts. This avoids orphaning existing Character references and avoids forcing one Rule Concept entity type to represent incompatible mechanical contracts.

Installations that already persisted the earlier direct cross-type normalization are migrated in place when the same reviewed native record is imported again. The existing SourceEntity ID and native revision identity are retained, and existing Rule Concept/binding IDs and keys are not rewritten. The corrected skill facet is attached through canonical revision lineage, so an existing Character reference such as `competency.tool.alchemists-supplies` continues to resolve while exposing the new shared `Alchemy` training identity and the correct ranked-skill facet mechanics. Fresh imports use the corrected skill identity directly. The same compatibility rule applies to the earlier Forgery -> Forgery Kit direct normalization.

The Character mechanics catalog now promotes that learned identity into a first-class universal `competencies` surface. One semantic entry exposes the stable semantic key, family, training-state key, reviewed aliases, implementation mechanic keys, profiles/facets, relationships, and provenance. Source-shaped `mechanics` remain available for evaluation and backward compatibility, so Character-owned ranks and other facet-specific numeric state stay keyed to the applicable implementation/profile rather than being converted into the universal training state.

This is an in-place migration: existing SourceEntity and Rule Concept IDs/keys are retained. Compatibility keys allow pre-normalization Character references to resolve during migration. The older source evidence remains immutable.
