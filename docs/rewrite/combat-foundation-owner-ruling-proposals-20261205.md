# Combined combat foundation — proposed owner rulings

**Historical, unapproved proposals only.** The current [decision register](combat-foundation-decision-register-20261205.md) and subsequent explicit owner rulings control. Do not reuse this document as an implementation authorization or a current outstanding-decision checklist. P01–P08 and C01–C06 have been reconciled; G03/G08 were resolved by subsequent explicit owner approval in the current decision register; the proposals below are historical and must not be implemented where inconsistent. G06/G07 are downstream work.

Status: **UNAPPROVED — review packet only.** December 5, 2026. PR #278, branch `feature/combat-foundation-resume-20261203`. Consolidates the twelve proposal groups discussed after the bounded implementation review. A request to continue the review is not approval of a gameplay ruling. No canonical rule, runtime, training grant, or consumer contract is changed by this document.

Baseline: `428becc832b9d00f9f777dd70b2305ceab6c5945`, all three workflows passed. See [decision register](combat-foundation-decision-register-20261205.md), [dependency register](combat-foundation-dependency-register-20261204.md), [owner contract](combat-execution-owner-contract-20261205.md), and [mastery audit](weapon-mastery-execution-audit-20261205.md). Existing approved rules prevail over any inconsistent proposal below. Source-specific exceptions must be verified rather than inferred. Neither resource experiment is selected.

## Review procedure

Approve, revise, reject, or defer by decision ID (or individual numbered subdecision). Approving a group approves only its explicit proposed rulings; items marked open are not approved by implication. Proposed deferrals preserve the existing fail-closed behavior. Implementation should follow dependency order, with exact source review, explicit approved examples, focused tests and full CI. Do not interpret approval of one group as approval of another.

| Priority | IDs | Purpose |
|---|---|---|
| 1 | C01, C02, C03, C04 | Shared attack, damage, and vitality foundation |
| 2 | C05, G01, G02 | Ranged delivery and attack-relative positioning |
| 3 | G03, G04, C06 | Attack entitlement, source profiles, and interrupted execution |
| 4 | P01–P06, P08, G08 | Physical procedures, movement, defensive timing, and equipment eligibility |
| Deferred/source-specific | P07, G05, G06, G07 | Qualifying constructions, individual abilities, material/crafting work |

## C01 — Natural and unarmed attack training

- C01a: Use the existing approved four-point BAB-based playtest formula for ordinary unarmed and natural weapon attacks. Ordinary unarmed attacks are inherently proficient; natural weapon qualification depends on explicit source definitions. Proficient contribution BAB; nonproficient BAB − PM. Unknown qualification remains unresolved.
- C01b: Preserve independent ability, damage, reach, anatomy and attack opportunity requirements. A natural weapon is not a manufactured item. No extra attack or mastery arises merely from anatomy.
- Open: deliberate migration of explicit older formulas such as Draconic Natural Weapons (Strength + Proficiency Bonus). Inventory the affected native sources; do not silently convert or mix BAB and PM. The basic unarmed damage profile and exceptional natural-source grants were not selected here.

## C02 — Critical damage composition

- C02a: Intrinsic base dice of the selected attack/effect receive the established max + one rolled set (single) or max + two sets (double). Static/ability modifiers apply once; supplemental/rider dice roll once unless specifically authorized otherwise. Preserve Concentrated Shot and Vicious Strike exclusions.
- Example: 2d6 + 4 + 1d6 supplemental: ordinary 3d6 + 4; single 12 + 2d6 + 4 + 1d6; double 12 + 4d6 + 4 + 1d6. A critical-only Vicious Strike die is added only on its eligible critical.
- C02b: Best applicable replacement critical threshold wins; duplicate thresholds do not accumulate. Explicit range extensions are distinct and apply only as authorized. Automatic critical is ordinarily single, not a manufactured natural 20 or eligibility for optional escalation.
- Preserve optional escalation, straight follow-up d20s, natural-face constraints and triple direct-zero consequence.
- Open: exact classification of each source's intrinsic versus supplemental dice (including spell scaling, Sneak Attack/Smite, and imported multipliers); precise interaction of multiple explicit extensions, lower bounds, and qualifying expanded-range hits. No blanket reclassification of existing effects.

