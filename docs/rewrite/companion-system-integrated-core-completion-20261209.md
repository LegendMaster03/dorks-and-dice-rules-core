# Companion System — integrated core implementation report (2026-12-09)| 2 | undefined | I: separate occurrence projections and independent lifecycle health/resource evidence; no durable individual store tested || 3 | undefined | I: exact per-grant selection across two same-definition individuals; missing and wrong selections rejected || 4 | undefined | I: common ability, HP and training arithmetic; typed additive/minimum/derived ability grants; conflicts unresolved || 5 | undefined | P: ordinary health, command and Skill check receiving; full projected-input combat/resource receiving chain still missing || 7 | undefined | P: automatic class receipts, multiclass and creature training/ability application; full production ability execution not demonstrated || 8 | undefined | P: actual elective specialization recipient receipt and relationship capability execution tested separately; complete elective-to-relationship execution chain not demonstrated || 9 | undefined | I: bounded personal and companion statistics plus relationship capability execution; other effect families and actual owners incomplete || 12 | undefined | I: automatic multiclass independent history restoration and peer invocation composition; mixed specialized tracks remain || 14 | undefined | I: nonrepeatable/ repeatable ability contributions, fixed training and conflicting derived values; other effect categories remain || 16 | undefined | I: bond lifecycle receiving with owner-verified acquisitions; test owner, not actual persistence || 18 | undefined | I: explicit verified capacity and per-grant selection; multi-slot lifecycle/command receiving still limited || 19 | undefined | I: dismissed slot retained in lifecycle receiving and multi-slot roster tests || 20 | undefined | I: dismissal/return retain individual identity, existing HP, available dice and resource balances in composed test || 21 | undefined | P: bounded ordinary living recovery and separate replacement; recovery from zero and revival require actual existing owners || 22 | undefined | I: staged independent replacement, grant rebinding and no transfer of unrelated HP/dice/resource/personal layers || 23 | undefined | K: invocation attachment preserves relationship and individual identity; durable attachment receiving remains || 26 | undefined | I: ordinary owner issue cost and exact authorization receipt in composed existing activity/event receiving || 27 | undefined | I: separate ordinary companion expenditure, existing commitment receiver and authorization consumption || 28 | undefined | I: candidate scope/timing/consumption/stale/replay tests with simulated owner receipt claims; no durable production owner || 29 | undefined | I: explicit ordinary recurring owner cost with fresh claims; special resource procedures remain || 30 | undefined | P: Standard mode context and ordinary actor boundaries tested; actual authoritative scheduler integration not demonstrated || 31 | undefined | P: Block mode context and independent budgets tested; actual interleaving and scheduler receiving not demonstrated || 32 | undefined | I: actual ordinary delegated Skill check candidate through direct or relationship-granted capability; other cooperation families remain || 33 | undefined | I: late receiving refusal, stale revisions and replay across composed candidates; no durable multi-owner transaction |

## Disposition

**Partial implementation; do not merge, deploy, or initiate Pact of the Chain redesign on the assumption that the shared system is complete.** The three pinned workstreams have been combined, corrected, and validated together. Additional receipt-backed acquisition and relationship-to-creature grant binding are implemented and tested. Production lifecycle, grant application, command settlement, cooperation, and consumer receiving are not complete. The successful validation is not an end-to-end acceptance result.

## Continuation — health, defense, movement, resource and magical grant application

**Disposition remains partial; do not merge or deploy.** Prior head `533d05ca97f295f718361ce55e2631bc8ea8616a` passed [48381295731](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48381295731). The development branch was unchanged at the start. Eight commits, nine changed code/test paths, on the same development branch. Integration target remains at the pinned starting revision. No changes to the actual published ruleset, main, deployment, consumer authentication or storage.

- `ff8c9478ca8bd5d6f1af0126c98d1feca292bb29`: explicit typed mechanical grant parameters and preserved previously issued occurrence key construction.
- `a43a0683480399f31952175efbb113b92697f72a`: apply typed HP/HD, defense, movement and resource contributions using shared ordinary projections and individual Hit Die validation.
- `a0a2ba12c6e0a8c43dfaf09e6acb7e42d5848816`: existing Health and Resource Systems receive additive entitlement changes without refilling existing balances.
- `eb4a0d7cfad1d5338738f3dad68165de7651e923`: project exact recipient spell access through NativeSpellGrantScope and NativeSpellAccess.
- `a259a8d75fba5dc80989e894eadd0750c201051c`: integrated typed adapter, conflict, eligibility feedback and bonding tests.
- `c9fb3edd11f12e9f9895f40cea4443c30d5cefa8`: actual existing casting lifecycle test and replacement receiving test; combined character HD coverage check.
- `a81461239c3cea29b8646e79c8082384efd7d46b`: explicitly refuse replacement if the departing individual's effective health/resource entitlements would change and no approved loss settlement exists; independent eligible successor test.
- `c2bf7252b7310aa47eac234d76d9884ce3542c16`: reuse the same additive receiving for a previously maintained individual following committed ordinary character advancement.

### Typed application and boundaries

The existing canonical recipient grant declaration adds explicit maximum-hp-addition (hit-points.maximum), hit-die-pool (hit-dice, amount, dieFaces, baseHitPointGain), defense-contribution (recognized typed contribution excluding dexterity), movement-speed (explicit replacement mode; character bounded to walk, creature supports existing native modes), resource-entitlement (distinct resource ID, explicit maximum and recovery), and spell-access (native spell, explicit castingAbility and castingMethod, bounded to the recipient as executor and provider). These are implementation parameters, not new balance rules. Hit Die base gains must be explicitly authored fixed values in this bounded case; no assumed rolls or average gains, level conversion, automatic spell slots or universal recharge rule. Special existing class/slot resource IDs are excluded from the generic resource grant adapter to avoid a competing progression rule. Existing resource identities that overlap need their owning composition rule; no silent precedence or addition. New typed parameters participate in occurrence identity and duplicate grouping, while existing occurrence keys are unchanged. Retain exact acquisition provenance.

