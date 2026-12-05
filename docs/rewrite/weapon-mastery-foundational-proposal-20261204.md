# Weapon mastery — foundational trait proposal

Status: design proposal for owner review, not approved gameplay content or executable trait definitions. The ordinary weapon catalog is approved as initial calibration; existing open procedures and balance flags remain open.

## Progression and authoring

Training 0 untrained, 1 proficient, 2 first mastery, displayed mastery rank = max(0, training - 1). Initial, developed and advanced techniques may commonly occur at internal levels 2, 3 and 4; these are guidelines, not universal entitlements, a required progression shape or a level cap. Use existing canonical trait definitions and direct traitGrants on type/group/property/item. Group and property inheritance are authoring layers, not separate advancement tracks. Do not add a universal mastery resource or select class advancement schedules.

## First reusable effects

| Trait | Proposed operation |
| --- | --- |
| Push | After damaging hit, reuse ordinary displacement contest and size restrictions to move target up to 5 ft away. |
| Topple | After damaging hit, reuse ordinary Trip contest and size restrictions to apply Prone. |
| Slow | Damaging hit reduces target Speed by 10 ft, floor zero, until wielder's next turn starts; strongest applicable Slow rather than additive occurrences. |
| Sap | Damaging hit gives Disadvantage on target's next attack, expires at wielder's next turn start. |
| Vex | Damaging hit gives Advantage on wielder's next eligible attack against same target, expires at end of wielder's next turn. |
| Graze | Ordinary eligible miss deals positive applicable ability modifier as source damage, subject to mitigation; no critical or successful-hit receipt. |
| Cleave | After hitting target, additional eligible attack against different target within weapon reach and 5 ft of original target; omit positive ability damage modifier, retain penalties and resource/configuration restrictions. |
| Flex | When one hand is sufficient, one-handed use receives authored ordinary Versatile benefit; does not grant an extra free hand or override inherent two-handed requirements. |
| Speed Loader | Once per own-turn refresh interval, integrate an otherwise Object Interaction-cost reload into an eligible attack; retain ammunition, quantity, hand and timing restrictions. |
| Quick Parry | Improves existing Parry +2 to +4 against one eligible attack, same Reaction and timing. |
| Long Tether | Extend one selected eligible attack or maneuver's reach by 5 ft, declared before resolving eligibility; no persistent threatening reach. |
| Pull | Qualifying flexible weapon damaging hit, reuse displacement contest and size restrictions, pull target up to 5 ft toward wielder. |
| Constant Vigilance | Authorized Reaction for one eligible melee attack when creature enters reach via its movement; use shared reaction/Disengage procedure, no automatic halt. |

A qualifying hit may explicitly substitute for ordinary maneuver contact only for the authored mastery extension. Reuse shared opposed contests, exact verified size, actual reach/contact, and condition/forced displacement settlement. No second paid attack or automatic contest success. Ordinary maneuvers and their replacement attack costs remain unchanged.

## Activation and combination proposal

For optional hit/miss riders above, choose at most one per originating attack, each usable once between starts of the wielder's turns. Do not apply this limit to passive Flex, configuration changes, independent paid Reactions, intrinsic traits or other explicitly defined techniques. Resolve triggering attack's ordinary outcome before selecting a post-hit rider; pre-attack extensions must be declared before their eligibility check. A Cleave additional attack does not recursively produce free mastery riders/additional attacks. Additional attacks still require verified delivery, equipment, ammunition and geometry. A miss damage event cannot establish a hit or trigger on-hit riders. Duration and consumed grants use existing effect timing and actual standard/block turn events. Distinct weapons do not refresh an actor's per-trait use. No separate spendable resource pool. This is an initial playtest combination rule, not yet approved.

## Assignment examples (not final)

| Weapon or group | Mastery I | Mastery II | Mastery III |
| --- | --- | --- | --- |
| Greataxe | Cleave | Push | Superior strike candidate |
| Greatsword | Graze | Cleave | Superior strike candidate |
| Warhammer | Push | Topple | Superior strike candidate |
| Rapier | Vex | Long Tether | Specialized attack candidate |
| Longsword | Flex | Sap | Specialized attack candidate |
| Parrying Dagger | Quick Parry | Vex | Specialized defense candidate |
| Crossbows | Speed Loader | Weapon-specific candidate | Weapon-specific candidate |
| Bullwhip | Pull | Long Tether | Specialized control candidate |
| Pike | Constant Vigilance | Push | Formation technique candidate |

The examples do not approve exact unlock ranks, assignments, or effects. Retain further traits and Superior Strikes from weapon-mastery-trait-reconciliation-20261204.md for the next pass. Ordinary crossbow effectiveness still needs balance review independently of mastery. Shield defensive capabilities remain separate design work.

## Integration and validation

Shared physical maneuver/contest and movement reaction contracts were inspected on the parallel General Combat branch. Do not modify them in this workstream without coordination. New mastery-specific authorization and settlement adapters remain necessary; the existing general evaluators do not execute these traits automatically. No runtime or test changes in this design increment.
