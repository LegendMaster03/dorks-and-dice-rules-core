# Forging — native implementation and shared-contract handoff

Status: partial native implementation, not merge-ready. PR #252. Baseline PR #251 / Foundation v7, reviewed candidate `262fc4fd6865f753e40ba9ad05210610d6683801`, merged main `f8a7630bd2c866c473e095b909a265c762c582bc`. Main contains the accepted baseline tree; this branch retains the original integration candidate ancestry. No main merge, deployment, production registration or other workstream merge.

## Reference and scope

Heliana's Guide to Monster Hunting v2.02, printed pp. 112–113: Forging combines physical and magical production concurrently, uses the Manufacturing-associated ability for the magical skill check, resolves their quality separately, and uses the longer production duration rather than the sum. Preserve approved Dorks & Dice adaptations; no universal team averaging, rarity upgrades, cost table, or effect semantics imported. Printed p. 120 addresses rarity upgrading, which remains external.

The initial implementation supports one singular physical product, one checked physical activity, and immediate composition or exactly one timed child. In a mixed timed/immediate configuration the immediate child has no credited elapsed duration; invocation order is not an additional work duration. Both children being timed remains unresolved rather than treating sequential elapsed production as concurrent Forging. The single timed physical child currently requires one stage and one finished intermediate; the timed Enchanting child uses its existing authored stage topology. No new balance or native recipe catalog is claimed.

## Resolved mismatch and shared amendment (integration review required)

Manufacturing creates a root-owned intermediate, not an existing inventory holding. The original Enchanting transformation and shared reworking path independently validate verified existing-item identity/revision. Existing-item staging and root transfer cannot add magic to an unpublished product. The original negative authority fixture continues to reject substituting an intermediate ID for an inventory holding ID.

The additive amendment on this draft:

- `NativeCraftingScope.GetChildRecipe`: read-only exact authorized child definition access, restricted to the compiled descriptor's declared child routes; actual invocation still independently validates recipe and qualifications.
- `NativeEnchantingSelection.ProvisionalTarget`: exact producer invocation and internal product identity, separate from the existing-item target. Only parent-provided selection with the verified Forging substitution and a first authorized addition is supported. The actual projection comes from the scope ledger, not from transport configuration. The target may not also be a material, including period allocations.
- `NativeCraftingIntermediateChange`: exact expected producer-pinned stock and resulting same-identity projection. Foundation accepts only the Enchanting child of a Forging parent at Invocation completion, checks exact before projection, immutable identity/definition/quantity/recovery source, preservation of prior property/quirk/receipt identities, exact added Enchanting receipt and allowance, and claims a transformation marker in the existing consequence ledger. Conflicting/consumed/repeated targets fail closed. The product is not consumed and recreated and the original producer envelope is retained.
- `NativeCraftingPlan.IntermediateTransformations`: exact operation provenance; pending or failed plans expose no committable transformations. The same provisional ledger contains the resulting projection. The root uses the existing terminal transfer and a distinct inventory occurrence ID. No fabricated holding, second material ledger, detached quirk effect, or new provenance store.
- Enchanting shares its existing qualification, check, material, derivation, potency, and Quirk resolvers. It binds target authorization to the complete intermediate projection and operation; checks retained quirk destination eligibility after the additions and validates derived properties against the final projection. First addition establishes a new applicable magical allowance without changing the original physical receipt. Existing-item rework remains unchanged.
- Timed Enchanting pins the exact provisional target in its performer identity; legacy no-provisional-target identities are unchanged. Root persists the exact child states. No transport-provided opaque child progress is accepted.

This is a narrow proposed shared contract implementation in PR #252, not an approved integration change. Foundation and Enchanting files are the only shared runtime consumers touched. Construct Assembly and Wild Cooking can continue against their existing contracts; do not merge their active branches or migrate them speculatively. Integration owner must review API shape, saved-state compatibility, and exact composition authority before merging. No F-10 registry work.

## Native Forging root

Register `new NativeForgingProcedure()` with the existing trusted Foundation procedure list together with the Manufacturing and Enchanting handlers. The reserved route already exists; no HTTP route or production host registration is added.

The root recipe contains a typed `profile` (exact Manufacturing and Enchanting recipe references, explicit optional failure/abandonment dispositions) and `selection` (authorized Enchanting material/pool allocations and casting context). The root rejects client-selected existing or provisional targets; it derives the exact target from the Manufacturing child. The one physical check is resolved through the existing Manufacturing-associated ability policy and the selected magical ability must match. The child independently enforces its mandatory recipe knowledge and contextual qualification. Invocation-scoped roles can independently assign performers, and actual input evidence is bound to those participants.

Immediate composition invokes both leaf handlers, adds magic to the same provisional physical projection, and transfers the exact intermediate only at root completion. Pending/ineligible/unresolved plans suppress all committable effects. The root does not award a child result independently.

