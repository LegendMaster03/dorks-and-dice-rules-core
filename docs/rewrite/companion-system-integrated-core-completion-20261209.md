# Companion System — integrated implementation and acceptance report

Date: 2026-12-09. Scope: original Workstream D assignment, not only the latest increment.

## Disposition

**Completion criteria are not fully met. Retain the development branch; do not merge or deploy.** The integrated Rules Core has exercised concrete recipient-aware progression, relationship/lifecycle receiving, payment and permission settlement, existing initiative boundaries, and representative cooperative mechanical execution. These are tested owner-receivable candidates, not proof of durable consumer acceptance. The remaining blockers and implementation gaps below must not be converted into implicit mechanical rulings or hidden behind a test authority. Pact of the Chain and other excluded class paths are unchanged.

## D1 — exact integration and ancestry

Repository: `LegendMaster03/dorks-and-dice-rules-core`.
Development branch: `feature/companion-integrated-core-20261209`.
Unchanged integration target: `feature/companion-system-20261209`, baseline `6582f19812c2da5a114e8e376a1fa62a37aaa3b0`.

| Workstream | Pinned revision incorporated |
|---|---|
| A — shared creature mechanics | `62c90e33c5f8ed9d5e6fd35c9dc3317c4212cb20` |
| B — feature acquisition and grants | `1d642dbc1601d727dd0fd3ca34685aeab3f2e72c` |
| C — core Companion System | `5bfc98de67e3464e8bb9ec993c45eb234c94ee35` |

Named candidate branch heads matched those revisions when initially verified. All three descend from the integration baseline. Their 25 changed paths were disjoint. The actual ancestry-preserving merge `4e95f3737afcccf189cec082b57db0ac534416f0` uses baseline as first parent and A, B, C as additional parents. No textual conflicts, unverified substitute revisions, or cherry-pick substitution. The final code revision is `5202f0062cbb20469c34dee7128e2c882424eec7`. Its comparison is 66 commits ahead of baseline, zero behind, 41 changed paths (including this report). The prior A/B/C ancestry was checked again at the preceding code revision `865330ef082d091fd2366ce965497fce4ac92eb2`, all zero behind; the final code revision is its test-placement correction child. This report is a separate documentation-only commit; its own SHA is not embedded recursively.

## D2–D8 — integrated contracts and implementation

| Area | Supported and implemented | Remaining boundary |
|---|---|---|
| D2 effective creature | Ordinary occurrence-keyed projection, shared character/creature arithmetic and fixed skill composition, independent native health/HD/movement/type/CR, typed grant input, natural attack accuracy and verified existing combat roll | Actual native BAB/PM, defense, save, damage and trait conversions not established for Owl/Wolf; actual owner-backed complete creature capability/condition/equipment inputs |
| D3 acquisition and grants | Exact earned decisions in existing class planner, automatic multiclass histories, real elected Bard specialization milestone receipts, owner-scoped independent personal benefits, peer eligibility and explicit per-grant recipient selection, typed statistical/training/health/defense/movement/resource/spell adapters and relationship capabilities | Mixed automatic/specialized elective track coverage; all-purpose legacy capability adapters; source-specific permanent/learned/temporary materialization; actual production grant routing; elective receipt through relationship execution tested in separate stages |
| D4 relationships | Canonical invocation access and peer eligibility; one default shared maintained/deployed/directed capacity, explicit additional limits; maintained roster, ordinary lifecycle and attachment receiving; explicit recipient choices, no arbitrary redistribution | Existing owner loads authoritative complete roster and acquisitions/capacity, including source-specific recipient redistributions; multi-slot attachment/advancement/command paths not generalized |
| D5 lifecycle | Bond, acquire, dismiss, return, deploy, withdraw, release, bounded living recover/restore, independent replacement; same individual's additive entitlement receipt after ordinary advancement and attachment; complete other-individual read dependencies for targeted multi-roster lifecycle | Entitlement decrease/loss, zero-HP/revival and ephemeral manifestation require explicit existing-owner procedures; actual durable atomic receiving |
| D6 commands | Explicit issuance payment, consumption and recurring costs, separate companion activity payment, fresh event receipts and revocation; Standard/Block shared controller mapping, existing logical turn-boundary receiver, independent actor budget, turn-limited expiry | Authoritative scheduler state and actual event/cost/condition/effect receiving through existing consumers; unimplemented special source-cost procedures, additional-slot command routing |
| D7 cooperation | Delegated Skill and shared Perception use existing timed ability check; natural attack uses verified projected progression, actual timed combat roll; at-will magic completion uses existing casting lifecycle and source-pinned magic effect receiver | Actual delivered observation/communication, attack damage/mitigation and magical effect settlement at existing owners; other source-specific cooperation families, tiered spell/provider payment arrangements |
| D8 consolidation | Common arithmetic, native training, health, resource, combat, check, spell access, casting, effect, and initiative contracts; common recipient and cooperative permission binding | Actual production adapters must preserve these boundaries; no proof of future consumer implementations |