NativeStatisticArithmetic and NativeHitDieEntitlements supply shared replacement, distinct defense, individual pool validation, HP and ability arithmetic. Ordinary character projection retains armor, shield, encumbrance, condition, origin and class-level processing; creature projection uses independently authored native facts. Distinct explicit speed replacements or defense contributions competing for the same typed key are unresolved. Resource overlap is unresolved. Character projection retains saved resource balances and exposes unknown balances as null. Creature projection remains entitlements only. A granted characteristic changing an attached invocation's eligibility (such as a Hit Die increase crossing a maximum) is explicitly unresolved rather than selecting pre- or post-grant eligibility precedence; the affected effective creature and grant resolution are withheld.

### Health/resource lifecycle and ordinary advancement

NativeHealthResolution.ReceiveEntitlementIncrease and NativeResourceResolution.ReceiveEntitlementIncrease are internal existing-owner composition helpers. The prior individual state must match the prior projected entitlements. They preserve current HP, temporary HP, mortality flags, existing die availability and existing resource values; increasing a maximum is not healing or recovery. Every new pool or resource requires an explicit owner-verified initial value. Existing pool removals/alterations, decreases or changed recovery terms refuse until a source-specific loss/reconciliation rule is provided. Bonding and replacement use the common receiving helper over actual independent individual state, with staged revision changes and receipt claim; late atomic refusal returns no candidate. Replacement also checks the departing creature's post-relationship entitlement coverage. A departing creature that would retain stale HP/HD/resource benefits is blocked pending explicit loss settlement. Independent replacement receiving remains supported when the departing individual's saved health/resource entitlements already match its ordinary projection and the successor's actual initial state/explicit new balances are verified.

PlanAdvancement in NativeCompanionLifecycleReceiving uses the same receiving helper and existing owner authority, with explicit prior applied and current committed character revisions/acquisition receipts, same relationship/individual, exact prior state and monotonic earned identity coverage. It neither grants a new class level nor accepts a preview as earned, and it does not mutate character or relationship revision. It stages the health/resource changes and exact receipt for atomic receiving, denies unverified histories, stale state, missing initial balances, loss, replay and late refusal. Bounded to the single-maintained-recipient path. There is no registered production authority or durable transaction; actual owners must independently verify the prior applied/current committed histories and stage the exact receipt and revision changes. Attachment and multi-slot advancement receiving remain incomplete.

### Magic

NativeRecipientSpellAccessProjection exposes existing NativeSpellGrantScope and NativeSpellAccessResult plus exact granting-source provenance. Duplicate nonrepeatable identical benefits share a GrantId across actual permissible sources; choosing a source does not create an additional allowance. No implied casting permission, action, free use, slot, resource, or spell effect. The test uses a synthetic explicitly authored zero-tier spell and the actual NativeCastingLifecycle with test-only owner evidence for initiation and completion; wrong actor and denied action fail, terminal completion replay fails, no payment or spell-effect delivery is asserted committed. Additional casting routes, provider/executor combinations, actual effect delivery, combat action settlement and source-specific casting resources require their existing receivers. No published creature or spell was changed.

### Current remaining priorities

D2 real native Owl/Wolf executable coverage remains unresolved: the promoted native profiles contain abilities, size, speeds and senses, but no approved native HP/Hit Dice, defense, attack progression/damage or save profile. Do not infer these from source-shaped records. D3 now has bounded typed numerical, training, resource, spell access and a relationship capability route; still missing general mixed specialized/automatic and elective application, source-specific permanent/learned/temporary materialization, other native capability owners, and actual verified roster ingress. D4/D5 still require attachment and multi-slot state receiving, source-specific loss and zero-HP/restoration/manifestation. D6/D7 need actual scheduler and further cooperation/effect execution. Durable receiving through actual owners is still an acceptance blocker, not resolved by test authorities or detached candidates. No new universal mechanical rules, progression, security or persistence systems.

### Validation

Statistical adapters [48386467094](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48386467094), additive state receiving [48386744163](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48386744163), spell access [48386909052](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48386909052), integrated adapters/bond [48387334923](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48387334923), casting and replacement [48387671075](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48387671075), departing loss guard [48387913222](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48387913222) passed. Exact departing-loss code run:
```
    62 Warning(s)
    0 Error(s)
Passed!  - Failed:     0, Passed:    36, Skipped:     0, Total:    36, Duration: 492 ms - RulesCore.Mechanics.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   229, Skipped:     0, Total:   229, Duration: 42 s - RulesCore.Host.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:  3255, Skipped:     0, Total:  3255, Duration: 1 m 19 s - RulesCore.Mechanics.Tests.dll (net10.0)
  "records": 2042,
Ran 826 tests in 9.424s
```
Exact latest code run [48388299390](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48388299390), job 148604745934, observed in_progress at report creation:
```
Run actions/checkout@v4: success
Run actions/setup-dotnet@v4: success
Run dotnet restore RulesCore.slnx: success
Run dotnet build RulesCore.slnx -c Release --no-restore: success
Run dotnet test tests/RulesCore.Mechanics.Tests/RulesCore.Mechanics.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~NativeEffectiveCreatureTests|FullyQualifiedName~NativeRecipientFeatureGrantsTests|FullyQualifiedName~NativeCompanion': success
Run dotnet test RulesCore.slnx -c Release --no-build: success
Run python3 tools/audit_native_baseline.py --native data/rulesets/first-party-001/native --strict: success
Run python3 tools/validate_ruleset_split.py: success
Run python3 -m unittest discover -s tests -p 'test_*.py' -v: in_progress
```
Focused tests are included in the full Mechanics suite; pending checks are not counted as passing. The documentation-only commit follows the code revision.

