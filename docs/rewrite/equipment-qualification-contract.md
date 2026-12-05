# Native equipment qualification contract

Status: numerical equipment training replaces binary coverage. See [numerical-equipment-training-contract.md](numerical-equipment-training-contract.md) for current arithmetic and [equipment-trait-inheritance-contract.md](equipment-trait-inheritance-contract.md) for shared traits. Source intake consolidation remains pending.
Ruleset: first-party-001.
Source decision: docs/rewrite/native-rules-design-specification.md, November 9, 2026.

## Architectural decision

Equipment training is one numerical level per canonical equipment type. Proficiency and mastery are derived, not separate authoritative tracks. The resolver collects verified earned source grants, uses the highest minimum level plus distinct cumulative advancements, and resolves transitive equipment group coverage. No separate group level or item-instance training is stored. See the numerical contract for current authoring and source intake boundaries.

Native equipment types and groups live in data/rulesets/first-party-001/native/equipment-qualifications.json. This is an **equipment training taxonomy**, NOT a complete item inventory, item catalog, or collection of purchasable objects. NativeCatalogLoader checks referenced groups, category consistency, and cycles. No display-name inference is permitted.

**Weapon hierarchy:** Weapon is the top-level equipment category (`equipmentCategory: "weapon"`, with the broad scope `equipment.group.weapon.all`). Weapon families such as **Maces**, **Swords**, and **Axes** are intermediate equipment groups under this category, identified by `equipment.group.weapon.family.*`. Individual canonical weapons remain `equipment-type` leaves. Simple and Martial are independent classifications relative to weapon families, not replacements for the weapon-family hierarchy. Every currently reconciled native weapon type has an explicit authored family membership; additional source weapon definitions must be assigned a reviewed family when promoted to native content.

## Identity schema

A specific type:

    {
      "id": "equipment.weapon.longsword",
      "name": "Longsword",
      "kind": "equipment-type",
      "equipmentCategory": "weapon",
      "groupIds": [
        "equipment.group.weapon.martial",
        "equipment.group.weapon.family.sword",
        "equipment.group.weapon.melee"
      ]
    }

A group:

    {
      "id": "equipment.group.weapon.martial",
      "name": "Martial Weapons",
      "kind": "equipment-group",
      "equipmentCategory": "weapon",
      "parentGroupIds": ["equipment.group.weapon.all"]
    }

A weapon family is an intermediate group beneath Weapon:

    {
      "id": "equipment.group.weapon.family.mace",
      "name": "Maces",
      "kind": "equipment-group",
      "equipmentCategory": "weapon",
      "parentGroupIds": ["equipment.group.weapon.all"]
    }

Its individual weapon types have both a family membership and a Simple/Martial classification:

    { "id": "equipment.weapon.mace",
      "kind": "equipment-type", "equipmentCategory": "weapon",
      "groupIds": ["equipment.group.weapon.simple", "equipment.group.weapon.family.mace"] }

    { "id": "equipment.weapon.morningstar",
      "kind": "equipment-type", "equipmentCategory": "weapon",
      "groupIds": ["equipment.group.weapon.martial", "equipment.group.weapon.family.mace"] }

Here, `equipment.weapon.mace` denotes the **base Mace weapon type**, not an individual weapon owned by a character. `equipment.group.weapon.family.mace` grants proficiency across the Mace family. This distinction applies throughout the weapon catalog. Mace-family proficiency covers the base Mace and Morningstar; proficiency with only the base Mace does not. Simple Weapon proficiency covers the Mace but not the Martial Morningstar. All Weapons covers both.

Valid categories: weapon, armor, shield, tool. An equipment type can belong to multiple authored groups. Parent groups confer broader coverage; sibling groups do not. A native item can point to a type with equipmentTypeId, but item possession does not infer qualification. Unknown items and missing links return unresolved rather than not proficient.

## Base weapon types, magic variants, item definitions, and inventory instances

The weapon hierarchy stops at the **base weapon type**, not at an owned or named item. The next levels belong to the item system, not to separate proficiency tracks:

