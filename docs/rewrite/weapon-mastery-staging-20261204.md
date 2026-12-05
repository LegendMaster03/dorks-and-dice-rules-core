# Equipment mastery activation and foundational effect staging

Equipment branch only; reviewed shared General Combat contracts at 86ee61426904613d2c2e83b440a12a6f581a1a61 (verified damage, reactive defense, effect timing). No shared file edits.

NativeEquipmentMasteryUsage checks verified committed-use evidence supplied by the authoritative owner, keyed by actor, exact logical turn refresh, canonical trait, originating attack and operation/event. One optional rider per originating attack and one use of each optional rider per actor refresh. Weapon switching does not refresh uses. Deadeye is independently once per refresh; no blanket limit for Focused Strike, Vicious Strike or Long Tether beyond their exact event scope. No second turn clock, resource, effect store or persistent ledger. Unknown history is not unused. The host commits the use with the effect, verifies complete history and actual event identity, and controls lifecycle and replay. Speed Loader now consumes the same NativeEquipmentMasteryUsage receipt contract through ammunition staging. Both adapters consume one authoritative receipt history and return candidate uses; neither stores it.

StageMastery resolves actual source holding, revision, selected profile, training and canonical trait availability using existing equipment composition. Exact verified attack context and event phase are required. Optional riders are rejected on constituent attacks; other activated techniques remain separate. The host must verify attack outcome, damage trigger, actual source/target geometry and other effect-specific facts, including that a prior hit qualifies for the selected rider. No caller-asserted public authorization. The current API is an internal candidate planner, not executed settlement.

| Trait | Candidate |
| --- | --- |
| Push, Pull, Topple, Disarming Strike | Ordinary shared contest extension, exact target and optional held item; no extra paid attack or automatic success. |
| Slow | 10 ft Speed reduction, strongest applicable occurrence, floor zero; next wielder start. |
| Sap | Next attack Disadvantage, wielder next start. |
| Vex | Wielder next attack against exact target Advantage, wielder next end. |
| Concussive Blow | Next Strength/Dexterity check Disadvantage, wielder next start. |
| Graze | Positive governing ability modifier as independently verified miss-damage event; no successful-hit receipt. |
| Weak Spot | Ignore up to 3 applicable flat DR before mitigation; never percentage or immunity bypass. |
| Deadeye | Minimum of 19 and actual existing critical threshold, before rolling. |
| Long Tether | +5 ft on selected melee attack before reach eligibility; no threatening reach or automatic authorization. Maneuver declaration may use the distinct BeforeManeuverEligibility phase and exact selected maneuver event; no requirement to fabricate an attack ID. |
| Focused Strike | Bonus Action preparation; wielder next eligible attack with exact weapon, current end. |
| Vicious Strike | One supplemental base-size die for qualifying critical before mitigation; no fabricated roll, no escalation of supplemental die. |

Effects are explicit typed candidates; magnitudes have effect-specific meaning. Deadline labels must bind the exact shared logical turn-boundary occurrence (including Delay/restructure semantics); they are not a clock or a generic condition. In Vex TargetId restricts the wielder's next attack. Focused Strike binds actual holding, not an independent advantage pool. Graze must use shared Other damage event, not hit-only damage authorization. Critical supplemental damage requires verified settlement. Long Tether's candidate does not override other range/clearance checks. Defenses, additional attacks, advanced replacement activation/completion and operational effects now have separate equipment adapters; see the defensive, advanced and operational staging records. Authoritative holds, object durability, movement reactions and holding/configuration settlement remain integration dependencies. Passive Flex and Distant Striker already resolve in profile calculation; Speed Loader/Rapid Reload have separate ammunition candidates. No catalog status marked executable just because a candidate can be staged.

Tests authored for actor-wide usage, one rider per attack, independent actors/refreshes, replay, missing evidence, constituent suppression, locked grants, correct timing, miss-only damage, prior critical threshold and reach extension. Full compilation and .NET test execution remain unverified.

Self-review: Focused Strike may prepare an explicitly authored non-damaging control profile without resolving its pending control procedure. Long Tether declarations cannot extend beyond the approved 5 ft; a later effect on that attack can consume the already committed, exact holding/profile/attack reach evidence without treating that as a permanent reach increase or bypassing another pending procedure. Per-attack effects reject a second activation with a different effect event ID.