## Continuation — recipient-aware advancement and application

This increment builds on the earlier lifecycle, command and cooperative receiving work. **Disposition remains partial; do not merge or deploy.** Previous branch head `2b760e5ae4339ab716caeb92bfb53d79b4fa2ceb` and analyzer correction `255f5bc16e16f73f3cd72c7d99d7715ef25ff758` both passed CI. The integration target remains at `6582f19812c2da5a114e8e376a1fa62a37aaa3b0`.

Code revision: `23e750606ddd60912685b0e4a346de172eb36358` (ten commits and ten changed code/test paths since the preceding report). Changes:
- `5c797b43ae0e4d49dbf23419a371703b7c9c8bcb`: complete roster projection, explicit per-grant relationship selection, common personal training adapter.
- `899da815195f2fb25e963d1271fad240414d7f2d`: shared ability-score composition for both character and creature.
- `cbbc00902fc5d746fccfca61df29cc46ecb4c7b4`, `5d52d4aeacd09d207f6189fb7e2c62bb466c4864`, `d21a0509b991b3ad72e685595947b9eba667a72b`: automatic multiclass receipt restoration, read-only verified personal projection boundary, integrated roster/statistical and multiclass tests. The first host compilation failed because direct calls crossed a private Mechanics assembly boundary; the corrected bounded projection entry point preserves that encapsulation without adding friend assembly access, service authentication, or a public grant endpoint.
- `6e34c7e7af18d127bee8ce44144bf40d797c2aa6`, `dbe6365d3ed199107d3e83df8039019963e91ef5`: verified Bard specialization recipient application and the actual existing elective/milestone receipt test.
- `d5038a57e235d0083477b860d6671ed05cc57f0c`: relationship-targeted capability routing through cooperative Skill receiving, with direct and grant-based test cases.
- `62354da6dd53b51b62a212444d8625bdccb7c8e8`, `23e750606ddd60912685b0e4a346de172eb36358`: preserve prior committed automatic benefits during prospective advancement, reject incomplete recipient identity coverage, reverify receipt descriptions and require resolved spell-acquisition coverage after recomposition; fix one new nullable spell-grant warning.

### D2/D3 statistics and recipients

The canonical `recipientGrants` declaration now supports explicit `ability-addition`, `ability-minimum`, and `ability-derived` kinds targeting one of the six existing native abilities for a character or companion. The shared NativeStatisticArithmetic.ComposeAbilityScore uses the existing base replacement, additive contribution, then maximum minimum semantics. Identical nonrepeatable effects collapse through the existing grant resolver, repeatable occurrences remain distinct, and conflicting replacements leave the score and dependent values unresolved. One independently applicable typed layer per ability grant retains source occurrence identity and avoids hiding conflicts in precomposed maps. Character projection applies the same arithmetic after existing base/ASI resolution. A duplicate creature statistic occurrence supplied in an ordinary layer and the resolved recipient contributions is rejected. No class-level-to-stat scaling or new stacking rule for fixed Skill bonuses is inferred.

The existing character projector now applies receipt-restored independent personal Skill modifiers, Skill proficiency, Competency ranks and ability effects. The new read-only ProjectWithRestoredRecipients boundary checks owner/revision/catalog/class scope, rereads canonical declarations, and compares the exact expected candidate acquisition identities for each committed scope. The established host remains responsible for verifying actual receipt history. Relationship-dependent personal training is available through the same internal ProjectWithRecipientGrants adapter when the actual verified roster is supplied; no production relationship snapshot ingress/consumer was registered.

### D3 automatic and elective acquisition

NativeClassDecisionPlanner accepts additional committed automatic class histories through the existing delegated class-decision request (`OtherClassHistories`). Each actual track must have its exact independent history and source-specific receipts. The requested class occurrence identifies the advancement operation, not a primary invocation. A project result exposes the complete restored recipient-bearing scopes (`VerifiedRecipientScopes`) while preserving the existing single-target field. Previously earned benefits remain active during an automatic advancement candidate, but the uncommitted new level's grant is not applied or exported as verified. The test covers adding a second class, duplicate and repeatable personal improvements, missing/forged history, missing canonical identities, stale owner scope, advancing an existing class and restoration of its newly earned benefit. Consumers still need to load and submit the actual additional histories; mixed specialized/automatic tracks are not completed.

The existing Bard artistic binding now reuses the ordinary Character Projector for independent personal recipient grants only after the specialized acquisition history and exact recipient identities have been restored. An integration fixture copies the real native catalog, substitutes a test-only level-six Cubism feature, obtains the actual level-three specialization choice receipt and subsequent level-six directed acquisition receipt, verifies decision level 3 versus earned feature level 6, and rejects missing or altered history. Nothing is published or changed in the real Bard catalog. This is a bounded existing elective path, not general subclass acquisition or full mixed automatic/Bard progression. Prior-recipient application during subsequent specialized advance candidates is not yet generalized.

### D3/D4 roster and relationship capability routing

ProjectRoster consumes the complete owner-loaded roster and corresponding individual projection requests. Additional capacity is still independently verified by the existing capacity resolver. A multi-slot roster requires an exact per-grant relationship selection; absent selections are unbound, repeated/unknown selections and incomplete rosters are rejected. A single maintained relationship retains the existing binding behavior. Independent personal grants do not require a companion selection. The tests use distinct individuals of the same definition, a maintained dismissed slot, separate grants to each individual, retained ineligible/learned grants, and explicit capacity. This is read-only roster composition; lifecycle and cooperative/command receiving still require integration of multi-slot owner selection and complete state coverage.

