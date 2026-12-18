# Fragmented Beast progression proof

The Dragon prototype uses an explicit Type parent. The original proof below exercises a different shape through the same definition preview and static compositor. Its data lives in the test fixture, not in the published Bestiary. At the time of this proof the imported Owl, Wolf, Dire Wolf, and Winter Wolf were unchanged; see the Wolf cutover below. The test stats, names, level ranges, and Type-default fragments do not establish species balance or taxonomy.

- **Owl:** a direct creature with Beast membership, no Family, and no mechanical Type parent. Flight, Hit Dice and talon profiles resolve at authored levels; requests above its authored range fail.
- **Wolf and Dire Wolf:** two entries share a small Canid Family that has Beast membership but no Type parent. The Wolf retains the Family's bite and movement; Dire Wolf overrides size, damage and movement and has a higher minimum level. Neither has an NPC class.
- **Frost Wolf and its exclusion control:** a nested Family adds Elemental alongside Beast. The mixed preview reports both Types instead of picking a primary. An otherwise similar descendant removes Elemental: it loses the synthetic mapped cold resistance but retains Family movement and Beast classification. A third canonical membership can be added without a two-Type cap; unknown membership fails.
- **Precedence:** identical Beast and Elemental default contributions apply once. Conflicting peer defaults fail until a Family or Creature explicitly resolves them. Removing a Type eliminates its candidate before the comparison.

## Scope of the preview bridge

The existing classification pass first resolves keyed `creatureTypeIds` declarations on the Family/Creature graph. A preview definition can map a canonical Type ID to a standalone Type progression fragment with `typeDefaultProgressionIds`. Only effective memberships contribute those fragments to the native statblock. The map is an authoring seam for the prototype, not a ruling that every Elemental has cold resistance or that every Type uses a shared mechanical progression. Neither the mapping nor the test balance is a final catalog schema.

The old scalar/explicit-parent path stays intact for Dragon. Set-based membership in the preview does not yet mix with explicit Type-parent edges in the same Family graph, and it is deliberately refused by live individual receiving instead of supplying incomplete facts to consumers that still accept only one Type. The new preview does not change eligibility, harvesting or cooking, Origin methods, or external SRD type parsing.

## Taxonomy implication

This is evidence that loose creature families do not need a taxonomy-shaped inheritance tree. It is not evidence that Humanoid, Monstrosity, or Magical Beast can already be removed from every consumer. For migration, decide what each old entry actually is, select meaningful native Types where warranted, and preserve anatomy or learned abilities as traits where a Type would add the wrong rules. Do not mechanically map every catch-all entry to Beast plus a second label. Audit live Type predicates and mixed explicit/implicit Type precedence before changing the catalog.

## Native Wolf cutover

The first Creature-built conversion has one active first-party identity, `monster.wolf`. The ordinary Wolf and Large Wolf are editable level-2 and level-5 presets, not species, age categories, class tracks, CRs or new copies. The former standalone Dire Wolf first-party ID is removed; SRD and working sources are unchanged. Old static import behavior remains covered by a test-only Wolf fixture, not a catalog alias.

The Canid family has an implicit Beast membership and no Type parent. It owns ordinary movement, jaw, base Bite and Pack Tactics; Wolf owns levels 1–8 and its own growth to Large at 5. Large size is not an automatic upgrade for all beasts or every future Canid. Pack Tactics is inherited reference guidance for separately tracked individuals, not a swarm or an automatic encounter bonus. Bite has a typed Reflex save against Prone on a hit, limited to targets no larger than the wolf; the same relative-size rule is used at both sizes. Neither preset installs live encounter authority, and keyed Type receiving remains a separate gate. The authored numbers are playtest inputs, not a conversion from CR.