### File and contract map

All A/B/C original completion reports remain in the branch. Relevant changed implementation paths (under `src/RulesCore.Mechanics/` unless otherwise noted):

- `NativeCreatureProjector.cs`, `NativeEffectiveCreature.cs`, `NativeCharacterProjector.cs`, `NativeMechanicsContracts.cs`: source definition distinct from individual occurrence; shared NativeStatisticArithmetic, NativeHitDieEntitlements and fixed Skill occurrence/overlap arithmetic; typed permanent/applicable/equipment/temporary layers from actual owners; unknown characteristic is unsupported, not zero; exact catalog/occurrence binding. Derived, additive and minimum contributions use shared arithmetic; conflicting replacements remain unresolved. Personal grants compose with existing character logic, not another projector.
- `NativeHealthResolution.cs`, `NativeResourceResolution.cs`: shared additive entitlement settlement over existing balances. Current HP, temporary HP, mortality, spent dice and current resource balances are retained. New pools require explicitly supplied, authorized initial balances. Refuse reductions, removed pools, or changed recovery terms without existing approved receiving procedure. Fixed aggregate native HP baselines validate die count, faces and base total instead of fabricating recorded rolls.
- `../RulesCore.Host/NativeClassDecisionPlanner.cs`, `NativeBardCharacterBinding.cs`, `NativeRecipientFeatureGrants.cs`: existing class-level decision receipt mechanism extended to exact acquisition identities, restores automatic multiple-class tracks and existing Bard elective specialization, rejects missing/forged/stale or premature choices. Candidate advancement does not confer new benefits; prior committed benefits retained during prospective advancement. Identity includes feature, class track, earned level and decision occurrence. Source-specific selectors, recipient role, executor, provider, persistence, repeatability, typed parameters and provenance are separate. No primary invocation, creature class progression, levels, XP or independent choice system.
- `NativeCompanionRecipientBinding.cs`, `NativeCompanionRelationships.cs`: read canonical definitions for exact owner/revision/class occurrence, bind actual roster and acquisition-scoped invocations. Nonrepeatable equivalent benefits deduplicate without losing granting sources. Distinct repeatable occurrences remain distinct. Unbound and ineligible grants retain acquisition evidence; replacement re-evaluates. When a grant changes the eligibility criterion itself, refuse unresolved precedence rather than treating pre- or post-grant eligibility as a new rule. Multi-slot roster requires exact individual snapshots and explicit per-grant selection.
- `NativeCompanionLifecycle.cs`, `NativeCompanionLifecycleReceiving.cs`: compose relationship candidate and ordinary health/resource candidates with exact individual state, independent successor, read revisions, receipt claims and final atomic receiving gate. Advancement and additional-source attachment use common additive settlement. For explicit multiple slots, the targeted lifecycle path now consumes the complete prior/proposed roster, prior/next grant selections and exact other-individual revisions. It refuses redistribution that changes another individual's applicable grants/values or health/resource entitlements rather than losing or duplicating them; that case needs its own multi-recipient receiving. Dismissal retains maintained slot and current health/resources. Departure/replacement is blocked when unreceived old entitlement loss would leave stale state. Living recovery uses existing health procedure; actual recovery from zero must use its condition/magic settlement.
- `NativeCompanionPermissions.cs`, `NativeCompanionCommandExecution.cs`, `NativeCompanionInitiativeReceiving.cs`: access does not grant innate ability or permission to use it; ordinary autonomy query distinguishes movement/behavior/communication/self-preservation from offensive use. Explicit command procedure, allowed payments, target, window, cost and recurring cost receipts; ordinary existing activity/event planner for both actors. Each actor has separate budget, action and event revisions. Shared initiative uses actual scheduler ControllerId, effective initiative, active block, actor turns, schedule revision; Standard singleton, Block shared active member roster, existing NativeCombatBoundaryExecution. Turn-bound permission expires at actual companion logical end boundary. No scheduler recreation, extra turn/refresh or implicit emergency attack.
- `NativeCompanionCooperativeSkillExecution.cs`, `NativeCompanionCooperativeAttackExecution.cs`, `NativeCompanionCooperativeMagicExecution.cs`: shared canonical binding and exact previously paid ordinary activity. No additional payment or skill bonus. Direct capability and relationship-granted capability route; Skill total from actual creature, shared Perception check bounded to native Perception; verify actual reporting/sensory evidence through owner. Coordinated natural accuracy and context use the existing NativeCombatTimedRoll and NativeVerifiedCombatAttack. Magic verifies canonical earned recipient spell, caster/individual/target/method, retained action claim, actual ability modifier and owner-approved scaling, existing NativeCastingLifecycle, source-pinned NativeMagicEffectResolution and event checkpoint. Bounded to ordinary at-will completion with one target, not a free leveled spell or universal caster-level formula. Effect delivery/mitigation and health/condition/material/maintenance consequences remain with existing atomic owner receiving gate.
- `NativeVerifiedCombatAttack.cs`: explicit owner-projected BAB/proficiency basis as an alternative to experimental point arithmetic, independently verified by existing attack authority. Raw preview refuses this authority-dependent input. The same ResolveProjectedProgression and existing roll, defense, condition and positional mechanics execute the natural attack. No new combat formula.
- Tests: `tests/RulesCore.Host.Tests/NativeClassDecisionPlannerTests.cs`; `tests/RulesCore.Mechanics.Tests/NativeEffectiveCreatureTests.cs`, `NativeRecipientFeatureGrantsTests.cs`, `NativeCompanionRelationshipsTests.cs`, `NativeCompanionLifecycleTests.cs`, `NativeCompanionPermissionsTests.cs`, `NativeCompanionCommandExecutionTests.cs`; Python source mirror and native regressions, existing selected shared advancement/NPC and complete unrelated regression suites.
- Workflow: `.github/workflows/companion-integrated-core-validation.yml` (read-only contents, push on assigned branch and manual dispatch; no deployment). Previous workstream-specific validation retained and not counted as integrated evidence.