The existing delegated Skill receiver now has two bounded acquisition routes: direct invocation capability and a resolved relationship-targeted capability occurrence. For the latter, the referenced native feature, exact recipient relationship, companion executor, character resource provider, and provenance must match the bound grant. The existing command authorization, paid activity checkpoint, actual Skill total, effect/roll receiver and owner atomic receiving gate still apply. The existing cooperation authority receives the resolved capability and must verify the actual referenced feature procedure and costs. Raw capability IDs, incorrect grant keys or resource-provider roles, missing payments, owner refusal and replay are not accepted as execution. This demonstrates a concrete relationship grant routed to an existing subsystem; it does not introduce a universal feature interpreter or imply other provider/capability combinations execute.

### Remaining implementation boundaries

D2: real Owl/Wolf and other catalog creature combat capabilities still need approved native facts and executable receiving; missing native type/CR/HD facts are not fabricated. D3: Hit Dice/HP, defense, movement, resource, spell and further native capability grant adapters; durable learning/permanent/temporary effect settlement; relationship-dependent personal grant ingress; full automatic/specialized mixed tracks and general conventional electives. D4: complete actual owner-loaded roster/eligibility/capacity receipt sources and multi-slot selection receiving. D5–D7: additional lifecycle/health/resource consequences, source-specific authorization expiration, actual Standard/Block scheduler and durable receiving, and other cooperative activity families. No production owner authority, database, new authentication or deployment was introduced.

### Validation

The roster implementation passed [48377970101](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48377970101), shared ability arithmetic passed [48378229548](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48378229548), automatic multiclass acceptance passed [48378960266](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48378960266), elective acquisition passed [48379700758](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48379700758), and the relationship capability increment passed [48380104966](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48380104966). Exact latest code run [48380639815](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48380639815), job 148577395999, observed completed (success) at report creation:
```
    62 Warning(s)
    0 Error(s)
Passed!  - Failed:     0, Passed:    34, Skipped:     0, Total:    34, Duration: 492 ms - RulesCore.Mechanics.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   229, Skipped:     0, Total:   229, Duration: 41 s - RulesCore.Host.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:  3253, Skipped:     0, Total:  3253, Duration: 1 m 20 s - RulesCore.Mechanics.Tests.dll (net10.0)
  "records": 2042,
Ran 826 tests in 5.476s
```
Focused tests are included in full Mechanics counts. The report-only commit follows this code revision; no pending check is asserted as passing.

## Continuation — lifecycle, command and cooperative check receiving

The following supersedes the initial D5–D7 progress assessment below. The initial integration history and evidence are retained. **Status remains partial; do not merge or deploy.** Development continued from the verified documentation commit `b2cd5ae0837fd9cef98de6c0067eb04a1186c717` (its CI passed). Integration target remained unchanged.

Code revision: `20629cece37747cd499fdaf4048ea27a79008624`. Six subsequent commits, seven changed code/test paths:
- `5aa534490f892968752e3c5d94a0baf171f662c2` and `b5eeeea498c2a0ed307f8e21729f32f58145bac0`: command issue/use receiving and five command test cases.
- `1f1ef5cfcb26c72414be44fac6a58eb6ccdadf23` and `df8b7e06dafff85d65668c48f3bc0efd3b504d4d`: bounded lifecycle receiving and integrated lifecycle test.
- `559d68587f71455647c06ef633501dbbbc25c35e` and `20629cece37747cd499fdaf4048ea27a79008624`: delegated cooperative Skill check and integrated test.

### D5

NativeCompanionLifecycleReceiving reuses the canonical recipient binder, relationship planner, NativeHealthResolution, existing resource entitlements and health snapshots. Bonding, dismissal/return and other existing bounded lifecycle transitions stage the relationship without reconstructing an individual. The actual saved HP, Hit Dice availability, resource balances and owner-supplied independent state remain read dependencies. Replacement requires a different verified individual, reevaluates attached peer invocations and earned applicable grants, preserves the relationship and does not copy the old individual's state or replay learning. Both individuals' health and state revisions are read dependencies. Explicit living-creature recovery may use Heal, SpendHitDie or RecoverHitDice. Ordinary dead-creature revival is unsupported; recovery from zero requiring condition/magic settlement refuses and must use the existing composed receiver. Resource recovery, full manifestation/position/encounter consequences, lost-entitlement and defeated-slot policy, multiple-recipient selection, and actual durable receiving remain outstanding. The integrated test verifies bonding, dismissal/return, healing, late atomic refusal, stale revision, dead/zero refusal, replacement training/provenance and independent HP/die/resource values.

### D6

NativeCompanionCommandExecution composes NativeCompanionPermissions with NativeCombatCommitmentResolution, NativeCombatActivityResolution, NativeCombatEventResolution and NativeCombatExecutionEnvelope. Issuance stages the owner cost and issued authorization; use stages the companion commitment, applicable recurring ordinary owner cost and permission consumption, with exact distinct receipt claims. The owner verifies current canonical procedures, complete relationship/roster/capacity, actor mapping, communication and restrictions, and historical issue payment. Single-use permissions are consumed; continuing permissions still require each authored recurring payment. Both activity states retain their own selected action-budget policy and ordinary turns. The scheduler mode and revision are read dependencies, not a new scheduler. Replayed cost/commitment receipts, stale revisions, spent budgets and late receiving refusal produce no partial candidates. The five test cases use an in-memory test authority and ordinary activity boundaries in Standard and Block contexts under both resource policies; these are not actual persisted scheduler acceptance.

