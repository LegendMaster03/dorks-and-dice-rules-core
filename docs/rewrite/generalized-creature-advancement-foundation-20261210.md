# Generalized creature advancement — foundation projection increment

Date: 2026-12-10. Baseline: 6242271d4eea4021f768b67c47ca25c854a00218.
Status: Phase 2 implementation increment, not completion or acceptance.

The owner approved the Phase 1 design D1–D12: creature advancement independent of relationship, explicitly governed foundations, ordinary individual preservation, authorized creation, independent Hit Die type/count, separate possession/availability/permission/execution, typed capability rules, explicit eligibility reference points, reusable acquisition semantics, peer advancement sources, existing state-owner settlement and baseline versus elective development.

## Implemented boundary

NativeCreatureProjector.ProjectOwnerLoadedFoundation uses a trusted existing individual owner to load exact catalog/individual/revision-scoped foundation evidence. NativeCreatureFoundation composes already resolved per-source replacement inputs for Hit Die pools, ability scores, BAB and PM. Equivalent replacements retain all contribution identities and apply once; conflicts fail closed. Ordinary individuals cannot receive this kind of replacement by projection. Unaffected identity and characteristics are retained. Existing permanent, applicable, equipment and temporary layers still use NativeEffectiveCreature and shared arithmetic. This is an opt-in read-only primitive: the ordinary request has no foundation override field. A source-derived aggregate initiative is withheld on governed projection.

The evidence is owner-resolved, not a catalog progression declaration, persisted advancement receipt, creation procedure or authority to change an existing individual. Stable pool identity is demonstrated in fixtures; actual old/new state comparison and owner settlement are not yet implemented for this foundation path.

## Remaining

- Canonical advancement definitions, progression authority and acquisition verification, including independent creatures.
- Authorized creation and restoration of established foundations; explicit eligibility reference points and conflict checks.
- Complete typed capability availability/effectiveness and enforcement by the existing mechanical owners, including passive effects.
- Integrate owner-loaded foundation evidence into roster, advancement, creation, replacement, entitlement settlement and encounter receiving. Do not use ordinary projection in place of a governed individual's owner-loaded foundation.
- Complete consumer handoff and acceptance coverage. Existing ordinary creatures, Pact of the Chain, Pact of the Blade, Sidekick classes, Trainer and active catalog are unchanged.

No production consumer integration, new authentication, store or deployment is authorized or claimed. Tests are synthetic native fixtures; no SRD combat profiles are asserted to be executable. CI must pass on this exact branch revision before acceptance. Local git DNS and .NET SDK were unavailable; use branch-specific non-deploying validation.