### Recipient-aware typed application

Supported grant declarations use existing grant occurrence contracts. Implemented bounded adapters include ability addition, minimum and derived replacement; Skill proficiency/modifier and Competency ranks; maximum HP addition, explicitly authored Hit Die pool/fixed base gain, typed defense contribution, explicit movement replacement, distinct resource entitlement with declared maximum/recovery, exact native spell access with method and casting ability, and explicit relationship capability with executor/provider roles. Existing spell/resource routes are not replaced by arbitrary slot grants. Duplicate resource identities and competing defense/movement/ability replacements are withheld unless the actual owner has an approved composition rule. Relationship-dependent effects apply only to applicable actual recipients. Learned, creature-permanent and temporary grants requiring actual individual state owner remain gated; do not reapply or copy them on replacement. Existing independently persisted personal layers remain on their individual.

### Representative real content and test features

Owl and Wolf are ordinary native Bestiary records with no companion-specific profile. `data/rulesets/first-party-001/native/bestiary/owl.json` and `wolf.json` preserve selected historical source definitions and separately normalize type (beast), size, CR (0 / 1/4), ability scores, movement, senses, and native Hit Die/HP baseline. Owl 1d4, fixed aggregate base HP 2, Constitution -1, maximum 1. Wolf 2d8, fixed aggregate base HP 9, Constitution +1, maximum 11. Approved Constitution-per-die arithmetic preserves the selected totals without invented individual rolls, automatic companion scaling or a new Bestiary progression formula. No executable ordinary resource pool declared for these bounded profiles; unresolved trait effects are not inferred. Real records exercise eligibility, HP, independent occurrence, bond/dismiss/return and explicit capacity using a bounded synthetic access feature. Attack progression, damage, saves, defense, inherited traits and other capability data remain explicitly unresolved pending approved native conversion. Synthetic creature profiles with explicit combat inputs exercise actual shared combat mechanics separately. The coordinated Fire Bolt fixture uses the exact selected source spell, explicit test-authorized scaling basis and source-pinned existing effect candidate; it is not an approved universal creature scaling rule or production spell-effect authority.