The bounded implementation explicitly supports ordinary owner costs (Action, Bonus Action, Reaction, attack replacement, object interaction) using existing settlement; an expressly cost-free issue uses the ordinary FreeActivity path. More specialized resource/granted-action costs require their existing exact receiver. No universal command cost/window has been selected. The permission collection is proposed as part of the existing relationship revision in the owner-loaded transport, not a new store or approved physical persistence schema; actual owners must map and atomically receive it. The current Before-to-During commitment path is intentionally narrower than all possible authored timing. Source-specific effect settlement and authorization revocation/retention on actual lifecycle changes remain owner obligations.

### D7

NativeCompanionCooperativeSkillExecution provides one bounded, explicitly authorized cooperation case: a companion performs its own ordinary default-ability Skill check for an owner's task. The existing canonical recipient binder supplies the effective Skill total, and the actual paid command's current event, evidence, capability and authorization are verified. The existing NativeCombatTimedAbilityCheck handles the actual dice, conditions, effects and checkpoint; no new skill formula, universal Help bonus, extra dice or payment. The envelope includes additional character, relationship, individual, owner activity and scheduler read dependencies. The test runs the actual issuance and commitment planners, then the ordinary check receiver using the companion's acquired +3 Skill modifier; a die of 12 and modifier of 5 yield 17. Incorrect modifier, missing capability, stale state, replay and late receiving refusal are tested. It is a bounded delegated Skill check, not implementation of arbitrary shared perception, attack, defense, spellcasting or movement cooperation.

### Acceptance matrix updates

Cases 1, 7–9 and 12: no change to incomplete real authored content/general receipt or character/relationship effects. Cases 16, 19–23: cross-contract lifecycle candidates now demonstrate independent state and grant rebinding; production owner receiving and source-specific restoration remain outstanding. Cases 26–29: composed commitment and receipt tests now demonstrate ordinary owner/companion expenditure, consumption, recurring cost, and non-replay at the candidate boundary. Cases 30–31: both mode contexts tested, actual scheduler/initiative integration remains unverified. Case 32: one ordinary delegated Skill check is demonstrated through existing timed check receiving; other cooperation families remain unauthored/unimplemented. Case 33: late refusal and stale/replay checks now demonstrated across composed candidates; actual durable concurrency/rollback still not demonstrated. Cases 34–38: repository regressions and architectural audit remain distinct from full consumer acceptance.

No production content, class design, historical source, authentication, storage or deployment workflow was changed in this continuation. No production authority was registered. D5–D7 are materially advanced but still partial. D2–D4 gaps in the initial report remain, particularly full creature-native executable capabilities, general automatic multiclass/elective acquisition, all-recipient application and explicit multi-recipient selection. Reuse actual typed owner procedures for further coverage; do not fill the missing mechanics with new universal defaults.

### Continuation validation

Command tests and full suite passed on `b5eeeea498c2a0ed307f8e21729f32f58145bac0`: [run 48245449522](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48245449522), 29 focused, 3248 Mechanics, 227 Host, 826 Python. Lifecycle full validation on `df8b7e06dafff85d65668c48f3bc0efd3b504d4d`: [run 48246162322](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48246162322), 30 focused, 3249 Mechanics, 227 Host, 826 Python, 62 warnings and zero build errors. Cooperative implementation before the additional test also passed [run 48246788735](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48246788735). The exact final code run [48246902393](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48246902393) has the following observed results at this report's creation (completed, success):
```
    63 Warning(s)
    0 Error(s)
Passed!  - Failed:     0, Passed:    31, Skipped:     0, Total:    31, Duration: 656 ms - RulesCore.Mechanics.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:   227, Skipped:     0, Total:   227, Duration: 59 s - RulesCore.Host.Tests.dll (net10.0)
Passed!  - Failed:     0, Passed:  3250, Skipped:     0, Total:  3250, Duration: 1 m 41 s - RulesCore.Mechanics.Tests.dll (net10.0)
  "records": 2042,
Ran 826 tests in 7.642s
```
The focus suite is included in full Mechanics totals. No unexecuted test is counted as passing. This report-only commit follows the code revision.

Post-validation test-style correction: the 63 warnings on the final code run include one new xUnit2017 warning from the cooperative receipt assertion. Commit `255f5bc16e16f73f3cd72c7d99d7715ef25ff758` replaces Assert.False(collection.Contains(...)) with Assert.DoesNotContain(...), preserving the same assertion. Compared with the fully validated `20629cece37747cd499fdaf4048ea27a79008624`, only this one test assertion and this report differ; no production code has changed. The correction's [run 48247469935](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48247469935) was in_progress when recorded. The 31 focused, 3250 Mechanics, 227 Host, and 826 Python successes above refer to the completed exact code run, not an assumed later result.

## Branch and ancestry

Development branch: `feature/companion-integrated-core-20261209`. Integration target (unchanged): `feature/companion-system-20261209`.

Baseline: `6582f19812c2da5a114e8e376a1fa62a37aaa3b0`.
Pinned A: `62c90e33c5f8ed9d5e6fd35c9dc3317c4212cb20`.
Pinned B: `1d642dbc1601d727dd0fd3ca34685aeab3f2e72c`.
Pinned C: `5bfc98de67e3464e8bb9ec993c45eb234c94ee35`.

All pinned revisions matched their named branch heads at verification. Each descended from the baseline. Their 25 changed paths were disjoint. Merge commit `4e95f3737afcccf189cec082b57db0ac534416f0` has the baseline as first parent and A, B, C as additional parents; no textual conflict resolution or cherry-pick substitution was necessary.

