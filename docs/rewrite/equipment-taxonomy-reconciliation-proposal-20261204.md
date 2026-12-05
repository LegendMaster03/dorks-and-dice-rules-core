# Equipment taxonomy reconciliation proposal — 2026-12-04

Status: initial identity catalog implemented on development branch; weapon statistics, trait assignments and balance pending. This restores the latest 97-type working repertoire from the owner-supplied end-of-chat transcript. The hierarchy is approved; individual memberships, variant mappings and final mechanical distinctions remain pending. The earlier 82-type proposal is superseded because it prematurely removed retained candidates. This is not a completed working/legacy or supplementary source audit. Starting revision 7f87372ede8dd204f600943b3e95e76305244a46. Initial General Combat head observed bc9acfb3cc93f8b2269d4c8351b6d5937a267e8c; subsequent integration review observes 9239e5d6796d2eaf2d8cbfa604edb62f866b2602. Parallel branch changes are not merged here.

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

97 unique candidate weapon types (87 conventional, 10 technological), independently recounted from the transcript's table, and four proposed shield types. Listing each type once is for counting only; there is no mechanical primary/secondary distinction. The transcript's earlier subtotal of 80 is superseded by its corrected 87. Retain these candidates through statistics and mastery design; consolidate only with demonstrated mechanical redundancy. The 97 identities are now present in the native qualification catalog; this does not author their attack statistics or mastery effects.

## Cross-memberships to reconcile

- Preserve approved parent relationships from weapon-taxonomy-expansion-20261204.md. Restore the latest example memberships: Hoopak (Staves, Slings, Spears); Kusarigama (Sickles, Flexible Weapons); Throwing Knife (Daggers, Thrown Blades); Parrying Dagger (Daggers, Parrying Weapons); Tonfa (Clubs, Parrying Weapons); Lucerne Hammer (Hammers, Picks, Polearms); Halberd (Axes, Bladed Polearms); Poleaxe (Bladed Polearms, Axes); Javelin (Spears, Thrown Weapons); Nunchaku (Flails, Clubs); Sai (Parrying Weapons). These are proposed individual memberships, not independently approved classifications.
- Review further proposed memberships: Bec de Corbin in Polearms; qualifying individual spear, hammer and pick types in Polearms; Staff Sling in Staves if its attack profile warrants it; Slungshot in Flexible Weapons; Handaxe and Light Hammer in appropriate thrown groups. Do not make the entire Spears family a child of Polearms.
- Ranged Weapons remains unresolved; the direct-parent proposal below recommends making it the common parent of Projectile Weapons and Thrown Weapons. Existing authored grants must be reconciled during the development cutover.
- Previously proposed consolidated names: Bastard Sword and Hand-and-a-Half Sword to Longsword; Bo Staff to Quarterstaff; Kanabo to Tetsubo; Yari to appropriate spear type; Horseman's Pick to War Pick; War Dart to Plumbata where construction matches; Net to Weighted Net. These are the working compatibility proposals, not settled historical equivalences. Do not split Net and Weighted Net or introduce a replacement Pole Pick identity without new justification and approval.
- Generic source name mappings require explicit defaults: Club/Cudgel, Dagger/Quillon Dagger, Dart/Light Dart, Mace/Flanged Mace, Flail/One-Handed Flail, Spear/War Spear, Sling/Hand Sling, Sickle/Hand Sickle, Whip/Bullwhip, Blowgun/Short Blowgun, Pistol/Flintlock Pistol, Sap/Flat Sap. Preserve stable IDs where appropriate. These mappings remain proposed.
- Prior differentiation concerns: Hand Sickle/Kama; Flat Sap/Blackjack; War Pick/Heavy War Pick; Glaive/Naginata/Guandao; Scimitar/Saber/Cutlass/Falchion; Longbow/Yumi. Retain until meaningful distinctions are evaluated. Cultural origin alone neither requires nor precludes a separate type.
- Shields: Buckler, Light Shield, Heavy Shield, Tower Shield. Generic Shield is provisionally mapped to Light Shield; confirm during shield design.

## Direct parent reconciliation — implemented working hierarchy

This section replaces the need for an exhaustive expanded list of ancestor memberships. Use the restored roster above as direct type membership in each listed family, with additional direct memberships below. Never author a redundant ancestor already reachable from another direct membership.

