# Equipment content authoring readiness — 2026-12-04

Status: architecture sufficient to begin collaborative mechanical design; not a release acceptance or a claim of successful build/test execution.

## Established authoring model

- The native catalog contains 97 weapon type identities and four shield identities. Direct equipment group memberships and parent-group edges form the nonexclusive DAG. Type distinctions and provisional classifications are to be reconciled as actual statistics and capabilities are designed.
- One equipmentTrainingGrants contract supplies fixed or selected minimum levels and independent advancements. The highest applicable floor plus distinct advances gives the type's training level. Proficiency and mastery are derived; there is no parallel mastery track.
- Direct traitGrants on type, group, item, retained property or trait contribute canonical traits. Inherited routes compose training thresholds and applicability facts. Alternative routes do not duplicate effects.
- Equipment type identity is shared by linked ordinary, crafted and magical item variants. Current retained crafting properties supply additional traits through the existing crafting contract. Relative handling facts are evaluated separately from inherent properties.
- Use the existing canonical trait definition and direct inheritance mechanism. Do not create a new per-weapon progression registry, generic weapon advancement resource, or an independent combat engine.

## Design sequence

1. Agree on ordinary weapon statistics and handling/property semantics, including relative size and weight, mechanism-imposed hand requirements, alternate grip and attack configurations, and reach/range. Avoid committing a detailed attack-profile schema before the intended mechanics justify its fields.
2. Reconcile shared properties and mastery traits from the approved redundancy audit, referencing General Combat operations instead of duplicating them.
3. Design and author weapon families and individual weapons together; derive the complete progression and compare the playable identities. Keep all 97 candidates until mechanical distinctions have been considered. Revisit provisional Simple/Martial and multi-family memberships in this pass.
4. Design the four shield types using the same training and trait mechanism.
5. Integrate the actual attack profiles and trait effects, verify the complete character/inventory/API and consumer path, and run the full validation suite.

## Integration dependencies

The General Combat branch at 9239e5d6796d2eaf2d8cbfa604edb62f866b2602 supplies a shared size category difference and verified attack/damage interfaces. Its weapon qualification input remains binary at the attack procedure boundary, which can consume the derived proficient status from numerical training. A complete authoritative equipment handling assessment and live selected attack configuration are still required. Exact thresholds and physical formulas are mechanical design questions, not missing generic inheritance infrastructure.

Existing inventory item rows are not complete weapon attack profiles; do not represent type identities or source SRD facts as executable native attacks. Authored trait effects still need actual operation definitions and applicability checks. Connect the retained crafting property adapter to verified inventory state before live execution. Source-edition conversion, supplementary equipment audit and any exceptional alternate qualifications remain content reconciliation work.

The current main head observed in this review is 74f0be76d49c159f1c795ecb2e14b459d747309a. The equipment branch derives from the earlier combat revision, and the compare against main reported 66 commits ahead and 26 behind at e9ab047. Do not open an integration PR to main with unrelated combat work or silently reconcile another workstream's decisions. Coordinate and reconcile the branches before integrated acceptance.

## Validation boundary

The identity catalog and direct relationships have previously undergone structural checks. Tests exist for numerical training, inheritance, malformed references, retained properties and current handling conditions. No .NET SDK is available in the current execution environment, and the branch push has not triggered the repository's main/PR CI. Full compilation, Python and C# suite execution, integration with newer parallel work, and Character Sheet/Rules Wiki consumer cutover remain unverified. Do not claim playtest readiness.

No more independent architectural expansion is required before mechanical design discussion. New structural changes should follow demonstrated content requirements.
