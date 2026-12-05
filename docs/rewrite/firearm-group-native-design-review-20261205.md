# Full firearm group native design review — 2026-12-05

Status: proposed mechanical reconciliation for owner review; not a change to executable catalog statistics. The owner explicitly clarified that external systems are inspiration, not compatibility targets. The previous supplementary source audit is provenance, not a binding specification. All numbers and identities refer exclusively to fictional tabletop rules.

Reviewed branch checkpoint 96183f8395a1d9f682e587ce464b5e1fd94c2d65: six blackpowder, five modern, three energy types; 14 total. All inherit Projectile Weapons via Firearms. Eight modern/energy ammunition procedures remain pending. Only blackpowder has authored sound values. Neither an external property tree nor an external class schedule is adopted.

## Approved display names

Owner approved December 5: Double-Barreled Pistol, Percussion Revolver, Long Rifle, Cartridge Revolver and Bolt-Action Rifle. Native type/item identifiers remain stable; naming approval does not approve proposed statistics, handling changes, group changes or progression. Earlier source audits and approval records retain their historical terminology.

## Taxonomy and ordinary identity

Keep technology and form as independent group dimensions. Add optional Handguns, Long Guns and Scatterguns groups as direct children of Firearms; Scatterguns overlaps Long Guns for current types, but a future compact scatter weapon need not belong to Long Guns. No additional handling policies or automatic mastery grants on these groups until common mechanics warrant them. Broad group advancement intentionally extends to all matching types, not separately per route. No new type needed solely for appearance or technology. Keep existing exact IDs where feasible.

- Handguns: Flintlock Pistol, Double-Barreled Pistol, Percussion Revolver, Cartridge Revolver, Semiautomatic Pistol, Laser Pistol.
- Long Guns: Musket, Blunderbuss, Long Rifle, Bolt-Action Rifle, Automatic Rifle, Shotgun, Laser Rifle, Antimatter Rifle.
- Scatterguns: Blunderbuss and Shotgun.
- Magitech: construction/variant dimension, not automatically a fourth technology family; reuse base type training when operation remains equivalent. A distinct type requires genuinely distinct operating/qualification mechanics. Actual altered profiles currently fail closed; no magic-variant claim of support.

The new Blunderbuss and Long Rifle have explicit minimumHands=2, unlike prior long firearms. Remove these two new floors in the next approved content revision unless an actual construction dependency warrants an exception. Preserve the approved Firearms relative handling policy (Light one, Normal/Heavy two, Excessive unusable); the form label alone does not determine hands. Weight is independent of Bulk.

## Comparative balance findings

Current average unmodified base dice per landed ordinary attack: Shortbow 3.5, Longbow 4.5, Yumi 5.5, Hand Crossbow 4.5, Light Crossbow 5.5, Heavy Crossbow 6.5. Flintlock 5.5, Musket 6.5, Blunderbuss 7.5, Double-Barreled Pistol 3.5, Percussion Revolver 4.5, Long Rifle 5.5; modern handguns 5.5 each, modern long guns 7 each; Laser Pistol 5.5, Laser Rifle 7, Antimatter Rifle 9. These are not expected DPR.

Action-cost replenishment consumes an entire ordinary Attack Action opportunity; Rank I Rapid Reload moves it to the one ordinary Object Interaction. Consequently single-attack characters and characters with Extra Attack value the same weapon very differently. Illustrative isolated sustained single-attack cycle without mastery: one attack and one reload Action for a one-use game resource yields half the per-hit base dice per turn (Musket 3.25 versus Longbow 4.5). With a one-interaction reload and one ordinary attack, both can attack every turn in the simplified case, Musket 6.5 vs Longbow 4.5; actual outcomes depend on hit probability, modifier, defenses, other interaction use, starting resources, critical rules and attack entitlements. Do not balance using a single DPR value.

Double-Barreled Pistol is currently inferior to Percussion Revolver on ordinary damage, range and resource endurance at same Bulk/Weight and reload cost; its late close-range mastery is not adequate ordinary differentiation. Make it a distinctly compact equipment type (proposed Bulk -2 instead of -1), favor equipment access and close-range utility. Its benefit must be tested across size/Strength, not assumed for every Medium wielder. Cartridge Revolver and Semiautomatic Pistol currently share base dice, Bulk, Weight and reload cost; distinguish focused attack versus sustained sequence, not an artificial new class system. Musket versus Long Rifle: propose Musket 2d8 base piercing dice rather than 1d12, preserving its individual-attack identity and ordinary resource tradeoff; review critical escalation and flat DR before approval. Keep Long Rifle's current ordinary dice for comparison. Blunderbuss: retain disruption, no automatic cone, multi-hit or extra attack just from its name. No compulsory across-technology parity: availability, supply, price, defenses, and encounter assumptions are setting decisions, not universal numerical discounts.

## Proposed three-rank assignments

All effects below already have canonical definitions. Rank I/II/III are training 2/3/4. A changed assignment is a proposal, not a new canonical trait or an executable grant.

