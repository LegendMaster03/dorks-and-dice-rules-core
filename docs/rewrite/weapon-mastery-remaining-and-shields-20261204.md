# Remaining mastery and shield mechanics

Status: owner-approved initial precision, operational, destructive and shield mechanics, December 4, 2026. Foundational and advanced mastery definitions are approved separately. Individual progression assignments and unresolved dependencies remain pending. No independent training track, second trait registry or new general resource pool.

## Precision

| Trait | Proposed effect |
| --- | --- |
| Focused Strike | Bonus Action; Advantage on next eligible attack with the weapon before current turn ends. |
| Deadeye | Once per own-turn refresh interval, declare one eligible attack at critical range 19–20 before rolling. Does not reduce a better existing threshold or cumulatively stack duplicate grants. Other critical-range feature composition remains with shared critical system. |
| Distant Striker | Increase normal ranged distance by 50%, capped at authored maximum range; maximum range unchanged. |
| Weak Spot | Optional hit rider, ignore up to 3 points of applicable flat DR on the triggering attack. Declare after hit but before mitigation; damage immunity and percent modifiers remain. Requires a valid hit and damage profile, not prior final HP loss. |
| Vicious Strike | On a qualifying critical hit, add one rolled die of the base weapon die size (e.g. d6 for 2d6), once per attack, as supplemental damage. Do not include in maximized/escalated base dice. Complete supplemental critical settlement depends on shared damage procedure. No triple-critical damage inferred. |

## Operational and mobile mastery

| Trait | Proposed effect |
| --- | --- |
| Quick Draw | Once per own-turn refresh interval, draw accessible eligible weapon without spending ordinary Object Interaction, retaining timing and physical eligibility. |
| Rapid Reload | Eligible authored Action-cost reload instead costs Object Interaction, retaining resource and operating requirements. |
| Steady Loader | Eligible one-handed weapon reload no longer requires a second free hand where construction supports authored exception. |
| Close-Quarters Combat | Remove applicable ordinary close-range ranged attack penalty with weapon; depends on final ordinary range penalty. |
| Flexible Weaponry | Once per own-turn refresh interval, integrate an otherwise interaction-cost change between eligible configurations into an attack. Do not introduce a cost for otherwise free changes. |
| Nimble Duelist | While using eligible relatively Light weapon and no shield, +1 dodge AC during Partial Defense. Existing posture restrictions and suppression apply. |

Rapid Reload and Speed Loader modify ordinary baseline replenishment; do not chain to turn Action-cost reload into integrated reload. No increase in ordinary attack capacity or extra Reaction. Generic additional-attack candidates that duplicate Flurry/Battery/Hail remain consolidated rather than separately granted; multiple-weapon extensions wait for ordinary multiple-weapon procedure. No general Quick Draw entitlement for other equipment.

## Destructive mastery

| Trait | Proposed effect |
| --- | --- |
| Heavy Cleave | On eligible melee attack reducing original target to zero through ordinary HP damage, optionally transfer excess damage to one distinct adjacent eligible target within actual reach. Require separate verified attack roll against recipient and normal target mitigation. Use original resolved excess HP damage as incoming cap; no new base/rider dice, critical escalation or recursive transfer. Reuse existing excess damage fact and do not turn reduce-to-zero critical consequence into damage. |
| Shattered Steel | During eligible Sunder, increase base weapon damage dice by one ordinary base die of the same size. Object-specific resolution/durability remains pending. Apply approved Impact and mitigation once; do not auto-destroy object. |
| Concussive Blow | On damaging bludgeoning hit, optional rider imposing Disadvantage on next Strength or Dexterity ability check before wielder's next start. Does not apply to saves or all attacks; reuse verified scoped roll-mode effect. |

Heavy Cleave is distinct from ordinary Cleave and subject to foundational per-rider usage rules. Shattered Steel requires an object receiver, not creature health. Weak Spot and Heavy Cleave do not bypass ordinary mitigation beyond their expressly specified effect.

## Shield baseline

Shields use approved one-arm/hand policy for Light through Heavy handling; Excessive is unusable. Standard Medium base Bulk values unchanged.

