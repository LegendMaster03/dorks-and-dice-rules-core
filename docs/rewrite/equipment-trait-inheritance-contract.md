# Generic equipment trait inheritance

Status: owner-approved direction; generic pure resolver implemented in this increment. Equipment group/type/item adapter implemented; canonical trait catalog binding implemented; numerical level reduction implemented; unified source intake, handling fact authority and consumer integration remain pending.

## Authoring

Reuse existing equipment groups and types, with only direct group relationships. Each group, type, material, property, modification or trait may supply the same direct `traitGrants` entries:

```json
{
  "traitGrants": [
    { "traitId": "trait.example", "requiredTrainingLevel": 2, "requiredFactIds": ["equipment.example-fact"] }
  ]
}
```

Training level defaults to zero; required facts default to empty. These examples are illustrative, not approved gameplay content. A trait definition can grant another trait, and its own effect stays in the canonical mechanical definition. Do not create a second mechanical trait registry. Canonical traits use normal native catalog entities with `kind: "trait"` and optional direct `traitGrants`. The same authoring reader validates all direct grants; the loader rejects unknown references and inheritance cycles. The equipment adapter obtains canonical trait links from its own snapshot rather than accepting a caller-supplied definition list.

## Resolution

- Group parents and direct type memberships remain the existing DAG. Resolve ancestors once and adapt their direct trait grants as verified source occurrences.
- Trait-to-trait grants form an acyclic directed graph. Reject cycles and unknown targets even if currently locked.
- One route inherits all gates along its path: maximum training threshold, union of required facts. All conditions on a route must hold. Separate routes are alternatives, not stacked entitlements. Deduplicate equivalent routes from the same root source occurrence; preserve distinct origins and distinct conditions. A lower conditional threshold does not erase a higher unconditional one.
- The projected trait list is unique by canonical identity; retain routes for provenance and derived progression presentation. A trait can be available, locked, inapplicable or unresolved. Unknown facts are not false and never establish availability. Null training means unresolved, not zero; a level-zero trait does not depend on training. No universal maximum level.
- A source can be conditional without introducing a new training category. For example, a verified relative-heavy property can supply a level-zero trait that grants another trait at a higher training level. A specific effect can additionally have its own activation/eligibility rules.

## Authority

The resolver is pure and internal to the trusted mechanics composition boundary; it is not an endpoint accepting arbitrary client-supplied grants or facts as authority. Equipment identity, group membership, earned training, material occurrence/transfer, modifications, relative size, mass, anatomy, grip and configuration must be resolved by their authoritative systems first. Do not infer material effects from display names or bypass the existing crafting transfer/loss contract. Relative property conditions consume actual resolved handling facts rather than hardcoded universal size thresholds. Mechanism-imposed hand requirements remain distinct from relative handling and actual hands used.

No general-purpose rules-expression interpreter, separate property training, standalone mastery profile, effect execution engine, persisted inherited trait list or separate group training level is needed. Complete progression is a derived view; ordinary operation authorization and effects remain with their existing owners.

## Development cutover

Owner clarification: the entire system is in development; there is no requirement to preserve existing content. The binary coverage model is removed directly; numeric training grants now carry either a minimum level or an advancement. Do not implement legacy flag migration, dual APIs or compatibility layers solely for current development state. Preserve existing infrastructure where useful, and retain intentional source-edition conversion as a distinct feature. Update active consumers and tests to the new contract rather than retaining superseded behavior.

## Open integration

The trusted equipment adapter now projects direct group/type/linked-item grants and shares the ancestor traversal with qualification coverage. Canonical trait definitions are bound to the native snapshot; additional verified property/material sources are inputs. Actual item/handling composition remains pending. The existing authenticated equipment-training coverage endpoint now exposes a derived reference trait view using resolved numerical training, without accepting unverified context facts. Actual item/configuration execution remains outside that reference view. Next consolidate source authoring and choice intake, connect verified material and handling facts. Author actual trait mechanics and unlocks only after those contracts are available. No existing gameplay traits or source grants are changed by this increment.