| Direct parent | Direct child groups |
|---|---|
| Weapons | Blades, Impact Weapons, Hafted Weapons, Polearms, Flexible Weapons, Ranged Weapons, Spears, Staves, Sickles, Parrying Weapons, Entangling Weapons, Simple Weapons, Martial Weapons, Melee Weapons |
| Blades | Swords, Daggers |
| Impact Weapons | Clubs, Hammers, Maces, Saps |
| Hafted Weapons | Axes, Hammers, Picks, Maces |
| Polearms | Bladed Polearms |
| Flexible Weapons | Flails, Whips |
| Ranged Weapons | Projectile Weapons, Thrown Weapons |
| Projectile Weapons | Bows, Crossbows, Blowguns, Slings, Firearms |
| Thrown Weapons | Darts, Thrown Blades, Thrown Impact Weapons |
| Firearms | Black Powder Firearms, Modern Firearms, Energy Weapons |

Approved relationships are retained. Ranged Weapons as the common parent is the principal new proposal. A dual-mode weapon may be both Melee and Ranged; classification is not the current attack configuration. Inherent melee or ranged operating modes should be assigned where justified by the authored equipment, not inferred from improvisation. Do not make all Spears Polearms or all daggers Thrown Weapons. Do not introduce Pole Hammer/Pole Pick subgroups until useful for actual training or traits.

### Additional direct type memberships

| Additional direct group | Types outside its listed family |
|---|---|
| Axes | Halberd, Poleaxe |
| Hammers | Poleaxe (if hammer face is an intended profile) |
| Picks | Lucerne Hammer |
| Polearms | Lucerne Hammer, Bec de Corbin, War Spear, Lance, Pike, Trident; Heavy War Pick and Harpoon only if final handling supports it |
| Staves | Hoopak; Staff Sling if staff attack is supported |
| Spears | Hoopak |
| Flexible Weapons | Kusarigama, Slungshot |
| Daggers | Throwing Knife |
| Parrying Weapons | Parrying Dagger, Tonfa |
| Clubs | Nunchaku |
| Thrown Blades | Handaxe |
| Thrown Impact Weapons | Light Hammer |
| Thrown Weapons | Javelin, Quillon Dagger, War Spear, Weighted Net, Bolas; Harpoon if designed to be thrown |

Thrown membership for other types (including Shortspear, other dagger forms and Harpoon) depends on intended ordinary attack profiles. A throwing mode is not permission to activate every inherited technique while using a melee mode. A trait grant may require an applicable verified configuration fact.

Simple/Martial remain orthogonal training scopes pending class and weapon-statistics authoring. Melee Weapons membership may coexist with ranged family membership for dual-mode designs; ordinary use must still be resolved from the actual profile. Do not model Heavy, Light, Finesse or Two-Handed as permanent equipment training classifications just because a source edition uses those labels. In particular, the old Martial Weapons with Finesse or Light group should be reviewed with class grants and relative-property eligibility rather than expanded as a physical taxonomy branch.

### Development cutover

The owner clarified there is no requirement to preserve existing developmental content or entitlements. Replace binary qualification contracts and update active consumers directly; no versioned legacy migration or dual API. Existing group IDs and item links can be reused for convenience, not as a preservation constraint. Source-edition conversion remains a feature. Existing class and other grants affected by changed group meaning must be deliberately reconciled as part of the cutover, not preserved by a parallel legacy classification.

## Dependency register

Independent: taxonomy, compatibility maps, numerical training, mastery profile contract. Shared General Combat dependencies: reaction authorization, displacement, grapple, Block/Interpose, critical resolution, and object damage. Crafting dependencies: ammunition and modifications. No duplicate combat procedure. Keep combat-capabilities.json untouched until extraction is coordinated.

## Remaining mechanical reconciliation

The first identity-catalog increment implements the proposed hierarchy, direct memberships, all 97 weapons and four shields. Individual classifications can be refined through mechanical authoring; no statistics or mastery effects are implied. Do not reopen the approved hierarchy. Full supplementary/legacy source review and statistics reconciliation still required. The old two-bit qualification contract and separate mastery intake have been replaced by unified numerical training without legacy migration. No universal mastery cap.

## Identity catalog implementation

- Ranged Weapons now inherits to Projectile Weapons and Thrown Weapons. Dual-mode weapons retain Melee membership as appropriate. Harpoon and Shortspear are provisionally thrown; Trident is thrown per source profiles. Poleaxe hammer membership, Heavy War Pick/Harpoon polearm membership and Staff Sling melee/staff membership are deferred until the intended attack profiles warrant them.
- Simple/Martial assignments for newly introduced types are provisional design defaults, not balance approval. Retain the existing Martial Weapons with Finesse or Light scope for currently authored grants until those grants are replaced; it is not a new physical-property classification.
- Existing IDs are reused for renamed weapon types only for convenience. All 39 source weapon item records (including Net, previously classified unresolved) explicitly reference their native type. The generic Shield is provisionally mapped to Light Shield, retaining its existing ID. No new purchasable items or attack statistics are manufactured in this increment.
- The additional historical aliases remain proposed source mappings rather than silently inferred item identities. Actual crafted and magical variant linkage is reviewed as those items are authored.
