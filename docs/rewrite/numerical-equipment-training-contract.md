# Numerical equipment training — implementation contract

Status: numerical coverage and grant arithmetic implemented. Source intake consolidation and class-specific schedules remain pending.

Every canonical equipment type resolves one training level. Zero is untrained, one proficient, two first mastery, and displayed mastery is max(0, level - 1). No separate group level, bitmask, or persisted mastery entitlement. A linked ordinary or magical item uses the same type.

An earned source grant has one positive minimumLevel or advancement. An omitted amount is an ordinary minimum of one. Use the highest minimum plus the sum of distinct applicable advancements. Distinctness is (source definition, earned occurrence, authored grant ID), evaluated per equipment type. Multiple selections or paths to the same weapon do not multiply a single grant; different earned grants accumulate. A single advancement from level zero reaches level one. Explicit prerequisites, such as the current counted mastery choice's proficiency requirement, are separate from arithmetic. Conflicting amounts for one grant fail closed. Integer overflow fails closed; no gameplay cap is imposed.

The common existing qualification source parser now accepts the amounts on fixed and counted choice entries, including group targets. It currently reads the existing equipmentProficiencyGrants block; the remaining weaponMasteryGrants intake supplies +1 advances to the same reducer. These are transitional implementation paths, not parallel authoritative training systems or a requirement to preserve legacy content. Consolidate them into a single source authoring and selection contract in the next increment. The old coverage flags are removed; both existing coverage endpoints return the same numerical result with unified provenance and derived proficient/masteryLevel values. No backwards-compatible mask is maintained.

Only duplicate ordinary specific-tool minimum-one grants qualify for the existing alternate-tool choice. Numerical advancements and higher floors are never converted into a different tool proficiency.

The equipment-training coverage response also returns a derived catalog trait projection from the same effective training level. It supplies no handling or material fact assertions; conditional applicability may remain unresolved. Trusted actual-item composition can supply verified facts through the internal resolver. Trait inheritance consumes effective training for the item type. Activation and specific trait unlock requirements remain separate from training level. The current increment does not authorize new combat effects, class schedules, or handling rules.

Example (current source parser):
```json
{"equipmentProficiencyGrants":{"fixed":[
  {"id":"training","targetId":"equipment.group.weapon.martial","minimumLevel":1},
  {"id":"sword-practice","targetId":"equipment.group.weapon.family.sword","advancement":1}
]}}
```

The equipment-qualification-contract.md describes the shared identity and selection contract. This document and equipment-trait-inheritance-contract.md govern current numerical training and trait inheritance.
