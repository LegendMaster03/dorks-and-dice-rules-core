# Weapon and shield mastery coverage register — 2026-12-04

> **Current E integration status:** [Integrated acceptance checkpoint](combat-foundation-integrated-acceptance-20261205.md) is the controlling implementation/validation inventory. All four branches are incorporated; the original typed-prefix regression is fixed. Latest fully validated code at this checkpoint: `c4fff93ce561ff219306b463430db0e63daffba1` (3,143 Mechanics, 220 Host, 825 Python at the validated positioned sequence; workflows 47620016917, 47620016959, 47620016912). Independent acceptance remains incomplete. The [current mastery audit](weapon-mastery-execution-audit-20261205.md) records 49 bounded paths, zero partial/staging/conditional-only. P07 removes the independent Steady Loader construction gate; actual source eligibility and owner authority remain mandatory. Earlier completion labels and pending CI statements below retain historical provenance, not current outstanding-task status. See the [consumer handoff](combat-foundation-consumer-implementation-handoff-20261205.md) for separate owner implementation.

Implementation and validation checkpoint. The canonical definitions below are copied from the approved native equipment trait catalog at `88954bdd92eb93164399ba2528717592439715a6`; this register does not change their rules. Equipment names and training requirements are derived from direct type grants and transitive group grants. Numbers are **numerical equipment training levels**, not a second mastery level. Parenthetical facts are additionally required. Eligibility is not authorization.

All 49 mastery traits have an equipment-side implementation path. This combined register preserves General Combat receiving status and rederives unlocks from the combined canonical catalog, including exceptional-Bulk equipment and provisional ordinary firearm progression. The profile paths are calculations, not encounter settlement; other paths return candidates for the owning combat, movement, equipment, inventory or object system. An explicit available applicable Steady Loader mastery assignment authorizes one-handed reload of an eligible one-handed weapon normally requiring two hands for separate reload. P07 removes the independent construction gate. Actual handling, hand occupation, ammunition, reload cost and applicable owner verification remain required; no new equipment grants. No candidate is proof of authoritative execution. Individual regression and CI annotations below retain their historical implementation checkpoints. The combined baseline `ec55612e47486942c444e9399c554dbf640052a3` passed all three workflows (220 host, 2,930 mechanics, 825 Python). The [current execution audit](weapon-mastery-execution-audit-20261205.md) supersedes the earlier evidence classifications: 49 bounded composed paths, zero partial/staging/conditional-only. The approved P07 assignment is the applicable one-handed reload authorization, not a separate construction fact. This does not establish authoritative encounter execution. The current public equipment training and coverage endpoints are reference projections; none of these internal candidate methods is exposed as an authoritative consumer command.

Historical validation reconciliation: the combined branch at `27be1ab1b1b78f3324424babf4b5e98a1013aa99` passed all three workflows (220 host tests, 2,813 mechanics tests, Python and Docker checks). The older per-trait CI annotations record historical increments; they are not evidence of present CI failures or a complete per-trait execution audit. The dependency register and combat execution owner contract document subsequent shared receiving, including ordinary hit/miss, paid constituent and timed-effect receiving. The December 5 [execution audit](weapon-mastery-execution-audit-20261205.md) supersedes the historical status and regression annotations below for implementation planning; it distinguishes bounded composition, partial direct evidence, staging-only paths and conditional availability without implying durable execution.

## Quick Draw

- ID: `trait.equipment.quick-draw`
- Approved definition: Once per own-turn refresh interval, draw accessible eligible weapon without spending ordinary Object Interaction, retaining timing and physical eligibility.
- Equipment and unlocks: Handaxe (2); Quillon Dagger (2); Tanto (2); Light Dart (2); Weighted Net (2); Light Hammer (2); Shortspear (3); Javelin (2); Yklwa (3); Wakizashi (2); Chakram (2); Shuriken (2); Throwing Knife (2); Boomerang (2); Double-Barreled Pistol (3).
- Activation: Once per refresh, ordinary draw timing.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Verified accessible equipment / free activity.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Shared free draw and exact holding handoff receiving implemented; CI pending. Durable equipment owner authority pending.

## Cleave

- ID: `trait.equipment.cleave`
- Approved definition: After hitting target, additional eligible attack against different target within weapon reach and 5 ft of original target; omit positive ability damage modifier, retain penalties and resource/configuration restrictions.
- Equipment and unlocks: Handaxe (3); Battleaxe (3); Greataxe (2); Glaive (3); Guandao (2); War Scythe (3); Multi-Headed Flail (3); War Sickle (2); Scimitar (3); Greatsword (3); Double-Bladed Scimitar (2); Falchion (3); Saber (3).
- Activation: Optional hit rider.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Additional attack / distance / resource / damage modifier.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Shared constituent attack receiving implemented; original committed hit evidence, positive ability omission, no extra slot. CI pending; durable authority and exceptional critical composition pending.

## Hamstring

