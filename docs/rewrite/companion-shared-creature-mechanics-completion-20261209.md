# Workstream A — Shared creature mechanics and effective creature projection

Date: 2026-12-09

Status: implemented and tested foundation; partial mechanical coverage, integration acceptance outstanding. Do not merge or deploy.

Repository: LegendMaster03/dorks-and-dice-rules-core
Development branch: feature/companion-shared-creature-mechanics-20261209
Integration branch: feature/companion-system-20261209
Verified starting revision: 6582f19812c2da5a114e8e376a1fa62a37aaa3b0

## Scope and architecture

The existing NativeCreatureProjector retains its preliminary definition projection. ProjectEffective(NativeEffectiveCreatureRequest) adds an ordinary individual creature projection. This is not a new companion type or a character-creation pathway. Native creature source normalization and statistical composition are separated from feature acquisition, relationship authorization and state ownership. No new persistence, HTTP endpoint, authentication, advancement, command authority or Pact of the Chain behavior was introduced.

Reviewed the approved companion-system design and associated combatant-model, combat-owner, integrated acceptance and ruleset-first records, along with the existing character/creature projectors, native mechanics contracts, health, combat, resources, skill, competency, condition and equipment components. Source edition values are not authoritative merely because a monster definition contains them.

## Files and commit sequence

- src/RulesCore.Mechanics/NativeCreatureProjector.cs — existing projection entry point extended, preliminary ability arithmetic shared.
- src/RulesCore.Mechanics/NativeEffectiveCreature.cs — typed inputs/results, source-neutral arithmetic and ordinary creature projection composition.
- tests/RulesCore.Mechanics.Tests/NativeEffectiveCreatureTests.cs — five focused fixture tests.
- data/rulesets/first-party-001/native/bestiary/owl.json and wolf.json — partial native normalization of explicit facts.
- .github/workflows/companion-shared-creature-validation.yml — isolated branch build, test and catalog validation; no deployment or write permission.
- docs/content-promotion/promotion-ledger.json — exact documented source divergences for owl/wolf only; no changes to working evidence.
- This report — reconciliation record and integration handoff.

Implementation commits:
- cdbb2b1dd5b4b1d26f9c0692a966f79828382c75 — occurrence projection and shared arithmetic.
- c163dc3bde84d30339db27dc5d94e8a40b28ad05 — typed training contribution consumption and layered input extensions.
- ff0c5d9b9164f30d8515927a8ed3d8e9e3b37a65 — representative records, focused tests and validation workflow.
- This report and ledger correction are committed together as a subsequent documentation-only correction; identify the final branch SHA using git rev-parse HEAD or the GitHub branch ref. A commit can not embed its own SHA.

## Effective projection contract

NativeEffectiveCreatureRequest pins RulesetId and Fingerprint, independently identifies DefinitionId and OccurrenceId, and takes actual ConditionIds. The definition's explicitly normalized definition.nativeEffectiveProfile is read with strict typed JSON deserialization; absent native fields are unknown, not assumed zero. Permanent, Applicable, Equipment and Temporary layers carry already resolved NativeCreatureStatisticInputs. These are arithmetic inputs, not a second feature grant declaration or acquisition contract. They may supply ability additions, minima and derived bases; defense contributions; movement replacements; additional HP and native die pools; resolved BAB and proficiency replacements; resource entitlements; and source occurrence keys. Conflicting replacements and unclassified overlapping defenses remain unresolved. Ability calculation applies a resolved base, additions and the highest applicable minimum. This ordering and input representation are proposed integration details, not new source-edition rules.

Existing typed NativeCharacterSkillProficiencyGrant, NativeCharacterSkillModifierGrant and NativeCompetencyTrainingGrant inputs are accepted without character creation. ApplicableRecipientOccurrenceId must match the projected occurrence when applicable contributions are present. Skill duplicate selections use the existing composer. Functional anatomy and complete native equipment qualification coverage must be supplied by the appropriate trusted owner; neither is inferred. This is an in-process trusted composition contract, not a public request body.

