# Native training simplification — approved 2026-11-30

## Rules decision

Native Skills: governing ability modifier, applicable proficiency contribution, and other authorized modifiers. No Skill ranks, rank allocation, or rank entitlements. Preserve families, specialties and composite relationships. Retired rank inputs must not affect totals.

Native Competencies: independent persistent level, starting at zero, with explicit level increases. No proficiency state, proficiency bonus contribution, duplicate-proficiency-to-level conversion, or proficiency prerequisite. Applicable activity procedures may use a task ability and other authorized modifiers; the persistent level does not depend on them.

These decisions apply to first-party Dorks & Dice, not historical imported rule profiles.

## Implementation boundary

The initial implementation retired native Skill ranks and Competency proficiency mechanically while retaining development transport fields. Subsequent cleanup removes the retired duplicate policy, resolved Competency proficiency, proficiency prerequisites, influence targets, and Origin Skill-rank API response. Explicit authored level grants remain unchanged; retired proficiency grants do not become level grants. The remaining shared training input, patch and grant fields require coordinated cutover with consumers.

## Required follow-through before merge

- Audit every authored native Skill rank or Competency proficiency grant, choice, prerequisite and duplicate policy. Redesign Adaptable Learning individually. Convert authored proficiency-only Competency grants to one explicit level per owner approval; do not convert arbitrary saved records or Skill ranks. Until a replacement is approved, label retired benefits explicitly.
- Reconcile Life Experiences choice discovery and source validation, manifestation/influence writers, verified training composition, Origin facet metadata, endpoint schemas, and native catalog validation. Remove retired grant pathways and compatibility fields where safe; preserve historical external profiles.
- Historical development records are disposable under the subsequent generalized trait cleanup authorization. Coordinate any reset before executing it; do not maintain obsolete transport or automatically convert retired grants into current benefits. Explicit allocated Competency levels remain the current rule; levels previously derived only from duplicate proficiency must not be recreated.
- Integrate Character Sheet input mutation validation, projection, details, editing controls, guidance and saved-state handling. Review any other native consumers.
- Replace tests asserting retired behavior with tests of the approved current mechanics. Verify all applicable CI and integrated browser tests against exact coordinated revisions. This initial branch is not merge-ready.

## Authored content audit (initial indexed catalog search)

The owner approved converting the following eight authored proficiency-only benefit paths to one explicit level on 2026-11-30. All eight have been converted, retaining source identities, choice counts and equipment alternatives.

| Source | Converted benefit |
| --- | --- |
| General Dwarf Upbringing | Crafting Tradition: choose Smithing, Brewing or Stonemasonry |
| Rock Gnome Upbringing | Tinkering |
| General Goliath Upbringing | Clan Craft: choose Cooking or Leatherworking |
| Street-Raised Upbringing | Disguise, Cooking and Inscription branches of mixed choice (three paths) |
| Aristocratic Upbringing | Inscription and Cooking branches of mixed choice (two paths) |

Existing explicit +1 level benefits in Spy (Disguise, Inscription), Explorer (Inscription), Charlatan (Disguise, Inscription), Guild Artisan (selected guild trade), and Entertainer (Disguise) are retained. Their wording must be updated to use level terminology; no replacement benefit is needed for those explicit increases.

Human Adaptable Learning is the indexed native Skill rank schedule (four first-level, one each subsequent level). It is retired by the draft entitlement projection; its authored trait, inherited grant and public description still require reconciliation. The independently granted Skillful proficiency and Versatile Origin Feat remain distinct and must not be removed. The native duplicate Competency proficiency rule and its transport policy have since been removed. The search is not a complete recursive validation of every native entity or schema.

## Approved authored conversion

Each previously proficiency-only Competency benefit is now an explicit +1 level grant. The existing transport fields remain `ranks: 1, proficient: false` until schema cleanup. Existing explicit level grants are unchanged. No blanket conversion of saved character proficiency flags or duplicate-proficiency policies is authorized. The static catalog test checks all authored Origin Competency grants have a positive level and no proficiency; the authorized option matrix has been reconciled.

## Follow-through: active policies and authoring

The experimental duplicate Competency proficiency rule has been removed from the active catalog. The current Origin duplicate-training policy sums explicit level increases from distinct authorized source occurrences, capped by Core. Life Experience authoring now requires positive level grants and rejects proficiency-only or mixed proficiency effects. Current supernatural progression and persisted influence/manifestation validation use the same supported target set. The retired SkillRanks and CompetencyProficient targets have been removed; superseded saved effects are unsupported, not converted. Manufacturing has a separate, explicit procedure-specific IsQualified input and qualified-guidance rule. It is not the retired persistent Competency proficiency flag. Preserve that contract and existing recipe/rarity qualification checks; no new level threshold is assumed. A future automated procedure integration must establish qualification from the applicable rule rather than recreating generic Competency proficiency.

## Adaptable Learning

The active gene no longer advertises or encodes a Skill rank schedule. Its stable trait identity remains as a retired, no-effect placeholder so source/selection references can be reconciled. The obsolete Skill-rank entitlement response has been removed; the Origin workstream owns removal of the corresponding compatibility projector. The original gene load of 6 and Human/biological pricing require explicit reconciliation with a replacement or an approved removal before release; no load value or replacement benefit is assumed.