Follow-up commits:
- `e8871d92aca3eba8c545e4f49d05fa376dad5ed8`: shared statistic arithmetic, fixed skill modifier composition, narrow source-preservation regression corrections, integrated validation workflow.
- `ab94ac4190cf0b026e9dad4c7bae06189c86082c`: owner-scoped, receipt-backed recipient acquisition projection.
- `f2c984d358bcdf1ffa8155fd7921e92ed946055d`: authored invocation decoding, canonical entitlement and recipient binding, effective-creature training integration.
- `0f1b467a0ac1855308fd5b07eafaf1a68305ebbf`: focused integrated fixture and host receipt tests.

The last SHA is the fully tested code revision. This report is a separate documentation-only commit; its own SHA is not embedded recursively in its contents. The code comparison against baseline has 29 changed files and is 22 commits ahead, zero behind.

## D1–D8 implementation and boundaries

| Area | Implemented / reused | Outstanding |
|---|---|---|
| D1 integration | Actual ancestry-preserving merge; complete combined compilation and regression validation | No merge into integration target or main |
| D2 effective creature | A's ordinary creature projection; shared arithmetic with character projection for ability modifiers, HP, saves, and training totals; fixed skill modifier occurrence/overlap/overflow logic | Native combat input production, health/resource settlement with projected values, additional source normalization; existing extended save arithmetic remains separate where inputs differ |
| D3 acquisition and grants | B's recipient-aware grant projection; existing class-level decision history extended by recipient-feature-acquisition receipts; ordinary automatic fixture produces and restores exact receipt; shared training grant adapters consume eligible companion grants | General automatic multiclass host planning, real directed elective receipt exercise, character/relationship mechanical application, other grant effect categories and full derived/combat routing |
| D4 relationship | C's maintained relationship/capacity kernel plus authored invocation decoding and canonical acquisition binding; peer selector matching and eligibility | Actual production acquisition/attachment receiving; complete authoritative roster and eligibility evidence; explicit selection for multiple maintained companions |
| D5 lifecycle | C's candidate bond/dismiss/return/withdraw/deploy/release and attachment; independent occurrence/replacement projection fixture | Actual replacement/restoration/recovery operation, health/condition/resource preservation verified by real owners; durable transaction |
| D6 commands | C's permission and candidate activity planning reuses existing combat activity contracts | Production owner issuance, verified payment/receipt claims, consumption/replay protection, recurring costs, actual shared-initiative integration, atomic execution envelope receiving |
| D7 cooperation | Capability/permission vocabulary only | Executable cooperative communication/perception, combat, magic and movement/skill examples through existing systems |
| D8 consolidation | Shared arithmetic and training composition; no separate class advancement or new statistical, combat, authentication or persistence engine added | Audit of fully implemented routing and settlement remains impossible until those paths exist |

### File and contract changes

Original A/B/C changes and completion reports are retained. In addition to those workstreams:
- NativeCharacterProjector.cs and NativeEffectiveCreature.cs use common NativeStatisticArithmetic functions and one fixed-skill-modifier composition implementation. Existing character-specific armor/validation responsibilities stay in the character projector.
- NativeClassDecisionPlanner.cs adds the recipient-feature-acquisition decision to the existing level receipt mechanism. It checks restored history against exact acquisition identities; a preview does not become earned evidence. A missing, forged, mismatched or duplicate identity does not authorize the corresponding acquisition. NativeVerifiedRecipientAcquisitionProjection is a mechanics transport record for an owner-, revision-, catalog- and class-occurrence-scoped restoration, not a new authentication or persistence mechanism. The supported automatic single-track planner remains narrower than general multiclass progression.
- NativeRecipientFeatureGrants.cs and NativeCompanionRelationships.cs read optional companionInvocation declarations as part of canonical feature acquisition. An invocation-only feature is supported. NativeCompanionInvocationDefinition contains explicitly authored access, eligibility, integration and selectors/permissions; stable invocation identity is derived from the earned acquisition, not a caller-selected name. This is an implementation schema choice, not a new universal mechanical ruling.
- NativeCompanionRecipientBinding.cs is an internal projection bridge. It re-reads canonical feature definitions, checks identity/revision/catalog scope and roster capacity, derives supported eligibility facts from effective creature projection, evaluates peer invocations and resolves recipient roles. Supported training contributions for the selected companion are routed into NativeCreatureProjector.ProjectEffective via the existing training adapters. Character and relationship contributions can be represented, not generally applied. An empty roster preserves unbound grants; a multi-companion roster requires an explicit recipient selection rather than implicit broadcast. This bridge is not a public command endpoint or a replacement for owner verification.
- NativeEffectiveCreatureTests.cs adds a three-class peer-grant fixture, negative occurrence/revision checks, duplicate/ineligible handling, late binding, replacement projection and real Owl/Wolf facts. NativeClassDecisionPlannerTests.cs adds automatic receipt generation/restoration and refusal of missing/forged evidence.
- tests/test_all_native_monsters_source_mirror.py and tests/test_native_content_regressions.py narrowly recognize the exact promoted native Owl/Wolf profiles; all other historical source fields retain exact equality. The promotion ledger is A's existing record; no historical source was edited by the integration correction. The three failures observed in A's reported baseline are resolved.
- .github/workflows/companion-integrated-core-validation.yml runs only non-deploying validation on the development branch and manual dispatch, with read-only contents permission. Prior branch-specific workstream workflows remain intact and do not substitute for this integrated run.

### Representative content

Real native Owl and Wolf retain original source evidence with separately promoted normalized native profiles. Tests demonstrate size and movement/speed and preserve unknown Hit Dice/other facts rather than inventing values. These creatures are not demonstrated as production-executable combatants. A bounded synthetic fixture exercises distinct acquisition occurrences, compatible overlapping grants and ineligible grants, one maintained relationship, and separate creature occurrence identity. It is test data, not activation of an actual class or a substitute for production owner receiving.

### Architectural audit

