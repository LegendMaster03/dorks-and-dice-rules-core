# Core Companion Relationships — Workstream C implementation report

Date: 2026-12-09  
Base: `6582f19812c2da5a114e8e376a1fa62a37aaa3b0`  
Development branch: `feature/core-companion-system-20261209`  
Integration target (not merged): `feature/companion-system-20261209`

**Status: partial implementation; owner integration and .NET validation outstanding.** The implementation candidate immediately preceding this report is `2f0e5a1142ea8e30c1698f515d112d791a551aa7`. The report-only commit is subsequent. Do not treat this branch as integrated or release-ready.

## Implemented relationship-specific slices

| Objective | Candidate implementation | Remaining boundary |
| --- | --- | --- |
| C1 entitlement | Earned occurrence references, descriptive integration degree, independent eligibility, procedure/autonomy/command/cooperation/grant-selector/extension references; explicit attachment of later eligible earned sources to the same relationship. | B must supply verified acquisitions and bind applicable recipient grants. No production authority adapter. |
| C2 eligibility | Explicit IDs, type, size, maximum CR/HD, required and prohibited capability IDs, template IDs; three-state result; known empty capabilities are distinct from unknown. | A/catalog owner must supply actual supported structured evidence; native source strings and capabilities are not guessed or parsed by C. |
| C3 capacity | One maintained, deployed and directed participant per individual command by default; explicit character-scoped increases; independent limits; dismissed bond retains its maintained slot; duplicate relationship/individual identities rejected. | Canonical complete roster and capacity grant provenance supplied by owners. Unequal explicit limit profiles require reconciliation; no stacking rule invented. |
| C4 identity | Distinct character, relationship, creature definition and occurrence, invocation occurrences, bonded/ephemeral configuration, deployment and optional manifestation-state reference. | Persistent creature/manifestation state and catalog/encounter mapping belong to existing owners. |
| C5 lifecycle | Revision-checked relationship candidates for acquisition, bonding, deployment, withdrawal, dismissal, return and release, with explicit procedures and owner authority. Later attachment preserves the individual. | Recovery/restoration/replacement intentionally return integration-required; ephemeral withdrawal/dismissal/return are unresolved; physical movement, manifestation, costs and state transitions require owner receiving. Loss-of-entitlement/defeated-slot policies remain open. |
| C6 autonomy | Deployed routine movement, communication, behavior and nonoffensive self-preservation permission; explicit applicable activity permission for other categories. | Existing owners must classify actual activity and verify capability, training, communication, conditions and cost; no public activity classification or new unconditional action. |
| C7 commands | Authored command scope, activity kind/source, allowed native payments, communication/restriction and cost-procedure references; immediate, single-activity, turn-limited and continuing owner-issued authorization contracts. PlanUse checks scope, timing, consumption, target and receipt evidence and calls existing NativeCombatActivityResolution.Plan. | Issuance, actual owner cost settlement, expiration/replay enforcement, complete roster/command capacity and atomic receipt/effect receiving need integration. Continuing receipt identity must be verified by the owner on each use, not merely accepted as a string. |
| C8 cooperation | Seven capability families and explicit eligible capability-ID permission query. | Actual multi-participant mapping, costs and coordination with typed activity resolution are not implemented; no hypothetical class powers. |
| C9 combat | Existing per-actor activity settlement; rejects start/end/expiry activities as command uses; no action/turn creation. | Shared initiative scheduling, full event and owner execution envelope integration and runtime Standard/Block acceptance remain outstanding. |

No changes to Pact of the Chain, class progression, health/resource storage, initiative engine, catalog creature definitions, or public authentication/persistence. No parallel creature or advancement engine.

## Contracts and integration

- `NativeCompanionCreatureFacts` is a relationship eligibility input adapter, not an effective creature projection. A supplies the supported facts for the verified catalog and individual; null evidence is unresolved.
- `NativeCompanionEntitlement` references the exact B acquisition occurrence. B supplies canonical current earned source, explicit access, eligibility, procedure/command/capability and grant selector definitions. A/B and the owner resolve actual effects and recipient occurrence; do not treat caller-submitted IDs as earned.
- `NativeCompanionRelationshipState` is an owner-loaded relationship snapshot. `NativeCompanionLifecycle.Plan` and `NativeCompanionInvocationAttachment.Plan` return candidate replacements, not persistent state. Existing owner implementations must verify identity, scope, canonical definitions, expected revisions, complete roster, applicable requirements, receipt uniqueness and all related cost/effect handoffs in the existing receiving transaction. No new service or database.
- `NativeCompanionPermissions.PlanUse` receives an owner-issued authorization and actual existing companion combat activity state. It does not issue authorization or charge the character. Verify issue/recurring owner cost procedures and receipts using existing typed settlement; commit all related changes, authorization consumption, activity replacements, receipts and underlying effects atomically or reject. Use the existing combat execution envelope and actor/checkpoint mappings when wiring the actual receiver. Do not infer actor identity from owner or definition IDs.
- `NativeCompanionPermissions.AllowsDeployedAutonomy` and `AllowsCooperation` are permission queries only. The underlying owning system resolves activities and validates exact participant/target/cost evidence.
- Native `exclusive-companion-paths.json` is reconciled to the approved capacity rule. Retains historical class-specific alternatives without activating future classes; ordinary unrelated creatures do not count. This is native policy data, not a claim of executable catalog-to-owner wiring.