1. **Category:** Weapon — `equipmentCategory: "weapon"`.
2. **Family:** Swords — `equipment.group.weapon.family.sword`.
3. **Base type:** Longsword — `equipment.weapon.longsword`.
4. **Item definition:** an ordinary Longsword, a +1 Longsword, or a Flame Tongue Longsword. These are distinct definitions with their own item/magic properties; each can reference the same canonical `equipmentTypeId`.
5. **Owned instance:** the particular item in a character's inventory, with its own ownership, enchantments, charges, durability, modifications, or other state. Instances are not native proficiency targets.

For **ordinary and magic variants retaining the base weapon's proficiency rules**, native item definitions explicitly link to that base type. Example *illustrative resolved native item definitions* (not currently promoted source content):

    { "id": "item.example.longsword", "name": "Longsword",
      "kind": "item", "equipmentTypeId": "equipment.weapon.longsword" }

    { "id": "item.example.plus-one-longsword", "name": "+1 Longsword",
      "kind": "item", "equipmentTypeId": "equipment.weapon.longsword" }

    { "id": "item.example.flame-tongue-longsword", "name": "Flame Tongue Longsword",
      "kind": "item", "equipmentTypeId": "equipment.weapon.longsword" }

    { "id": "item.example.flame-tongue-rapier", "name": "Flame Tongue Rapier",
      "kind": "item", "equipmentTypeId": "equipment.weapon.rapier" }

A Longsword proficiency resolves identically for the first three item definitions; it does **not** grant proficiency with the Rapier, even though both magic items use the Flame Tongue variant. Sword-family proficiency can cover both. The `item.example.*` records are examples only; no magic effects or real item identities are created by them.

A reusable magic-variant template (for example, `magicvariant.1-weapon` or `magicvariant.flame-tongue`) is **not** automatically a proficiency target, an owned inventory instance, or a new base type. Composition of base items with variant templates must yield a resolved item definition with an explicit `equipmentTypeId`. The current working corpus contains base items, named magic items, and reusable magic variants, many still awaiting native reconciliation. The equipment resolver does not execute that composition, does not infer type from a source `baseItem` token or a display name, and does not promote working definitions by itself.

**Exceptional magic items require explicit reconciliation.** The retained source for Sun Blade, for example, allows proficiency through either Longswords or Shortswords. A single `equipmentTypeId` cannot represent that alternative. The existing evaluator does not yet have a verified item-specific alternate-proficiency rule, so do not treat a basic Longsword link as a complete Sun Blade implementation. Multi-form weapons or items that change their underlying weapon type require similarly explicit handling. These exceptions should be authored as approved mechanics, not silently inferred from magical names or properties.

## Authored grants

Eligible native Classes, Origins, features, feats, and other source entities may contain equipmentProficiencyGrants either at their root or inside definition. Fixed grants name one canonical type or group. For a Rogue:

    {
      "equipmentProficiencyGrants": {
        "fixed": [
          {"id": "thieves-tools", "targetId": "equipment.tool.thieves-tools"}
        ]
      }
    }

For an individual weapon *type*, use `targetId: "equipment.weapon.longsword"`. For a weapon family, use an explicit group such as `equipment.group.weapon.family.sword`. For all weapons, use `equipment.group.weapon.all`. Simple and Martial remain separate classification scopes (`equipment.group.weapon.simple` and `equipment.group.weapon.martial`). Shields use `equipment.group.shield.all`. Selecting a weapon `equipment-type` never implicitly selects its whole family.

Choice grants declare count and fromCategory. By default `selectionKind` is `equipment-type`: optional `fromGroupIds` limits candidates to individual types covered by the listed groups, and optional `fromTypeIds` limits them to an explicit set of individual types. Both restrictions apply together if present. Unknown, duplicate, or cross-category type IDs fail closed.

For a choice of **weapon families** or other equipment groups, set `selectionKind` to `equipment-group` and supply a **required** `fromGroupIds` list. In this mode, the list is an exact whitelist of selectable equipment groups, *not* a set of parent scopes to expand. This prevents a choice of one family (Maces or Swords) from inadvertently offering All Weapons or Martial Weapons. `fromTypeIds` is not valid in group-selection mode. Only offer broad categories when the authored source expressly authorizes them.

    {
      "equipmentProficiencyGrants": {
        "choices": [
          {
            "id": "gaming-set",
            "count": 1,
            "fromCategory": "tool",
            "fromGroupIds": ["equipment.group.tool.gaming-set"]
          }
        ]
      }
    }

