# Numerical equipment training — implementation contract

One numerical training level per canonical equipment type. Zero is untrained, one proficient, two first mastery, displayed mastery is max(0, level - 1). No separate group level, bitmask, or persisted mastery entitlement.

An earned source grant has one positive minimumLevel or advancement. An omitted amount is an ordinary minimum of one. Use the highest minimum plus the sum of distinct applicable advancements. Distinctness is (source definition, earned occurrence, authored grant ID), evaluated per equipment type. Multiple selections or paths to the same weapon do not multiply a single grant. A single advancement from zero reaches one. Invalid/conflicting amounts and integer overflow fail closed; no gameplay cap.

The sole native authoring block is equipmentTrainingGrants. Fixed and counted choices accept the same amounts; existing multiclass entry modes and explicit group/type selection scopes apply. Class feature sources verify their authored unlock level against the supplied parent-Class level; countByClassLevel is available for those choices. Actual source ownership remains the caller's authority responsibility. Class schedules and any further eligibility prerequisites are deferred to class design rather than retained from superseded mastery choices.

Only duplicate ordinary specific-tool minimum-one grants qualify for alternate-tool choices; numerical advancements and higher floors are never converted.

Example:

```json
{"equipmentTrainingGrants":{"fixed":[
  {"id":"training","targetId":"equipment.group.weapon.martial","minimumLevel":1},
  {"id":"sword-practice","targetId":"equipment.group.weapon.family.sword","advancement":1}
]}}
```

The authenticated equipment-training endpoint accepts rulesetId, fingerprint, sources and optional selectedChoices directly. Its coverage endpoint wraps that request in training with equipmentId. The response contains training, coverage, and traits, a derived reference projection from the same effective level. Neither endpoint accepts supplied training totals or unverified handling facts as authority. The old proficiency-only endpoint and separate mastery parser are removed in this development cutover.

Actual item composition can supply verified material and handling facts to the internal resolver. No new combat effects or class schedules are authorized here.
