# Weapon handling design

Status: owner-approved handling direction and Strength thresholds, December 4, 2026. Individual group policies, precise size limits, item baseline assignments and runtime implementation remain pending.

## Design goals

Keep the tabletop calculation short, discrete and reproducible without software. Equipment differentiates fighting styles and contributes to martial combat progression without replacing class identity. Martial classes are the primary consistent source of equipment advancement; other sources remain possible. Class advancement schedules and multiclass balance are outside this workstream. Independent earned advancement grants accumulate normally.

## Approved handling model

Each weapon has a baseline Light, Normal or Heavy handling category for its intended wielder size. Adjust for the relative size of the weapon and the wielder by one category per size difference. An item intended for a larger wielder becomes harder to handle; one intended for a smaller wielder becomes easier to handle.

Apply a Strength adjustment:
- Strength 7 or lower: one category heavier.
- Strength 8–17: unchanged.
- Strength 18 or higher: one category lighter.

The resolved handling category, rather than an independently assigned universal Two-Handed property, determines operating requirements through weapon group rules. Inherent mechanism limitations are represented by group rules, with specific weapon overrides where justified. Multiple conflicting inherited rules must be resolved explicitly; no arbitrary parent ordering.

Light is the lowest ordinary handling category; beyond Heavy is ordinarily unusable. Resolve handling when equipment, wielder size or Strength changes, not during every attack. Do not introduce continuous mass/Strength ratios or exact dimension calculations as part of ordinary handling. Actual weight remains relevant to inventory and crafting. Exceptional material adjustments remain a candidate, not an approved numeric rule.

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

- Maximum allowable relative size difference, independently of the Strength adjustment.
- Boundary ordering for combined adjustments beyond the ordinary handling range, including whether high Strength can compensate for an otherwise oversized weapon.
- Complete group-specific operation policies, exceptions, loading requirements, and each type's baseline handling.
- Handling adjustments from exceptional material/construction and unusual anatomy.
- Exact ordinary weapon property definitions, attack and damage statistics, mastery effects and unlock ranks.

The existing verified handling fact adapter and trait inheritance contract will consume these resolved characteristics. Do not infer handling eligibility from a source-edition label or grant traits from a claimed client fact. No runtime mechanics or content statistics are changed by this approval record.