A family-only selection can use an explicit whitelist:

    {
      "equipmentProficiencyGrants": {
        "choices": [
          {
            "id": "weapon-family",
            "count": 1,
            "fromCategory": "weapon",
            "selectionKind": "equipment-group",
            "fromGroupIds": [
              "equipment.group.weapon.family.mace",
              "equipment.group.weapon.family.sword"
            ]
          }
        ]
      }
    }

The engine rejects a source that supplies both a root and nested equipmentProficiencyGrants block, an unsupported property at the grant-block or grant-entry level, or a block with no grants for the requested mode. Those situations return unavailable rather than silently dropping effects. Evaluation is bounded across the entire request: up to 1,000 fixed-grant occurrences and 200 choice occurrences, separate from per-source limits. These limits are work-safety bounds, not gameplay limits.

Class sources may also declare multiclassFixed and multiclassChoices. A Source with GrantMode = multiclass reads ONLY these entry-specific grants; it never defaults to the standard Class grants. Not all Classes have an approved multiclass grant structure yet. Existing Bard artistic training and multiclass skill choices remain separate from equipment qualification.

## Resolver contract

NativeEquipmentQualifications.Resolve accepts RulesetId, Fingerprint, Sources, and optional SelectedChoices. Each Source has SourceId, OccurrenceId, and GrantMode (standard by default; multiclass only for Class sources). The caller MUST verify that the character earned the source, is at the appropriate advancement event, and satisfied feature/choice prerequisites; a matching ID alone is never proof of entitlement.

Choice key: sourceOccurrenceId/choiceId. Both component IDs reserve the slash separator; using a slash within either ID is invalid so that two unrelated choices cannot share the same persisted key. The combined key may contain up to 321 characters. SelectedChoices maps that key to distinct eligible qualification IDs of the declared count. Missing selections return needs-choices and eligible candidates, without partial qualification grants. Malformed grants, unresolved references, unsupported choices, and duplicated source occurrence IDs return unavailable without partial grants. Stale fingerprints return invalid.

A resolved projection lists each unique qualification and all matching NativeEquipmentQualificationProvenance occurrences. The current numerical reducer deduplicates identical earned grants per type, uses the highest minimum, and sums distinct advancements.

NativeEquipmentQualifications.Covers(projection, equipmentId) checks an equipment-type ID or a **resolved native item definition** explicitly linked by equipmentTypeId. Multiple mundane or magical item definitions can link to one canonical type without creating duplicate training. It does not accept an inventory-instance ID or unresolved magic-variant template. Results:
- resolved: numeric TrainingLevel, derived Proficient and MasteryLevel, and matching grant provenance
- unresolved: null TrainingLevel where the type/link/scope is unknown
- unavailable: null TrainingLevel when the grant projection has not fully resolved

Authenticated endpoints under /api/mechanics/v1/ (or /api/private/mechanics/v1/ on the private ingress):
- POST characters/equipment-proficiencies: a NativeEquipmentQualificationRequest
- POST characters/equipment-proficiencies/coverage: an object containing qualifications (same request) and equipmentId (the target)

Example qualification request:

    {
      "rulesetId": "first-party-001",
      "fingerprint": "<active-native-fingerprint>",
      "sources": [
        {
          "sourceId": "class.barbarian",
          "occurrenceId": "class-entry-1",
          "grantMode": "standard"
        }
      ]
    }

## Source-specific boundaries

