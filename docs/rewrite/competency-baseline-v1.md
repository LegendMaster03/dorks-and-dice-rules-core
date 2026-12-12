# Native Competency — grant and check contract

**Status:** Current native numerical contract, following the [November 30 training simplification](native-training-simplification-20261130.md). The former independent Competency proficiency and duplicate-proficiency policies are retired. Historical design evidence is available in Git history. This contract does not change external edition rules.

## Scope

A Competency represents one learned capability with a persistent, nonnegative level independent of Ability scores. Native Skills instead use their current proficiency and Ability-based mechanics without Skill ranks.

- Levels: 0 Untrained, 1 Apprentice, 2 Journeyman, 3 Expert, 4 Artisan, 5 Master, 6 Grandmaster. Core caps the effective level at 6; higher raw contributions do not confer higher levels.
- Valid, independently earned explicit level grants accumulate. The same occurrence may contribute only once.
- Associated equipment does not confer ownership, an extra bonus, or an automatic qualification. Source conversion requires an individually reviewed mapping; use the current native catalog rather than a frozen tool crosswalk.

## Checks and prerequisites

An ordinary Competency check modifier combines the applicable activity Ability modifier, effective Competency level, and applicable other modifiers. There is no independent Competency proficiency bonus. A missing activity Ability leaves the check total unsupported without invalidating the persistent level.

For magical item crafting, minimum levels 1–6 correspond to Common through Artifact rarity respectively. The applicable procedure still establishes recipe, material, equipment, eligibility and other requirements. A level does not by itself grant success, additional techniques, production speed, or material substitutions. Procedure-specific qualification is distinct from retired Competency proficiency.

`NativeCompetencyTraining.CheckPrerequisite` evaluates an explicit nonnegative minimum level against a valid native Competency identity. It reports unresolved for unknown identities or invalid requirements. The retained obsolete `RequiresProficiency` input cannot satisfy a native prerequisite.

## Grant and authority contract

`NativeCompetencyTraining.CombineValidated` aggregates already authorized occurrences. The effective grant fields are `SourceId`, unique `OccurrenceId`, native `CompetencyId`, and explicit level increment (`Ranks`). The reducer checks identities, bounded amounts and unique occurrences and rejects an invalid batch rather than providing partial training.

Retained development transport fields for Competency proficiency and duplicate-proficiency choices/policy do not contribute levels or create alternate grants. They are not current rules or supported authoring options; their coordinated removal is tracked separately.

Source ownership, eligible selections, repeatable purchases, authorization of explicit increments, and manual allocation remain the responsibility of the calling authority. A supplied identifier is not proof of entitlement.

## Character projection

For a resolved native Competency, `values[<id>.level]` includes `value`, `levelName`, and `maximumLevel`. An explicit raw earned-occurrence list, including an empty list, and an ordinary allocated training map establish the allocation split. The projection then exposes `values[<id>.earned-ranks]` and `values[<id>.allocation-maximum]` for resolved identities. A precomposed map does not establish that split. Consumers use the Core-projected level name and limits rather than deriving them independently.

## Verification

Retain regression coverage for explicit increments, distinct occurrences, order independence, invalid and duplicate grant rejection, level caps, explicit minimum-level prerequisites, independent persistent and check projections, and procedure-specific qualification. Historical proficiency conversion is not a gameplay acceptance criterion.
