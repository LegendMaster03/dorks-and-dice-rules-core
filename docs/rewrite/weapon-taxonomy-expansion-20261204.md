# Weapon taxonomy expansion — design record

Status: owner approved the direction of the supplementary weapon expansion and nested firearm subtypes on December 4, 2026. This is a design record, not a selectable native catalog. The complete final family table, unresolved classification choices, source edition mappings, weapon statistics and mastery profiles remain to be reconciled. The approval is not a decision that every conditional candidate must become a distinct type.

## Expanded baseline

The preceding 59-type proposal is the working baseline, not an implemented migration:

| Family | Proposed types |
|---|---|
| Axes | Handaxe, Battleaxe, Greataxe |
| Bladed Polearms | Glaive, Halberd |
| Blowguns | Short Blowgun, Long Blowgun |
| Bows | Shortbow, Longbow |
| Clubs | Cudgel, Greatclub |
| Crossbows | Hand Crossbow, Light Crossbow, Heavy Crossbow |
| Daggers | Quillon Dagger, Rondel Dagger, Parrying Dagger, Stiletto, Kris |
| Darts | Light Dart, Plumbata |
| Firearms | Pistol (proposed Flintlock Pistol), Musket |
| Flails | One-Handed Flail, Two-Handed Military Flail, Chain Morningstar, Multi-Headed Flail |
| Hammers | Light Hammer, Warhammer, Maul |
| Maces | Flanged Mace, Morningstar |
| Picks | War Pick, Horseman's Pick, Heavy War Pick |
| Saps | Flat Sap, Blackjack, Slungshot |
| Sickles | Hand Sickle, Kama, War Sickle |
| Slings | Hand Sling, Staff Sling |
| Spears | Shortspear, Medium Spear (proposed War Spear), Javelin, Lance, Pike, Trident |
| Staves | Quarterstaff, Short Staff |
| Swords | Shortsword, Longsword, Rapier, Scimitar, Greatsword |
| Whips | Bullwhip, Chain Whip, Scorpion Whip |

Preserve existing canonical IDs where appropriate and use explicit compatibility mappings; generic imported terms must not be assumed to identify a particular historical subtype without evidence. Avoid separate types whose distinction is merely cultural naming or construction. Review overlapping picks, saps, daggers and sickles for meaningful differences.

## Supplementary expansion

Include in reconciliation: Yklwa (Spears), Hoopak (Slings and Staves), Double-Bladed Scimitar (Swords), Nunchaku (Flails), Tonfa (Clubs), Shuriken (Darts or broader thrown-projectile group), Tanto (Daggers), Katana, Jian, Nodachi, Wakizashi (Swords), Naginata and Guandao (Bladed Polearms), Tetsubo (Clubs), Yumi (Bows), and Net (Entangling Weapons). Kanabo/Tetsubo overlap, Bo Staff and Yari variant treatment remain conditional.

Additional candidates: Sai, Harpoon, Scythe, Kusarigama, Boomerang, Chakram, Throwing Knife, Falchion, Saber, Cutlass, Estoc, Bastard Sword, Poleaxe, Lucerne Hammer, Bec de Corbin, Bolas and Weighted Net. Reconcile actual mechanical distinctions, cross-membership and ordinary Net versus Weighted Net before final inclusion. Proposed broader Polearms grouping, Entangling Weapons, Thrown Impact Weapons and Thrown Blades remain subject to final classification. Cultural equivalents are native design candidates, not assertions of separate D&D stat blocks.

## Firearms

Firearms is a child of Projectile Weapons and the parent of the following nested subgroups:

- Black Powder Firearms: Flintlock Pistol, Musket.
- Modern Firearms: Revolver, Semiautomatic Pistol, Hunting Rifle, Automatic Rifle, Shotgun.
- Energy Weapons: Laser Pistol, Laser Rifle, Antimatter Rifle.

These are game equipment groups. Energy Weapons placement does not assert real-world equivalence to conventional firearms. Technology-specific grants must use the intended subgroup; a broad Firearms grant intentionally includes all descendants. Optional future cross-cutting groups (e.g. Handguns, Rifles) may reference the same types. Each individual type resolves one training level. A grant applies once per type even when multiple membership paths exist. No separately tracked family or subtype level is introduced.

Technology-specific statistics, available equipment by setting, trait definitions and progression remain pending. Do not grant new proficiency implicitly from this design note or reinterpret existing class grants.

## Shields and boundaries

Shields remain a separate equipment category; Buckler, Light Shield, Heavy Shield and Tower Shield are proposed types pending generic Shield mapping and statistics. Natural weapons, unarmed strikes and improvised attack profiles remain separate reconciliation work.

The earlier native-catalog audit found 25 canonical weapon types and 15 unlinked mundane weapon items. This document does not change those counts in the executable catalog. No runtime edits or new selectable equipment are made here.

## Approved hierarchical classification model

Owner approval on December 4, 2026 establishes nonexclusive, hierarchical equipment families and Firearms under Projectile Weapons. Reuse the existing `groupIds` and `parentGroupIds` relationships as a directed acyclic graph. No mechanically primary family, separate tag system or group training levels are needed. An individual type may belong to multiple groups directly, groups may have multiple parents, and a single grant applies once per type despite multiple paths.

| Parent group | Child groups |
|---|---|
| Blades | Swords, Daggers |
| Impact Weapons | Clubs, Hammers, Maces, Saps |
| Hafted Weapons | Axes, Hammers, Picks, Maces |
| Polearms | Bladed Polearms; qualifying individual spear, hammer and pick types |
| Flexible Weapons | Flails, Whips |
| Thrown Weapons | Darts, Thrown Blades, Thrown Impact Weapons |
| Projectile Weapons | Bows, Crossbows, Blowguns, Slings, Firearms |
| Firearms | Black Powder Firearms, Modern Firearms, Energy Weapons |

Pole Hammers and Pole Picks are optional narrower groups if justified. Spears as a whole is not a child of Polearms; Javelin and Shortspear illustrate why type-level membership is necessary. Ranged Weapons was proposed as a broader group encompassing Projectile Weapons and Thrown Weapons; reconcile the existing ranged category and melee weapons with thrown attack profiles before making that relationship executable. Energy Weapons remain in Firearms for game classification.

Keep physical equipment properties distinct from training classifications. Do not infer a new class proficiency or broaden an existing grant just because a hierarchy has changed. Exact individual weapon memberships, conditional families, catalog counts, source mappings, statistics and mastery profiles are still pending final reconciliation. No native executable catalog changes are made by this record.
