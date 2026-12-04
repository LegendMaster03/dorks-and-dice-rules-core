# Equipment taxonomy reconciliation proposal — 2026-12-04

Status: proposed, pending owner approval; no executable catalog changes. This is an initial consolidated repertoire, not a completed working/legacy or supplementary source audit. Starting revision 7f87372ede8dd204f600943b3e95e76305244a46. General Combat head observed bc9acfb3cc93f8b2269d4c8351b6d5937a267e8c (four commits ahead; no catalog overlap).

## Verified baseline

25 native weapon types; 38 mundane weapon items; 15 missing type links. One generic shield type. Source SRD weapon records: 37 (2014), 38 (2024), 39 unique names combined. Net remains in working equipment. Lance, Trident, and War Pick statistics differ across editions.

## Proposed roster

- Axes: Handaxe, Battleaxe, Greataxe.
- Bladed Polearms: Glaive, Halberd, Poleaxe, War Scythe.
- Blowguns: Short Blowgun, Long Blowgun.
- Bows: Shortbow, Longbow.
- Clubs: Cudgel, Greatclub, Tonfa, Tetsubo.
- Crossbows: Hand Crossbow, Light Crossbow, Heavy Crossbow.
- Daggers: Quillon Dagger, Rondel Dagger, Parrying Dagger, Stiletto, Throwing Knife.
- Darts: Light Dart, Plumbata.
- Flails: One-Handed Flail, Two-Handed Military Flail, Nunchaku.
- Hammers: Light Hammer, Warhammer, Maul, Lucerne Hammer.
- Maces: Flanged Mace, Morningstar.
- Picks: War Pick, Pole Pick.
- Saps: Flat Sap, Blackjack, Slungshot.
- Sickles: Hand Sickle, War Sickle, Kusarigama.
- Slings: Hand Sling, Staff Sling, Hoopak.
- Spears: Shortspear, War Spear, Javelin, Lance, Pike, Trident, Yklwa, Harpoon.
- Staves: Quarterstaff, Short Staff.
- Swords: Shortsword, Longsword, Rapier, Scimitar, Greatsword, Double-Bladed Scimitar, Saber, Falchion, Estoc.
- Whips: Bullwhip, Chain Whip.
- Thrown Blades: Shuriken, Chakram.
- Thrown Impact Weapons: Boomerang.
- Entangling Weapons: Net, Bolas.
- Parrying Weapons: Sai.
- Black Powder Firearms: Flintlock Pistol, Musket.
- Modern Firearms: Revolver, Semiautomatic Pistol, Hunting Rifle, Automatic Rifle, Shotgun.
- Energy Weapons: Laser Pistol, Laser Rifle, Antimatter Rifle.

82 unique candidate types (72 conventional, 10 technological). Listing each type once is for counting only, not a mechanically primary classification.

## Cross memberships and conditional decisions

- Preserve all approved parent relationships. Halberd and Poleaxe also Axes; Poleaxe may need Hammer membership if its alternate profile qualifies. Lucerne Hammer also Picks and Polearms; Pole Pick also Polearms. War Spear, Lance, Pike, Trident qualify for Polearms provisionally; do not make Spears a child of Polearms. Harpoon membership depends on handling. Hoopak also Staves and conditional Spears. Staff Sling also Staves if staff attack is supported. Kusarigama also Flexible Weapons. Slungshot also Flexible Weapons. Throwing Knife and Shuriken also Thrown Blades; Parrying Dagger also Parrying Weapons. Sai is not automatically a blade.
- Handaxe and Light Hammer should receive applicable thrown group memberships; Javelin and other melee/thrown configurations need explicit handling. Retain the existing ranged classification scope; do not attach Projectile Weapons and Thrown Weapons to the legacy Ranged Weapons group until grants are audited. A broader ranged-capable classification remains optional.
- Generic source name mappings require explicit approved defaults, not historical identity claims: Club/Cudgel, Dagger/Quillon Dagger, Dart/Light Dart, Mace/Flanged Mace, Flail/One-Handed Flail, Spear/War Spear, Sling/Hand Sling, Sickle/Hand Sickle, Whip/Bullwhip, Blowgun/Short Blowgun, Pistol/Flintlock Pistol. Sap/Flat Sap similarly for existing native type. Preserve stable IDs where possible.
- Conditional/variant review: Kris and Tanto (dagger forms); Katana, Jian, Nodachi, Wakizashi, Cutlass, Bastard Sword (sword forms); Kama (sickle); Naginata/Guandao (glaive forms); Yumi (bow); Bo Staff (quarterstaff); Yari (spear); Kanabo (tetsubo); Horseman's Pick (war pick); Heavy War Pick/Bec de Corbin (pole pick or lucerne hammer as applicable); Chain Morningstar and Multi-Headed Flail (flail forms); Scorpion Whip (whip); Weighted Net (net). Promote separate types if a substantive mechanical distinction is established. Do not automatically collapse ambiguous source names.
- Shields proposed: Buckler, Light Shield, Heavy Shield, Tower Shield. Generic shield mapping remains pending.

## Dependency register

Independent: taxonomy, compatibility maps, numerical training, mastery profile contract. Shared General Combat dependencies: reaction authorization, displacement, grapple, Block/Interpose, critical resolution, and object damage. Crafting dependencies: ammunition and modifications. No duplicate combat procedure. Keep combat-capabilities.json untouched until extraction is coordinated.

## Next approval gate

Approve or amend repertoire, conditional variants, cross-memberships, and default source mapping policy before executable catalog edits. Full supplementary/legacy source review and statistics reconciliation still required. Existing qualification implementation uses two-bit flags and requires versioned migration, including dormant mastery entitlements. No universal mastery cap.
