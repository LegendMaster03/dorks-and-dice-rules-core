# Weapon statistics and ordinary properties

Status: owner-approved ordinary property and damage/range calibration, December 4, 2026. Complete type statistics, runtime integration and mastery unlocks remain pending. See weapon-handling-design-20261204.md for signed Bulk, Weight and group policies.

## Ordinary statistics

Use the existing equipment identities, group DAG, numerical training and canonical trait inheritance. Attack profiles specify delivery (melee, thrown, projectile), base dice, damage type, governing ability, additional reach or normal/maximum range, and applicable configuration/ammunition. Do not duplicate a statistic as independent mechanical truth. Default governing abilities: Strength for melee/thrown, Dexterity for projectile. Explicit profile exceptions permitted. Finesse allows Strength or Dexterity, same ability for attack and applicable damage. Reuse shared combat attack and damage operations; no new attack formula, automatic critical multiplier or training track.

## Properties

| Property | Approved baseline |
| --- | --- |
| Finesse | Alternative Strength or Dexterity for applicable attack and damage. |
| Versatile | Authored benefit for voluntary two-hand grip when one hand suffices. Actual two-handed techniques are distinct. |
| Reach | Add authored feet to the creature's applicable natural reach; no derivation from wielder size or Bulk. |
| Thrown | Authored thrown attack profile. |
| Ammunition | Compatible resource consumed by attack. |
| Reload | Capacity, replenishment quantity, hands and activity cost. |
| Adaptable | Select allowed damage type before attack; different statistics require distinct profiles. |
| Attached | Authored attachment, disarm/removal, occupied location and attachment activity; no universal immunity to removal. |
| Loud | Authored nominal audible distance; detection remains with perception/environment. |
| Impact | Double applicable object/structure damage before mitigation; not automatically applicable to creatures or Constructs. Execution depends on object damage/durability. |
| Parry | Spend Reaction when targeted by melee weapon attack; +2 applicable AC against that attack, before outcome finalized. No extra Reaction allowance. |

Light, Heavy and required hands are derived. Loading is a capacity/replenishment configuration rather than a separate cap on Extra Attack. Scourge is represented by flexible classification and reach; thrown versatility by alternate profiles. Use existing shared combat and attachment procedures.

Replenishment may be integrated in attack, an Object Interaction, an Action or a longer authored procedure. Initial calibration: bow and hand sling integrated, conventional crossbow one bolt and Object Interaction, repeating crossbow magazine and Object Interaction (not a new type), flintlock pistol one shot and Action, revolver cylinder and Object Interaction. Exact quantities/costs for all other weapons and state verification remain to be authored. No new weapon action budget.

## Damage calibration

Guidelines, not hard constraints: Bulk -2 typically 1d4 or less; -1 typically 1d4–1d6; 0 typically 1d6–1d8; +1 typically 1d10–2d6. Utility, reach, defense and flexibility may trade against damage. Projectile weapons may exceed the guideline where limitations compensate. Use conventional dice distributions; no independent critical multipliers at this stage. Changing the wielder does not change the weapon's base damage or reach extension. Physical size variants may separately modify Bulk, Weight, damage and reach; no automatic damage scaling from Bulk.

| Reference weapon | Bulk | Damage | Properties |
| --- | ---: | --- | --- |
| Quillon Dagger | -1 | 1d4 P | Finesse, Thrown |
| Handaxe | -1 | 1d6 S | Thrown |
| Shortsword | -1 | 1d6 P | Finesse |
| Rapier | 0 | 1d8 P | Finesse |
| Longsword | 0 | 1d8 S | Versatile 1d10, Adaptable P |
| Battleaxe | 0 | 1d8 S | Versatile 1d10 |
| Warhammer | 0 | 1d8 B | Versatile 1d10, Impact |
| Quarterstaff | 0 | 1d6 B | Versatile 1d8 |
| Shortspear | -1 | 1d6 P | Versatile 1d8, Thrown |
| Greataxe | +1 | 1d12 S | |
| Greatsword | +1 | 2d6 S | |
| Maul | +1 | 2d6 B | Impact |
| Glaive | +1 | 1d10 S | Reach |
| Halberd | +1 | 1d10 S | Reach, Adaptable P |
| Pike | +1 | 1d10 P | Reach |
| Bullwhip | -1 | 1d4 S | Finesse, Reach |
| Shortbow | -1 | 1d6 P | Ammunition |
| Longbow | 0 | 1d8 P | Ammunition |
| Hand Crossbow | -1 | 1d6 P | Ammunition, Reload |
| Light Crossbow | 0 | 1d8 P | Ammunition, Reload |
| Heavy Crossbow | +1 | 1d10 P | Ammunition, Reload |

B/P/S = Bludgeoning/Piercing/Slashing. Range calibration in feet: Quillon Dagger 20/60; Handaxe 20/60; Javelin 30/120 (illustrative damage 1d6 P for melee/thrown); Hand Sling 30/120; Shortbow 80/320; Longbow 150/600; Hand Crossbow 30/120; Light Crossbow 80/320; Heavy Crossbow 100/400. Melee reach extensions: Glaive +5, Halberd +5, Pike +10, Bullwhip +5. Verify reach with shared spatial and movement reaction procedures. No independent minimum range rule is approved.

## Balance and remaining work

High Strength and size may enable one-handed great weapons. Test shield and multiple-weapon combinations rather than automatically prohibiting them. Reload costs constrain Extra Attack; longer reach increases control potential. Complete attack profiles, item weights, exact reload details, entangling procedure, special damage types, mounted/trap operation, shield defense, mastery traits and unlock levels remain pending. Source data are inventory facts, not executable attacks. Runtime and consumer integration, and full tests remain unverified. Do not edit parallel General Combat rules without coordination.
