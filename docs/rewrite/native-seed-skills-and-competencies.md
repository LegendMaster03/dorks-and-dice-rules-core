# Native Skills and Competencies — corrected baseline

**Status:** Native competency identity baseline and a limited initial rank/proficiency mechanics slice. The ordinary additive check is implemented on the competency reconciliation branch, but mastery thresholds, caps, entitlement validation, advancement costs, and full crafting integration remain undecided. Obsolete intermediate definitions are removed when reconciled; original external sources remain available for research.

## Native data organization

- **`data/rulesets/first-party-001/native/skills.json`** defines individual Skills, derived composite Skills, and specialized Perform entries.
- **`data/rulesets/first-party-001/native/competencies.json`** defines native Competencies as **single learned capabilities**, each with its own proficiency and level. A competency does not contain a historical Craft skill and a separate tool proficiency.
- **`data/rulesets/first-party-001/working/competencies.json`** contains only intermediate definitions still needed for ongoing design. It is not a permanent archive or a required representation of every retired identity.
- **`data/conversions/skill-name-mappings.json`** retains earlier skill-name translations for source conversion, not native mechanical definitions.

The native JSON describes the Dorks & Dice ruleset rather than imposing the source edition's internal distinction between skills and tool proficiencies.

## Skills

The 44 selected native Skills retain the existing composite and family structures. Neither the former `skill.forgery` nor `competency.forgery` is a native advancement identity; reproduction uses the appropriate manufacturing discipline. The existing Skills data includes standalone skills, independently addressable children, computed parent Skills, and the Perform skill family.

A Skill has proficiency and level in character state. Its normal Ability-score interactions and any explicit composite calculations belong to the Skill mechanics. Those calculations are not automatically imposed on Competencies.

The approved [supernatural skill consolidation](skill-supernatural-consolidation-20261129.md) folds Spellcraft into Arcana and Psicraft and Knowledge (Psionics) into Psionics. The retained skills govern knowledge, identification, analysis, and technical understanding, not casting or manifestation eligibility.

The [approved retirements](skill-audit-approved-retirements-20261129.md) also remove Use Magic Device, Use Psionic Device, The Planes, Scry, Concentration, and Autohypnosis as Skill identities. Mental self-regulation remains a future feature-design consideration. Scrying and concentration remain supernatural procedures.

The [approved Animal Handling consolidation](skill-animal-interaction-consolidation-20261129.md) retires Animal Empathy as a separate Skill and retains Wisdom for the combined capability. Animal training procedures are deferred.

The [information acquisition review](skill-information-acquisition-review-20261129.md) retires Gather Information and clarifies the distinct scopes of Search and Investigation; their separation is subject to playtesting.

The [communication and interpretation review](skill-communication-interpretation-review-20261129.md) retires Innuendo, Read Lips, and Decipher Script. Lip reading is retained as a specialized capability for future design; other applications use the appropriate existing mechanics.

The [Appraise review](skill-appraise-review-20261129.md) retains Appraise as an Intelligence-based Skill for estimating commercial value, distinct from technical assessment, identification, and negotiation.

The [orientation review](skill-orientation-review-20261129.md) retires Intuit Direction. Navigation and Cartography were unchanged by that review, but were subsequently reconciled in the Competency audit. The subsequent [Tracking review](skill-tracking-review-20261129.md) adds independent Wisdom-based Tracking and retains standalone Survival; harvesting remains unchanged.

The [physical manipulation review](skill-physical-manipulation-review-20261129.md) renames Open Lock to Lockpicking without changing its stable ID. Ordinary Dexterity checks remain available when no specialized Skill applies.

## Competencies

The native catalog contains **16** competency identities. The approved `competency.smithing` replaces the earlier provisional Blacksmithing identity. Armorsmithing and Weaponsmithing have been retired as native competencies because weapon and armor production can use multiple methods and materials. Each definition has one `profile` with:

- **`proficiency`:** binary proficiency as part of the competency itself, not a separately tracked tool proficiency;
- **`level`:** an independently represented advancement dimension for the same competency;
- **`levelScale`:** undecided pending the numerical progression review;
- **`abilityResolution`:** activity-dependent rather than inherited from historical Craft rules.

The profile expresses the agreed shape of the capability; the initial character-projector calculation now uses independent rank and proficiency contributions. The profile still does **not** define a maximum rank, Journeyman/Expert/Master thresholds, advancement costs, or special techniques.