- ID: `trait.equipment.hamstring`
- Approved definition: Replace one attack. Ordinary damage; damaging hit halves target Speed until wielder's next turn start. No multiplicative stacking with itself.
- Equipment and unlocks: Handaxe (4); Halberd (4); Tanto (4); Bolas (4); Hand Sickle (4); War Sickle (4); Longsword (4); Saber (4); Chakram (4); Scorpion Whip (4).
- Activation: Replace attack.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Ordinary damage / timed half Speed.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Melee and normal-range projectile/thrown damaging child receiving implemented; new CI pending. Long-range policy and durable authority pending.

## Flex

- ID: `trait.equipment.flex`
- Approved definition: When one hand is sufficient, one-handed use receives authored ordinary Versatile benefit; does not grant an extra free hand or override inherent two-handed requirements.
- Equipment and unlocks: Battleaxe (2); Shortspear (2); Trident (2); Quarterstaff (2); Longsword (2); Katana (2); Estoc (2).
- Activation: Passive profile.
- Path: `NativeEquipmentAttackProfiles.cs` — `ResolveStandardAttackProfile / ResolveVerifiedItemAttackProfile`.
- Shared operation / remaining settlement dependency: Grip / Versatile die selection.
- Regression: `StandardProfilesResolveGripAndMasteryWithoutChangingIntrinsicDamage` (authored; not executed).
- Status: Derived profile implemented; authoritative attack consumption pending.

## Heavy Cleave

- ID: `trait.equipment.heavy-cleave`
- Approved definition: On eligible melee attack reducing original target to zero through ordinary HP damage, optionally transfer excess damage to one distinct adjacent eligible target within actual reach. Require separate verified attack roll against recipient and normal target mitigation. Use original resolved excess HP damage as incoming cap; no new base/rider dice, critical escalation or recursive transfer. Reuse existing excess damage fact and do not turn reduce-to-zero critical consequence into damage.
- Equipment and unlocks: Battleaxe (4); Guandao (4); Nodachi (4); Falchion (4).
- Activation: Optional ordinary-HP-reduction rider.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Separate attack / verified excess HP damage cap / mitigation.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Shared excess-damage constituent receiving implemented; exact original ordinary zero-HP excess, recipient mitigation, no extra slot or critical escalation. CI pending; durable authority and exceptional critical outcomes pending.

## Push

- ID: `trait.equipment.push`
- Approved definition: After damaging hit, reuse ordinary displacement contest and size restrictions to move target up to 5 ft away.
- Equipment and unlocks: Greataxe (3); Halberd (2); Poleaxe (2); Cudgel (3); Greatclub (2); Light Hammer (3); Warhammer (2); Maul (3); Lucerne Hammer (2); Lance (2); Pike (3); Heavy Shield (3); Battering Ram (2).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Displacement contest / size.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Shockwave

- ID: `trait.equipment.shockwave`
- Approved definition: Action. Physical weapon sweep/displacement, not magical area damage; up to three distinct reachable creatures, ordinary displacement contest per verified contact, up to 10 ft away on success, no weapon damage.
- Equipment and unlocks: Greataxe (4); Greatclub (4); Maul (4); Battering Ram (4).
- Activation: Action.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Contact / displacement contests without damage.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Constant Vigilance

- ID: `trait.equipment.constant-vigilance`
- Approved definition: Authorized Reaction for one eligible melee attack when creature enters reach via its movement; use shared reaction/Disengage procedure, no automatic halt.
- Equipment and unlocks: Glaive (2); Bec de Corbin (2); War Spear (2); Pike (2).
- Activation: Movement-entry Reaction.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Authorized opportunity / reach / Reaction payment.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Exact movement-entry Reaction and shared melee attack receiving implemented; CI pending. Durable authority pending.

## Whirling Strike

- ID: `trait.equipment.whirling-strike`
- Approved definition: Action. One melee attack per distinct target, up to three targets within reach.
- Equipment and unlocks: Glaive (4); Naginata (4); Multi-Headed Flail (4); Greatsword (4); Double-Bladed Scimitar (4).
- Activation: Action.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Distinct melee attack plans.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Disarming Strike

- ID: `trait.equipment.disarming-strike`
- Approved definition: Optional foundational-style rider after damaging hit, reuse ordinary opposed Disarm against one actual eligible held item, without another paid attack; exact initiator roll evidence from existing attack receipt, no automatic success.
- Equipment and unlocks: Halberd (3); Tonfa (4); Parrying Dagger (4); One-Handed Flail (3); Sai (3); Hand Sickle (2); Kama (3); Trident (3); Jian (3); Cutlass (3); Chain Whip (3).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Disarm contest / held item / original roll.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Slow

- ID: `trait.equipment.slow`
- Approved definition: Damaging hit reduces target Speed by 10 ft, floor zero, until wielder's next turn starts; strongest applicable Slow rather than additive occurrences.
- Equipment and unlocks: Naginata (2); Yumi (3); Plumbata (2); Bolas (2); Slungshot (2); Hand Sickle (3); Hand Sling (2); Harpoon (2); Boomerang (3); Scorpion Whip (2); Mangonel (2); Onager (2); Traction Trebuchet (2); Counterweight Trebuchet (2); Heavy Machine Gun (3); Long Rifle (3).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Timed Speed reduction / strongest effect.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Long Tether

