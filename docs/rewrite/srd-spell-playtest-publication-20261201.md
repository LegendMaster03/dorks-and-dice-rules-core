# SRD spell reference publication for playtesting

Owner-authorized publication for the Character Sheet spell UI, December 1, 2026.

- Source: the repository's separately published, source-verified SRD 5.1 and SRD 5.2.1 packages.
- Selection: one definition per stable spell ID; SRD 5.2.1 takes precedence on shared IDs. Retain SRD 5.1-only Branding Smite and Feeblemind. This produces 341 spell identities (339 modern and two legacy-only).
- Location: `data/rulesets/first-party-001/native/spells/`. The original staged candidates remain unchanged in `working/spells/`; historical coverage and migration ledgers continue to describe their preserved sources.
- Transformation: remove only `catalogReferences`, because publisher page identities are package-local. Preserve source release, publisher URL, page numbers, attribution, CC-BY-4.0 license, official text layout, structured reference fields and any source limitations.
- Scope: reference publication for testing, not final Dorks & Dice spell reconciliation, spell-list eligibility, automatic casting, action costs, resource spending, damage or effect execution. The ordinary delegated option API continues to expose bounded reference metadata, not unrestricted source bodies.
- Public distribution remains subject to existing fingerprint-specific approval; this publication does not change distribution settings.

The split validator permits the preserved working overlap only where the published spell exactly matches the selected attributed SRD source after the package-local catalog-link removal. A corpus test independently checks completeness, uniqueness and equality against the source union.
