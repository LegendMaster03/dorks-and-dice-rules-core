# Forging — native implementation and shared-contract handoff

> Integrated status: [consolidated acceptance report](crafting-framework-fgh-integration-acceptance-20261201.md) supersedes historical implementation-candidate and pending-CI statements for PR #257. The original workstream snapshot below is retained for provenance.

Status: native implementation candidate with all primary production paths; not merge-approved. Latest expanded acceptance CI and shared integration review are required. PR #252. Baseline PR #251 / Foundation v7, reviewed candidate `262fc4fd6865f753e40ba9ad05210610d6683801`, merged main `f8a7630bd2c866c473e095b909a265c762c582bc`. Main contains the accepted baseline tree; this branch retains the original integration candidate ancestry. No main merge, deployment, production registration or other workstream merge.

## Reference and scope

Heliana's Guide to Monster Hunting v2.02, printed pp. 112–113: Forging combines physical and magical production concurrently, uses the Manufacturing-associated ability for the magical skill check, resolves their quality separately, and uses the longer production duration rather than the sum. Preserve approved Dorks & Dice adaptations; no universal team averaging, rarity upgrades, cost table, or effect semantics imported. Printed p. 120 addresses rarity upgrading, which remains external.

The implementation supports one singular physical product, one checked physical activity, and immediate, mixed, or dual-timed composition. In a mixed timed/immediate configuration the immediate child has no credited elapsed duration. In dual-timed production both verified work streams share a game-time start, but their windows, resource expenditures and completion checks are independently credited. Either child may finish its work first. The elapsed span is the maximum of the actual child cursors minus their common origin (interruptions remain elapsed gaps); it is not their sum. Root publication requires both completed work streams and actual physical stock. The timed physical child currently requires one stage and one finished intermediate; the timed Enchanting child uses its existing authored stage topology. No new balance or native recipe catalog is claimed.

## Resolved mismatch and shared amendment (integration review required)

Manufacturing creates a root-owned intermediate, not an existing inventory holding. The original Enchanting transformation and shared reworking path independently validate verified existing-item identity/revision. Existing-item staging and root transfer cannot add magic to an unpublished product. The original negative authority fixture continues to reject substituting an intermediate ID for an inventory holding ID.

The additive amendment on this draft:

- `NativeCraftingScope.GetChildRecipe`: read-only exact authorized child definition access, restricted to the compiled descriptor's declared child routes; actual invocation still independently validates recipe and qualifications.
- `NativeEnchantingSelection.ProvisionalTarget`: exact producer invocation and internal product identity, separate from the existing-item target. Only parent-provided selection with the verified Forging substitution and a first authorized addition is supported. The actual projection comes from the scope ledger, not from transport configuration. During concurrent timed work, a planned producer recipe reference may pin the exact Manufacturing recipe before the actual product occurrence exists. This is valid only in the staged child; terminal production requires the actual product ID and exact recipe provenance. It is not a product or holding. The target may not also be a material, including period allocations.
- `NativeCraftingIntermediateChange`: exact expected producer-pinned stock and resulting same-identity projection. Foundation accepts only the Enchanting child of a Forging parent at Invocation completion, checks exact before projection, immutable identity/definition/quantity/recovery source, preservation of prior property/quirk/receipt identities, exact added Enchanting receipt and allowance, and claims a transformation marker in the existing consequence ledger. Conflicting/consumed/repeated targets fail closed. The product is not consumed and recreated and the original producer envelope is retained.
- `NativeCraftingPlan.IntermediateTransformations`: exact operation provenance; pending or failed plans expose no committable transformations. The same provisional ledger contains the resulting projection. The root uses the existing terminal transfer and a distinct inventory occurrence ID. No fabricated holding, second material ledger, detached quirk effect, or new provenance store.
- Enchanting shares its existing qualification, check, material, derivation, potency, and Quirk resolvers. It binds target authorization to the complete intermediate projection and operation; checks retained quirk destination eligibility after the additions and validates derived properties against the final projection. First addition establishes a new applicable magical allowance without changing the original physical receipt. Existing-item rework remains unchanged.
- Timed Enchanting pins the exact provisional target in its performer identity; concurrent production pins the exact planned producer recipe, producer invocation and target definition so binding remains stable when the actual product becomes available. Terminal authorization additionally binds the actual complete intermediate. Legacy no-provisional-target identities are unchanged. Root persists the exact child states. No transport-provided opaque child progress is accepted.

