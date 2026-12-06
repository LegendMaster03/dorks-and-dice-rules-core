# Supplementary blackpowder playtest calibration — 2026-12-05

Status: branch-only authored playtest increment following the owner's direction to add the supplementary source. New numerical choices and unlocks are implementation proposals for review, not independently owner-approved final balance. Reference: `weapon-gunners-magazine-reconciliation-20261205.md`. Existing ordinary dice, range, weight, Bulk, handling policy and mastery assignments are unchanged.

## Identity and progression

Four additional Martial types inherit the existing Black Powder Firearms family and level-2 Rapid Reload. New level-3 and level-4 grants are canonical existing traits, not new operations.

| Type | Mastery I | Mastery II | Mastery III |
| --- | --- | --- | --- |
| Blunderbuss | Rapid Reload | Graze | Reeling Blow |
| Blackpowder Pistol | Rapid Reload | Vex | Close-Quarters Combat |
| Blackpowder Revolver | Rapid Reload | Vex | Hail of Ammunition |
| Blackpowder Rifle | Rapid Reload | Slow | Piercing Shot |

Keep Flintlock Pistol separate from the lower-damage fantasy Blackpowder Pistol; keep Revolver and Hunting Rifle in the modern family. Long blackpowder additions specify mandatory two-hand firing; shorter additions retain relative handling. Source Revolver Light discrepancy is not imported as a static property. No Nick grant. Source Piercing Shot is not universally granted; Rifle uses the native procedure only.

## Ammunition and sound

All six blackpowder identities now use the existing native Firearm Bullet inventory definition as one abstract game ammunition unit per ordinary attack. Separate Action-cost replenishment uses the existing staged quantity/capacity and hand contract. Rapid Reload inherits once and modifies the original Action cost, not an integrated attack; no implicit loaded state, free attack, or new authorization. Source-derived capacity and audible distances for the new types are fictional game calibration. Existing Flintlock's capacity and nominal sound are an authoring inference; Musket uses the reference calibration. The nominal `sound.audibleDistanceFeet` field is descriptive until perception/environment settlement exists. No echo/underwater modifier is imported. No real-world firearm or ammunition specifications are implied.

## Balance and scope

Blackpowder Rifle trades one damage die step relative to Musket for range and sustained attacks; this may not be enough compensation when engagement distances and attack budgets vary. Compare in playtest rather than silently rebalance Musket. Blackpowder Revolver's sustained attacks compete with modern Revolver once the latter gains its own setting-specific capacity. Blunderbuss has short range and uses existing Reeling Blow reaction suppression; no implicit cone or extra targets. All new types use standard native item linkage with no new prices or recipes. Source technique candidates remain deferred where a distinct effect needs mechanical approval or another system. No new class or attack budget.

## Validation

Precommit data checks verified all 105 weapon/shield links against standard, mundane and harvesting item catalogs, unique identities, valid group closure, canonical traits, exactly three inherited/direct mastery unlocks per type, 119 profiles and 315 grants; existing types identical except ammunition/sound on Flintlock Pistol and Musket. A focused Python regression is authored for blackpowder family inheritance, ammunition reference and native linkage. Full repository checkout and .NET SDK are unavailable; Python repository tests and C# runtime tests are not represented as executed. Authoritative attack, inventory and sound settlement remain with their owners. No changes to General Combat or main.
