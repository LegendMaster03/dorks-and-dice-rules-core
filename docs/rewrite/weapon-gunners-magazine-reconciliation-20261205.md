# Gunner's Magazine supplementary weapon and mastery reconciliation

Status: source audit and native design delta, 2026-12-05. Candidate changes below are not approved mechanical replacements or executable catalog grants. Source: Loot Tavern Publishing, Gunner's Magazine, Beta 3 (v0.90), 2025, pp. 38–49; owner-provided private reference. This document records original reconciliation decisions rather than reproducing source prose or importing a third-party ruleset. Publication permission for source content is not established.

## Native equipment delta

The source presents five fictional blackpowder weapon profiles (pp. 38–39, 43). All belong to the existing Firearms → Projectile Weapons hierarchy. Do not create a separate training track or parallel firearm taxonomy.

| Source identity | Current native match | Proposed disposition |
| --- | --- | --- |
| Blunderbuss | None; modern Shotgun is distinct | Add a blackpowder type candidate; close-range scatter-themed identity, not an alias of Shotgun. Inherit Rapid Reload I, propose Graze II and Reeling Blow III only if its ranged procedure permits the latter; otherwise evaluate Sap or Piercing Shot. |
| Musket | equipment.weapon.musket | Existing identity; retain approved native profile and Rapid Reload / Distant Striker / Deadeye until reviewed. Source differs in range and suggests Sap / Piercing Shot. |
| Pistol | equipment.weapon.flintlock-pistol (partial analogue) | Source is a multi-shot fantasy pistol rather than necessarily the native flintlock. Consider distinct Blackpowder Pistol item/profile only if meaningful construction distinction is approved. Do not alias silently or replace existing flintlock. |
| Revolver | equipment.weapon.revolver (modern family) | Consider Blackpowder Revolver as a setting-specific variant if mechanically distinct; do not move or alter existing modern type. Source proposes Vex and Piercing Shot. |
| Rifle | equipment.weapon.hunting-rifle (modern family) | Consider Blackpowder Rifle separate from Musket and modern rifle; propose inherited Rapid Reload I, Slow II, Piercing Shot III. Confirm differentiation and setting tier before promotion. |

Source uses one common ammunition category, explicit finite capacities, audible range and an Action-cost replenishment procedure. Native firearms already carry Reload/Ammunition/Loud (energy profiles differ), but capacity/resource and audible distance are explicitly pending. Source is a useful setting-profile reference, not a reason to overwrite native approved ordinary statistics. Author fictional setting-specific capacity, supply identity, replenishment quantity, hands and sound together, via existing NativeEquipmentAmmunition staging and sound property. Preserve verified state, replay checks and actual attack-event expenditure; no assumed loaded state. Do not make Light an intrinsic permission overriding relative Bulk or mechanism hand requirements.

Source conflicts: Revolver has Light in the p. 43 summary but not pp. 38–39; the source Pistol has Nick, which the native audit reserved for Rogue evaluation. Resolve neither by importing source labels. The modern/blackpowder separation and actual item/profile variant model must be resolved before assigning new IDs, prices, weights, or ammunition values. Existing approved native weapon statistics and three-rank assignments remain unchanged.

## Technique-by-technique comparison

The 22 techniques in the three printed trees (pp. 44–49) are all accounted for below. Native ranks I–III correspond to training levels 2–4; do not import martial level, tiers, class fractions, rest-based technique selections or separate Superior Strike resource. Names in the source column identify reference concepts; native names have their existing authored meanings.

