# Full firearm ordinary authoring — 2026-12-05

Status: native playtest authoring on the weapon mastery feature branch following the owner's instruction to continue from the ordinary balance review. The specific new game-resource budgets and resource names are provisional implementation choices, not separate explicit owner approvals. External firearm references are inspiration, not a conversion specification.

## Changes

- Add overlapping Handguns, Long Guns and Scatterguns qualification groups under Firearms. No group-wide additional handling policy, trait grant or independent progression. Technology membership is unchanged. Existing equipment identifiers and all mastery grants are unchanged.
- Double-Barreled Pistol Bulk is -2; existing Weight unchanged. Remove the two unapproved mandatory firing-hand overrides on Blunderbuss and Long Rifle. All firearm firing configurations inherit the approved relative Bulk policy. Separate replenishment hands remain distinct.
- Complete all eight previously pending fictional resource profiles using the existing interchangeable inventory-resource transfer and attack expenditure contract. New native items Modern Firearm Supply, Energy Charge and Antimatter Charge are abstract consumable game units, not literal cartridge, magazine, or physical battery specifications. No price, mass, manufacturing recipe or real-world engineering claim. Inventory mass for these new resources remains uncalibrated and must not be assumed zero.
- Conventional modern and laser replenishment uses Object Interaction; Antimatter Rifle uses Action rather than the undefined extended cost. Blackpowder profiles remain unchanged apart from the handling corrections above. Modern Loud values are abstract tabletop sensory calibration; detection belongs to perception/environment. Energy weapons do not gain implicit silence.
- Retain all ordinary damage, range, Weight, existing trait definitions and unlocks. No new mastery trait, setting unlock, attack entitlement or live settlement operation.

Game resource budgets are deliberately coarse and independent of any actual weapon specification. They are chosen for initial playtesting of short versus sustained attack sequences. Review in playtest against ordinary Extra Attack, other interaction costs, and resource availability. Speed Loader may be less useful for long-endurance equipment; revisit during final mastery progression. Antimatter's Action cost requires testing against its exceptional damage and higher Bulk. Do not interpret the model as a physical reload procedure.

## Checks

Independent JavaScript structural checks: 51 groups, all 14 firearm group closures, 105 weapon/shield links, 315 mastery grants, 119 attack profiles, 23 of 25 projectile resource profiles, no duplicate item IDs or redundant group edges; 1008 firearm size/Strength/hands combinations matched inherited handling policy. Non-firearm types unchanged. Existing firearm damage, range, weight and mastery grants verified unchanged. Focused Python regression authored but not executed. No .NET compiler or full repository checkout available. Authoritative runtime combat and inventory settlement, actual composition, modified ammunition and sensory effects remain unresolved. No main or General Combat edits.