| Type | I | II | III |
| --- | --- | --- | --- |
| Flintlock Pistol | Rapid Reload | Focused Strike | Close-Quarters Combat |
| Musket | Rapid Reload | Focused Strike | Deadeye |
| Blunderbuss | Rapid Reload | Graze | Reeling Blow |
| Double-Barreled Pistol | Rapid Reload | Quick Draw | Close-Quarters Combat |
| Percussion Revolver | Rapid Reload | Vex | Hail of Ammunition |
| Long Rifle | Rapid Reload | Distant Striker | Piercing Shot |
| Cartridge Revolver | Speed Loader | Focused Strike | Deadeye |
| Semiautomatic Pistol | Speed Loader | Vex | Hail of Ammunition |
| Bolt-Action Rifle | Distant Striker | Focused Strike | Deadeye |
| Automatic Rifle | Speed Loader | Slow | Hail of Ammunition |
| Shotgun | Close-Quarters Combat | Sap | Reeling Blow |
| Laser Pistol | Speed Loader | Focused Strike | Vex |
| Laser Rifle | Distant Striker | Deadeye | Piercing Shot |
| Antimatter Rifle | Focused Strike | Weak Spot | Vicious Strike |

Do not imply attack geometry or damage resistance from the type name. Native Piercing Shot requires compatible projectile resource and verified geometry; its canonical implementation is not an external save-based line attack. Reeling Blow is the existing reaction suppression; no duplicate suppression rule. Hail is an Action with distinct targets, not unlimited automatic attacks. No automatic ordinary attack count from mechanism or training. Check apparent sequence duplicates (e.g. Percussion Revolver and Semiautomatic Pistol differ in reload mastery and setting; shared concepts can be correct).

## Ammunition, energy and sound

Use the same revision-bound inventory resource and expenditure contract. Define setting-specific abstract game supply categories for blackpowder, modern and energy rather than presuming interchangeable resources across technologies. Reuse the existing native Firearm Bullet for the current blackpowder game model; modern resource and energy resource identity proposals require native item authoring and exact compatibility. Energy supply is an interchangeable game resource unit, not a physical battery engineering model; rechargeable or noninterchangeable devices need the actual item composition and state owner. Each ordinary attack consumes its authored game units. Resource availability, portability and price can differentiate settings. Do not assume a generic real-world ammunition capacity or imply actual engineering specifications.

Separate replenishment cost, maximum units and transfer quantity; use the existing ordinary activity budget. Retain Action baseline for blackpowder and Object Interaction baseline for modern/conventional energy unless playtest changes them. Antimatter's extended cost has no approved duration/settlement; propose explicit full-turn or out-of-combat replenishment policy only after General Combat owner confirms representation. Do not author a magic recharge duration or a separate energy pool merely to fill a schema. Complete all eight pending profiles using independent fictional playtest calibration after resource identity and endurance target approval. The current adapter supports one interchangeable definition per loaded state, partial compatible replenishment and exact attack receipts; modified ammunition and per-unit effect provenance remain pending.

Loud is authored nominal sound, not a guaranteed perception event. Keep sensory/environment effects separate from attack resolution. Energy weapons lacking Loud are not automatically silent. No automatic stealth permission or fixed underwater/echo multiplier. Native sound field is descriptive until perception integration.

## New mastery candidates

- Concentrated Shot: genuine new choice to sacrifice remaining ordinary Attack Action capacity for increased precision/critical opportunity. First design how forfeiture is recorded, exclude conditional extra attacks, and prevent recursive attack replacement. Prefer a fixed nonstacking benefit rather than threshold reduction per unused attack; compare to Deadeye before approval.
- Lightweight: only if a distinct mobility benefit is justified by resolved entire equipment configuration; not automatic for a Light weapon while carrying heavy gear. Compare encumbrance, armor and Nimble Duelist. This is cross-weapon, not firearm-exclusive.
- Combined-load effects: do not invent a new load operation or simulate real firearm modification. Consider a fictional equipment-specific extra-resource attack mode via existing expenditure and damage receipts; no extra attacks or unchecked capacity bypass. Keep separate pending approval.
- Additional attacks: review Rapid Fire, Quick Shot and Swift Striker against existing Hail, Flurry, ordinary Extra Attack and class identity. None needs a new attack engine. Generic multiple-weapon and reaction triggers remain in their existing workstreams.
- Specialized ammunition, magical construction, alternate melee profiles: use actual item/crafting and shared attack-profile contracts, not a firearm-only parallel progression. Distinct effects may be future content.

## Acceptance before native revisions

Test 1/2/3 ordinary attacks, proficiency and each rank, empty/full/partial game resource, opportunity cost of other interactions, actual hands, size/Strength, range, target geometry, interruption, hit/miss/critical/DR and equipment-swapping receipt scope. Compare short encounters and sustained encounters; no assumption that reload is free or that another Reaction is granted. Run full repository validation after integration. Existing catalog and source reconciliation remain unchanged until owner review. No runtime edits or parallel General Combat changes.
