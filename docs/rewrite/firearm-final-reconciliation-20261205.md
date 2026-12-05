# Final firearm reconciliation — 2026-12-05

Status: equipment-side playtest authoring complete for the fourteen firearm types; integration and balance acceptance pending. The owner instructed continuation from the prior candidate work. Exact progression changes below are implementation choices for review, not separately explicit approval. Preserve approved names, numerical training contract, all ordinary profiles, item IDs and technology/form memberships.

## Progression

| Weapon | I (2) | II (3) | III (4) |
| --- | --- | --- | --- |
| Flintlock Pistol | Rapid Reload | Focused Strike | Close-Quarters Combat |
| Musket | Rapid Reload | Focused Strike | Concentrated Shot |
| Blunderbuss | Rapid Reload | Graze | Reeling Blow |
| Double-Barreled Pistol | Rapid Reload | Quick Draw | Close-Quarters Combat |
| Percussion Revolver | Rapid Reload | Vex | Hail of Ammunition |
| Long Rifle | Rapid Reload | Slow | Piercing Shot |
| Cartridge Revolver | Speed Loader | Focused Strike | Deadeye |
| Semiautomatic Pistol | Speed Loader | Vex | Hail of Ammunition |
| Bolt-Action Rifle | Distant Striker | Focused Strike | Concentrated Shot |
| Automatic Rifle | Speed Loader | Suppressive Shot | Hail of Ammunition |
| Shotgun | Close-Quarters Combat | Sap | Reeling Blow |
| Laser Pistol | Speed Loader | Focused Strike | Vex |
| Laser Rifle | Distant Striker | Deadeye | Piercing Shot |
| Antimatter Rifle | Focused Strike | Weak Spot | Vicious Strike |

Changes: Musket Focused Strike II and Concentrated Shot III support individual attack commitment; Double-Barreled Pistol Quick Draw II reinforces compact access; Cartridge Revolver Deadeye III differentiates its precision progression; Bolt-Action Rifle Concentrated Shot III rewards attack commitment; Automatic Rifle Suppressive Shot II gives distinct scoped control instead of Slow. Long Rifle retains Slow II and Piercing Shot III to distinguish it from precision rifles and avoid automatically stacking range benefits. No new attack count or implicit firearm-specific action economy. Do not revise damage until integrated playtests. The six changed grants preserve three levels per type; new traits are assigned only to these three initial types. All mechanics are fictional game rules.

## Remaining source-candidate disposition

All 22 reference techniques were covered in the supplementary source audit. Preserve existing native mappings for aim, reload, critical range and superior strikes. No remaining candidate requires a new firearm-only mastery for initial playtest.
- Double Load / Twin Load / Enhanced Discharge: defer; Concentrated Shot supplies a distinct ordinary attack-capacity tradeoff, not a resource-expenditure analogue. Additional resource-powered attacks require separate effect/composition approval; no new ammunition loading or physics system.
- Rapid Fire / Quick Shot / Swift Striker: no independent generic extra attack grants now; revisit only where existing Hail, Flurry, Extra Attack and class features leave an actual gap. Multi-Weapon Fighting / Combination Strike remain ordinary multi-weapon or class dependencies. Riposte stays in class/feat/authorized-reaction scope.
- Lightweight / Featherweight: evaluate alongside encumbrance, relative handling and Nimble Duelist across equipment, not a firearm-only rule.
- Aerodynamic Ammunition / Tinkered, Tooled and Runed Artillery / specialized ammunition: defer to crafting and actual item effect provenance; no bypass of loaded-unit identity.
- Flexible Weaponry reference effect: future alternate melee profile/actual item configuration; keep native same-name trait unchanged.
- No separate superior strike unlock, property tree or imported class schedule. Nick remains outside this workstream.

## Corrective catalog review

Three new abstract game resource definitions were incorrectly appended to the reproducibly generated mundane-equipment.json in the previous ordinary authoring increment. Restore that file byte-for-byte to the prior generator checkpoint (7831d6b) and move the exact three definitions to native/items/firearm-resources.json. Existing generator/report tests remain unchanged. No changed IDs, ammunition costs or resource facts; unknown mass and prices remain unresolved, not zero. All item catalogs are included in native item-link validation.

## Validation and handoff

Independent checks: 51 groups; 101 weapons, 4 shields, 119 attack profiles, 49 mastery definitions all assigned, 315 derived grants, 105 inventory links; all fourteen resource IDs resolve. Non-firearm types and all ordinary statistics unchanged. New focused Python progression regression authored. Native traits remain provisional pending actual attack-opportunity settlement, damage/critical classification, suppression effect lifecycle, inventory mutation and movement. No local .NET SDK or complete repository checkout; full suite and generated-file reproduction not run. No main or General Combat edits. Firearm equipment design/authoring is closed for initial playtest; reopen only for defects or balance feedback. General Combat remains the authoritative owner of the shared operations.