The promotion ledger names the authorized native normalization; Python mirror tests assert exact promoted profile content and HP formula preservation, then assert original selected definition equality for every other source field. No preserved working evidence is edited. Workstream A's three source-mirror failures are corrected narrowly. No unrelated published class path or temporary Pact of the Chain feature was redesigned or activated.

### Architectural duplication audit

No parallel creature statistical engine, class advancement system, companion level/XP, companion combat/health/magic/movement/skill/resource formula, second scheduler, independent persistence authority/database, new authentication handshake, or general scripting engine was added. Each receiving planner is a bounded composition over existing owners and typed operation/receipt contracts; the actual owner, not the planner, authenticates state and commits. No test authority is registered for production. The additional owner verification interfaces are in-process existing-system extension points, not service-authentication protocols or independent authorities. This audit covers code on this branch only; actual receiving consumer implementations remain unproven.

## D9 — integrated acceptance matrix

K = kernel/permission only; I = bounded integrated mechanical or receiving-candidate test; R = repository regression; P = partial evidence; N = not demonstrated. **None of these statuses means durable consumer acceptance.** See final validation below. 

| # | Required case | Evidence / status |
|---|---|---|
| 1 | Ordinary native creature without companion metadata | I: exact native Owl/Wolf projection, health and lifecycle; complete native attack/defense/save/trait conversion still P |
| 2 | Independent same-definition occurrences | I: distinct occurrence, HP/dice, second native individual, replacement and independent resource evidence |
| 3 | Grants affect correct individual | I: per-grant multi-roster selection and rejected missing/wrong selections |
| 4 | Derived statistics update | I: common ability, HP/HD, defense, movement and training arithmetic |
| 5 | Combat, health, resource consumers | I: ordinary health/resource receiving, timed attack, spell effect and check; full executable native combatant/durable settlement still P |
| 6 | Unknown characteristics unresolved | I: real native projection/eligibility and incomplete combat coverage |
| 7 | Automatic progression grants companion ability | I: actual automatic receipt restoration and existing individual advancement receiving with typed grants |
| 8 | Elective relationship capability | P: actual Bard specialization/milestone acquisition and separately verified relationship capability Skill execution; continuous elective-to-execution proof remains missing |
| 9 | Multiple recipients | I: character and companion stats/training/resource/spell access plus relationship capability, explicit executor/provider; additional combinations remain gated |
| 10 | Earn before acquisition | I: unbound earned receipts |
| 11 | Later acquisition applies grants | I: actual bond receiving applies eligible explicit entitlements without refilling prior state |
| 12 | Multiple peer classes | I: automatic multiclass receipt restoration and peer invocation composition; mixed specialized acquisition remains partial |
| 13 | Ineligible grants retained | I: retained ineligible/unknown; eligibility feedback explicitly unresolved |
| 14 | Repeatable/nonrepeatable composition | I: exact provenance, numerical/training/HP/HD and spell access; conflicts refused |
| 15 | Ordinary progression | R: existing full .NET suites and receipt fixtures |
| 16 | Acquisition requires entitlement | I: owner-verified canonical access and native/synthetic bond receiving |
| 17 | Reject unauthorized second companion | I: ordinary capacity and second-bond rejection |
| 18 | Explicit capacity increase | I: complete roster receiving of explicit second maintained slot, one deployed; separate selections in projection |
| 19 | Dismissal retains bonded slot | I: real and synthetic dismissal/return and roster checks |
| 20 | Return preserves identity and state | I: exact native and synthetic individual, HP/dice/resources |
| 21 | Restoration versus replacement | P: bounded living recovery and distinct replacement; zero-HP/revival and loss settlement remain gated |
| 22 | Replacement advancement; no unrelated state transfer | I: independent successor, rebound eligible entitlement, refusal of unreceived departing entitlement loss |
| 23 | Compatible invocation attachment | I: exact peer attachment candidate and additive state receiving; no identity change or balance refill |
| 24 | Innate ability is not permission | K/I: permissions separate from ordinary ability and paid command receiving |
| 25 | Ordinary autonomy | K: explicit ordinary autonomous categories, offensive actions require grant; no actual autonomous movement/communication receiving proof |
| 26 | Owner command payment | I: existing owner activity payment, verified cost receipt |
| 27 | Companion execution expenditure | I: independent ordinary activity payment and consumption |
| 28 | Unauthorized/expired/consumed/replayed rejected | I: issuance/use/scheduler expiry, exact scope, fresh claims and refusal |
| 29 | Recurring costs | I: continuing permission requires new ordinary owner cost and valid budget |
| 30 | Standard Initiative | I: existing logical boundary receiving, singleton active actor, common effective initiative/controller, independent budgets; actual consumer scheduler not durably connected |
| 31 | Block Initiative | I: existing logical boundary receiving, active interleaved actors and independent resources; actual consumer scheduler not durably connected |
| 32 | Cooperative execution | I: delegated Skill, shared Perception, coordinated natural attack roll, existing at-will casting and source-pinned magical effect; actual downstream damage/health and communication delivery not demonstrated |
| 33 | Stale/rejected operation atomicity | I: late refusal, stale scope and replay return no partial candidate; no durable multi-owner transaction |
| 34 | Warlock/Bard and unrelated progression | R: existing full suites |
| 35 | Character/combat regression | R: existing full suites |
| 36 | Source preservation | R: exact added normalization and remaining source equality |
| 37 | Catalog and promotion ledger | R: strict audit, ruleset split and Python suites |
| 38 | No parallel engine | Code review and integrated regression; no parallel systems introduced |

