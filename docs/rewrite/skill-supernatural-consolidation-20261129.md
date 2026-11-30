# Supernatural skill consolidation — 2026-11-29

**Status:** Owner-approved catalog decision. This is not a new magic or psionics subsystem. This record describes the first implementation pass; see [subsequent approved retirements](skill-audit-approved-retirements-20261129.md) for the current catalog.

Skills represent capabilities rather than contexts. Separate advancement requires sufficiently clear and meaningful gameplay applications. The theoretical/practical boundary between Arcana and Spellcraft, and between Psionics and Psicraft, is too ambiguous for ordinary adjudication.

| Retained native identity | Retired native identities | Governing ability |
| --- | --- | --- |
| `skill.arcana` | `skill.spellcraft` | Intelligence |
| `skill.psionics` | `skill.psicraft`, `skill.knowledge-psionics` | Intelligence |

The retained skills cover theoretical knowledge, practical understanding, identification, and analysis in their respective domains. Neither grants casting, manifestations, crafting permission, or item activation exceptions. Arcana retains its existing planar knowledge scope pending the separate decision on The Planes. No automatic rank conversion, stacking, migration, or new training entitlement is introduced. Source-name mappings are inert future-import evidence.

The native catalog changes from 81 to 78 entries; the competency catalog is unchanged. Historical working source mirrors remain inert and unchanged. Provisional non-Warlock class drafts are not revised or approved by this pass; historical class-skill lists remain source evidence for later redesign. Profession, Perform, Performance, Use Magic Device, Use Psionic Device, The Planes, Scry, Autohypnosis, Concentration, and other unresolved audit proposals remain unchanged. Vehicle and psionics subsystem design are deferred.

Validation: verify unique native IDs, both retained skills' governing abilities and scope, exact ledger divergences against the historical mirror, and future-import mapping targets. Full repository validation runs through existing CI.