- ID: `trait.equipment.long-tether`
- Approved definition: Extend one selected independently authorized melee attack or weapon-mediated maneuver's reach by 5 ft before eligibility. Only one attack/contact in a multi-constituent technique; no extension to unarmed maneuvers, continuing holds, persistent threat or Reaction trigger reach.
- Equipment and unlocks: Naginata (3); Guandao (3); Two-Handed Military Flail (3); Rapier (3); Nodachi (3); Bullwhip (3); Scorpion Whip (3).
- Activation: Before attack or maneuver eligibility.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Selected reach extension.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Topple

- ID: `trait.equipment.topple`
- Approved definition: After damaging hit, reuse ordinary Trip contest and size restrictions to apply Prone.
- Equipment and unlocks: War Scythe (2); Greatclub (3); Tetsubo (3); Two-Handed Military Flail (2); Warhammer (3); Slungshot (4); War Sickle (3); Quarterstaff (3); Battering Ram (3).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Trip contest / Prone.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Sweeping Trip

- ID: `trait.equipment.sweeping-trip`
- Approved definition: Action. Up to three eligible distinct targets within weapon reach; ordinary Trip contact and opposed check for each, no inherent damage.
- Equipment and unlocks: War Scythe (4); Two-Handed Military Flail (4); Quarterstaff (4).
- Activation: Action.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Contact / Trip contests without damage.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Weak Spot

- ID: `trait.equipment.weak-spot`
- Approved definition: Optional hit rider, ignore up to 3 points of applicable flat DR on the triggering attack. Declare after hit but before mitigation; damage immunity and percent modifiers remain. Requires a valid hit and damage profile, not prior final HP loss.
- Equipment and unlocks: Poleaxe (3); Heavy Crossbow (3); Rondel Dagger (2); Stiletto (3); Tanto (3); Plumbata (4); Chain Morningstar (2); Lucerne Hammer (3); Flanged Mace (3); Morningstar (2); War Pick (2); Heavy War Pick (3); Bec de Corbin (3); Javelin (4); Harpoon (3); Estoc (3); Antimatter Rifle (3); Ballista (3); Heavy Ballista (3); Falconet (3); Field Cannon (3); Naval Cannon (3); Bombard (3); Autocannon (3); Artillery Cannon (3); Antimatter Cannon (3).
- Activation: Optional hit before mitigation rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Flat DR modification.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Reeling Blow

- ID: `trait.equipment.reeling-blow`
- Approved definition: Replace one attack. Ordinary damage; damaging hit prevents Reactions until wielder's next turn starts. Not Dazed or Stunned.
- Equipment and unlocks: Poleaxe (4); Cudgel (4); One-Handed Flail (4); Chain Morningstar (4); Warhammer (4); Morningstar (4); Blackjack (4); Shotgun (4); Blunderbuss (4).
- Activation: Replace attack.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Ordinary damage / timed Reaction suppression.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Melee and normal-range projectile/thrown damaging child receiving implemented; new CI pending. Long-range policy and durable authority pending.

## Focused Strike

- ID: `trait.equipment.focused-strike`
- Approved definition: Bonus Action; Advantage on next eligible attack with the weapon before current turn ends.
- Equipment and unlocks: Short Blowgun (2); Long Blowgun (3); Longbow (3); Yumi (2); Light Crossbow (3); Weighted Net (3); War Pick (3); Katana (3); Flintlock Pistol (3); Musket (3); Cartridge Revolver (3); Bolt-Action Rifle (3); Laser Pistol (3); Antimatter Rifle (2); Scorpion (3); Organ Gun (3); Antimatter Cannon (2).
- Activation: Bonus Action preparation.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Scoped advantage / turn expiry.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Distant Striker

- ID: `trait.equipment.distant-striker`
- Approved definition: Increase normal ranged distance by 50%, capped at authored maximum range; maximum range unchanged.
- Equipment and unlocks: Short Blowgun (3); Long Blowgun (2); Shortbow (3); Longbow (2); Light Dart (3); Plumbata (3); Weighted Net (4); Bolas (3); Hand Sling (3); Staff Sling (3); Javelin (3); Chakram (3); Shuriken (4); Bolt-Action Rifle (2); Laser Rifle (2); Mangonel (3); Onager (3); Traction Trebuchet (3); Counterweight Trebuchet (3); Swivel Gun (3); Black Powder Mortar (3); Artillery Cannon (2); Laser Cannon (2).
- Activation: Passive profile.
- Path: `NativeEquipmentAttackProfiles.cs` — `ResolveStandardAttackProfile / ResolveVerifiedItemAttackProfile`.
- Shared operation / remaining settlement dependency: Range profile / normal-distance cap.
- Regression: `InheritedBowPolicyAndRangeDoNotDependOnStrengthScaling` (authored; not executed).
- Status: Derived profile implemented; authoritative attack consumption pending.

## Vex