`associatedAbilities` lists ordinary ability associations for activity checks; an explicit procedure-specific ability rule takes precedence. Competency level and proficiency do not depend on ability scores. The approved crafting audit retires Locksmithing into Tinkering and renames Gemcutting to Jewelry Making and Poisoning to Poison Making without changing the retained IDs.

The subsequent textile and leather audit consolidates Basketweaving into Weaving (Constitution or Dexterity) and Cobbling into Leatherworking (Dexterity). Weaving includes basketry and textile fabrication; Leatherworking includes hide preparation and leather footwear. Leatherworker's Tools are associated with Leatherworking. The November 30, 2026 owner decision removes the direct Cobbler's Tools association; Cobbler's Tools remain ordinary equipment, with applicability determined by individual procedures. Cobbling remains consolidated into Leatherworking. Other material-appropriate methods remain available for footwear; explicitly authored checks may use another ability, including Intelligence for appropriate footwear procedures.

The subsequent mineral and ceramic audit retains Stonemasonry (Strength) and Pottery (Dexterity or Intelligence), and renames Glassblowing to Glassworking (Constitution, Dexterity or Intelligence) while retaining `competency.glassblowing` and Glassblower's Tools. Sculpting is retired as an independent advancement identity; sculptural fabrication uses the appropriate material-specific Competency and technique knowledge, with no universal replacement or automatic rank transfer. A separate artistic-production subsystem remains a future design question.

The writing and visual arts audit consolidates Calligraphy and Cartography into Inscription (`competency.inscription`, Dexterity, Intelligence or Wisdom), associated with the proposed combined Inscription Tools. Painting and Bookbinding are retired as independent Competencies; magical painting manufacture uses Inscription, while ordinary visual arts and the former Aristocratic Painting training option are deferred to the Bard/Perform review. Book construction uses applicable methods and techniques. Painter's Supplies remain ordinary equipment, not a Competency association; individual recipes may require them. Navigator's Tools retain a separate binary qualification following retirement of the Navigation Competency. Physical item records, pricing and contents of Inscription Tools are deferred to equipment reconciliation; original edition records remain unchanged.

`associatedTools` lists applicable equipment identities such as Alchemist's Supplies, Inscription Tools, and Smith's Tools. These names do not create additional training entries or establish possession of an item. Competencies that do not currently have a named tool association are still full competencies.

For example:

- **Alchemy:** one competency, with Alchemist's Supplies as associated equipment.
- **Woodworking:** one competency covering carpentry, joinery, woodcarving and bowmaking, associated with Carpenter's Tools and Woodcarver's Tools; Dexterity or Strength applies according to the activity.
- **Bow manufacture:** may use Woodworking or another appropriate method competency depending on the activity and recipe. Bowmaking is not a separate native competency or level. The superseded intermediate Bowmaking definition has been removed.
- **Trap construction:** uses the applicable method, materials, equipment, spell or feature for the particular trap; no universal `competency.trapmaking` advancement track remains. Detection, disarming, placement and construction remain distinct activities. The superseded intermediate Trapmaking definition has been removed.
- **Ship construction:** uses applicable manufacturing methods and vessel-specific rules when they are reconciled. Shipmaking is not a standalone native proficiency/level. The superseded intermediate Shipmaking definition has been removed; *VoidSea* construction, repair, and progression remain deferred to a naval-system review.
- **Smithing:** one competency, associated with Smith's Tools. Metal weapons and armor can use Smithing where appropriate, while items made using other materials or techniques use their applicable competencies. No universal weapon- or armor-specific advancement track is introduced.
- **Forgery:** retired; reproduce an item using the applicable material-specific Competency. Forgery Kit remains an equipment candidate. Navigation is retired; Navigator's Tools is a binary equipment qualification. Applicable Skills resolve navigation.
- **Lockpicking:** a Skill for opening locks without their intended keys, using suitable equipment. It does not confer Tinkering or any other manufacturing competency.
- **Trap disarming:** an activity using the relevant Skill, Competency, equipment, spell, or feature appropriate to the trap. Neither Trap Disarming nor a general Disable Device Skill constitutes a separate native advancement track.
- **Thieves' Tools:** remain equipment, not a leveled competency. Their proficiency can be granted as a narrow, binary equipment qualification under the shared weapon/armor/shield/tool model. Possession, equipment proficiency, and the Lockpicking Skill remain distinct; their check interaction has not yet been selected.

### Crafting-related Profession Skills consolidated

**Brewing, Cooking, and Herbalism** each serve as the single native learned-capability identity for the overlapping 3.x profession-based craft and the 5.x associated tools:

