# Weapon handling design

Status: owner-approved Bulk-based handling, independent Weight, signed storage, and recurring Strength thresholds (updated December 5, 2026). Standard weapon and shield Bulk assignments and inherited group operating policies remain approved. The native handling calculation implements the revised thresholds; supported operation remains deferred.

## Design goals

Keep the tabletop calculation short, discrete and reproducible without software. Equipment differentiates fighting styles and contributes to martial combat progression without replacing class identity. Martial classes are the primary consistent source of equipment advancement; other sources remain possible. Class advancement schedules and multiclass balance are outside this workstream. Independent earned advancement grants accumulate normally.

## Approved handling model

Creature size and equipment Bulk share a signed numerical scale centered on Medium (0). Creature size indices are Fine -4, Diminutive -3, Tiny -2, Small -1, Medium 0, Large 1, Huge 2, Gargantuan 3, and Colossal 4. Equipment Bulk is an independently authored abstract measure of handling difficulty, incorporating size, weight, construction and balance. It is not a physical weight, creature footprint, or intended wielder size.

Bulk and creature size index use signed 8-bit integers (C# sbyte). Strength adjustment, effective capacity and relative Bulk use int arithmetic; exceptional Strength can exceed the signed-byte adjustment range. Use a byte-backed enum for the derived handling category.

Effective handling capacity = creature size index + floor((Strength - 5) / 10). Strength must be nonnegative.
- Strength 0–4: -1 capacity.
- Strength 5–14: 0 capacity adjustment.
- Strength 15–24: +1 capacity.
- Strength 25–34: +2 capacity.
- Strength 35–44: +3 capacity.
- Each additional ten points: +1 capacity, with no gameplay cap.

The December 5 revision replaces the original one-time thresholds. It changes handling capacity only; carrying capacity, physical clearance, anatomy, inherent operating requirements and equipment Bulk/Weight remain independent.

Relative Bulk = equipment Bulk - effective handling capacity.

| Relative Bulk | Handling |
| --- | --- |
| -1 or lower | Light |
| 0 | Normal |
| 1 | Heavy |
| 2 or higher | Excessive (ordinarily unusable) |

The resolved handling category determines operating requirements through weapon group rules, rather than a universal separately assigned Two-Handed property. Inherent mechanism limitations are represented by group rules, with specific weapon overrides where justified. Multiple conflicting inherited rules must be resolved explicitly; no arbitrary parent ordering.

Resolve handling when equipment, creature size or Strength changes, not during each attack. Bulk and Weight are independent equipment statistics. Weight remains measured in pounds for inventory, carrying capacity, encumbrance and physical load. Materials, construction and modifications may alter either or both where authored. Neither statistic automatically determines the other. There is no quadratic or exponential conversion from physical weight to Bulk, no universal weight-based handling table, and no additional intended-wielder-size adjustment to the already authored Bulk. Physical clearance and actual dimensions are distinct concerns. The signed category index is not a statement that physical spatial size grows linearly.

## Approved group handling policies

Policies inherit through the existing group DAG. Define the policy once at the highest applicable group; a more specific explicit declaration overrides its ancestor. Conflicting incomparable declarations require an explicit resolution. Do not use traversal order as precedence.

| Group | Light | Normal | Heavy | Excessive |
| --- | --- | --- | --- | --- |
| Weapons (default) | 1 hand | 1 hand | 2 hands | Unusable |
| Bows | 2 hands | 2 hands | 2 hands | Unusable |
| Crossbows | 1 hand | 2 hands | 2 hands | Unusable |
| Firearms | 1 hand | 2 hands | 2 hands | Unusable |
| Shields | 1 arm/hand | 1 arm/hand | 1 arm/hand | Unusable |

Firearm subfamilies inherit from Firearms. All other weapon groups inherit Weapons unless explicitly overridden. Crossbows and Firearms share a reusable operating pattern. Heavy bows remain usable with two hands. Light Crossbow operation refers to relative handling, not the type name. Actual hands used remain distinct from minimum hands required. Versatile benefits require voluntary use of two hands when one is sufficient; separate two-handed techniques may require actual two-handed use regardless of the minimum.

Construction-specific operating-mode minimums: Kusarigama requires two hands when using both components together; Staff Sling and Hoopak require two hands when launching ammunition; Double-Bladed Scimitar requires two hands when using both blades together. Such minimums do not make an otherwise unusable item usable. Exact mode contracts and loading requirements remain pending.

## Approved standard weapon Bulk calibration

Base weapon types represent standard equipment designed for Medium creatures, regardless of the weapon's own physical dimensions. The normal authored range is -2 through +1 inclusive. This is a base-catalog design convention, not a storage or runtime limit. Individual variants designed for creatures of other sizes, exceptional equipment, mounted siege equipment and trap mechanisms may lie outside it. Do not imply that exceptional Bulk alone grants a mounted or trap operating mode, or that a sufficiently large or strong creature automatically bypasses an installation requirement. The relevant mechanism or mounting constraints still need to be authored. Bulk remains independent of physical Weight.

| Bulk | Standard weapon types | Count |
| --- | --- | ---: |
| -2 | Stiletto, Light Dart, Flat Sap, Hand Sling, Shuriken | 5 |
| -1 | Handaxe, Short Blowgun, Shortbow, Cudgel, Tonfa, Hand Crossbow, Quillon Dagger, Rondel Dagger, Parrying Dagger, Kris, Tanto, Plumbata, Bolas, Nunchaku, Light Hammer, Sai, Blackjack, Slungshot, Hand Sickle, Kama, Shortspear, Javelin, Yklwa, Short Staff, Shortsword, Wakizashi, Chakram, Throwing Knife, Boomerang, Bullwhip, Flintlock Pistol, Revolver, Semiautomatic Pistol, Laser Pistol | 34 |
| 0 | Battleaxe, Long Blowgun, Longbow, Light Crossbow, Weighted Net, One-Handed Flail, Chain Morningstar, Warhammer, Flanged Mace, Morningstar, War Pick, Kusarigama, Staff Sling, Hoopak, Trident, Harpoon, Quarterstaff, Longsword, Rapier, Scimitar, Katana, Jian, Falchion, Saber, Cutlass, Estoc, Chain Whip, Scorpion Whip, Musket, Hunting Rifle, Automatic Rifle, Shotgun, Laser Rifle | 33 |
| +1 | Greataxe, Glaive, Halberd, Naginata, Guandao, War Scythe, Poleaxe, Yumi, Greatclub, Tetsubo, Heavy Crossbow, Two-Handed Military Flail, Multi-Headed Flail, Maul, Lucerne Hammer, Heavy War Pick, Bec de Corbin, War Sickle, War Spear, Lance, Pike, Greatsword, Nodachi, Double-Bladed Scimitar, Antimatter Rifle | 25 |
| Total | | 97 |

These assignments have been checked against the current catalog: every weapon type appears exactly once.

| Shield type | Bulk |
| --- | ---: |
| Buckler | -1 |
| Light Shield | 0 |
| Heavy Shield | +1 |
| Tower Shield | +1 |

Heavy and Tower Shields remain distinct through their defensive and other authored properties, not through a forced second-hand requirement.

## Open decisions

- Whether exceptional physical geometry requires an independent usability restriction beyond the resolved Bulk and group rules.
- Exact operating-mode contracts, loading requirements, mounting and trap operation constraints.
- Specific Bulk and Weight changes from exceptional material/construction, and unusual anatomy.
- Full individual weapon statistics, mastery effects and unlock ranks; approved ordinary property and calibration baseline is in weapon-statistics-design-20261204.md.

The existing verified handling fact adapter and trait inheritance contract will consume these resolved characteristics. Do not infer handling eligibility from a source-edition label or grant traits from a claimed client fact. No runtime mechanics or content statistics are changed by this approval record.

## Multiple weapons and shield training — approved December 5, 2026

Ordinary weapon selection is independent of a universal main/off-hand assignment. Use any eligible actually wielded weapon for an existing attack opportunity with normal attack and damage calculations. Additional attacks, coordinated benefits and modified costs require individually authored capabilities, not merely more weapons or limbs. An untrained eligible shield retains passive AC and Speed penalty; ordinary bash uses nonproficient attack training (BAB − PM). Intrinsic Block and mastery require their applicable training. Other attacks are not penalized solely for wielding the shield; ordinary occupation and spell component restrictions apply. See `rule.combat-capabilities`. No new universal attack entitlement or shield penalty.