NativeEffectiveCreatureProjection returns catalog identity, definition and occurrence identity, status, Values (NativeNumeric), pre-condition typed DefenseContributions where available, NativeHitDieEntitlement pools, NativeResource entitlements (Current = null), NativeOrdinaryAttackOption natural-attack accuracy candidates, issues, native size and sensory ranges, verified equipment qualifications and submitted contribution occurrence keys. Keys are provenance references, not a claim that every submitted contribution was applied. Unknown or conflicting dependencies fail closed. The aggregate status remains partial until capability coverage is complete; a missing native profile is unsupported. There is no persistent HP, resource balance, condition ledger, independent creature advancement or authorization in the projection. Individual die-pool keys include the occurrence identity; maximums are independent of current values. The owner must retain and validate state rather than reset it on projection.

## Shared functionality and character integration

NativeStatisticArithmetic exposes AbilityModifier, MaximumHitPoints and TrainingTotal as source-neutral helpers. The preliminary and effective creature projectors use shared ability arithmetic. HP uses explicit base gains plus Constitution modifier times die count plus approved additional HP; no automatic die rolls, owner-level-to-HD rule, imported HP average or guessed floor. Training uses resolved contribution arithmetic, not character advancement.

Existing native mechanics reused include:
- NativeDefenses and NativeConditionEffects for Normal, Touch and Flat-Footed AC and condition handling.
- NativeConditionEffects.MovementSpeedFactors for movement and NativeCombatActivityResolution for tested movement expenditure.
- NativeCombatAttackModifiers.ResolveProjectedProgression and existing NativeCombatAttackResolver for natural accuracy and hit evaluation, with verified functional anatomy.
- NativeSkillProficiencyContribution.Evaluate, NativeCharacterTrainingComposer.ComposeSkillProficiencies, NativeCompetencyTraining.CombineValidated and NativeCompetencyRankNames.
- NativeHitDieEntitlement, NativeHealthState/NativeHealthResolution, NativeResource and NativeResourceResolution for independent occurrence state and resource transitions.
- Existing resolved NativeEquipmentQualificationProjection, passed through only for the matching catalog.

NativeCharacterProjector is deliberately unchanged to avoid concurrent edits with Workstream B. At integration, replace the ability-modifier calculation (baseline around line 167) with NativeStatisticArithmetic.AbilityModifier; replace the HP summation (around 959–980) with MaximumHitPoints, retaining the character-side validation and issue handling; replace the final skill/competency arithmetic (around 1051–1140) with TrainingTotal, preserving armor adjustments, and reconcile equivalent save arithmetic (around 437–470). Review overflow and existing error semantics before substituting. Extract the existing fixed-skill-modifier composition (around 615–655) and the corresponding effective-creature composition to a shared helper; at present the same one-grant policy is expressed separately, so complete consolidation of that logic is still outstanding. Preserve B's acquisition edits. No claim that character projection already invokes these new helpers.

## Representative native definitions and evidence reconciliation

Owl: six explicitly recorded ability scores, tiny size, 5-foot walking speed, 60-foot flying speed, 120-foot darkvision.
Wolf: six explicitly recorded ability scores, medium size, 40-foot walking speed, 60-foot darkvision.
The only authoritative-record difference from preserved working evidence (after the existing baselineStatus/statBlockFoundationId normalization) is /definition/nativeEffectiveProfile in each record. These fields are explicitly transcribed source facts, not calculated source-edition mechanics. Existing source actions, traits, AC, HP, skill values and prose remain unchanged and unexecuted. No companion metadata is required by the projection. Owl and wolf do not yet have native executable attacks/defense/HP coverage.

The focused tests use synthetic native runner and winged monsters with explicitly authored, differing movements, native defense inputs, natural attack candidates, native die gains and resource entitlements. Fixture numbers are test inputs, not production balance rulings. Tests exercise ordinary creature occurrence, independent state and hit dice, changed ability/derived statistics, attack/health/resource/activity resolver calls, existing typed training, missing anatomy and unconverted source refusal, conflicts and arithmetic edge cases. This is not a complete production creature execution acceptance test.

## Workstreams B, C and D

B owns acquisition, applicability, repeatability, recipient and provenance. Observed B's NativeApplicableRecipientGrant in feature/companion-feature-grants-20261209: filter for the actual bound creature recipient occurrence, then use its SkillModifier(), SkillProficiency() and CompetencyTraining() adapters. Retain B's Provenance and OccurrenceKey outside the projection and supply exact source keys for traceability. A does not decide whether a grant was earned or deduplicate acquired features. B's current authored effect vocabulary covers typed training and capability references; other stat/resource/equipment/movement effects need authoritative typed adapters before they are used. A capability reference alone does not activate a procedure. No direct compile dependency on the parallel B branch is introduced.