Feature acquisition remains source/occurrence-based and recipient-independent; companion routing consumes acquired evidence instead of independently resolving class progression. Stable occurrence identity avoids treating a species definition as an individual. Relationships reference creature occurrence IDs instead of becoming a duplicate HP or resource store. Shared calculations and existing typed training adapters are reused; command candidates use existing activity planning, not a second combat engine. Lifecycle candidates have not added health or resource resolvers. No separate scheduler, database, security handshake, global authentication change, or class-specific companion engine was introduced. Pact of the Chain and the other excluded class paths were not redesigned. No test authority is registered as a production authority. This is a bounded code audit, not proof that future completed command/cooperation pathways will avoid duplication.

## D9 integrated acceptance matrix

K = tested kernel behavior only, I = tested bounded cross-contract mechanical/projection integration, R = repository regression validation, P = partial evidence only, N = not demonstrated. None of these labels indicates actual durable consumer acceptance.

| # | Required case | Evidence / status |
|---|---|---|
| 1 | Ordinary native creature without companion metadata | P: real normalized Owl/Wolf facts, synthetic executable fixtures only; approved native combat profiles remain incomplete |
| 2 | Independent same-definition occurrences | I: separate occurrence projections and independent lifecycle health/resource evidence; no durable individual store tested |
| 3 | Grants affect correct creature | I: exact per-grant selection across same-definition individuals; missing and wrong selections rejected |
| 4 | Derived stats update | I: common ability, HP, Hit Die, defense, movement and training calculations with typed recipient grants |
| 5 | Combat, health, resource consumers | P: ordinary health/resource receiving, command, Skill and casting lifecycle handoff; complete native creature combat/effect receiving still missing |
| 6 | Unknown characteristics unresolved | I: real native projection and eligibility tests |
| 7 | Automatic progression grants companion ability | I: automatic receipt restoration and committed-advancement receiving on same individual with explicit health/HD/resource grants; production owner not registered |
| 8 | Elective relationship capability | P: actual elective specialization recipient receipt and relationship capability execution tested separately; complete elective-to-relationship execution chain not demonstrated |
| 9 | Multiple recipients | I: bounded personal/companion statistics, resource and magical access plus relationship capability execution; production receiving incomplete |
| 10 | Earn before acquisition | I: earned receipts retained before any maintained individual is bound |
| 11 | Later acquisition applies earned grants | I: late bonding applies explicit earned health/HD/resource entitlements without refilling existing state; test owner only |
| 12 | Multiple peer classes | I: automatic multiclass history restoration and peer invocation composition; mixed specialized tracks remain |
| 13 | Ineligible grants retained | I: ineligible grants withheld; grant-induced eligibility feedback explicitly unresolved |
| 14 | Repeatable and non-repeatable composition | I: duplicate and repeatable ability/training/HP/HD grants, shared spell entitlement and explicit conflict handling; no arbitrary source precedence |
| 15 | Ordinary progression | R: full .NET suite |
| 16 | Acquisition requires entitlement | I: bond receiving with owner-verified acquisitions; test owner not durable persistence |
| 17 | Reject unauthorized second companion | K: capacity tests |
| 18 | Explicit capacity increase | I: explicit verified capacity and per-grant selection; multi-slot lifecycle/command receiving limited |
| 19 | Dismissal keeps bonded slot | I: dismissed slot retained in lifecycle and roster tests |
| 20 | Return preserves identity and individual state | I: dismissal/return preserve individual identity, existing HP, dice availability and resource balances |
| 21 | Restoration versus replacement | P: bounded living recovery and distinct replacement; zero-HP/revival and entitlement-loss settlement unresolved |
| 22 | Replacement advancement and unrelated-state exclusion | I: independent replacement and earned grant rebinding without transfer; refuse departing health/resource entitlement loss absent explicit receiver |
| 23 | Compatible invocation attachment | K: invocation attachment preserves relationship and individual identity; actual attachment receiving incomplete |
| 24 | Innate ability is not permission | K: permission tests |
| 25 | Ordinary autonomy | K: permission tests |
| 26 | Owner command payment | I: ordinary owner issue cost and exact authorization receipt using existing activity/event receiving |
| 27 | Companion execution expenditure | I: separate companion expenditure and authorization consumption through ordinary commitment |
| 28 | Unauthorized, expired, consumed, replayed permissions | I: scope, timing, consumption, stale and replay checks with test owner; no durable production owner |
| 29 | Recurring command costs | I: recurring ordinary owner cost and fresh claims; special resource procedures remain |
| 30 | Standard Initiative boundary | P: Standard mode context and actor boundaries tested; actual scheduler integration not demonstrated |
| 31 | Block Initiative boundary/interleaving | P: Block mode context and separate budgets tested; actual scheduler/interleaving not demonstrated |
| 32 | Cooperative execution | I: delegated Skill check through direct or relationship-granted capability; magical lifecycle handoff separately tested; other cooperative families remain |
| 33 | Reject stale operation atomically | I: late atomic refusal, stale revision and replay across composed candidates; no durable transaction |
| 34 | Warlock/Bard and unrelated progression | R: full existing suites |
| 35 | Character/combat regression | R: full existing suites |
| 36 | Historical source preservation | R: narrow explicit profile assertions plus full source equality for remaining fields |
| 37 | Catalog and promotion ledger | R: strict audit, split validation, Python suites |
| 38 | No parallel engine | Code review: no new companion-specific statistical/advancement/combat/persistence engine; full audit remains contingent on completion |

## D10 owner rulings

These remain unresolved. Recommendations below are proposals, not adopted defaults.