- Barbarian martial group covers the native Longsword and other explicitly classified martial weapon types; shield proficiency is independently represented.
- The Weapon category is above individual weapon-family subcategories. A Mace-family grant covers the explicitly grouped Mace (Simple) and Morningstar (Martial). An individual Mace grant does not confer Morningstar proficiency; neither individual grant implies proficiency with the whole family. Group and classification grants can overlap, retaining provenance without stacking.
- A specific weapon grant does not confer its sibling weapons. Broad and narrow overlapping grants preserve their independent provenance with one numerical outcome.
- Rogue Thieves' Tools proficiency does not imply skill.open-lock. Open Lock Skill does not grant Thieves' Tools proficiency. Possessing the tool item does not confer proficiency.
- A Gaming Set qualification does not imply every Gaming Set; Musical Instrument qualification does not imply every instrument unless an authored group does so.
- Smithing, Cooking, Forgery and other native Competencies retain their own ranks/proficiency. Associated tools are equipment associations, not an independent required training track. The engine never derives equipment grants from associatedTools. Duplicate Competency proficiency is governed separately by the configurable rank-or-alternate policy.
- The Rogue's existing martial-with-finesse-or-light-property scope is currently represented by an explicit native group with membership for the types reconciled so far. It is not a general 5.x item property filter and must grow alongside the equipment catalog.
- Druid natural attacks in eligible forms are form/combat entitlements, not presumed equipment proficiencies. Existing raw class content is retained for that separate reconciliation.

## Numerical training and inherited trait reference

The two-bit mask is removed. The current common source intake accepts numerical minimumLevel or advancement fields on fixed and counted choices. The existing dedicated mastery source intake contributes +1 advancements to the same reducer while source intake consolidation remains pending; it is not a second character progression track. See [numerical-equipment-training-contract.md](numerical-equipment-training-contract.md).

The existing authenticated equipment-training endpoints resolve earned sources and selected choices from the active snapshot. The coverage response includes coverage.trainingLevel, coverage.proficient, coverage.masteryLevel, unified coverage.provenance, and traits. The latter is a catalog-derived progression/availability view from the same resolved training level, not a verified actual-item attack context. Conditional facts absent from this reference evaluation remain unresolved. No legacy mask or parallel versioned API is maintained.

## Outstanding policy

Weapon hit calculations, armor penalties, shield defense/usage, tool and Skill check interactions, untrained use, Advantage and bonus stacking are NOT selected by this evaluator. The approved duplicate Skill and specific-tool proficiencies may be replaced with another proficiency of the same kind after source authorization. The equipment evaluator itself does not invent choices, and broad/narrow weapon overlap does not award wild weapon proficiency. Approved domain-specific evaluators must supply these later.

Conditional grants need trusted, server-validated form/feature state. A client-submitted flag is not sufficient proof of a conditional entitlement. Such authoring and checking are deferred until that source context is approved.

Land and Water Vehicles are source-authored Soldier/Sailor operator qualifications (`qualificationCategory: "vehicle"`, `vehicleType: "land"` / `"water"`). They are not equipment IDs, tool handling, Navigation Competency, owned vehicles, or Weapon Mastery. The shared four-category equipment resolver does not execute them. Vehicle operation mechanics and taxonomy are outside Pillars 1 and 3; preserve these grants for the separate vehicle system without remapping them to tools.

**Gladiator's approved arena-weapon choice is not an exhaustive static allowlist.** The native choice uses `selectionKind: "equipment-type"`, `fromCategory: "weapon"`, `count: 1`, and `fromGroupIds: ["equipment.group.weapon.all"]`. The group supplies **candidate base types**, not a grant of proficiency with every weapon. The chosen type must match the ordinary, mundane, inexpensive starting weapon. The DM determines whether the weapon suits the character's arena discipline under the written rule. The Gladiator benefit and starting-item entry now reference the same `equipmentTypeChoiceId: "arena-weapon"`; the item carries `itemRequirements` for matching type, mundanity, and price suitability. Arena appropriateness is resolved by the DM rather than a machine-enforced predicate. The current equipment resolver does **not** adjudicate those contextual item constraints or materialize owned instances. The future Origin selection authority must preserve the matching base weapon type and ordinary starting item; it does not need to decide arena suitability. Do not narrow the approved "any appropriate arena weapon" rule to an arbitrary `fromTypeIds` list; the type catalog includes Weighted Net and Trident; complete statistics and starting item suitability remain pending. Do not infer missing catalog identities or their memberships from names.

Validation: NativeEquipmentQualificationsTests exercises coverage, overlap, provenance, actual item links, tool/Skill separation, crafting associations, counted choices, narrow instruments/games, multiclass distinctions, and fail-closed malformed grants and groups. Tests must not assert an exact catalog count or fingerprint.

## Current design

Use the numerical training and generic trait inheritance contracts linked at the beginning of this document. The previous binary entitlement model is superseded; no legacy migration is required for development content.