## C03 — Damage mitigation, grouping and triggers

- C03a: Retain percentage modification, then applicable flat DR, nonnegative floor, temporary HP, ordinary HP. Round down after percentage modification and before DR; no universal minimum 1 damage.
- C03b: Preserve typed damage entries and originating hit/effect identity. Combine applicable entries for a reduction's authorized scope; do not apply one physical DR independently to each physical damage type. Example: 12 slashing − 3 DR = 9; 7 fire at 50% = 3; total 12.
- C03c: Hit = successful attack even if no damage; taking/dealing damage = positive post-mitigation damage before temporary HP; losing HP = positive ordinary HP loss; reducing to zero = actual positive-to-zero transition; killing = verified death. Ordinary concentration and damage-at-zero triggers use positive post-mitigation damage, including absorbed temporary HP, absent explicit exceptions.
- C03d: Independent applicable flat DR grants add; improvements such as Bulwark and Quick Parry replace their underlying magnitude rather than duplicate it. Independently authorized defensive reactions may compose if eligible.
- Open: percentage stacking, overlapping/nested mitigation groups, allocation of shared DR across unlike types where allocation affects further consequences, exact rounding aggregation within equivalent entries, concentration save formula/source-specific damage bases, and competing defensive grant order. Do not permit arbitrary splitting of equivalent damage to manipulate rounding.

## C04 — Health, defeat and direct-zero

- C04a: Massive damage kills when excess damage after temporary HP and ordinary HP equals or exceeds maximum HP. At 30 max, 10 current and no temp, 39 damage leaves dying; 40 kills. At zero, 30 qualifying damage kills. Preserve ordinary death-save rules otherwise.
- C04b: Same ordinary health lifecycle for player/monster and Standard/Complex unless explicit source policy changes it. DM may authorize immediate defeat/death for ordinary enemies instead of tracking dying; stable, dying, dead, exceptional survival and alternative vitality are distinct. Defeat is not automatically death.
- C04c: Eligible melee attack reducing target to zero may knock it unconscious and stabilize it without separate nonlethal damage pool. Other delivery requires explicit eligibility. Proposed preference: massive-damage instant death prevents ordinary knockout.
- C04d: Direct zero bypasses ordinary mitigation and temporary HP absorption; does not inherently remove the temporary grant, trigger damage effects, kill, or create failed saves. Example: 20 HP + 10 temp becomes 0 HP + 10 temp absent explicit effect. Apply ordinary zero-HP consequences and verify actual source defenses.
- C04e: Source-defined survival, transformation, phases and alternative vitality resolve at authored windows; no universal component spillover, negative HP or complex vitality.
- Open: specific precedence when survival/knockout/instant death compete; exact authorization and timing of DM immediate death. Death-save scope and already-zero direct-zero interactions must not be silently expanded.

## C05 / G01 / G02 — Ranged delivery and positioning

### C05

- C05a: Normal range no penalty; beyond normal within maximum range Disadvantage; beyond maximum range unavailable. Distant Striker modifies actual normal range.
- C05b: Ordinary ranged attack under immediate hostile melee threat has −2 attack penalty, once regardless of number of threats. Threatener must be aware and capable of threatening. Close-Quarters Combat removes this penalty only, not long-range Disadvantage. No automatic penalty for harmless adjacent creatures.
- Open: exact definition of qualifying ranged attack (weapon, thrown, spell) and threatening eligibility, including exceptional reach and ranged sources without a weapon-style range pair.

### G01