- ID: `trait.equipment.vex`
- Approved definition: Damaging hit gives Advantage on wielder's next eligible attack against same target, expires at end of wielder's next turn.
- Equipment and unlocks: Short Blowgun (4); Shortbow (2); Quillon Dagger (3); Rondel Dagger (3); Parrying Dagger (3); Stiletto (2); Kris (3); Light Dart (4); Hoopak (4); Yklwa (2); Shortsword (2); Rapier (2); Scimitar (2); Jian (2); Saber (2); Shuriken (3); Throwing Knife (3); Semiautomatic Pistol (3); Laser Pistol (4); Percussion Revolver (3).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Scoped next attack vs target / expiry.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Deadeye

- ID: `trait.equipment.deadeye`
- Approved definition: Once per own-turn refresh interval, declare one eligible attack at critical range 19–20 before rolling. Does not reduce a better existing threshold or cumulatively stack duplicate grants. Other critical-range feature composition remains with shared critical system.
- Equipment and unlocks: Long Blowgun (4); Light Crossbow (4); Rondel Dagger (4); Stiletto (4); War Pick (4); Rapier (4); Throwing Knife (4); Cartridge Revolver (4); Laser Rifle (3); Scorpion (4); Laser Cannon (3).
- Activation: Once per refresh, before roll.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Critical range composition.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Hail of Ammunition

- ID: `trait.equipment.hail-of-ammunition`
- Approved definition: Action. Up to three projectile attacks against distinct targets within normal range, spend actual ammunition for each.
- Equipment and unlocks: Shortbow (4); Semiautomatic Pistol (4); Automatic Rifle (4); Heavy Machine Gun (4); Autocannon (4); Percussion Revolver (4).
- Activation: Action.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Distinct projectile attacks / per-attack ammunition.
- Regression: `ProjectileTechniquesRequireNormalRangeAndExplicitDeliveryGeometry` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Piercing Shot

- ID: `trait.equipment.piercing-shot`
- Approved definition: Replace one attack. Up to two aligned targets within normal range, separate attack rolls; second omits positive ability damage modifier and retains penalties. Must verify actual unobstructed delivery geometry and capability; no implicit penetration of barriers. Proposed fictional special technique uses one projectile with two target receipts.
- Equipment and unlocks: Longbow (4); Yumi (4); Heavy Crossbow (4); Laser Rifle (4); Ballista (4); Heavy Ballista (4); Laser Cannon (4); Long Rifle (4).
- Activation: Replace attack.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Aligned geometry / shared projectile / two receipts.
- Regression: `ProjectileTechniquesRequireNormalRangeAndExplicitDeliveryGeometry` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Sap

- ID: `trait.equipment.sap`
- Approved definition: Damaging hit gives Disadvantage on target's next attack, expires at wielder's next turn start.
- Equipment and unlocks: Cudgel (2); Tonfa (3); One-Handed Flail (2); Chain Morningstar (3); Nunchaku (2); Flanged Mace (2); Flat Sap (2); Blackjack (2); Short Staff (2); Longsword (3); Shotgun (3); Buckler (2); Light Shield (2).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Scoped next attack roll mode / expiry.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Quick Parry

- ID: `trait.equipment.quick-parry`
- Approved definition: Improves existing Parry +2 to +4 against one eligible attack, same Reaction and timing.
- Equipment and unlocks: Tonfa (2); Parrying Dagger (2); Sai (2); Cutlass (2).
- Activation: Parry modifier, same Reaction.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Verified Parry / AC.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Shared paid equipment response and scoped AC/mitigation receiving implemented; CI pending. Durable owner authority pending.

## Concussive Blow

- ID: `trait.equipment.concussive-blow`
- Approved definition: On damaging bludgeoning hit, optional rider imposing Disadvantage on next Strength or Dexterity ability check before wielder's next start. Does not apply to saves or all attacks; reuse verified scoped roll-mode effect.
- Equipment and unlocks: Tetsubo (2); Flanged Mace (4); Flat Sap (4); Blackjack (3); Slungshot (3); Hand Sling (4); Staff Sling (4); Boomerang (4); Mangonel (4); Onager (4); Traction Trebuchet (4); Counterweight Trebuchet (4); Bombard (4); Black Powder Mortar (4).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Scoped Strength/Dexterity check roll mode / expiry.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Shattered Steel

- ID: `trait.equipment.shattered-steel`
- Approved definition: During eligible Sunder, increase base weapon damage dice by one ordinary base die of the same size. Object-specific resolution/durability remains pending. Apply approved Impact and mitigation once; do not auto-destroy object.
- Equipment and unlocks: Tetsubo (4); Light Hammer (4); Lucerne Hammer (4).
- Activation: Eligible Sunder damage modifier.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Verified object ID/revision / Impact / object durability.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Ordinary object handoff and exact extra base die/Impact receiving implemented; CI pending. Critical composition and durable object owner remain pending.

## Speed Loader