## D10 — unresolved rulings

Recommendations are proposals, not adopted defaults.

| Ruling | Consequences and owners | Alternatives / recommendation | Acceptance scope |
|---|---|---|---|
| Numerical scaling | Character advancement, creature projection, magic/combat | Source-specific typed grants versus approved generic table; prefer explicit source declarations until common formula approved. Never default character level or Hit Dice to companion magic progression. | Particular invocation/capability |
| Default command cost | Character activity/resource and combat settlement | Explicit source cost versus common rule; require explicit terms for supported procedures. | Particular command |
| Default execution window | Command, event and scheduler owners | Immediate, bounded or continuing; require authored window. | Particular command |
| Emergency offense | Activity eligibility and combat | Require explicit grant versus universal exception; prefer explicit source exception. | Particular autonomy capability |
| Unequal overlapping capacity | Relationship owner | Maximum/additive/explicit composition; reject conflicting unapproved limits. | Multiple-slot overlap |
| Defeated companion slot | Health and relationship owners | Maintain slot pending procedure versus immediate release; prefer retaining bonded identity until explicit operation. | Defeat lifecycle |
| Loss of all entitlements | Advancement, relationship and individual owners | Explicit suspension/release/retention, with removal settlement; prefer explicit suspension and authorized transition, not implicit destruction/refill. | Lifecycle; core acceptance where loss must execute |
| Recovery/restoration | Health, conditions, resources, effects and relationship | Explicit source-specific procedure versus universal resurrection; prefer existing composed health/condition/effect procedure. | Restoration capability; core where required |
| Incompatible replacement selections | Relationship, eligibility, progression | Refuse/request authorized alternatives versus source exception; prefer explicit compatible selection. | Replacement capability |
| Native combat progression | Bestiary, effective projection, attack/defense/damage/save owners | Author approved complete ordinary native profiles or resolve general creature BAB/PM/save/defense and damage composition rules; do not reverse-engineer imported totals. | Core representative native executable creature acceptance |
| Permanent/learned/temporary application | Existing individual training, improvement and effect owners | Define exact activation/expiry and durable occurrence receipts for source-specific grants; prefer using existing training/ability/effect operations and actual independent state. No automatic learn-on-preview or copying on replacement. | Remaining materialization acceptance |
| Entitlement decrease or grant-induced eligibility | Health/resource/relationship and advancement owners | Explicit source settlement/precedence or reject conflict; prefer explicit transition and authoritative re-evaluation over blanket clamping or implicit release. | Affected lifecycle/eligibility cases |

