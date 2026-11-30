# Quirk workstream handoff

Code and fixture contract revision: `f8e8813ca5f3e4c68c9f1be1211595c203a25fd7`. Base: `44412f35ce5782607271656fc4257f4a4b946a12`. Initial code revision; integrated candidate: `9149d617b372899641a2043da1ce1e1d65a30daa`, incorporating `main` at `abf1debd62dea5cc6cbab034f2df42d654175d95` (PR #236, generalized Emphasis). The final documentation-only revision is the PR head.

Own new quirk definitions, bounded selection/outcome policy primitives, resolved occurrences, reusable quirk and essence mechanics, and their tests. NativeCraftingQuirkDefinition identifies a definition and general effect references. NativeCraftingQuirkOccurrence carries distinct occurrence identity, definition, origin kind/ID and properties. NativeCraftingProperty refers to general property/effect definitions and source occurrence with optional data. NativeCraftingProduct holds resolved properties and quirks.

Procedures own selection triggers and outcome policies. No universal flaw count or success policy; failed checks may consume resources without yielding functional output. Recipe Cooking will reuse shared helpers rather than invoke Enchanting. Quirk helpers do not independently award inventory, commit child activities, or apply unresolved effect semantics. Preserve provenance when transforming intermediate products.

Do not edit shared framework files or Recipe-owned definitions without coordination. Open dependencies: general effect semantics, item catalog binding, real procedure outcome policies and verified commit. Full quirk tables, balance and protected-source content are out of scope. Use synthetic fixtures; distinguish supported from unresolved effect semantics. Coordinate minimal additive contract changes with Foundation.