- ID: `trait.equipment.speed-loader`
- Approved definition: Once per own-turn refresh interval, integrate an otherwise Object Interaction-cost reload into an eligible attack; retain ammunition, quantity, hand and timing restrictions.
- Equipment and unlocks: Hand Crossbow (2); Light Crossbow (2); Heavy Crossbow (2); Cartridge Revolver (2); Semiautomatic Pistol (2); Automatic Rifle (2); Laser Pistol (2); Scorpion (2); Ballista (2); Heavy Ballista (2); Heavy Machine Gun (2); Autocannon (2).
- Activation: Once per refresh, attack-integrated reload.
- Path: `NativeEquipmentAmmunition.cs` — `StageAmmunition`.
- Shared operation / remaining settlement dependency: Activity / inventory expenditure.
- Regression: `ReloadMasteryUsesBaselineCostAndActorRefreshWithoutChaining` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Close-Quarters Combat

- ID: `trait.equipment.close-quarters-combat`
- Approved definition: Remove applicable ordinary close-range ranged attack penalty with weapon; depends on final ordinary range penalty.
- Equipment and unlocks: Hand Crossbow (3); Flintlock Pistol (4); Shotgun (2); Double-Barreled Pistol (4).
- Activation: Passive ranged penalty modifier.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Applicable close-range penalty resolution.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Steady Loader

- ID: `trait.equipment.steady-loader`
- Approved P07 definition: An explicit available applicable Steady Loader mastery assignment authorizes one-handed reload of an eligible one-handed weapon normally requiring two hands for separate reload. P07 removes the independent construction gate. Actual handling, hand occupation, ammunition, reload cost and applicable owner verification remain required; no new equipment grants.
- Equipment and unlocks: Hand Crossbow (4).
- Activation: Conditional reload grip modifier.
- Path: `NativeEquipmentAmmunition.cs` — `StageAmmunition`.
- Shared operation / remaining settlement dependency: Verified applicable mastery assignment, required hands and occupation / inventory expenditure.
- Regression: `SteadyLoaderGrantAuthorizesOneHandedReloadAndRetainsCost`; `SpeedLoaderCommitsReloadWithinOneProjectileReleaseWithoutAnotherPayment`.
- Status: Bounded reload receiving implemented and tested; durable authoritative expenditure remains consumer work.

## Flurry

- ID: `trait.equipment.flurry`
- Approved definition: Replace one attack and spend Bonus Action. Three attacks using eligible currently Light-handling weapon. Second/third omit positive ability damage modifier; retain penalties.
- Equipment and unlocks: Quillon Dagger (4; equipment.handling.light); Nunchaku (4; equipment.handling.light); Kama (4; equipment.handling.light); Shortsword (4; equipment.handling.light); Scimitar (4; equipment.handling.light); Wakizashi (4; equipment.handling.light).
- Activation: Replace attack plus Bonus Action.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Three attacks / later damage modifier omission.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Graze

- ID: `trait.equipment.graze`
- Approved definition: Ordinary eligible miss deals positive applicable ability modifier as source damage, subject to mitigation; no critical or successful-hit receipt.
- Equipment and unlocks: Kris (2); Multi-Headed Flail (2); Maul (2); Heavy War Pick (2); Greatsword (2); Nodachi (2); Double-Bladed Scimitar (3); Falchion (2); Blunderbuss (3).
- Activation: Optional ordinary miss rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Ability-modifier source damage / mitigation.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Vicious Strike

- ID: `trait.equipment.vicious-strike`
- Approved definition: On a qualifying critical hit, add one rolled die of the base weapon die size (e.g. d6 for 2d6), once per attack, as supplemental damage. Do not include in maximized/escalated base dice. Complete supplemental critical settlement depends on shared damage procedure. No triple-critical damage inferred.
- Equipment and unlocks: Kris (4); Morningstar (3); Heavy War Pick (4); Lance (3); Katana (4); Antimatter Rifle (4); Swivel Gun (4); Falconet (4); Field Cannon (4); Naval Cannon (4); Organ Gun (4); Artillery Cannon (4); Antimatter Cannon (4).
- Activation: Qualifying critical supplemental die.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Damage settlement / one base-size die.
- Regression: `MasteryStagesExactRiderEffectsWithoutExecutingCombat` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Nimble Duelist

- ID: `trait.equipment.nimble-duelist`
- Approved definition: While using eligible relatively Light weapon and no shield, +1 dodge AC during Partial Defense. Existing posture restrictions and suppression apply.
- Equipment and unlocks: Nunchaku (3; equipment.handling.light); Sai (4; equipment.handling.light); Flat Sap (3; equipment.handling.light); Kama (2; equipment.handling.light); Short Staff (3; equipment.handling.light); Shortsword (3; equipment.handling.light); Jian (4; equipment.handling.light); Wakizashi (3; equipment.handling.light).
- Activation: Passive Partial Defense.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Relative Light / no shield / dodge AC.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Exact attack-scoped passive contribution and shared verified AC receiving implemented; CI pending. Durable authority and consumer wiring pending.

## Skewer

- ID: `trait.equipment.skewer`
- Approved definition: Replace one attack. Ordinary piercing damage; damaging hit permits ordinary grapple contest to establish a scoped weapon-mediated hold.
- Equipment and unlocks: Bec de Corbin (4); Shortspear (4); Lance (4); Trident (4); Harpoon (4); Estoc (4).
- Activation: Replace attack.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Piercing damage / scoped Grapple hold.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Flexible Weaponry