| Ruling | Consequence / affected owners | Alternatives and recommendation | Scope |
|---|---|---|---|
| Numerical scaling | Effective creature projection/advancement; no automatic HD, proficiency or level formula | Explicit source-authored grants or general scaling table; prefer explicit source grants until a common rule is approved | Invocation/capability |
| Default command cost | Character action/resource owner and combat execution | Explicit per-procedure costs or common defaults; require explicit terms for supported procedures | Command capability |
| Default execution window | Activity/scheduler/permission owner | Immediate, explicit bounded window, or continuing; require authored window | Command capability |
| Emergency offensive autonomy | Eligibility, activity and combat authorization | Denial unless granted, or authored emergency exception; prefer explicit exception | Particular autonomy capability |
| Unequal overlapping capacity | Relationship owner and capacity composition | Maximum, additive, or explicitly composable grants; do not choose without ruling | Multiple slots / overlapping sources |
| Defeated companion slot | Relationship and health owners | Retain until release/replacement, or free automatically; recommend preserving bonded relationship pending explicit procedure | Defeat lifecycle |
| Loss of all entitlements | Advancement and relationship owners | Suspension, forced release, or explicit retention grace period; recommend explicit suspension/transition policy rather than implicit destruction | Entitlement-loss lifecycle |
| Recovery/restoration | Health, effects, resource and relationship owners | Source-specific recovery/restoration or universal resurrection rule; use authored procedures and existing health mechanics | Restoration capability |
| Incompatible replacement | Relationship and eligibility/advancement owners | Refuse, prompt alternative, or source-specific exception; prefer fail-closed with explicit compatible choice | Replacement capability |
| Native progression formulas | Bestiary/effective statistics and combat owners | Author explicit supported inputs or adopt verified common formulas; do not infer from historical SRD fields | Executable native creature coverage |

Unresolved policy choices need not prevent explicitly configured paths. Actual production grant routing, owner receiving, lifecycle and command execution are independent blockers even if all optional default rulings remain deferred.

## Consumer receiving requirements

The existing combat-foundation consumer handoff (2026-12-05) identifies the following pinned owner boundaries; the external repositories were not revalidated in this implementation:
- Character Sheet: PostgresCharacterStateStore.cs (CommitVerifiedIntegerBatchAsync, ApplyInventoryTransactionAsync, GetMagicCastAsync), NativeMagicOwnerService.cs, existing native-health-rest-persistence contract. Extend actual owner snapshots with verified acquisition decisions, relationship/individual state and occurrence-keyed health/conditions/resources; verify revisions and exact receipt claims. Individual transactions do not establish multi-owner atomicity.
- Block Initiative: InitiativePreviewEndpoints.cs and encounter-storage.ts. Provide actual authoritative encounter ownership, distinct creature actor identities, existing scheduler boundary/activation checks and receipt-protected command/expenditure/consumption. A browser local-storage preview is not proof of durable settlement.
- Site: ToolDelegationCapabilities.cs, ToolHostApiController.cs and existing tool-authentication contract. Extend only existing owner-operation authorization where necessary; no new service authentication handshake.
- Existing combat execution envelope and typed settlement architecture must coordinate owner costs, companion activity, effects, permission consumption and receipt claims. No durable multi-owner atomic commit has been demonstrated. Until such a receiver exists, a candidate is not a committed operation.

## Initial integration validation

Local GitHub network resolution failed and the local environment lacked dotnet; actual validation executed in non-deploying GitHub Actions. Final code revision `0f1b467a0ac1855308fd5b07eafaf1a68305ebbf`, run [48243043341](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48243043341), job 148094587370, completed successfully. Actual logs:

| Check | Result |
|---|---|
| dotnet restore RulesCore.slnx | Pass |
| dotnet build RulesCore.slnx -c Release --no-restore | Pass, 62 warnings, 0 errors |
| Focused Mechanics filter FullyQualifiedName~NativeEffectiveCreatureTests\|FullyQualifiedName~NativeRecipientFeatureGrantsTests\|FullyQualifiedName~NativeCompanion | 24 passed, 0 failed, 0 skipped |
| dotnet test RulesCore.slnx -c Release --no-build: Mechanics | 3243 passed, 0 failed, 0 skipped |
| Same: Host | 227 passed, 0 failed, 0 skipped |
| python3 tools/audit_native_baseline.py --native data/rulesets/first-party-001/native --strict | Pass, 2042 records |
| python3 tools/validate_ruleset_split.py | Pass |
| python3 -m unittest discover -s tests -p 'test_*.py' -v | 826 tests, OK |

Focused tests are a subset of the full suite, not additional test totals. Full suite totals 3470 .NET and 826 Python. There were 62 build warnings; no claim is made that warnings were individually resolved. Earlier corrected baseline `e8871d92aca3eba8c545e4f49d05fa376dad5ed8` passed [48242116058](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48242116058) (22 focused, 3241 Mechanics, 226 Host, 826 Python, 62 warnings). Receipt and bridge commits also passed [48242539857](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48242539857) and [48242852743](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48242852743) respectively. The final code run includes the added host and Mechanics integration fixtures. No production consumer acceptance or deployment was performed.

## Readiness and recommendation

D1 is complete. D2–D7 now include substantial bounded mechanical integration: canonical receipt-backed grant application, shared numerical/health/resource inputs, spell access and casting lifecycle, automatic multiclass and existing elective receipt integration, explicit roster selection, independent lifecycle and replacement candidates, additive receiving after ordinary committed advancement, paid command receiving and delegated cooperative Skill checks. They remain partial. Real executable native creature conversion, general recipient effect and durable state materialization, complete source-specific lifecycle, authoritative shared initiative and other cooperative effects, and actual atomic owner receiving are not complete. Retain the branch; do not merge into integration target or main, deploy, or initiate Pact of the Chain redesign on the assumption the shared system is complete. The authoritative design remains unchanged; bounded schema/receiving decisions and unresolved rulings are implementation evidence, not adopted universal mechanics.