| Shield | Bulk | Shield AC contribution | Speed adjustment | Bash damage |
| --- | ---: | ---: | ---: | --- |
| Buckler | -1 | +1 | 0 | 1d4 B |
| Light Shield | 0 | +2 | 0 | 1d4 B |
| Heavy Shield | +1 | +3 | -5 ft | 1d6 B |
| Tower Shield | +1 | +4 | -10 ft | 1d6 B |

Use existing shield AC component and applicable defense profile (not Touch AC). Only highest active ordinary shield bonus; do not add multiple shield bonuses by default. Speed adjustments apply while equipped, floor zero; no additional attack penalty proposed. One equipped shield occupies its required arm/hand; no generic permission to use it for other equipment. Don/doff ordinarily Action per existing action economy. Ordinary bash is an explicitly authored melee attack profile using Strength; does not automatically grant a bonus attack or Prone. Shield training uses same numerical system; exact untrained defensive consequence and shield attack qualification adaptation remain pending. Independent nonshield defenses compose normally. Existing Light Shield inventory reference equipment.shield.shield supplies 6 lb source fact only; other weights need authoring.

Approved initial ordinary Block design (shared combat coordination required): a proficient user of an equipped shield may spend Reaction after an eligible physical weapon hit but before damage settlement, reduce incoming damage by 1d6 + shield AC bonus using shared flat mitigation. No extra reaction. Apply once to event's applicable physical damage, not every packet. Does not change hit to miss or cancel independent consequences; no universal magic defense. General Combat has not finalized Block/Interpose/Protection/Interception, so coordinate this as shield-specific proposal and do not replace its rules.

| Shield mastery | Proposed effect |
| --- | --- |
| Bulwark | Improve ordinary Block from 1d6 to 1d10, plus shield AC bonus; same Reaction. |
| Interpose | Spend Reaction when adjacent ally is hit by eligible physical weapon attack within shield-interposition geometry; use Block reduction for ally rather than self, no automatic transfer of entire attack. |
| Shield Wall | While adjacent to similarly equipped, willing ally with this trait, +1 shield AC against applicable attacks; no stacking per adjacent ally. |
| Numbing Collision | On successful damaging shield bash, apply approved Sap effect as optional rider; do not create duplicate canonical effect. Grant Sap under shield-specific scope rather than separate trait. |
| Redirect Strike | When own Block reduces eligible melee weapon damage to zero, use ordinary Reposition contest to move the attacker up to 5 ft if within applicable reach; no additional damage or paid attack. |
| Shield Slam | Already approved advanced procedure; use shield attack and displacement contest plus Prone. |

Initial shield progression examples: Buckler (Quick Parry-equivalent is not granted without Parry; instead Nimble Duelist is not applicable with shield, use Sap/Redirect Strike/Interpose candidates); Light Shield (Sap, Interpose, Shield Slam); Heavy Shield (Bulwark, Push, Shield Slam); Tower Shield (Bulwark, Interpose, Shield Wall). Exact ranks and assignment scope remain pending. Shield-specific defense/mitigation needs shared owner review, including nonproficiency, AC suppression, projectile eligibility, grouped damage, reaction timing and whether an ordinary attack with shield uses shield training.

## Reconciliation and deferred scope

Retain canonical shared effects where old labels are redundant (Numbing Collision = shield-scoped Sap; Reinforcement = Block improvement; Focused Strike = aim improvement; Lunging Strikes = reach extension if actual weapon eligible). Do not create duplicate effects just for distinct source names. Precision and DR traits replace redundant critical-threshold or weak-spot variants only when effect equivalent. Unarmed training, spell-focus usage, magical/ammunition crafting grants, exact double-load effects, multiple-weapon procedures, generic defensive reactions, and object durability are not resolved here. They remain separate dependencies, not automatic grants. Specific additional attack grants with mechanically distinct triggers can be evaluated during individual progression design. No independent martial level or resource pool.

General Combat branch f44c59c86f58699311ac11bb49a05f9010a62bfe inspected; defensive-fighting and shield AC components exist; Block, Interpose and other defense procedures remain pending. No runtime, combat-owner files or tests changed. Full test execution remains unverified.
