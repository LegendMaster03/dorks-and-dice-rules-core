# Weapon handling design

Status: owner-approved Bulk-based handling, independent Weight, signed storage, and Strength thresholds, December 4, 2026. Individual group policies, Bulk assignments and runtime implementation remain pending.

## Design goals

Keep the tabletop calculation short, discrete and reproducible without software. Equipment differentiates fighting styles and contributes to martial combat progression without replacing class identity. Martial classes are the primary consistent source of equipment advancement; other sources remain possible. Class advancement schedules and multiclass balance are outside this workstream. Independent earned advancement grants accumulate normally.

## Approved handling model

Creature size and equipment Bulk share a signed numerical scale centered on Medium (0). Creature size indices are Fine -4, Diminutive -3, Tiny -2, Small -1, Medium 0, Large 1, Huge 2, Gargantuan 3, and Colossal 4. Equipment Bulk is an independently authored abstract measure of handling difficulty, incorporating size, weight, construction and balance. It is not a physical weight, creature footprint, or intended wielder size.

Bulk and creature size index use signed 8-bit integers (C# sbyte). Strength handling adjustment also fits sbyte; use promoted int arithmetic for intermediate differences to avoid overflow. Use a byte-backed enum for the derived handling category.

Effective handling capacity = creature size index + Strength adjustment.
- Strength 7 or lower: -1 capacity.
- Strength 8–17: 0 capacity adjustment.
- Strength 18 or higher: +1 capacity.

Relative Bulk = equipment Bulk - effective handling capacity.

| Relative Bulk | Handling |
| --- | --- |
| -1 or lower | Light |
| 0 | Normal |
| 1 | Heavy |
| 2 or higher | Excessive (ordinarily unusable) |

The resolved handling category determines operating requirements through weapon group rules, rather than a universal separately assigned Two-Handed property. Inherent mechanism limitations are represented by group rules, with specific weapon overrides where justified. Multiple conflicting inherited rules must be resolved explicitly; no arbitrary parent ordering.

Resolve handling when equipment, creature size or Strength changes, not during each attack. Bulk and Weight are independent equipment statistics. Weight remains measured in pounds for inventory, carrying capacity, encumbrance and physical load. Materials, construction and modifications may alter either or both where authored. Neither statistic automatically determines the other. There is no quadratic or exponential conversion from physical weight to Bulk, no universal weight-based handling table, and no additional intended-wielder-size adjustment to the already authored Bulk. Physical clearance and actual dimensions are distinct concerns. The signed category index is not a statement that physical spatial size grows linearly.

## Illustrative group rules

These examples establish the intended shape of group rules; they are not a final complete group policy catalog.

| Group | Light | Normal | Heavy |
| --- | --- | --- | --- |
| Swords | One hand | One hand | Two hands |
| Axes | One hand | One hand | Two hands |
| Hammers | One hand | One hand | Two hands |
| Crossbows | One hand | Two hands | Unusable |
| Bows | Two hands | Two hands | Unusable |
| Blowguns | One hand | One hand | Two hands |

Light crossbow operation refers to the relative handling category, not solely the Light Crossbow type name. Firing and loading may have distinct hand requirements. Actual hands used remain distinct from minimum hands required; Versatile is a candidate benefit for additional grip, not another minimum-hands property.

## Open decisions

- Whether exceptional physical geometry requires an independent usability restriction beyond the resolved Bulk and group rules.
- Complete group-specific operation policies, exceptions, loading requirements, and each type's authored Bulk.
- Specific Bulk and Weight changes from exceptional material/construction, and unusual anatomy.
- Exact ordinary weapon property definitions, attack and damage statistics, mastery effects and unlock ranks.

The existing verified handling fact adapter and trait inheritance contract will consume these resolved characteristics. Do not infer handling eligibility from a source-edition label or grant traits from a claimed client fact. No runtime mechanics or content statistics are changed by this approval record.