- G01a: Partial cover +2 AC, substantial cover +5 AC, total cover direct attack unavailable. Cover is attack-relative and applies to normal/Touch/Flat-Footed AC; applicable Reflex saves gain the same bonus where obstruction actually protects against the effect. No ordinary Fortitude/Will bonus.
- G01b: Combine geometry into degree of cover, not cumulative obstruction bonuses. Preserve existing +2 unwilling-rider cover and inaccessible mount-target rule.
- G01c: Concealment is distinct from cover: use actual perception, senses, targeting and existing roll modes rather than a second universal percentage miss-chance system.
- Open: exact geometry/cover classification and effect paths, interaction with existing mounted cover and source-specific total-cover exceptions, and explicit concealment/sensory circumstances.

### G02

- G02a: Universal ordinary flanking gives +2 eligible melee attack, not Advantage. Both participants must be capable of threatening the same target from opposing directions across its actual occupied footprint; no cumulative bonus for extra flankers.
- Open: exact geometric criteria and unusual footprints/reach, condition/perception eligibility, interaction with special defenses and source-specific flanking abilities.

## G03 / G04 — Multiple weapons and improvised weapons

### G03

- G03a: Ordinary attack opportunities may be distributed among any eligible actually held weapons; additional limbs or weapons do not inherently grant attacks.
- G03b: Proposed ordinary Multiple-Weapon Fighting capability: after eligible Attack Action weapon use, one Bonus Action attack with a different eligible simultaneously wielded weapon, once per turn. Normal BAB/training; omit positive ability damage modifier on this additional attack unless explicitly authorized (negative modifier retained). No universal primary/off-hand assignment.
- G03c: Existing resource policies govern cost. Specialized anatomy or features may grant additional attacks only explicitly. Ambidextrous/advanced fighting and Nick are possible authored improvements, not approved grants; Nick would relocate rather than duplicate an entitlement.
- Open: exact eligible weapon combinations (Light/Bulk, grip, shields, ranged configurations), timing of simultaneous holding, negative damage floor, and whether/how existing class features should extend it. Do not implement unrestricted additional attacks before these criteria are settled.

### G04

- G04a: Physically equivalent object can use the corresponding weapon attack profile and training if verified. It does not automatically inherit all properties/mastery capabilities.
- G04b: Fallback ordinary handheld improvised profile: 1d4, actual damage type, Strength default, actual reach, 20/60 feet if eligible for improvised throwing, nonproficient unless explicitly qualified, no automatic mastery.
- G04c: Exceptional objects use verified actual profiles; applicable durability and material rules remain separate.
- Open: exact equivalence/throwing eligibility, Size/Bulk and breakage, unusual item profiles. No permanent catalog entry needed for every object.

## C06 — Interrupted activities

- C06a: Uncommitted resources remain available; committed costs and completed consequences remain unless an explicit rule reverses them. Opening a window does not universally spend resources. Continue/Modify/Delay/Fail/Cancel remain distinct; canceled attempt is not a miss.
- C06b: Parent may close once every constituent has actual terminal or authorized nonexecution disposition. Preserve earlier hits/misses, damage, costs and receipts. Unused ordinary Attack Action opportunities remain available within original turn/sequence; technique/full-turn/source-specific opportunities do not convert to ordinary slots.
- C06c: Released ammunition, actual completed movement, committed attack opportunities and paid held-spell costs remain spent. Cancel invalid remaining Whirlwind/Flurry constituents; no new target or refund by implication. Uncommitted casting costs remain available subject to the actual casting procedure.
- C06d: Proposed new Charge timing: −2 AC exposure begins when actual charging movement begins, including interrupted approach, not only on completion.
- C06e: Authorized delayed continuation retains original costs, completed constituents, remaining scoped permissions and expiry; no repeated payment/refresh or automatic cross-turn continuation. Preserve DM reaction ordering except explicit source priority.
- Open: source-specific dispositions, exact commitment points, cancellation versus partial-completion parent outcome vocabulary, and special casting interruption rules. A proposed general default does not override authored refunds.

## P01 / P02 — Physical contests

### P01

- P01a: Trip requires strict greater opposed total; ties preserve existing state. No automatic counter-trip. Preserve Touch contact, cost, existing modifiers and condition provenance.
- P01b: Confirm Reposition ordinary limit of one category larger, as for Trip/Shove/Bull Rush/Drag; explicit scoped exceptions allowed. Preserve Overrun's absence of universal size cap and Tumble meeting DC. Do not change existing Grapple tie rules.

