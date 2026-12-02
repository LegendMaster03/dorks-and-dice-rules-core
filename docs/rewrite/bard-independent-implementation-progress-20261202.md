# Bard independent implementation — increment 1

**Base:** `309ef1edcf62146dc8aaed3e813b3581704c3ffc`.
**Design reference:** [Bard design at d9492f5](https://github.com/LegendMaster03/dorks-and-dice-rules-core/blob/d9492f51993affff4e13273883979f82f08f0be7/docs/rewrite/bard-artistic-expression-design.md), particularly sections 4, 8.3 and 8.4. Section 8.5 spellcasting proposals remain unapproved.

The owner directs parallel work on Bard implementation and the shared magic-system design. Implement the approved non-spellcasting baseline now. Do not implement candidate casting methods, duplicate shared magic infrastructure, revive the legacy full caster, or publish incomplete Bard as a finished selectable class.

## Increment 1

- Restore `competency.painting` to the universal native catalog and Crafting Methods and Disciplines, preserving Inscription. Painter's Supplies association; activity-dependent governing ability; no persistent proficiency or inherent magic. Dexterity, Intelligence and Wisdom are provisional illustrative task associations for the existing presentation contract, not a fixed ability or additional grants. Existing category-backed choices such as Guild Artisan may now discover Painting; individual previous fixed grants are not reassigned.
- Add deterministic Bard calculations for approved inspiration and restorative dice, resource maxima/recovery milestones, technique selections, occurrence-time capped Competency increment, and Painting geometry/capacity checks. Use already-authorized inputs only. These functions do not constitute a character projection, spellcasting, action execution, authenticated state or persistence. The resource maxima are separate; use existing resource operations rather than create duplicate pools.
- Add focused C# and Python tests. Full CI must run against the branch before any merge.

## Next implementation increments

1. Author native class, expressions and techniques with actual scoped choice authorization. Keep incomplete class unavailable for production character selection. Use existing class catalog conventions, not historical rank or full-caster records. Resolve current defensive/attack contract before projecting it.
2. Integrate occurrence-based training and scoped advancement: evaluate against actual persistent pre-occurrence level; record consumed/skipped milestone once; preserve independent level sources. Existing aggregate reducer cannot reconstruct chronological grant eligibility from a final total; do not turn the new helper into a retrospective floor.
3. Integrate shared Inspiration, recovery, and technique entitlements with existing resource/action/check contracts.
4. Cooking and Singing effect/activation contracts; Painting reservation, preparation, identity and lifecycle integration. Reuse existing cooking, effect and action authorities. Incomplete native object, restoration and save procedures require explicit manual resolution or documented gaps.
5. Character Sheet and appropriate combat consumer integration; exact integrated validation. Only integrate conventional spellcasting after a reviewed shared magic-system contract is available, or an explicitly approved temporary contract. Do not claim the independent class can currently execute spells.

The existing design branch remains the living design record. No main merge or deployment authorized.

## Increment 2 — Expression catalog and advancement eligibility

Authored three independent Artistic Expression records and eleven early Artistic Technique records, plus the common selected rule. Stable catalog identities do not imply automatic features or spell grants. No active class record yet: the existing advancement resolver does not have a general nonselectable class gate for complete progression tables. Keep the old Bard source/legacy records untouched. The new pure catalog-backed choice calculation evaluates one actual technique milestone, verifies Expression ownership scope against catalog definitions, rejects duplicate/mistimed prior occurrences, and uses the supplied occurrence-time training. It does not authenticate the caller, prove ownership, persist the choice, award training, or validate past training from a current snapshot. Those remain integration responsibilities. Later repertoire is deliberately incomplete. A missing prior choice is reported unresolved, not banked. The class definition and integration into the authoritative character advancement path remain outstanding. No new magic-system work.

## Increment 3 — occurrence-time advancement transition

Implement a host-owned transition candidate for one actual Bard advancement at a time. Record level, pre-occurrence training, the exact capped increment (including zero), and the selected technique. Revision checks prevent replay against a newer authoritative snapshot; immutable result construction does not mutate input state. Projection revalidates saved decisions and emits the existing NativeCompetencyTrainingGrant and NativeCharacterSkillProficiencyGrant transport types with stable source occurrences, plus the selected technique IDs. No retrospective floor or reconstruction from current training. The existing reducer consumes the output in a focused test alongside an independent training grant. This is not a second training total or a new resource system.

Boundary: this is a calculation/transition candidate, not production persistence, class authorization or a new public API. The trusted host must bind state to the actual class occurrence, catalog and character revision, verify pre-occurrence training and commit atomically. Expression ownership is fixed in the initial single-Expression scope. Saved technique choices cannot be reconstructed from current proficiency. Incomplete higher-level repertoire remains a blocker for advanced selections. Native class profile, shared features/resources, host/Character Sheet integration and actual effect execution remain outstanding; the legacy Bard remains inactive. Both complete CI workflows passed for increment 2 at 2f50907.
