# Rules Core documentation

Rules Core's current implementation is the native, ruleset-first service on `main`. This index separates operational contracts, evolving game design, and historical evidence.

## Current implementation and operational contracts

- [Architecture](architecture.md) — native runtime, content authority, API surfaces, authentication, and service boundaries.
- [Native mechanics API](native-mechanics-api.md) — current versioned mechanics routes and their authorization/evaluation boundaries.
- [Authenticated native catalog](native-authenticated-consumer-catalog.md) — Site-authenticated catalog queries.
- [Private tunnel deployment](private-tool-tunnel-deployment.md) — Rules Wiki ingress isolation and deployment topology.
- [Server-Timing](server-timing.md) — instrumented request timing contract.
- [CI and native content validation](rewrite/ci-validation-boundary.md) — which checks apply during active rules development.
- [Repository README](../README.md) — build, test, and manually authorized deployment.

The authoritative gameplay definitions are in `data/rulesets/first-party-001/native/`; documentation describes those rules but does not activate them. `working/` and `reference/` are not runtime fallbacks.

## Governing table authority

**Across the entire Dorks & Dice tabletop system**, first-party rules provide coherent defaults that a table may customize. DM rulings, homebrew, and campaign choices should remain distinguishable from first-party rules, but departures from the defaults are not intrinsically invalid. This principle is recorded in the [living native rules design specification](rewrite/native-rules-design-specification.md#governing-design-principle--the-rules-are-a-framework-not-a-constraint-on-the-table), which applies beyond any individual subsystem.

## Living game design and integration

- [Native rules design specification](rewrite/native-rules-design-specification.md) — approved choices, proposals, and unresolved decisions; proposals are not automatically operative rules.
- [Native equipment qualifications](rewrite/equipment-qualification-contract.md) — equipment proficiency and Weapon Mastery entitlement evaluation.
- [Competency baseline](rewrite/native-seed-skills-and-competencies.md) and [competency mechanics slice](rewrite/competency-baseline-v1.md) — consult alongside the latest native data and development branch; the design is still evolving.
- [Character Origins equipment integration](rewrite/character-origins-equipment-integration.md) — active integration work, not a completed migration.
- [Warlock modular alpha review](content-promotion/warlock-modular-alpha-0.3.1.md) — test-slice decisions; source analyses and unresolved proposals remain under `rewrite/`.
- [Continuous content promotion](content-promotion/README.md) — promotion policy and a dated audit snapshot.

Many `rewrite/` files are *research or decision records*, not current API specifications. A historical cross-edition comparison is not an approval of a mechanical change. Prefer native JSON and executable tests for current implemented behavior, and the living specification for unresolved game-design decisions.

## Current integrated design and receiving records

- [Generalized creature advancement](rewrite/generalized-creature-advancement-design-and-acceptance-20261211.md) — controlling design, acceptance, and bounded limitations; [Chain design handoff](rewrite/generalized-creature-advancement-chain-handoff-20261211.md) and [consumer receiving addendum](rewrite/generalized-creature-advancement-consumer-handoff-20261211.md) remain active workstream references.
- [Shared companion design](rewrite/companion-system-design-and-integration-20261209.md), [integrated Core acceptance](rewrite/companion-system-integrated-core-completion-20261209.md), and [consumer receiving handoff](rewrite/companion-consumer-receiving-handoff-20261209.md) — relationship mechanics and outstanding receiving work; consult the generalized advancement addendum for subsequent extensions.
- [Combat decision register](rewrite/combat-foundation-decision-register-20261205.md), [integrated acceptance](rewrite/combat-foundation-integrated-acceptance-20261205.md), and [consumer handoff](rewrite/combat-foundation-consumer-implementation-handoff-20261205.md) — consult current native data and tests for subsequent changes.

The superseded incremental generalized advancement reports and original companion A–C and combat A–D workstream handoffs are preserved in [the pre-cleanup documentation tree](https://github.com/LegendMaster03/dorks-and-dice-rules-core/tree/f6c02072f5f1ca6ac1d49ce37d75e29e81f37a87/docs/rewrite). Their integrated successors remain the active references. Historical checkpoints are not outstanding-work lists or independent merge instructions.

## Historical evidence retained for tooling

- `rewrite/phase-1a-native-working-ledger.json` is read by `tools/validate_ruleset_split.py` and must not be deleted as routine documentation cleanup.
- `baseline-bootstrap.md`, `competency-reconciliation-audit.md`, `mechanical-relationships.md`, and `universal-character-concepts.md` are **legacy evidence only**. They remain because `data/reference/` audit records cite them; they do not describe the native runtime.
- `rewrite/phase-1a-original-native-readme.md`, `rewrite/phase-1a-audit.md`, and original SRD staging reports explain the migration snapshot; they are not current implementation guides.
- `rewrite/native-reconciliation-statistics.json`, `rewrite/monster-legacy-feature-results.json`, and `content-promotion/promotion-ledger.json` have audit/test/script or provenance consumers. Their counts are not fixed native catalog requirements.

Temporary handoffs, obsolete phase-completion notes, legacy endpoint instructions, and superseded proposals are removed rather than copied into an ever-growing archive. Git history preserves those records. Restore a historical decision only after reconciling it with the current native ruleset.