This is a narrow proposed shared contract implementation in PR #252, not an approved integration change. Foundation and Enchanting files are the only shared runtime consumers touched. Construct Assembly and Wild Cooking can continue against their existing contracts; do not merge their active branches or migrate them speculatively. Integration owner must review API shape, saved-state compatibility, and exact composition authority before merging. No F-10 registry work.

## Native Forging root

Register `new NativeForgingProcedure()` with the existing trusted Foundation procedure list together with the Manufacturing and Enchanting handlers. The reserved route already exists; no HTTP route or production host registration is added.

The root recipe contains a typed `profile` (exact Manufacturing and Enchanting recipe references, explicit optional failure/abandonment dispositions) and `selection` (authorized Enchanting material/pool allocations and casting context). The root rejects client-selected existing or provisional targets; it derives the exact target from the Manufacturing child. The one physical check is resolved through the existing Manufacturing-associated ability policy and the selected magical ability must match. The child independently enforces its mandatory recipe knowledge and contextual qualification. Invocation-scoped roles can independently assign performers, and actual input evidence is bound to those participants.

Immediate composition invokes both leaf handlers, adds magic to the same provisional physical projection, and transfers the exact intermediate only at root completion. Pending/ineligible/unresolved plans suppress all committable effects. The root does not award a child result independently.

Persistent composition uses a root revisioned `NativeForgingProgress`, retaining the exact Manufacturing child state and/or Enchanting child dictionary under the existing child-state key. The physical target ID, associated ability, casting context and concurrent first-start are pinned. Either or both children can work, interrupt, resume and incur their own authored recurring costs. In dual-timed production the caller selects the physical operation or a magical work period through the root `work` configuration; their independently verified windows may overlap, including for the same forger performing the combined activity. A first window at a different origin fails closed. Operation ordering is not game-time ordering; root revisions can advance independently of each child's credited work. The root rebases the Manufacturing envelope's revision only from the verified saved root state when magical work has advanced the revision. A completed physical product remains provisional until terminal magical transformation. Magical work may precede physical stock, but magical terminal publication may not. Root publication is Activity completion. The leaves verify their own windows, attendance, allocations, checkpoints and check events. A premature final operation, stale or missing progress, closed activity or repeated event is not a new award.

The integrated F-02 decision supersedes the historical optional default-failure policy. Ordinary Forging catastrophe commits only child-authorized due expenditures, closes the root as failed without publishing a forged product, and defaults to destroying exact provisional physical stock on magical catastrophe. The explicit preserve/destroy stock dispositions remain available. Physical catastrophe requires no separate authoring flag and never invokes an unstarted magical allocation. Root abandonment requires an authored disposition and exact verified confirmation for current activity/revision/stock; completed prior expenditures remain untouched. There is no universal physical destruction or refund rule. Retry mechanics remain leaf-owned where authored; the root retains the other child's committed work and exact stock while a stage restarts with fresh evidence and expenditures. The concurrent physical-retry and magical-retry fixtures exercise the actual leaf failure policies. Physical catastrophe after committed magical work retains earlier committed costs; unresolved child dispositions still fail closed. No root-wide retry policy is inferred.

## Independent quality reworking

After the actual Forging root award is committed to a verified final holding, existing Manufacturing and Enchanting replacement handlers can rework their own quality category; the root does not add another rework mechanism. Fixtures materialize the actual award at a simulated verified inventory revision, perform physical-only or magical-only rework, and assert exact product and inherent property identity, the other category's original occurrence and producer receipt, historical receipts and applicable magical allowance. Magical replacement selects the original allowance and exact magical occurrence with fresh same-potency essence; different potency or cross-category replacement is rejected. Production persistence and actual inventory adapters remain external.

## Acceptance matrix

Evidence is actual native handlers through Foundation, synthetic exact-revision recipes and trusted authority fixtures, not approved first-party Forging recipes or production storage. Current executable fixtures are in `NativeForgingIntermediateAuthorityTests`. Baseline D/E leaf tests cover existing item reworking; they do not certify every Forging configuration.