## Existing consumer handoff and remaining implementation work

This assignment does not authorize rewriting external consumer repositories or installing new infrastructure. Rechecked existing owner contracts, not a consumer integration test:

- Character Sheet `cc61407fdb275cb525a2b2e52b50ae0a26c74741`: `src/CharacterSheet.Infrastructure/Persistence/PostgresCharacterStateStore.cs` (CommitVerifiedIntegerBatchAsync, GetMagicCastAsync, retained event receipts), `src/CharacterSheet.Application/Characters/Recovery/NativeMagicOwnerService.cs` (actual character-state verified batch/cast). Existing scoped character operations provide a receiving foundation. Extend actual owner-loaded snapshots and existing atomic batch/receipt operations for maintained relationship roster, independent individual state, complete earned acquisition histories, capacity/selection and health/HD/conditions/resources. Establish real receiving of permanent/learned/temporary occurrence changes, not a new companion store or authentication system. No complete production receiver for these domains was verified here.
- Block Initiative `3059c66748fcf8582958c63e0b9886626787c374`: existing InitiativeEngine.ResolveEffectiveInitiatives and ControllerId resolve shared initiative; StandardInitiativeModeStrategy and BlockInitiativeModeStrategy produce actual distinct combatant turn layouts. Existing EncounterTurnState maintains turn state. `src/BlockInitiative.Web/Initiative/InitiativePreviewEndpoints.cs` reconstructs preview state from submitted encounter data/advance count; `src/BlockInitiative.Web/Client/src/persistence/encounter-storage.ts` uses browser persistence. Supply actual owner-verified schedule revision/active block/turn actor mappings and receipt-protected boundary and command transactions to the existing NativeCombatExecutionEnvelope receiving path. Preview/local storage does not demonstrate durable authoritative scheduling. Do not introduce another scheduler.
- Site `aa15e85c5edf032275320b20442fe6c09501be5f`: `dorks-and-dice-site/Services/Tools/ToolDelegationCapabilities.cs`, `dorks-and-dice-site/Controllers/ToolHostApiController.cs`. Use existing authenticated owner delegation and scope validation. Do not establish another service signature, handshake or security mechanism.
- All applicable actual owners must recheck exact original revisions, receipts, event, source and state changes and receive the entire candidate atomically. A late refusal yields no write candidate; that does not prove an actual multi-owner transaction. Existing combat/health/magic/effect/resource owners must receive damage, recovery from zero, material/maintenance and source-specific costs. No durable production acceptance is asserted.
- Rules Core gaps not merely external policy: continuous elected relationship capability proof, mixed specialized/automatic history coverage, durable materialization routing, multi-slot attachment/advancement/command receiving and explicitly authorized redistribution, and actual autonomous execution/other source-specific cooperation. These must not be represented as done just because a projection or permission test exists. Remaining optional future invocation-specific mechanics should not trigger a foundational architecture rewrite.

## Validation history and exact final code evidence

Baseline integration validation `0f1b467a0ac1855308fd5b07eafaf1a68305ebbf`, [48243043341](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48243043341): 3243 Mechanics, 227 Host, 826 Python, 24 focused; 62 build warnings, zero errors. Previous continuation `c2bf7252b7310aa47eac234d76d9884ce3542c16`, [48388299390](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48388299390): 3256 Mechanics, 229 Host, 826 Python, 37 focused; 62 warnings, zero errors. Both passed strict audit (2042 records) and split validation.

