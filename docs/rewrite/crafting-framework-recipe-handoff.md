# Recipe workstream handoff

Code and fixture contract revision: `f8e8813ca5f3e4c68c9f1be1211595c203a25fd7`. Base: `44412f35ce5782607271656fc4257f4a4b946a12`. This identifies the implementation, not the subsequent documentation-only revision.

Own new recipe definitions, validation, discovery and acquisition/knowledge contracts and tests. Reuse NativeRecipeLearning for eligibility; NativeCraftingProcess and existing Construct recipe/material definitions for compatibility. Do not impose a universal stage sequence.

Translate authorized authored and DM-defined recipes into NativeCraftingRecipe (Reference, ProcedureId, Requirements, Parameters). Define bounded typed parameter schemas and explicit requirements/alternatives. Procedures own allowed defaults, mandatory invariants, outcome and check resolution. No scripts. Table-authored definitions require independent authorship/access verification and revision pinning. INativeCraftingAuthority.GetRecipe returns a source/revision-pinned definition; the framework checks revision. The actual provider and HTTP integration remain deferred.

Use NativeCraftingReference for general item/material references and NativeCraftingProduct for intermediate/final/recovery output. Define detailed transformations, stage inputs/outputs, dependency and retained-material accounting without a parallel inventory. Do not auto-charge inputs merely from a recipe definition; the procedure produces the authoritative consequence plan. Preserve current Construct quotation, no Construct migration.

Do not edit shared framework files or Quirk-owned files without coordination. Open dependencies: general item/effect catalog, DM persistence (unverified), authority provider, actual stage/check execution, real procedure handlers and transactional persistence. Test authoring/round-trip, invalid/unauthorized/stale sources and typed schemas with synthetic fixtures. Report concrete contract gaps to Foundation rather than introducing competing models.
