# Native Skill governing abilities — 2026-11-29

**Historical snapshot:** The later [approved supernatural consolidation](skill-supernatural-consolidation-20261129.md) supersedes the separate identities for Spellcraft, Psicraft, and Knowledge (Psionics). The [subsequent approved retirements](skill-audit-approved-retirements-20261129.md) further supersede several identities. The [animal interaction consolidation](skill-animal-interaction-consolidation-20261129.md) subsequently retires Animal Empathy. The [communication and interpretation review](skill-communication-interpretation-review-20261129.md) subsequently retires Innuendo, Read Lips, and Decipher Script. The counts and table below describe the earlier governing-ability correction only.

The owner clarified that existing Skills retain the original edition's governing ability until deliberately revised. This catalog correction changes only the missing `defaultAbility` fields. The preserved working snapshot is unchanged.

All 81 native identities were inspected: 51 already specified an ability and 30 omitted it. Existing Skill families, independently ranked children, and composite parents are unchanged. The 5.x definitions and specialty families retain their existing governing abilities.

| Native ID | Governing ability |
| --- | --- |
| `skill.animal-empathy` | charisma |
| `skill.appraise` | intelligence |
| `skill.autohypnosis` | wisdom |
| `skill.balance` | dexterity |
| `skill.climb` | strength |
| `skill.concentration` | constitution |
| `skill.decipher-script` | intelligence |
| `skill.escape-artist` | dexterity |
| `skill.gather-information` | charisma |
| `skill.hide` | dexterity |
| `skill.innuendo` | wisdom |
| `skill.intuit-direction` | wisdom |
| `skill.jump` | strength |
| `skill.knowledge-psionics` | intelligence |
| `skill.listen` | wisdom |
| `skill.move-silently` | dexterity |
| `skill.open-lock` | dexterity |
| `skill.psicraft` | intelligence |
| `skill.psionics` | intelligence |
| `skill.read-lips` | intelligence |
| `skill.ride` | dexterity |
| `skill.scry` | intelligence |
| `skill.search` | intelligence |
| `skill.spellcraft` | intelligence |
| `skill.spot` | wisdom |
| `skill.swim` | strength |
| `skill.the-planes` | intelligence |
| `skill.tumble` | dexterity |
| `skill.use-magic-device` | charisma |
| `skill.use-psionic-device` | charisma |

Sources: retained `data/reference/srd/structured/skills.json`, `data/reference/skill-reconciliation-audit.json`, and `data/conversions/skill-name-mappings.json`; D&D 3.0 Player's Handbook skill list (https://dnd.arkalseif.info/skills/rulebook/players-handbook-30--106/); D&D 3.5 SRD skill descriptions (https://www.d20srd.org/indexes/skills.htm) and psionic class skill definitions (https://www.d20srd.org/srd/psionic/prestigeClasses/elocater.htm and https://www.d20srd.org/srd/psionic/prestigeClasses/psionUncarnate.htm).

The catalog contains both Knowledge (Psionics) and Psionics; the existing import mapping identifies the latter with Knowledge (Psionics), which uses Intelligence. Both identities retain that governing ability for now. Whether these identities should be consolidated is outside the assignment; no identity has been removed or repurposed. Innuendo, Intuit Direction, Read Lips, Scry and Animal Empathy refer to earlier 3.0 material, not exclusively 3.5.

The promotion ledger records a narrow, exact `/defaultAbility` divergence for each amended identity against the immutable provisional working mirror. No additional source-data differences are allowed by this change.
