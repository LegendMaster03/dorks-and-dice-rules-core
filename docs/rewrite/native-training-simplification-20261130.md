# Native training simplification — approved 2026-11-30

## Rules decision

Native Skills: governing ability modifier, applicable proficiency contribution, and other authorized modifiers. No Skill ranks, rank allocation, or rank entitlements. Preserve families, specialties and composite relationships. Retired rank inputs must not affect totals.

Native Competencies: independent persistent level, starting at zero, with explicit level increases. No proficiency state, proficiency bonus contribution, duplicate-proficiency-to-level conversion, or proficiency prerequisite. Applicable activity procedures may use a task ability and other authorized modifiers; the persistent level does not depend on them.

These decisions apply to first-party Dorks & Dice, not historical imported rule profiles.

## Initial implementation boundary

This draft changes native projection, catalog capabilities, the Competency reducer and the existing Human rank entitlement projector. Legacy input fields remain readable during transition but must not contribute retired effects. Explicit authored level grants remain unchanged; retired proficiency grants do not become level grants. Old proficiency prerequisites report unresolved rather than treating them as satisfied.

## Required follow-through before merge

- Audit every authored native Skill rank or Competency proficiency grant, choice, prerequisite and duplicate policy. Redesign Adaptable Learning and affected sources individually; do not automatically replace grants with bonuses or levels. Until a replacement is approved, label retired benefits explicitly.
- Reconcile Life Experiences choice discovery and source validation, manifestation/influence writers, verified training composition, Origin facet metadata, endpoint schemas, and native catalog validation. Remove retired grant pathways and compatibility fields where safe; preserve historical external profiles.
- Decide migration handling for existing saved records without deleting data or automatically converting retired grants. Explicit allocated Competency levels are retained; levels previously derived only from duplicate proficiency must not be recreated.
- Integrate Character Sheet input mutation validation, projection, details, editing controls, guidance and saved-state handling. Review any other native consumers.
- Replace tests asserting retired behavior with tests of the approved current mechanics. Verify all applicable CI and integrated browser tests against exact coordinated revisions. This initial branch is not merge-ready.