### P02

- P02a: Disarm ties favor existing holder. Proposed critical comparison uses ordered outcome classes (critical failure, ordinary, critical success); higher class prevails; both ordinary or both critical success compare totals; both critical failures preserve possession. Apply only within applicable critical scope; no damage escalation or direct-zero effect on possession. The ordered comparison makes the previously unlisted success-versus-failure case explicit for review, not approved.
- P02b: Preserve historical attacker roll for Disarming Strike; no repeated payment or roll. Critical damaging hit may affect the comparison only under the applicable approved scope.
- P02c: Successful Disarm releases the affected grip; tether/other attachment survives unless separately removed. Integrated/natural weapons ineligible; secured shield or attachment requires actual mechanism. Actual custody and landing remain verified.
- Open: exact interaction with expanded critical range, automatic critical, optional table escalation, securing procedures and critical-scope policy.

## P03 — Grapple, Pin, Throw and simultaneous holds

- P03a: One directional hold per actual establishment and physical means; ordinary holds permit ordinary Pin/Throw, weapon/anatomical holds only when explicitly qualified. No inherent Skewer maintenance/escape/release damage.
- P03b: Ordinary escape from a pinned hold removes Pin first, then underlying Grapple via its own attempt; explicit exception can remove both. Automatic underlying hold break removes linked Pin.
- P03c: Independent simultaneous holds and condition sources; ordinary condition effects do not multiply merely by count; attack-relative effects use relevant relationships. Additional available limbs can establish additional holds with normal costs.
- P03d: When moving several held creatures, double ordinary movement cost once if any held creature requires it; respect every incoming/outgoing hold, no automatic dragging of unrelated holders. Forced displacement breaks only verified reach exits; actual lift/carry uses existing load system.
- P03e: Reevaluate actual limb/weapon/grip, incapacity, reach and applicable size eligibility on change; invalid dependency breaks only relevant hold, no automatic renewed contest.
- P03f: Pin speech/casting effects follow actual existing conditions and occupied anatomy; no universal prohibition of speech/all magic merely from Pin. Required component physically unavailable prevents relevant casting; specialized restrictions require explicit source.
- Open: verify existing Pinned condition text before changing speech/casting, exact multi-holder geometry and coupled movement, source-specific weapon Pin/Throw and Size change exceptions. Retain gated cases until resolved.

## P04 / P05 — Jumping and movement

### P04

- P04a: Preserve existing automatic/exceptional formulas and run-up. Keep exact fractional standing distances/heights rather than round to integer.
- P04b: Failed exceptional jump reaches the greater of automatic distance or distance justified by actual check total, capped at attempted distance and actual clearance/available movement. Invert existing DC: long running total, long standing total/2, high running total/4, high standing total/8. Spend actual travel; subsequent uncontrolled fall separate. Formula inversion for fractional distances is an explicit proposed clarification, not an approved rule.
- P04c: Safe ordinary landing requires no save; shortfall over ground lands at actual position; shortfall over gap initiates fall. Reflex may catch accessible ledge or address unstable landing when physically possible. No automatic damage/Prone for failed Jump alone.
- P04d: Pole Vaulter +5 feet to long jump distance only, including standing; no vertical bonus and no additional movement allowance. Example Strength 16: running 16→21, standing 8→13, high 6/3 unchanged.
- Open: exceptional DC interaction with Pole Vaulter (bonus to achieved distance versus attempted/check requirement), general falling damage and thresholds, exact landing/ledge DCs, fractional check/geometry treatment and interruption.

### P05

- P05a: Apply flat Speed reduction before percentage reduction, floor zero; strongest Slow and nonmultiplying Hamstring retained. 30 − 10 = 20, then half = 10.
- P05b: Independent movement expenditure surcharges add rather than multiply: ordinary 1 ft per foot, applicable difficult terrain +1, Squeeze +1, Grapple transport +1. Distinguish Speed, eligibility, allowance and expenditure. 30 ft allowance at 3 ft/ft travels 10 ft.
- P05c: Preserve approved Emphasis cancellation and defer other grant combinations until actual sources require a ruling.
- Open: broader percentage Speed stacking, duplicate terrain sources, mixed modes, fractional costs and exact interaction with other source-specific multipliers.