| Source technique | Native disposition |
| --- | --- |
| Aerodynamic Ammunition | Distinct ammunition modification; not equivalent to Distant Striker's wielder range improvement. Defer to ammunition modification/crafting contract. |
| Tinkered Artillery | Distinct prepared ammunition effects; crafting and condition delivery dependencies. |
| Superior Strike: Ammunition | No separate unlock; individual weapon grants such as Piercing Shot and Hail of Ammunition already use training inheritance. |
| Double Load | Candidate extra ammunition expenditure/damage; distinct from additional attack. See combined-load review below. |
| Tooled Artillery | Higher-impact prepared ammunition; requires area effect, obscuration and crafting/consumption contract. |
| Rapid Fire | Conditional extra attack; compare Hail of Ammunition and ordinary Extra Attack. Not identical: can target same creature and uses a skill check in source. Defer pending attack-budget design. |
| Runed Artillery | Magical ammunition modification; critical, visibility, damage and crafting composition dependencies. |
| Lightweight | Distinct passive movement candidate while lightly equipped; not equivalent to Nimble Duelist. Review against native encumbrance, relative handling and armor/shield rules. |
| Multi-Weapon Fighting | Damage modifier on additional multi-weapon attack; defer to ordinary multi-weapon rules rather than duplicate them. |
| Superior Strike: Light | No separate property-wide unlock. Existing per-type grants. |
| Combination Strike | Advantage on multi-weapon follow-up attack; distinct conditional improvement, requires ordinary multi-weapon resolution. |
| Riposte | Existing approved disposition: generic reactive trigger belongs in ordinary/class/feat design unless a specific equipment-dependent extension is justified. |
| Featherweight | Overlaps Nimble Duelist's defense niche; movement/save benefits require independent review, no automatic stacking or full source import. |
| Swift Striker | Conditional extra Light attack, compare Flurry (different action cost and attack sequence). Do not add to attack chains without budget review. |
| Flexible Weaponry | Same name, different effect. Source improves improvised melee use of projectile equipment; native trait integrates an otherwise costly configuration transition. Candidate separate melee-profile extension only if actual native profile and eligibility justify it. |
| Hyper Focus | Existing Focused Strike covers the aim effect. |
| Speed Loader | Existing Speed Loader / Rapid Reload cover native replenishment changes; preserve separate original cost eligibility and non-chaining. Do not import removal of a 5e attack limit. |
| Superior Strike: Loading & Reload | No separate property-wide unlock. |
| Steady Loader | Same name, materially different effect. Source exchanges unused attacks for critical improvement; native removes a second-hand reload requirement only when authored construction permits. Consider a separately named concentrated-shot candidate only after critical composition and attack-budget review. |
| Twin Load | Combined-load candidate, costs an attack to prepare; not automatically identical to Double Load. Source tree graphic and prose disagree on prerequisite tree. Native qualification will use equipment training, not either external prerequisite. |
| Dead-Eye | Existing Deadeye is limited to one declared attack with a nonstacking 19–20 threshold; do not replace with passive stacking reduction. |
| Quick Shot | Conditional additional attack; distinct from Hail of Ammunition and Flurry, pending class/ordinary action-budget reconciliation. |

Piercing Shot (p. 42) is already an authored native trait. The source resolves a line with saves and proficiency-scaled damage; native uses up to two verified aligned attack receipts and shared damage settlement. Preserve the native procedure. Improved Extra Attack (p. 40), Gunner features/attachments, prostheses, magic items and feats are not ordinary weapon mastery additions and remain outside this workstream.

## Proposed next authored changes

1. Establish whether blackpowder Blunderbuss, Pistol, Revolver and Rifle warrant distinct type IDs or setting-specific item variants of shared types. Blunderbuss is the clearest missing identity; Rifle also needs a distinct role from Musket. Keep all existing identities and approved values until explicit reconciliation.
2. Design source-inspired profiles together with ordinary fictional setting capacity and sound policy; assign three native mastery ranks using canonical trait references. Blackpowder Rapid Reload is already inherited at level 2; avoid redundant direct grant.
3. Revisit concentrated-shot and lightly equipped movement as potentially distinct shared mastery candidates. Combined-load techniques require verified ammunition state, explicit extra expenditure and attack-budget integration; source-inspired crafting modifications require provenance and per-unit consumption. Do not introduce executable traits before those contracts are ready.
4. Update native catalog, inventory item linkage, coverage and canonical tests together once profiles are approved. Validate family DAG, inherited grants, handling eligibility, all attack profiles and ammunition/attack receipts. Coordinate shared combat dependencies on the general combat branch.

## Validation boundary

Reviewed source text pp. 38–49 and current equipment-qualifications/equipment-traits plus prior approved progression and redundancy audit on feature/weapon-equipment-mastery-20261204. Source PDF page images unavailable via current connector; table discrepancies are explicitly recorded from extracted text. The branch compare against main showed 95 commits ahead and 26 behind at review time. This is a documentation-only source reconciliation; no runtime or main changes, no approval inferred for changes to existing mechanics. .NET SDK unavailable; no runtime test execution. Source is copyrighted; do not distribute its text/art or private PDF in repository.