- `skill.profession-brewer` is retired in favor of `competency.brewing` and Brewer's Supplies as applicable equipment.
- `skill.profession-cook` is retired in favor of `competency.cooking` and Cook's Utensils.
- `skill.profession-herbalist` is retired in favor of `competency.herbalism` and the Herbalism Kit.

The corresponding occupation is not an additional advancement track. Activities that are not the craft itself may use other appropriate Skills and rules. The entire remaining Profession family and its 22 specialties are now retired by the [approved skill audit](skill-audit-approved-retirements-20261129.md). Use existing capabilities for the particular activity; no new Competency, occupation system, or universal conversion is introduced.

These consolidations do not set competency level formulas, convert historical ranks, grant or require equipment proficiency automatically, or stack proficiency bonuses.

### Item categories and conditional benefits

Native crafting competencies identify learned methods and disciplines, rather than always representing a category of manufactured product. Bowmaking, Trapmaking, and Shipmaking have been retired as separate native output-category identities. `Smithing` is a single competency; making weapons or armor does not introduce separate Armorsmithing or Weaponsmithing levels. Specific recipes and applicable rules determine which competencies, tools, and abilities an activity uses.

Item-specific benefits can later be expressed through applicable modifiers or features. **No such benefits, level formula, or multi-competency procedure is assigned by this identity reconciliation.** The existing general parent/child structure remains available for genuinely independent specialized capabilities when justified, but this draft does not use it for armor and weapons.

## Baseline rank and proficiency execution

The current branch's [Competency Baseline v1 contract](competency-baseline-v1.md) permits independently earned **ranks** and **proficiency** on one native Competency, and evaluates the ordinary character check modifier as the applicable Ability modifier plus ranks plus one normal Proficiency Bonus when proficient, plus explicit other modifiers. The final rank cap, costs, milestone techniques and advanced feature stacking remain pending.

Separate feature or origin grants may supply ranks, proficiency, or both; properly validated, distinct occurrences may accumulate ranks. A pure post-validation grant reducer and typed rank/proficiency prerequisite helper exist, but neither establishes source ownership or validates a player's choices. Tool-to-Competency conversion requires a reviewed mapping; Thieves' Tools and Navigator's Tools remain separately granted, nonleveling equipment qualifications. Do not silently apply `associatedTools` as a second proficiency bonus or an equipment ownership grant.

This mechanics slice is **not yet an end-to-end Character Sheet or crafting integration**, and it has not been compiled in the current session.

## Shared equipment proficiency — approved structure

The established weapon and armor proficiency concept extends to a **single equipment proficiency qualification model** spanning weapon, armor, shield, and tool categories. An equipment proficiency is a scoped qualification granted by an applicable class, background, feature, or other approved rule; it is **not a second independently leveled Skill or Competency**. It is distinct from possessing equipment and from eligibility to attempt an activity. The mechanical consequence can differ by equipment category.

This is deliberately narrower than treating every named tool as an advancing Competency. Equipment proficiency is available where explicitly granted and relevant; the existence of `associatedTools` on a Competency does **not** itself create or require separate tool proficiency. Smithing and Smith's Tools must not automatically become two advancement requirements. Thieves' Tools proficiency can coexist with the Lockpicking Skill without merging their identities or creating a Trap Disarming track.

The native class data currently expresses weapon and armor grants, but the complete common equipment-proficiency representation and evaluator **have not been implemented or approved at the field/formula level**. Exact grant encoding, matching scope, prerequisites, effects on Skill/Competency checks, duplicate grants, and 5.x source-specific interactions remain for the general equipment/check reconciliation. Do not infer that all equipment categories share the same mechanical effect.

## Historical source information

The core Skills and Competencies catalogs contain no `srd`, `srd52`, previous-edition flags, old source keys, or historical name aliases. Earlier names such as Bluff and Sense Motive are represented **only** in future import-name mapping data. Native Skill names are the chosen Dorks & Dice names.

CC BY 4.0 attributions are retained in `data/reference/srd/manifest.json` because the initial 18 descriptions came from SRD-flagged structured records. Legal provenance documentation does not create a gameplay dependency on an original ruleset. Official-SRD coverage checking is still required before treating excerpts as verified distributable text.

## Checks and remaining work

While Skills and Competencies remain under active design, no test should freeze their provisional count, field layout, or historical working-catalog representation. JSON parsing and focused structural review can still be performed without imposing obsolete catalog requirements. Integration testing before deployment remains separate; executable progression mechanics are not yet implemented.