## P06 — Disengage and Partial Defense

- P06a: Preserve ordinary Disengage protection. For extended movement-Reaction protection when future end position is unknown, provisionally evaluate per reactor against actual start and current intention to end outside reach; reevaluate changes. No mandatory whole path or retroactive suppressed Reactions. DM adjudicates deliberate misuse in playtest. This is a proposed change to how the already approved start/end rule is received live, not proof that actual end eligibility has occurred.
- P06b: Partial Defense must precede any attack during the actor's current logical turn, not only the selected Attack Action's first attack. Earlier off-turn attack does not bar activation. Existing −4/+2 and expiry remain. Total Defense unchanged.
- Open: exact live disposition when voluntary change invalidates prior protection, evidence of intention, and unusual simultaneous movement.

## P07 / P08 — Conditional mastery eligibility

- P07: Leave Steady Loader conditional until an actual authored reload construction supports one-handed exception. Operating one-handed does not establish reloading one-handed. Do not change hand crossbow configuration merely to activate trait. No core implementation blocker.
- P08: Proposed Long Tether eligibility: actual selected weapon attack or weapon-mediated physical interaction (Trip already supported, Wrap, Skewer, Disarm, Sunder if source qualifies). Not ordinary unarmed Grapple/Shove, persistent threatening reach, or automatically Pin/Throw from established hold. Temporary establishment reach does not create persistent hold reach. Open: exact source eligibility and whether resulting hold survives scoped extension. Do not grant blanket eligibility.

## G05–G08 — Deferred capabilities and object/equipment boundaries

- G05: Retain shared Reaction framework; no generic grant. Reactive Trip/Grapple/Disarm, counterattack and protective movement are individual source-specific capabilities, not ordinary permissions.
- G06: Retain approved Dirty Trick family; defer individual Distract, Obscure Vision, Entangle, Hamper, Disrupt until actual class/equipment authoring. Each defines prerequisite, cost, resistance, condition/effect, duration and removal. No universal selectable condition maneuver.
- G07a: Proposed object integrity foundation: object AC, structural HP, material hardness as existing flat DR, typed resistance/vulnerability, functional/broken/destroyed states and repair. Functional means ordinary usable; Broken means ordinary function unavailable; Destroyed requires reconstruction rather than ordinary repair. No universal percentage threshold or material values selected. Develop alongside crafting/equipment. Component procedure remains explicitly authored and does not automatically use object durability or creature HP.
- G07 open: object AC/HP/hardness values, thresholds, repair/reconstruction costs, material/quality interaction, biological and construct component outcomes. Defer actual implementation until cross-system design reviewed.
- G08: Proposed passive shield AC remains available while nonproficient; normal equipment restrictions apply; intrinsic Block and mastery require existing training; Shield Bash uses BAB − PM if untrained. Add flat −2 to other attacks while actively wielding a nonproficient shield, not a second PM subtraction; no universal spellcasting ban. Clarification needed whether penalty also applies to bash, multiple untrained shields, active wielding versus merely holding, and spell/other attack eligibility. Do not alter shield AC/Speed or duplicate bash penalty by inference.

## Implementation acceptance and closure

No decision above is implemented by this packet. Current in-process coverage is bounded, not production acceptance. Existing historical validation, receipts, ownership and both experiment policies remain intact. Deferred capabilities need not block all class or bestiary authoring. Current full scheduler-driven and persistent cross-owner acceptance remain outstanding; consumer changes require separate authorization. The PR remains draft until the actual review/acceptance decision. Do not merge to main without explicit approval.

Owner review response can reference individual IDs, for example: "C01a/b approved; C02a approved, C02b revise; defer P07." Open items are not implicitly settled by approving a neighboring proposal.
