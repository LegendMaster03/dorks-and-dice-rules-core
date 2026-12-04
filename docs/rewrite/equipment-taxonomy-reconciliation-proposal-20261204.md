# Equipment taxonomy reconciliation proposal — 2026-12-04

Status: proposed, pending owner approval; no executable catalog changes. This restores the latest 97-type working repertoire from the owner-supplied end-of-chat transcript. The hierarchy is approved; individual memberships, variant mappings and final mechanical distinctions remain pending. The earlier 82-type proposal is superseded because it prematurely removed retained candidates. This is not a completed working/legacy or supplementary source audit. Starting revision 7f87372ede8dd204f600943b3e95e76305244a46. General Combat head observed bc9acfb3cc93f8b2269d4c8351b6d5937a267e8c (four commits ahead; no catalog overlap).

## Verified baseline

25 native weapon types; 38 mundane weapon items; 15 missing type links. One generic shield type. Source SRD weapon records: 37 (2014), 38 (2024), 39 unique names combined. Net remains in working equipment. Lance, Trident, and War Pick statistics differ across editions.

## Restored working roster

- Axes: Handaxe, Battleaxe, Greataxe.
- Bladed Polearms: Glaive, Halberd, Naginata, Guandao, War Scythe, Poleaxe.
- Blowguns: Short Blowgun, Long Blowgun.
- Bows: Shortbow, Longbow, Yumi.
- Clubs: Cudgel, Greatclub, Tonfa, Tetsubo.
- Crossbows: Hand Crossbow, Light Crossbow, Heavy Crossbow.
- Daggers: Quillon Dagger, Rondel Dagger, Parrying Dagger, Stiletto, Kris, Tanto.
- Darts: Light Dart, Plumbata.
- Entangling Weapons: Weighted Net, Bolas.
- Flails: One-Handed Flail, Two-Handed Military Flail, Chain Morningstar, Multi-Headed Flail, Nunchaku.
- Hammers: Light Hammer, Warhammer, Maul, Lucerne Hammer.
- Maces: Flanged Mace, Morningstar.
- Parrying Weapons: Sai.
- Picks: War Pick, Heavy War Pick, Bec de Corbin.
- Saps: Flat Sap, Blackjack, Slungshot.
- Sickles: Hand Sickle, Kama, War Sickle, Kusarigama.
- Slings: Hand Sling, Staff Sling, Hoopak.
- Spears: Shortspear, War Spear, Javelin, Lance, Pike, Trident, Yklwa, Harpoon.
- Staves: Quarterstaff, Short Staff.
- Swords: Shortsword, Longsword, Rapier, Scimitar, Greatsword, Katana, Jian, Nodachi, Wakizashi, Double-Bladed Scimitar, Falchion, Saber, Cutlass, Estoc.
- Thrown Blades: Chakram, Shuriken, Throwing Knife.
- Thrown Impact Weapons: Boomerang.
- Whips: Bullwhip, Chain Whip, Scorpion Whip.
- Black Powder Firearms: Flintlock Pistol, Musket.
- Modern Firearms: Revolver, Semiautomatic Pistol, Hunting Rifle, Automatic Rifle, Shotgun.
- Energy Weapons: Laser Pistol, Laser Rifle, Antimatter Rifle.

97 unique candidate weapon types (87 conventional, 10 technological), independently recounted from the transcript's table, and four proposed shield types. Listing each type once is for counting only; there is no mechanical primary/secondary distinction. The transcript's earlier subtotal of 80 is superseded by its corrected 87. Retain these candidates through statistics and mastery design; consolidate only with demonstrated mechanical redundancy. No individual type is made executable by this record.

## Cross-memberships to reconcile

- Preserve approved parent relationships from weapon-taxonomy-expansion-20261204.md. Restore the latest example memberships: Hoopak (Staves, Slings, Spears); Kusarigama (Sickles, Flexible Weapons); Throwing Knife (Daggers, Thrown Blades); Parrying Dagger (Daggers, Parrying Weapons); Tonfa (Clubs, Parrying Weapons); Lucerne Hammer (Hammers, Picks, Polearms); Halberd (Axes, Bladed Polearms); Poleaxe (Bladed Polearms, Axes); Javelin (Spears, Thrown Weapons); Nunchaku (Flails, Clubs); Sai (Parrying Weapons). These are proposed individual memberships, not independently approved classifications.
- Review further proposed memberships: Bec de Corbin in Polearms; qualifying individual spear, hammer and pick types in Polearms; Staff Sling in Staves if its attack profile warrants it; Slungshot in Flexible Weapons; Handaxe and Light Hammer in appropriate thrown groups. Do not make the entire Spears family a child of Polearms.
- Ranged Weapons remains unresolved. Preserve existing grant coverage during migration; evaluate a broader parent of Projectile Weapons and Thrown Weapons without silently broadening existing proficiency grants.
- Previously proposed consolidated names: Bastard Sword and Hand-and-a-Half Sword to Longsword; Bo Staff to Quarterstaff; Kanabo to Tetsubo; Yari to appropriate spear type; Horseman's Pick to War Pick; War Dart to Plumbata where construction matches; Net to Weighted Net. These are the working compatibility proposals, not settled historical equivalences. Do not split Net and Weighted Net or introduce a replacement Pole Pick identity without new justification and approval.
- Generic source name mappings require explicit defaults: Club/Cudgel, Dagger/Quillon Dagger, Dart/Light Dart, Mace/Flanged Mace, Flail/One-Handed Flail, Spear/War Spear, Sling/Hand Sling, Sickle/Hand Sickle, Whip/Bullwhip, Blowgun/Short Blowgun, Pistol/Flintlock Pistol, Sap/Flat Sap. Preserve stable IDs where appropriate. These mappings remain proposed.
- Prior differentiation concerns: Hand Sickle/Kama; Flat Sap/Blackjack; War Pick/Heavy War Pick; Glaive/Naginata/Guandao; Scimitar/Saber/Cutlass/Falchion; Longbow/Yumi. Retain until meaningful distinctions are evaluated. Cultural origin alone neither requires nor precludes a separate type.
- Shields: Buckler, Light Shield, Heavy Shield, Tower Shield. Generic Shield mapping remains pending.

## Dependency register

Independent: taxonomy, compatibility maps, numerical training, mastery profile contract. Shared General Combat dependencies: reaction authorization, displacement, grapple, Block/Interpose, critical resolution, and object damage. Crafting dependencies: ammunition and modifications. No duplicate combat procedure. Keep combat-capabilities.json untouched until extraction is coordinated.

## Next approval gate

Complete individual classification and compatibility reconciliation against the restored 97-type baseline; present consequential remaining decisions for approval before executable catalog edits. Do not reopen the approved hierarchy. Full supplementary/legacy source review and statistics reconciliation still required. Existing qualification implementation uses two-bit flags and requires versioned migration, including dormant mastery entitlements. No universal mastery cap.
