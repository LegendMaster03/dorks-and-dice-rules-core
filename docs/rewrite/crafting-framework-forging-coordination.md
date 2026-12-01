# Forging — shared contract coordination / implementation handoff

Status: blocked on narrowly scoped shared contract coordination; not an implementation candidate. Baseline 262fc4fd6865f753e40ba9ad05210610d6683801 (PR #251, Foundation v7). PR #251 has since merged into main at f8a7630bd2c866c473e095b909a265c762c582bc; the comparison reports zero file changes relative to the accepted candidate. The draft PR now targets main; the branch retains its original candidate ancestry.

## Reference and scope

Heliana's Guide to Monster Hunting v2.02, printed pp. 112–113: Forging combines physical and magical production concurrently, uses the Manufacturing-associated ability for the magical skill check, resolves the two quality outcomes independently, and takes the longer of the two production durations rather than their sum. Preserve approved Dorks & Dice adaptations; no universal team averaging, rarity upgrades, cost table, or effect semantics imported here. Printed p. 120 describes rarity upgrading, which remains external. The source is evidence for scheduling and qualification, not authority for new numerical balance.

## Confirmed contract mismatch (static inspection)

- NativeManufacturingProcedure accepts a child creation only when its products are Intermediate; Foundation adds a producer-pinned NativeCraftingIntermediate to Scope.Intermediates.
- NativeEnchantingProcedure.ValidProfile requires a transformation product to be Final; Configuration binds a NativeEnchantingTarget to a holding ID/revision. ResolveProduction requires a matching Context.ExistingItems entry of quantity one and Final kind, otherwise returns enchanting-target-unresolved.
- NativeCraftingQuirkReworking.Resolve independently resolves the target from Context.ExistingItems by holding ID and revision and rejects staged changes. It cannot accept an actual intermediate as its target.
- NativeCraftingFramework validates every returned ItemChange against verified ExistingItems and prevents consumption or another change of that holding. Staging/releasing a change is specifically an existing-holding operation, not intermediate transformation.
- NativeCraftingIntermediateTransfer publishes an unchanged intermediate projection with a distinct inventory occurrence ID; it cannot add magical quality. Neither ordinary transfer nor material consumption authorizes transforming an intermediate in place.
- Existing cross-workstream tests show real native leaf interoperability under a synthetic parent, or Manufacturing followed by Enchanting on a materialized holding. They do not demonstrate production Forging or transformation of an unpublished physical intermediate.

Executable authority fixture (added, not yet executed): `NativeForgingIntermediateAuthorityTests.ExistingHoldingTargetCannotBeSatisfiedByUnpublishedManufacturingIntermediate`.  invoke actual Manufacturing as a child of a trusted composing root with a one-unit Intermediate result containing an inherent property and Manufacturing quality receipt. Invoke actual Enchanting with its transformation profile targeting that physical product, leaving verified ExistingItems empty. The generated intermediate exists only in Scope.Intermediates, so the holding lookup cannot succeed. Supplying a fabricated existing holding or awarding the intermediate first violates the authority and root-publication requirements. A second child product generated from an ordinary material debit is not a substitute for preserving the same product identity.

## Proposed smallest shared amendment — coordination required

Introduce an explicit target variant for an exact producer-pinned intermediate (producer invocation, internal product ID, exact definition/revision, expected quantity, and verified current product projection). Keep the existing holding/revision target unchanged. The request may identify a target; the trusted root scope supplies the actual projection and confirms parent authorization. Restrict initial supported shape to a whole singular intermediate with an exact target definition, no arbitrary split or detached occurrence.

Separate target acquisition / validation from the existing shared quirk-reworking calculation so both verified target sources can use the same computation. Do not manufacture a NativeCraftingExistingItem, call a new quality resolver, or reinterpret an ordinary consumption as mutation. Bind authorization and check evidence to exact source identity, current projection and operation. Preserve the original Manufacturing receipt and exact property/quirk occurrence identities while adding the independent Enchanting receipt and applicable allowance.

Provide one typed, root-owned intermediate transformation consequence to Foundation (proposed contract, not approved API). Atomically validate exact producer, current target identity/projection, quantity, source and result; replace the internal projection while preserving its internal product ID and original producer provenance. Claim a stable transformation consequence ID in the existing ledger. Reject stale, replayed, unauthorized, consumed, partially split or conflicting targets. Update the existing provisional ledger rather than introducing another ledger. A transformed intermediate remains provisional across child completion and persistent resume; the root can later use existing terminal transfer or explicit authored disposition. Preserve exact transformation provenance in the plan/verified activity state, with bounded history and no duplicated occurrence award. Pending/unresolved/ineligible results must expose no committable changes or new activity snapshot. Existing-item staging and transfer behaviors must remain unchanged.

Affected consumers: Foundation scope, step/plan/activity contract and ledger validation; shared Quirk reworking; Enchanting target validation and work completion; Forging. Construct Assembly and Wild Cooking may continue against the existing interfaces if the amendment is additive; do not migrate them to this proposal automatically. No F-10 registry work.

## Forging-specific composition requirements

- Reserved route must use a dedicated native root, not a synthetic fixture.
- Author exact child recipe references, role assignments, and explicit capability substitution. Enchanting already declares the forging parent substitution but still requires its mandatory recipe knowledge. ManufacturingChecks.ResolveAssociatedAbility is the authoritative calculation; bind the magical ability to the applicable authorized physical activity ability rather than accepting a free choice. Check evidence remains independently bound to actual performers.
- Work duration must preserve authored overlap, including the source's concurrent/max-duration model when used. Sequential invocation order for projection dependency is not necessarily sequential elapsed work. Verify both child work windows and separate root-owned progress; do not debit an elapsed interval twice or claim that two sequential complete activities satisfy concurrent forging.
- Root must control completion, authorized failures, retry and abandonment. Do not infer that magical failure destroys the physical product or that every failed child authorizes a transfer. Explicit policy required.
- Final award via existing terminal transfer with distinct inventory ID; internal product and producer history remain conserved. Quality category rework must preserve unrelated history and allowance.

## Acceptance status

No Forging implementation or candidate validation is claimed. The new executable negative authority fixture exercises actual leaf handlers under a synthetic root. It must continue to reject the existing-holding target variant even after an explicitly authorized provisional-target variant is implemented. It is not a positive acceptance test for Forging. Existing baseline behavior is not Forging acceptance. The following matrix tracks the assignment's scenarios, with next validation targets:

| Scenarios | Status | Required validation |
|---|---|---|
| 1 | Not implemented | Actual registered native root through Foundation |
| 2–5 | Not run | Exact child participation, denied substitutions, authoritative ability binding and independent checks |
| 6–11 | Blocked by target amendment | Real native D-to-E transformation, identity/properties/quirks/receipts/essence |
| 12–14 | Not run | Authored checkless/zero-generation, independent destination eligibility, duplicate occurrence rejection |
| 15–16 | Blocked for composed transformation | Exact accounting and root-only publication with transformed provisional stock |
| 17–19 | Not run | Root-owned persistent work, interruption/resume, replay rejection and authored failure/retry/abandonment |
| 20 | Not run | Category-specific rework through actual root and unchanged other quality |
| 21–22 | Not run | Explicit unsupported configuration and no committable consequences on unresolved/pending/ineligible |

External dependencies remain deferred as directed: general effects, Attunement, rarity, durable inventory and spell resources, consumer migration, unrelated crafting workstreams, comprehensive catalog and final balance.

## Validation and disposition

Baseline workflows reported passing in PR #251. No runtime changes have been made. A dedicated negative authority test has been added; compilation and exact-candidate workflows have not yet been verified. Local environment could not clone GitHub and lacks the .NET SDK; connector source reads and branch/PR operations are available. The candidate is a coordination handoff and unvalidated executable authority fixture. Keep draft; not merge-ready, not a production deployment or human playtest candidate. Continue actual implementation once shared contract coordination is resolved in an environment capable of editing and executing the complete test suite. Do not merge PR #251 or main from this workstream.