## Files changed

- `src/RulesCore.Mechanics/NativeCompanionRelationships.cs`
- `src/RulesCore.Mechanics/NativeCompanionLifecycle.cs`
- `src/RulesCore.Mechanics/NativeCompanionPermissions.cs`
- `tests/RulesCore.Mechanics.Tests/NativeCompanionRelationshipsTests.cs`
- `tests/RulesCore.Mechanics.Tests/NativeCompanionLifecycleTests.cs`
- `tests/RulesCore.Mechanics.Tests/NativeCompanionPermissionsTests.cs`
- `data/rulesets/first-party-001/native/exclusive-companion-paths.json`
- `tests/test_selected_shared_advancement_and_npc.py`
- This report.

## Validation and acceptance

Actual executed commands:

```sh
git ls-remote https://github.com/LegendMaster03/dorks-and-dice-rules-core.git refs/heads/feature/companion-system-20261209
# exit 128: Could not resolve host: github.com
command -v dotnet
# no executable in PATH; no SDK at checked standard locations
# In an isolated directory containing the exact four files below:
python -m unittest discover -s tests -p 'test_selected_shared_advancement_and_npc.py' -v
# Ran 3 tests; OK
```

The isolated policy test used files read from the development branch through GitHub and copied into the local test directory. Their Git blob hashes were checked with `git hash-object` against the returned repository blob SHAs:

| File (relative to native/ except test) | Exact blob SHA |
| --- | --- |
| exclusive-companion-paths.json | 8e0942d4cc9030569c24bf3e6952de2329509039 |
| level-bands.json | 9660f72f4162fe38604765ac2d9ae795eff03446 |
| npc-monster-casting-resources.json | c8d005199fce31f3e82a238ab594d2b94f44d596 |
| tests/test_selected_shared_advancement_and_npc.py | 4d2a6606c7ef7c16976cf19b18b3b6cae3fe7651 |

GitHub comparison confirmed the implementation candidate was 11 commits ahead, zero behind the assigned starting revision. No push-triggered workflow run was returned for the checked candidate.

The new C# tests are **authored, not executed**. They cover access and ordinary-definition identity, per-source eligibility including unresolved evidence, default and explicit capacity, lifecycle continuity and denied transitions, late attachment, autonomy/cooperation permissions, scoped single-use and continuing commands, recurring receipt requirements, and ordinary action settlement under both experimental action policies. Test doubles exist only in tests. No actual runtime health/resource persistence or initiative acceptance has been demonstrated. Full Mechanics, Host, catalog and regression validation could not run in this environment. No compilation or CI success is asserted.

On a checkout with the repository toolchain, run the existing Mechanics and Host test projects and all catalog/Python validation from the repository's workflows. In particular:

```sh
dotnet test tests/RulesCore.Mechanics.Tests/RulesCore.Mechanics.Tests.csproj --filter FullyQualifiedName~NativeCompanion
dotnet test tests/RulesCore.Mechanics.Tests/RulesCore.Mechanics.Tests.csproj
python -m unittest discover -s tests -p 'test_selected_shared_advancement_and_npc.py' -v
```

The exact Host and comprehensive catalog workflow commands should be taken from the actual checkout, not inferred from incomplete connector excerpts.

## Remaining rulings and acceptance blockers

1. Resolve unequal simultaneous capacity grants without inventing acquisition-order precedence. Verify defeated-slot and lost-access handling, ephemeral continuity and source-specific restoration/replacement before enabling them. Deployment/return/withdrawal mappings in the bounded planner are candidate mappings for expressly authorized procedures, not universal magical storage rules.
2. Reconcile A's native creature facts with C's eligibility inputs and B's earned occurrence/provenance and recipient-binding contracts. Validate real ordinary catalog definitions rather than relying solely on synthetic facts.
3. Wire owner-authorized command issuance, actual costs and expiry/consumption and complete owner atomic settlement; prove non-replay, no duplicate payment, recurring cost and actual restriction checks. The current receipt-reference checks alone are insufficient for production.
4. Wire actual existing Standard and Block Initiative scheduling and typed owner receiving without new turns or refreshes. Implement actual cooperative participant coordination on demand through the existing mechanical systems.
5. Test restoration/replacement via existing Health and recipient grant rules; preserve earned applicable grants but never copy the old individual's personal state. Run full .NET and catalog validation before considering integration.
6. No universal Bonus Action cost, next-turn command window, automatic offensive emergency permission, or independent companion progression has been selected.

Integrate only after review with A/B and validation. No merge, deployment or future companion-class implementation performed.