C supplies the verified occurrence identity, relationship eligibility, actual condition state, functional anatomy, equipment and resolved applicable grants. C owns relationship commands and permissions, actor/provider bindings and existing persistent state owner coordination. Join NativeHealthState and resource balances to the same occurrence; validate maximum changes and preserve current HP, HD availability and balances without accidental refill. Use the projected defense contribution map with actual condition IDs in the attack resolver, not effective AC plus conditions a second time. For movement resolution supply pre-condition movement base and actual conditions; use the fully resolved movement ceiling for expenditure. The natural accuracy candidate is a preview and already incorporates numeric condition adjustment; verified combat must rederive from source inputs with the actual policy and must not apply the same condition contribution twice. Do not turn preview into an execution receipt. Existing NativeCombatActivityState uses the occurrence identity as ActorId; no companion combatant classification. Verify actual activity and grant authority at execution.

D must reconcile the shared arithmetic call sites and fixed-modifier composition, the B-to-A adapter, C owner/state bindings and exact catalog fingerprint, then test all streams together. Do not introduce another grant schema or ownership system. No integration branch or main modification was made by this assignment.

## Outstanding coverage and owner review

- Native creature type/inheritance normalization, explicit type-derived BAB and saving progression, die-gain policy and native production creature natural damage/attack profiles remain unresolved. Do not infer them from CR or imported formulas. Creature type inheritance and historical BAB/save conversion are already identified as unresolved in the native creature-type design.
- Natural weapon accuracy candidates are not complete attacks. Verified damage settlement, capability-driven activity authorization, magic access, inherent trait execution, resistance/immunity projection, special movement, and equipment-effect resolution are not implemented end to end here. Senses are explicit range facts, not a complete perception system.
- Equipment qualification is accepted from its existing trusted owner rather than recalculated from incomplete creature anatomy or inventories. Full source-normalized creature training is not supplied for the real examples.
- Statistical layer shape, replacement/addition/floor ordering, conservative overlap handling, status vocabulary and owner materialization/adapter behavior should be confirmed during integration. No new mechanical rule is inferred when authority is missing.

Acceptance disposition: ordinary native fixture projection, independent occurrence/state, applicable typed contribution arithmetic, derived updates, existing ordinary attack/defense/health/resource/activity integration, unsupported reporting and character regression are demonstrated in the focused or full .NET tests. Full real-creature executable coverage, verified owner combat settlement, complete character arithmetic consolidation and B/C cross-stream acceptance are not demonstrated. This is a partial foundation, not approval to integrate or deploy.

## Actual validation

Local checkout was unavailable due to GitHub DNS/network access, and the local environment lacked the .NET SDK. Validation ran in GitHub Actions on implementation commit ff0c5d9b9164f30d8515927a8ed3d8e9e3b37a65, run 48236399755.

- dotnet restore RulesCore.slnx — passed.
- dotnet build RulesCore.slnx -c Release --no-restore — passed, 62 warnings, 0 errors.
- dotnet test tests/RulesCore.Mechanics.Tests/RulesCore.Mechanics.Tests.csproj -c Release --no-build --filter FullyQualifiedName~NativeEffectiveCreatureTests — 5 passed.
- dotnet test RulesCore.slnx -c Release --no-build — 3,224 Mechanics + 226 Host passed, zero failed or skipped (focused tests included in Mechanics count).
- python3 tools/audit_native_baseline.py --native data/rulesets/first-party-001/native --strict — passed; 2,042 records, no candidate records, duplicate IDs or invalid records.
- python3 tools/validate_ruleset_split.py — failed on exactly the two unrecorded native profile divergences (monster.owl, monster.wolf). Corrected by the two precise promotion-ledger entries in the same commit as this report. The exact changed paths were independently compared to the preserved working JSON. The validator and working records are untouched. A new CI run is required to verify the correction.
- python3 -m unittest discover -s tests -p 'test_*.py' -v — skipped by that failed run; not yet verified.

Workflow URL: https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48236399755

Integration: review the final development branch diff and its CI status; resolve remaining A/B/C/D issues and run the same full validation on the combined branch before requesting owner approval. Do not merge or deploy on the strength of the initial .NET pass alone.