- ID: `trait.equipment.flexible-weaponry`
- Approved definition: Once per own-turn refresh interval, integrate an otherwise interaction-cost change between eligible configurations into an attack. Do not introduce a cost for otherwise free changes.
- Equipment and unlocks: Kusarigama (2); Staff Sling (2); Hoopak (2).
- Activation: Once per refresh, attack-integrated transition.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Verified configuration / Object Interaction cost.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Incorporated configuration transition and ordinary attack commitment receiving implemented; melee regressions authored, ranged integration coverage and CI pending. Durable authority pending.

## Pull

- ID: `trait.equipment.pull`
- Approved definition: Qualifying flexible weapon damaging hit, reuse displacement contest and size restrictions, pull target up to 5 ft toward wielder.
- Equipment and unlocks: Kusarigama (3); Bullwhip (2); Chain Whip (2).
- Activation: Optional damaging-hit rider.
- Path: `NativeEquipmentMastery.cs` — `StageMastery`.
- Shared operation / remaining settlement dependency: Displacement contest / size.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Wrap

- ID: `trait.equipment.wrap`
- Approved definition: Replace one attack with ordinary Grapple contact and contest, using an eligible flexible weapon and applicable weapon reach. Establish weapon-mediated hold on success.
- Equipment and unlocks: Kusarigama (4); Bullwhip (4); Chain Whip (4).
- Activation: Replace attack.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Contact / scoped Grapple hold.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Pole Vaulter

- ID: `trait.equipment.pole-vaulter`
- Approved definition: Eligible pole weapon extends ordinary jump distance by 5 ft; existing movement expenditure, clearance, and jump prerequisites remain.
- Equipment and unlocks: Hoopak (3).
- Activation: Ordinary jump modifier.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Movement / jump geometry and expenditure.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Fortified Position

- ID: `trait.equipment.fortified-position`
- Approved definition: While in existing Brace posture with eligible weapon, +2 applicable AC against melee attacks.
- Equipment and unlocks: War Spear (3).
- Activation: Passive Brace.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Posture / melee attack AC.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Exact attack-scoped passive contribution and shared verified AC receiving implemented; CI pending. Durable authority and consumer wiring pending.

## Pike Wall

- ID: `trait.equipment.pike-wall`
- Approved definition: While braced adjacent to another similarly braced eligible polearm wielder, successful authorized movement-entry Reaction attack permits ordinary displacement contest; win stops target's voluntary movement for rest of that turn, no forced displacement or additional Reaction.
- Equipment and unlocks: War Spear (4); Pike (4).
- Activation: Successful authorized formation Reaction attack.
- Path: `NativeEquipmentOperationalMastery.cs` — `StageOperationalMastery`.
- Shared operation / remaining settlement dependency: Displacement contest / voluntary movement stop.
- Regression: `OperationalMasteryRespectsTimingAndExistingStateOwners` (authored; not executed).
- Status: Constant Vigilance hit, ordinary Shove contest and turn-scoped voluntary movement receiving implemented; CI pending. Other entry grant sources and authoritative movement enforcement pending.

## Battery Strike

- ID: `trait.equipment.battery-strike`
- Approved definition: Replace one attack and spend Bonus Action. Two attacks against same eligible target; if both hit, second also permits ordinary Push contest for up to 5 ft away.
- Equipment and unlocks: Yklwa (4); Short Staff (4); Cutlass (4).
- Activation: Replace attack plus Bonus Action.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Two attacks / both-hit Push contest.
- Regression: `AdvancedMasteryStagesFixedTechniquesAndExactFollowUps` (authored; not executed).
- Status: Both-hit follow-up and shared Push receiving implemented; no additional payment. CI pending; durable authority pending.

## Rapid Reload

- ID: `trait.equipment.rapid-reload`
- Approved definition: Eligible authored Action-cost reload instead costs Object Interaction, retaining resource and operating requirements.
- Equipment and unlocks: Flintlock Pistol (2); Musket (2); Swivel Gun (2); Falconet (2); Field Cannon (2); Naval Cannon (2); Bombard (2); Organ Gun (2); Black Powder Mortar (2); Blunderbuss (2); Double-Barreled Pistol (2); Percussion Revolver (2); Long Rifle (2).
- Activation: Reload cost modifier.
- Path: `NativeEquipmentAmmunition.cs` — `StageAmmunition`.
- Shared operation / remaining settlement dependency: Activity / inventory expenditure.
- Regression: `ReloadMasteryUsesBaselineCostAndActorRefreshWithoutChaining` (authored; not executed).
- Status: Equipment candidate implemented; authoritative settlement and execution verification pending.

## Redirect Strike

- ID: `trait.equipment.redirect-strike`
- Approved definition: When own Block reduces eligible melee weapon damage to zero, use ordinary Reposition contest to move the attacker up to 5 ft if within applicable reach; no additional damage or paid attack.
- Equipment and unlocks: Buckler (3).
- Activation: Own Block reduces eligible damage to zero.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Reposition contest / reach.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Committed own Block and attributable-zero damage Reposition receiving implemented; CI pending. Durable authority and unresolved Reposition size cases pending.

