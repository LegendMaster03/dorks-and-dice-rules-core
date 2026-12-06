# Weapon Mastery trait reconciliation — redundancy audit

Status: owner-approved audit policy and individual reconciliation dispositions. Conditional candidates, exact procedures, and dependencies retain their stated unresolved status. No executable traits, weapon unlock levels, new ordinary grants, or runtime changes.

## Governing rules

- `data/rulesets/first-party-001/native/rules/combat-capabilities.json`: numerical equipment training, individual weapon profiles referencing shared traits, no independent general specialization progression.
- `data/rulesets/first-party-001/native/rules/action-economy.json`: explicit Reaction authorization, cost, trigger, timing and eligibility; Ready requires preparation Action and execution Reaction. Ordinary opportunity attacks are one eligible melee attack when a combatant leaves applicable reach using its own movement or actions. Entry, movement wholly within reach, casting and ranged attacks do not ordinarily provoke. Independent triggers are possible but must be authored.
- Source comparison: Bombuku's Notebook of Knowhow v1.00, April 2025, pp. 11–43; 2024 D&D mastery effects; prior combat design candidates. Source access rules and level thresholds are not automatically adopted.

## Approved dispositions

Remove redundant standalone mastery entries for generic Reactive Trip, Reactive Shove and Reactive Grapple: use existing maneuvers with separately authorized Reaction triggers. Generic Riposte and Opportunist should be evaluated as ordinary/class/feat trigger grants rather than equipment mastery. Do not make these free, universally available or automatic opportunity-attack substitutions merely by removing them from the candidate catalog. Review Bombuku's Got 'em as two effects: general reactive grapple authorization and equipment-dependent improved unarmed opportunity attacks. Preserve the latter only if justified by unarmed training. Constant Vigilance is not an ordinary opportunity attack: retain as candidate Reach-dependent entry trigger using the shared Reaction framework. Quick Parry should be evaluated as an improvement or distinct alternative resolution to proposed Parry, not a new defensive system. Numbing Collision and Redirect Strike provide shield-specific effects; retain as candidates. Suplex King is a class/feat candidate, not an approved mastery unlock.

## Other families

| Source/candidate | Approved reconciliation disposition |
|---|---|
| Push / Staggering Blow | One shared displacement trait; retain relative eligibility and actual equipment prerequisites. |
| Slow / Dizzying Strike | One shared movement impairment trait; proposed nonstacking baseline, exact duration/frequency pending. |
| Topple / Hammering Blow / Day Tripper | Shared Prone operation; retain distinct procedures only where equipment and trigger differences justify them. |
| Sap / Staggering Strike / Reeling Blow | Reuse temporary effect operations; different impairment scope is not redundancy. |
| Cleave / source Heavy Cleave | Keep additional attack and excess damage transfer distinct. |
| Graze | Retain equipment-dependent candidate; miss damage is not an extra attack. |
| Vex | Retain equipment-dependent candidate only where it fits actual weapon handling; otherwise class/feat. |
| Nick | Rogue candidate, not approved mastery unlock. |
| Flex | Candidate Versatile handling trait. |
| Ambidextrous / Multi-Weapon Fighting / Combination Strike | Reuse ordinary multiple-weapon procedure, if approved; retain distinct equipment-dependent improvements, not another base procedure. |
| Light / Versatile Swift Striker, Rapid Fire, Quick Shot, Flexible Attacker, Blitzer, Momentum Swing | Distinct conditional attack grants, not inherent in expanded Reactions or Extra Attack. Review class competition, equipment limits and chaining. |
| Hyper Focus / Focused Strike | Shared aim effect if retained; first evaluate whether ordinary aiming is desirable, then reserve distinct equipment-specific extension. |
| Lunging Strikes / Long Tether | Shared reach-extension trait with actual rigid/flexible equipment eligibility. |
| Shield Wall / Pike Wall | Shared formation effect with equipment-specific requirements. |
| Reinforcement / Bulwark | Shared mitigation operation; distinguish passive/limited mitigation from proposed Reaction Block. |
| Jink / Guard | Use Defensive Fighting and movement protection; retain only genuinely additional equipment-dependent benefits. |
| Cover | Avoid collision with ordinary physical cover terminology; candidate sustained shield-based ally defense, not ordinary cover replacement. |
| Colossal Strength | Reconcile relative equipment size rather than absolute Small/Tiny restriction. |
| Aerodynamic Ammunition / Tinkered, Tooled, Runed Artillery | Crafting/ammunition/magic dependencies; mastery may modify approved production/usage, not create parallel crafting. |
| Double Load / Twin Load | Reuse ammunition expenditure and attack-damage operations; distinct cost parameters, mutual compatibility review. |
| Speed Loader / Flexible Weaponry | Reuse reload and alternate attack-profile operations. |
| Steady Loader / Dead-Eye / Executioner / Very Heavy Striker / Uppercut Specialist / Bullseye | Reuse critical threshold and damage operations; review stacking with native critical escalation. |
| Dauntless / Weak Spot / Heavy Striker / Vicious Strikes | Reuse damage operations; preserve distinct triggers and damage-profile changes only where meaningful. |
| Direct Damage | Do not silently bypass temporary HP or concentration rules; review during damage/magic reconciliation. |
| Crushing Force | Review against relative size AC to avoid redundant or disproportionate advantage. |
| Concussive Blow | Reuse authored impairment effects; do not automatically import spell effect as weapon rule. |
| Shattered Steel | Blocked on object damage/durability. |
| Lightweight / Featherweight / Fighting Elegance / Nimble Duelist | Equipment/configuration-linked movement and defense candidates; review against existing Disengage and AC rules. |
| Welterweight / Trained, Expert, Master Pugilist / Tough Mother / Combination / Finisher | Review against unarmed profiles, class design and shared damage/mitigation operations; no generic unarmed progression alongside equipment training without approval. |
| Fortified Position / Pole Vaulter | Distinct equipment-linked movement control/assistance; retain candidates. |
| Disarming Strike / Fair Fighter / Wrap / Dual Maneuver / Crowd Control | Reuse Disarm, Grapple, Reposition; distinguish equipment-specific extensions from generic/class-only grants. |
| Get Over Here! | Retain flexible-weapon pull candidate using existing forced displacement. |
| Close-Quarters Combat / Distant Striker / Whirling Melee | Review actual ranged penalties, reach/range, hiding and equipment-specific mixed attack effects. |
| Weapon Focus | Defer to casting method reconciliation. |
| Shield Bash | Reuse shield attack profile and knockdown; candidate equipment-specific follow-up. |

## Superior Strikes

Battery Strike, Flurry, Hail of Ammunition, Hamstring, Piercing Shot, Reeling Blow, Shield Slam, Shockwave, Skewer, Sweeping Trip (source Trip), Whirling Strike are candidates, not approved unlocks. Reuse individual attack, area, temporary effect, displacement, Grapple and knockdown operations. They do not duplicate the Reaction framework simply by being active combat abilities. Weapon-level assignments, resource costs, martial DC, relative size and object interactions remain pending.

## Acceptance boundary

No new trait definitions or unlock schedules are authored here. Ordinary Reaction authorizations, remaining defensive and handling proposals, source technique variants and balance remain separate decisions. The owner approved these reconciliation dispositions on December 4, 2026. The next step is canonical reusable trait definitions and per-weapon unlock profiles, following weapon taxonomy reconciliation. Approval of a candidate's retention, consolidation or referral does not approve a new mechanical procedure, unlock level or Reaction authorization.