Persistent composition uses a root revisioned `NativeForgingProgress`, retaining the exact Manufacturing child state and/or Enchanting child dictionary under the existing child-state key. The physical target ID, associated ability, and casting context are pinned. One timed child can work, interrupt, resume, and incur its own authored recurring costs; the other child is immediate. A completed physical product remains provisional until the magical operation finishes. Root publication is Activity completion. Timed Enchanting work selection is supplied through verified root `work` configuration; the leaf still verifies its own window, attendance, allocations, checkpoints and check events. A premature final operation, stale or missing progress, closed activity or repeated event is not a new award.

Magic catastrophe requires authored leaf consumption and explicit root stock disposition (preserve or destroy). Physical catastrophe has no inferred combined consequence: only the explicit `CommitPhysicalFailureWithoutMagic` policy permits committing actual physical failure costs without invoking magic. Root abandonment requires an authored disposition and exact verified confirmation for current activity/revision/stock; completed prior expenditures remain untouched. There is no universal physical destruction or refund rule. Retry mechanics remain leaf-owned where authored; root-level multi-attempt/dual-timed retry coordination remains unresolved.

## Acceptance matrix

Evidence is actual native handlers through Foundation, synthetic exact-revision recipes and trusted authority fixtures, not approved first-party Forging recipes or production storage. Current executable fixtures are in `NativeForgingIntermediateAuthorityTests`. Baseline D/E leaf tests cover existing item reworking; they do not certify every Forging configuration.

| # | Scenario | Implementation / evidence disposition |
|---|---|---|
| 1 | Native reserved route | Actual root handler; immediate and persistent registration exercised. |
| 2 | Qualified physical/magical participation | Child mandatory qualification; separate participant fixture added. |
| 3 | Unauthorized substitution | Mandatory recipe knowledge and capability denial exercised; Foundation parent substitution gate retained; exact direct-root provisional target rejection still needs dedicated positive/negative coverage. |
| 4 | Physical ability association | Exact child check and associated ability; wrong-ability fixture. |
| 5 | Independent checks | Distinct child check bindings; exclusive-event reuse fixture added. |
| 6 | Actual D-to-E composition | Same internal physical product transformed by actual Enchanting. |
| 7 | Inherent properties | Fixture compares retained inherent properties. |
| 8 | Physical quirks | Exact occurrence preserved. |
| 9 | Magical quirks | Actual magical generation independently resolved. |
| 10 | Both histories | Original Manufacturing receipt and independent Enchanting receipt retained. |
| 11 | Essence identity, potency, allowance | Existing exact essence resolver; fixture verifies potency and single applicable magical allowance. |
| 12 | Zero-quirk/checkless | Magical checkless fixture with durable receipt; physical checkless without explicit associated ability unresolved. |
| 13 | Destination eligibility | Existing derivation and quirk eligibility paths reused; dedicated Forging fixtures with conflicting derived properties still needed. |
| 14 | Duplicate occurrence propagation | Foundation marker and shared Quirk invariants; dedicated duplicate intermediate transformation fixture still needed. |
| 15 | Resource/intermediate accounting | Exact child debits; root transfer one whole stock; recurring pool fixture added. |
| 16 | Provisional consequences | Pending cases award/debit nothing; persistent root saves stock before final publication. |
| 17 | Interrupted/resumed production | Both mixed timed configurations; saved JSON round-trip and interrupted windows; dual-timed concurrent scheduling unresolved. |
| 18 | Replay/repeated completion | Committed operation and closed activity fixture; independent check event reuse added. |
| 19 | Failure/retry/abandonment | Explicit preserve/destroy, unresolved failure, physical failure policy, abandonment; composed multi-attempt retry not independently accepted. |
| 20 | Rework one quality | Shared D/E reworking already exists for actual final holdings; direct Forged-product rework acceptance remains outstanding. No provisional replacement path. |
| 21 | Unsupported configuration | Wrong ability, missing failure disposition, both timed and unsupported target paths fail closed. |
| 22 | No consequences from nonresolved | Pending, ineligible, unresolved plans tested for products, debits, transformations, input uses and activity updates. |

## Validation and remaining scope

- Authority fixture fix `8e41554c5f90b938e382fd1a3fe7d4a6e21917a8`: both complete workflows passed (46577927486 / 46577927449). Original failure was a fixture constructor argument error, corrected.
- Expanded immediate candidate `e17252689b6df9c1f45a024f505845c0f79559cf`: both complete workflows passed (46578492340 / 46578492398).
- Mixed timed test candidate `972bcd370677dfdc87ab5169ff616800c9d2d897`: structure 46578978912 passed; native API 46578978926 release build and complete C# and Python suites passed at observation; Docker checks still running at that observation.
- Latest fixture increment `c0d78b8ab2e7d513014c6bd9427f605fcb7a712b`: adds separate participant, recurring cost, exclusive evidence, denied substitution and physical failure coverage. Exact candidate results must be verified; do not infer from earlier CI.

Remaining approved work: both timed child concurrent/max-duration scheduling; independent Forged-item quality rework; additional adversarial transformation/eligibility and combined retry fixtures; review exact contract with integration owner and perform integrated acceptance. No new general rarity, effect/Attunement, inventory/atomic host persistence, spell-resource persistence, Character Sheet migration, unrelated workstream, comprehensive catalog, or final balance. Unsupported optional configurations remain explicit unresolved. This branch is not ready for merge, production deployment or human playtesting.