## Interception

- ID: `trait.equipment.interception`
- Approved definition: Spend Reaction when adjacent ally is hit by eligible physical weapon attack within shield-interposition geometry; use Block reduction for ally rather than self, no automatic transfer of entire attack.
- Equipment and unlocks: Buckler (4); Light Shield (3); Tower Shield (3).
- Activation: Reaction on eligible adjacent ally hit.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Interposition geometry / Block for ally.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Shared paid equipment response and scoped AC/mitigation receiving implemented; CI pending. Durable owner authority pending.

## Shield Slam

- ID: `trait.equipment.shield-slam`
- Approved definition: Replace one attack. Eligible shield attack; damaging hit permits ordinary displacement contest, up to 5 ft away and Prone on success. Depends on approved shield attack profile.
- Equipment and unlocks: Light Shield (4); Heavy Shield (4).
- Activation: Replace attack.
- Path: `NativeEquipmentAdvancedMastery.cs` — `StageAdvancedMastery / StageTechniqueOutcome`.
- Shared operation / remaining settlement dependency: Shield attack / displacement / Prone.
- Regression: `ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources` (authored; not executed).
- Status: Shared trained shield bash, Push and Prone receiving implemented; CI pending. Durable owner authority pending.

## Bulwark

- ID: `trait.equipment.bulwark`
- Approved definition: Improve ordinary Block from 1d6 to 1d10, plus shield AC bonus; same Reaction.
- Equipment and unlocks: Heavy Shield (2); Tower Shield (2).
- Activation: Block modifier, same Reaction.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Verified Block die / shield AC.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Shared paid equipment response and scoped AC/mitigation receiving implemented; CI pending. Durable owner authority pending.

## Shield Wall

- ID: `trait.equipment.shield-wall`
- Approved definition: While adjacent to similarly equipped, willing ally with this trait, +1 shield AC against applicable attacks; no stacking per adjacent ally.
- Equipment and unlocks: Tower Shield (4).
- Activation: Passive formation.
- Path: `NativeEquipmentDefensiveMastery.cs` — `StageDefensiveMastery / StageOrdinaryEquipmentDefense`.
- Shared operation / remaining settlement dependency: Verified adjacency / nonstacking shield AC.
- Regression: `DefensiveMasteryStagesOnlyVerifiedSourceEffects` (authored; not executed).
- Status: Exact attack-scoped passive contribution and shared verified AC receiving implemented; CI pending. Durable authority and consumer wiring pending.

## Concentrated Shot

- ID: `trait.equipment.concentrated-shot`
- Provisional playtest definition: Once per own-turn refresh, commit two verified ordinary attack opportunities from the same Attack Action to resolve one eligible projectile attack. On hit, roll one extra set of selected base weapon dice as supplemental damage, not multiplied, maximized or escalated on critical hits. Apply ability modifier once. No additional attack, no alternate attack payment, and no recursion.
- Equipment and unlocks: Musket (4); Bolt-Action Rifle (4).
- Path: `NativeEquipmentAdvancedMastery.cs`, `NativeEquipmentTechniqueCommitment.cs`, `NativeCombatActivityResolution.cs` — verified two-opportunity commitment and independent projectile release/hit candidates; exact un-escalated supplemental faces, one governing ability modifier and independently verified ordinary (including critical) grouped subtotal feed shared mitigation.
- Status: Shared activation receiving candidate; exact-head CI required; durable authority and receiving pending; progression choice awaits owner review. See `firearm-concentrated-shot-suppression-proposal-20261205.md` and `firearm-final-reconciliation-20261205.md`.

## Suppressive Shot

- ID: `trait.equipment.suppressive-shot`
- Provisional playtest definition: Once per own-turn refresh, replace one verified ordinary projectile attack within normal range. On a verified hit or ordinary miss, an aware target has Disadvantage on its next attack until it voluntarily vacates its verified occupied footprint or the wielder's next turn starts. Nonstacking, no damage on miss, no new condition or Reaction.
- Equipment and unlocks: Automatic Rifle (3).
- Path: `NativeEquipmentAdvancedMastery.cs`, `NativeEquipmentTechniqueCommitment.cs`, `NativeCombatActivityResolution.cs` — verified one-opportunity commitment, normal-range projectile settlement, ordinary hit/miss timed occurrence, nonstacking next-attack consumption, verified voluntary footprint departure and logical expiry candidates.
- Status: Shared activation receiving candidate; exact-head CI required; durable authority and receiving pending; progression choice awaits owner review. See `firearm-concentrated-shot-suppression-proposal-20261205.md` and `firearm-final-reconciliation-20261205.md`.

## Remaining content and shared integration

