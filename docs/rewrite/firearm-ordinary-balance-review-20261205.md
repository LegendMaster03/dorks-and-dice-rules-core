# Firearm ordinary mechanics and attack economy review — 2026-12-05

Status: proposed design refinement after owner approval of the five display-name changes. All calculations refer to tabletop game attack opportunities, not real-world firearm behavior. Existing native catalog at b00e1061254b7e2263dad39c3edbeb9f065ce072 remains unchanged. External material is inspiration only.

## Six-round game model

Assume starting fully supplied, sufficient compatible standard game resource, one Action and one Object Interaction per turn, no competing activity, all required hands and eligibility available, ordinary attack capacity of 1/2/3, and maximum legal ordinary attack count. For a separate Action-cost replenishment the Action is forfeited; for an Object Interaction-cost replenishment one may spend the interaction before, between or after attacks. Rapid Reload discounts only the original Action cost. Speed Loader is included for mastered crossbows once per refresh when empty; no chaining with Rapid Reload. Integrated bows are unconstrained by separately loaded state. No attack-roll probability, critical, damage mitigation, mastery beyond rank I, bonus attack, range or interruptions are modeled. This is a bounded resource/action model, not authoritative execution or DPR.

| Weapon | Mean base dice on hit | Proficient attacks (1/2/3) | Rank I attacks (1/2/3) |
| --- | ---: | --- | --- |
| Shortbow | 3.5 | 6/12/18 | 6/12/18 |
| Longbow | 4.5 | 6/12/18 | 6/12/18 |
| Yumi | 5.5 | 6/12/18 | 6/12/18 |
| Hand Crossbow | 4.5 | 6/7/7 | 6/12/13 |
| Light Crossbow | 5.5 | 6/7/7 | 6/12/13 |
| Heavy Crossbow | 6.5 | 6/7/7 | 6/12/13 |
| Flintlock Pistol | 5.5 | 3/3/3 | 6/7/7 |
| Musket | 6.5 | 3/3/3 | 6/7/7 |
| Blunderbuss | 7.5 | 3/3/3 | 6/7/7 |
| Double-Barreled Pistol | 3.5 | 4/6/6 | 6/12/14 |
| Percussion Revolver | 4.5 | 6/10/12 | 6/12/18 |
| Long Rifle | 5.5 | 4/6/6 | 6/12/14 |

The model enumerates attack/replenishment order and maximizes attack count for each possible loaded state after each turn. Starting empty, spending Object Interaction for another purpose, ending early, or lack of hands changes the outcome. Rank I on bows is shown without additional attacks; its traits may alter range or accuracy. Native Hail of Ammunition is a separately authorized Action with distinct targets, not modeled as ordinary Extra Attack.

Important finding: at rank I a one-use weapon can support at most seven ordinary attacks in six rounds under these assumptions, despite greater Extra Attack capacity. The Long Rifle and Double-Barreled Pistol can instead realize most or all of two-attack capacity; the Percussion Revolver realizes all three. Distinction already exists without later mastery, but must be preserved through the later progression. A 2d8 Musket proposal increases individual damage but also strengthens one-attack users considerably; do not finalize that change solely to compensate for missed Extra Attack opportunities. An attack-concentrating mastery may be a cleaner tradeoff. Crossbows with Speed Loader are a relevant comparison because the second replenishment opportunity changes their ceiling.

## Proposed ordinary design decisions

