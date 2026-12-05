# Advanced equipment mastery staging

Equipment branch only. Shared General Combat activity, equipment maneuver, and movement response contracts inspected at 727e810ca90abff1ad733b8ef835a1525d44b786.

StageAdvancedMastery resolves the actual holding, canonical trait and selected attack profile, then produces a fixed list of source-specific attack or contest steps with explicit cost, target scope and modifiers. The owning host verifies source eligibility, target selection, range/contact/clearance, action sequence and current resources. No new action sequence or Extra Attack allowance; the owner commits the declaration and any required Bonus Action together, then verifies each child attack/contest and its ammunition expenditure separately. Interrupted plans cannot generate new attacks; committed costs are not refunded by this adapter. All techniques are once per actor refresh, and Cleave and Heavy Cleave also share the optional rider limit. Constituent attacks cannot recursively declare these techniques or optional riders.

| Technique | Staged procedure |
| --- | --- |
| Battery Strike | Replace attack + Bonus Action; two same-target attacks; if both hit, Push contest on second |
| Flurry | Replace attack + Bonus Action; three attacks, currently Light; second/third omit positive ability damage |
| Hail of Ammunition | Action; 1–3 distinct normal-range projectile targets, each requires ordinary ammunition |
| Piercing Shot | Replace attack; 1–2 aligned normal-range projectile targets; one shared projectile, second omits positive ability damage; exact delivery and receipt association required |
| Whirling Strike | Action; 1–3 distinct melee targets |
| Shockwave | Action; 1–3 distinct reachable targets; contact and displacement contest, 10 ft, no damage |
| Sweeping Trip | Action; 1–3 distinct reachable targets; ordinary Trip, no damage |
| Hamstring | Replace attack; damaging hit stages half Speed, until wielder next start, nonmultiplicative duplicate |
| Reeling Blow | Replace attack; damaging hit stages Reaction prohibition until wielder next start |
| Shield Slam | Replace attack; shield bash; damaging hit stages 5 ft displacement contest plus Prone on success |
| Skewer | Replace attack; melee piercing; damaging hit stages scoped weapon-mediated Grapple contest |
| Wrap | Replace attack; flexible weapon reach; scoped weapon-mediated Grapple contact/contest, no weapon damage |
| Cleave | Optional hit rider; one distinct reachable adjacent target, omit positive ability damage; no additional paid attack |
| Heavy Cleave | Optional rider after ordinary HP damage reduces target to zero; one distinct adjacent reachable target; separate verified attack roll and excess HP damage cap, no new dice or critical escalation |

StageTechniqueOutcome binds a committed declaration and exact verified constituent event and returns a follow-up candidate, not another activation. The host must preserve the original plan, identify the actual child event and exact target, recheck source/holding continuity, and commit effect and follow-up receipt atomically. In particular, Heavy Cleave needs shared verified excess damage and a separate capped incoming-damage event; no generic damage packet or replacement attack is created. Skewer/Wrap need the shared hold engine adapted to actual occupied weapon and hands. Piercing Shot requires an authoritative single-projectile multi-target authorization; ordinary ammunition fire cannot be called twice for that one projectile. Flurry's allowed targets and delivery use the actual approved source profile (no additional same-target requirement authored). Target selections are staged before constituent execution; actual eligibility is rechecked at each commitment.

Tests authored for fixed counts, payment, recursion/receipt guards, geometry, light handling, ability omission, damage-transfer cap and follow-up trigger evidence. These are source-specific plans, not authoritative combat execution. Compilation and test execution unverified.

Self-review: the declaration retains its resolved profile, ability and damage choice, as well as its declared grip. Follow-up receipts bind the parent activation operation and constituent step index; changing the child attack or effect event ID cannot produce another follow-up for that step. Host verification and atomic settlement are still required.

## Shared activation commitment

PlanTechniqueCommitment now stages the exact approved technique from the live verified source and committed-use history and commits the required ordinary Action or attack replacement through NativeCombatCommitmentResolution. Required additional Bonus Action is staged through the same shared budget before returning any candidate. Cleave/Heavy Cleave retain their verified hit-triggered no-additional-payment path. The current declaration event advances to During; exact fixed constituent event IDs bind parent activation, step index, actor, holding revision and step profile/target. No Attack Action or Extra Attack capacity is granted. The owner verifies the exact logical refresh, source, trigger, all entitlement and complete receipts; commit use, payment, event and child plan together. A later child must independently verify live source, eligibility, actual outcome, resource/ammunition and one-time consumption; this increment does not execute any child, grant a second rider, or persist anything. Tests cover Battery Strike dual payment under both resource policies, unavailable Bonus Action without partial commitment, fixed child count/identity, replay and ordinary Action technique without attack sequence creation.