- All 14 ordinary and 12 exceptional firearm types have authored game resource profiles. The combined catalog has 44 projectile types; two blowguns still require specific operating configuration facts. Steady Loader requires its explicit available applicable mastery assignment, not a separate construction fact. Unknown resource mass and pricing remain unresolved.
- Mounted/close-range Lance and remote Harpoon tether procedures remain pending. The approved ordinary Harpoon melee and thrown profiles are no longer blocked by the remote-tether dependency. Actual alterations that replace base attack profiles or change material-derived properties require approved composition rules; current adapters fail closed. Sling and Warhammer source-backed inventory mass remains unresolved; Slingshot and Tetherhook remain unrelated/unlinked inventory identities outside the approved equipment catalog.
- General Combat must consume verified equipment profiles and candidates, settle activity payment, grip/configuration transitions, inventory revision and expenditure, exact attack receipts, damage/critical/DR, scoped effects, formation/geometry, movement, opposed contests, object durability, and interruption. Do not independently authorize these operations inside equipment adapters. Commit usage receipts only with successful authoritative activation. Untrained-shield attack penalty composition is still pending shared combat policy.
- Numerical training and numerical Size/Strength handling are retained in the combined branch. Concentrated Shot has shared commitment, projectile and grouped damage candidates; Suppressive Shot has shared projectile, scoped outcome and timed-use candidates; durable owner-side atomic receiving remains outstanding; do not infer authoritative execution from staged candidates.

## Structural audit

Combined record-level reconciliation: 51 groups, 121 weapons, four shields, 139 attack profiles, 49 mastery definitions, 375 derived rank grants, 26 Firearms descendants (14 ordinary and 12 exceptional). All 125 weapon/shield types have inventory links; canonical item IDs, group references, trait grants and ammunition references were checked. All three workflows must pass at the combined revision before acceptance. No generated mundane-equipment replacement.

Historical December 4 catalog checks: 48 groups, 97 weapons (21 Simple and 76 Martial), four shields, 115 attack profiles, 47 mastery definitions and 303 derived mastery grants. All 101 weapon/shield types have native inventory links (60 new standard entries and one existing Nunchaku link added). No duplicate item/catalog IDs, invalid group references, cross-category group inheritance or static conditional membership detected. Independent catalog/model checks covered 7,272 size/Strength/hands combinations and 3,492 weapon size/Strength conditional-classification combinations without structural failures. These are not .NET execution or repository test results. The fixture JSON parses; the C# compiler and full repository test suite remain unverified.

## Corrective self-review

- Focused Strike preparation now accepts the valid Weighted Net control profile; ordinary Entangle settlement remains pending. Long Tether effects retain their exact committed attack-scoped reach evidence and cannot exceed 5 ft or bypass an unresolved special procedure.
- Mastery receipts reject repeat same-trait activations for an attack even with different effect events. Advanced follow-ups additionally bind their parent operation and constituent step. Declarations retain the actual chosen profile, grip, governing ability, and damage type.
- Ordinary ammunition attack candidates require and retain an exact attack event and profile. Nonempty loaded standard ammunition requires verified interchangeable-unit evidence, avoiding implicit treatment of modified ammunition as standard.
- The ordinary Harpoon melee/thrown attack profiles are separated from pending remote-tether behavior. No remote grapple or tether capability is added. The new metadata field records that specific unresolved dependency; mounted/close-range Lance remains pending.

Regression cases were added in the existing focused fixture. Full compilation, repository tests, and authoritative integration are not verified in this environment.

## December 5 supplementary blackpowder increment

Four additional weapon types and item links; totals: 48 groups, 101 weapons (21 Simple and 80 Martial), four shields, 119 attack profiles, 47 mastery definitions, 315 derived mastery grants. See `weapon-blackpowder-playtest-20261205.md` for calibration decisions and verification limits. Original checkpoint tests remain historical.

## December 5 full firearm ordinary increment

51 groups, 101 weapons, four shields, 119 attack profiles, 47 mastery definitions and 315 derived mastery grants. All 14 firearm resource profiles authored; modern and energy resource mass/price and authoritative settlement remain unresolved. See `firearm-ordinary-authoring-20261205.md`. No new mastery effects or changed mastery grants.

## December 5 additional mastery candidate implementation (historical checkpoint)

Concentrated Shot and Suppressive Shot are canonical unassigned equipment mastery definitions with staged trusted candidates (`NativeEquipmentAdvancedMastery.cs`). 49 canonical mastery definitions, 315 unchanged derived unlocks. The shared owner must settle exact ordinary Action opportunities and on-hit supplemental dice, or the scoped next-attack modifier and voluntary departure receipt. These are not new executable encounter operations. See `firearm-concentrated-shot-suppression-proposal-20261205.md`. Focused regressions authored; compilation and execution unverified.

## December 5 final firearm progression checkpoint

49 canonical mastery traits, all assigned; 315 total derived unlocks. Concentrated Shot: Musket (4), Bolt-Action Rifle (4). Suppressive Shot: Automatic Rifle (3). All weapon-side paths remain candidates, not authoritative settlement. See `firearm-final-reconciliation-20261205.md` for the complete progression, disposition of all source candidates and validation boundary.

Current Pole Vaulter receiving: validated `29bd98c1d14fd1017af8260e5f97882cb9cefb60` composes the passive +5 ft ordinary long-jump extension with shared ordinary movement and actual historical Jump checks where applicable. No native grants or definitions changed. See the December 5 execution audit for the bounded vertical, failed-jump, and owner receiving gates.