1. Retain all 14 currently named types, six Black Powder Firearms, five Modern Firearms, three Energy Weapons. No new type solely to mimic another ruleset.
2. Add Handguns, Long Guns and Scatterguns as cross-cutting qualification groups (all under Firearms), as in the preceding review. Do not grant default trait unlocks or replace the common handling policy. Preserve exact IDs. Magitech remains a variant dimension unless distinct training/operation justifies a type.
3. Remove the two unjustified firing minimumHands overrides introduced for Blunderbuss and Long Rifle, consistent with the approved relative Bulk policy. Reload hand requirements are separate.
4. Make Double-Barreled Pistol Bulk -2 (proposal) to differentiate compact access from Percussion Revolver. Keep all other current Bulk and Weight values in the first comparative playtest. This affects relative handling, not intrinsic Light status. Do not create a fixed Light property.
5. Hold existing damage/range values during the first complete resource-model playtest. In particular defer the earlier 2d8 Musket proposal until concentrated-attack design is evaluated. Prefer distinguishing individual impact, close-range disruption, precision and sustained attacks through real tradeoffs. Do not automatically equate increased technology with better damage.
6. Keep conventional game resource transfer separate from attack cost and preserve exact item identity. For modern and energy profiles, use abstract attack-resource budgets authored for the fictional setting, not physical magazine or battery specifications. A single broad resource definition per technology may be sufficient for the baseline, with later variants only where compatibility is mechanically important. Do not equate a charged resource item to a physical device or infer interchangeability from the name.
7. Keep the current modern/conventional energy Object Interaction reload baseline. The existing Speed Loader operates only when empty and only on original Object Interaction cost; a large resource budget can make it a weak rank I benefit. Do not differentiate modern weapon types only by endurance, since after ordinary replenishment they may all realize their full class attack budget.
8. Exceptional Antimatter Rifle: retain force damage, heavy handling and distinct resource identity; recommend ordinary Action-cost replenishment for the initial playtest in place of undefined extended cost, unless a specific shared downtime procedure is approved. No separate resource engine or physical engineering model. Energy weapons without Loud are not automatically silent; sensory resolution stays with perception.

## Full group gameplay differentiation target

| Type | Core role | Later mastery emphasis |
| --- | --- | --- |
| Flintlock Pistol | Compact burst | Single attack accuracy, close-range eligibility |
| Musket | Individual high-impact attack | Concentrating attack opportunities, critical/mitigation |
| Blunderbuss | Close-range reliable disruption | Graze and Reeling Blow |
| Double-Barreled Pistol | Compact access, flexible sidearm | Quick Draw and Close-Quarters Combat; no imported Nick |
| Percussion Revolver | Sustained attacks | Vex, flexible multiple-target actions |
| Long Rifle | Precision and sustained ranged control | Distant Striker and Piercing Shot; compare Slow |
| Cartridge Revolver | Deliberate individual attacks | Focused Strike and Deadeye |
| Semiautomatic Pistol | Flexible attack sequence | Vex and Hail of Ammunition |
| Bolt-Action Rifle | Deliberate long-range precision | Distant Striker, concentrated shot candidate |
| Automatic Rifle | Sustained ranged pressure | Slow, Hail of Ammunition, suppression candidate |
| Shotgun | Close-range control | Close-Quarters Combat, Sap, Reeling Blow |
| Laser Pistol | Energy sidearm | Precision rather than duplicating semiautomatic progression |
| Laser Rifle | Energy precision | Deadeye and Piercing Shot where geometry allows |
| Antimatter Rifle | Exceptional high-impact energy attack | Weak Spot and Vicious Strike |

These are role targets, not changed unlocks. Technology may differentiate damage type, setting access and supplies without requiring every trait to be different. No property-tree or separate attack entitlement. New suppression/concentrated-shot effects require individual mechanical design and approval before assigning them.

## Next increment

Owner review of proposed taxonomy, compact Bulk adjustment, removal of unapproved firing floors, damage hold and Antimatter replenishment cost. Then author fictional game-resource endurance parameters and exact compatible inventory identities for eight pending profiles, verify the existing profile/ammunition contracts and all 105 weapon/shield links. Preserve three mastery ranks and coordinate remaining combat settlement with General Combat. No changes to main, the parallel branch, runtime, or approved native catalog in this document-only increment. Full repository tests were not executed. The resource model was run independently in JavaScript, not in the actual C# engine.
