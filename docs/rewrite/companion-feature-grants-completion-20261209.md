# Workstream B — recipient-aware feature grants (partial implementation report)

Baseline: 6582f19812c2da5a114e8e376a1fa62a37aaa3b0. Branch: feature/companion-feature-grants-20261209. Status: implementation candidate, **not accepted or ready to integrate**. No merge, deploy, catalog class redesign, or new persistence authority.

## Changes

- NativeRecipientFeatureGrants: typed catalog acquisition/occurrence, recipient selector, activity role selectors, persistence, per-grant binding/applicability, duplicate composition retaining every source. Supports native capability references and adapters for existing Skill modifiers/proficiencies and Competency rank grants. No new arithmetic.
- NativeCharacterProjector: explicit recipient feature acquisition collected per progression occurrence, separate from legacy personal feature IDs; conventional validated subclass selection preview supported without inventing historical decision level. NativeMechanicsContracts: optional separate read-only acquisition list.
- NativeClassDecisionPlanner: malformed directed acquisition blocks automatic decision planning; existing level receipt retained. NativeBardCharacterBinding: read directed specialization feature from verified elective presentation provenance; no new decision budget.
- Synthetic Mechanics tests; branch-specific non-deploying CI.

## Integration boundaries and proposed schema

Root `recipientGrants` is an explicit opt-in, exclusive of legacy personal mechanics on that definition. Each entry has id, recipient (character/companion/relationship), effectKind (capability/skill-modifier/skill-proficiency/competency-ranks), effectId (native identity), explicit persistence and repeatable, optional numeric amount and eligibilityKey (required for non-character recipients), executor and resourceProvider (required for capability). Capability identity is not execution authorization. Mixed recipients are separate entries. Explicit acquisition identity contains feature, class/source, class occurrence, acquisition level, decision and decision level when available. Ownership is scoped to the verified owning character projection, not the recipient.

A: consume verified applicable contributions in the shared projection and route typed training to existing composers; capability reference is not an executable ability implementation. C: provide verified binding records scoped to one owner and current relationship snapshot, one per grant and concrete recipient; validate selector, actor/provider identities, eligibility, capacity and lifecycle. Do not expose the internal resolver as a public client grant endpoint. It assumes C has validated bindings; character binding also needs owner verification. No independent relationship or projection authority added. Explicit permanent/learned/temporary grants require the respective state-owner transition; resolver withholds them instead of replaying them on replacement. Unbound/ineligible/unavailable grants remain earned. Duplicate non-repeatable effect contributions collapse for same recipient and roles; repeatable contributions retain occurrence. Existing mechanical owners must resolve distinct numerical effects and conflicting derived values.

A and B overlap in NativeCharacterProjector and NativeMechanicsContracts; preserve both changes in integrated review. Do not merge until C binds actual recipients, A applies typed inputs, and host receipt/consumer review is complete.

## Remaining gaps and owner review

This is a partial workstream, not acceptance evidence. Recipient capability execution, ability/health/defense/resource/spell/movement grant adapters, character-recipient application, full stacking integration, explicit state materialization, relationship lifecycle and replacement not implemented. Ordinary subclass selection is a preview; verified receipt integration for general elective acquisition and multi-class automatic decision planning remains incomplete. Existing Bard specialization receipt path is extended but synthetic elective end-to-end verification is still required. Automatic catalog-derived acquisition projection is not by itself receipt validation; verify existing owner history before passing to C/A. Review other legacy personal grant consumers and malformed catalog validation before enabling authored content. No actual class content changed. Schema and integration semantics (including eligibility-key vocabulary and recipient binding cardinality) are proposed implementation details for A/C/owner review. No generic progression system added.

## Validation

Local git access failed (DNS resolution for github.com); no .NET SDK in local runtime. Source edited using GitHub connector. No local compile/test results claimed. Branch-specific CI configured to restore/build solution, run focused recipient tests and full solution tests (Mechanics/Host), strict catalog audit, split validator and full Python regression suite. CI results must be inspected for the actual commit before acceptance. Commands are in .github/workflows/companion-feature-grants-validation.yml. This report intentionally records outstanding verification rather than claiming passing tests.