Latest continuation:
- `153cc0ab6d94d5e175f666d8528ffe159152d036`: fixed aggregate ordinary native HP/HD and type/CR contract.
- `29f5e768e84fdc5721c251bd46629541bbf68a0a`: real native profile normalization, ledger/source preservation; health fixture authority mistakenly scoped to synthetic runner, corrected in `7bef0957231b560b85e2569c3fa0860444600170`.
- `8697aad881b8330cfee718ad7b9960e86950ee57`: existing scheduler/turn-boundary receiving, exact controller mapping and expiry. Corrected combined run [48390445667](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48390445667) passed.
- `33d4f257acf73e04272bccee9da74b89b1e94f38`: additional invocation attachment receiving; [48390698741](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48390698741) passed.
- `1b9976727d3bf038d6261b707ebf2c418cbe29b3`: shared cooperative binding, projected natural attack authority and timed attack receiving; [48391096760](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48391096760) passed. Test fixture contextual authority method corrected; `4245edf5c7e576be80957a038f0aa07e4c5cbfe5`, [48391847457](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48391847457) passed with perception and coordinated attack fixtures.
- `5cccda3401dc2b5bacdde50e3cf1b11773500ebd`: exact selected Owl/Wolf bond, dismissal and return fixtures, using existing Hit Die Remaining property; [48392204936](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48392204936) passed.
- `d13c0ba2e910b9b77049bc8e6c9d450439931477`: paid at-will cooperative magic completion and source-pinned effect test; [48392862927](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48392862927) passed, 3264 Mechanics, 229 Host, 826 Python, 45 focused, 62 warnings, zero errors, 2042 audit records, split passed.
- `865330ef082d091fd2366ce965497fce4ac92eb2`: complete-roster targeted lifecycle and explicit second maintained slot. Build [48393389889](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48393389889) failed because the test block was inserted into the wrong method (10 compile errors). Correction `5202f0062cbb20469c34dee7128e2c882424eec7` relocates it into the actual native lifecycle test, without suppressing or weakening tests.

Final exact code workflow [48393711195](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48393711195), job 148624223660: **success**, exact code revision `5202f0062cbb20469c34dee7128e2c882424eec7`. All workflow steps passed; build 62 warnings and 0 errors; focused 45 passed, full Mechanics 3264 passed, Host 229 passed, all .NET tests 0 failed and 0 skipped; strict native catalog audit 2042 records; split validation passed; 826 Python tests passed. No validation failures remain in this exact code run. The earlier compilation error and fixture-scope failures are documented above. 

Executed non-deploying validation commands (local .NET/GitHub access was unavailable):
```sh
dotnet restore RulesCore.slnx
dotnet build RulesCore.slnx -c Release --no-restore
dotnet test tests/RulesCore.Mechanics.Tests/RulesCore.Mechanics.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~NativeEffectiveCreatureTests|FullyQualifiedName~NativeRecipientFeatureGrantsTests|FullyQualifiedName~NativeCompanion'
dotnet test RulesCore.slnx -c Release --no-build
python3 tools/audit_native_baseline.py --native data/rulesets/first-party-001/native --strict
python3 tools/validate_ruleset_split.py
python3 -m unittest discover -s tests -p 'test_*.py' -v
```
Focused tests include the integrated progression/lifecycle, health, combat and magic fixtures; full tests include existing Host class decision/progression and unrelated combat suites. Focused totals are subsets of full Mechanics totals. No external consumer test, deployment or durable multi-owner acceptance.

## Readiness and merge recommendation

D1 is complete; D8 architectural consolidation reviewed; D10 unresolved decisions recorded. D2–D7 have concrete supported paths beyond isolated kernel checks, including complete-roster targeted lifecycle and ordinary source-specific cooperation. D9 is not fully satisfied. The outstanding native combat conversion, source-specific grant materialization, remaining acquisition/lifecycle/command integration, and production atomic owner receiving are blockers to declaring D complete. In particular, native combat profile limitations and absence of verified actual owner transactions are not solved by passing unit/integration tests or introducing permissive test authorities.

**Do not merge into the integration target or main, deploy, or begin the Pact of the Chain redesign on the assumption the shared system is finished.** Preserve the development branch for independent review against the explicit remaining acceptance requirements. No new universal mechanical ruling or redesign of excluded classes was adopted. The approved design remains authoritative.