| # | Scenario | Implementation / evidence disposition |
|---|---|---|
| 1 | Native reserved route | Actual root handler; immediate and persistent registration exercised. |
| 2 | Qualified physical/magical participation | Child mandatory qualification; separate participant fixture added. |
| 3 | Unauthorized substitution | Mandatory recipe knowledge and capability denial; Foundation parent substitution gate retained; direct Enchanting root and root-injected provisional target negatives added. |
| 4 | Physical ability association | Exact child check and associated ability; wrong-ability fixture. |
| 5 | Independent checks | Distinct child check bindings; exclusive-event reuse fixture added. |
| 6 | Actual D-to-E composition | Same internal physical product transformed by actual Enchanting. |
| 7 | Inherent properties | Fixture compares retained inherent properties. |
| 8 | Physical quirks | Exact occurrence preserved. |
| 9 | Magical quirks | Actual magical generation independently resolved. |
| 10 | Both histories | Original Manufacturing receipt and independent Enchanting receipt retained. |
| 11 | Essence identity, potency, allowance | Existing exact essence resolver; fixture verifies potency and single applicable magical allowance. |
| 12 | Zero-quirk/checkless | Magical checkless fixture with durable receipt; physical checkless without explicit associated ability unresolved. |
| 13 | Destination eligibility | Actual combined physical-property and physical-quirk prerequisite, conflicting magical quirk, duplicate ordinary derivation cases added. Existing material derivation resolver reused. |
| 14 | Duplicate occurrence propagation | Foundation marker and shared Quirk invariants; test-only fault injection after actual child resolution rejects duplicate change, stale before projection and removed physical occurrence. |
| 15 | Resource/intermediate accounting | Exact child debits; root transfer one whole stock; recurring pool fixture added. |
| 16 | Provisional consequences | Pending cases award/debit nothing; persistent root saves stock before final publication. |
| 17 | Interrupted/resumed production | Both mixed and dual-timed configurations; saved JSON round-trip, common origin, both duration orderings and interrupted windows. |
| 18 | Replay/repeated completion | Committed operation and closed activity fixture; independent check event reuse added. |
| 19 | Failure/retry/abandonment | Explicit preserve/destroy, unresolved failure, physical failure policy, abandonment; dual-timed physical and magical stage retry fixtures added. |
| 20 | Rework one quality | Actual root award materialized at verified revision; independent physical and magical replacement, wrong essence and cross-category replacement fixtures added. No provisional replacement path. |
| 21 | Unsupported configuration | Wrong ability, missing failure disposition, mismatched concurrent start, premature terminal and unsupported target paths fail closed. |
| 22 | No consequences from nonresolved | Pending, ineligible, unresolved plans tested for products, debits, transformations, input uses and activity updates. |

## Validation and remaining scope

- Authority fixture fix `8e41554c5f90b938e382fd1a3fe7d4a6e21917a8`: both complete workflows passed (46577927486 / 46577927449). Original failure was a fixture constructor argument error, corrected.
- Expanded immediate candidate `e17252689b6df9c1f45a024f505845c0f79559cf`: both complete workflows passed (46578492340 / 46578492398).
- Mixed timed candidate `972bcd370677dfdc87ab5169ff616800c9d2d897`: both complete workflows passed (46578978912 / 46578978926).
- Previous report-bearing candidate `026be3529c9ee6d66fe42d2edbeb289394b8ba3b`: both complete workflows passed (46579312459 / 46579312400).
- Concurrent runtime-only increment `fa1098a63d2ce51965c180ceade4d8c2520d92b0`: structure passed, native API CI failed the obsolete fixture asserting dual-timed rejection. Replaced the obsolete assertion with positive and negative concurrent coverage.
- Concurrent acceptance candidate `ee0425a29e4db33bcfe9fb02c60689222f16c7d2`: both complete workflows passed (46579847604 / 46579847568).
- Rework test candidate `df4d63a92fc3ce748406145572f08faf8257b068`: structure passed; native API CI failed two test fixture assertions (incorrect neutral magical check roll for Intelligence 10 and reference-based JSON property equality after serialization). Corrections in `31add753fbc516c62ab6ce23356d6c63d3864130`.
- Expanded retry, adversarial, rework and direct authority fixture candidate `e8f9a7800c167ec5ddc9b500529e5640c2653a8b`: exact final CI must be verified; do not infer from earlier complete runs.

Remaining acceptance: confirm latest full CI, review the exact shared amendments with integration owner, and perform combined branch integrated acceptance. Unsupported optional configurations include physical checkless production without an authorized associated-ability mechanism, multi-stage physical topology with ambiguous check association, provisional reworking, and broader product shapes. No new general rarity, effect/Attunement, inventory/atomic host persistence, spell-resource persistence, Character Sheet migration, unrelated workstream, comprehensive catalog, or final balance. This branch must not merge or deploy without authorization and independent acceptance.
