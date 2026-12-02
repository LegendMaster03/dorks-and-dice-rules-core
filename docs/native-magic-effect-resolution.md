# Native magic effect contract — workstream C (draft)

Pinned baseline: cd9667c1fd1697b8b1249973bf2515ba2b9c0bc8. Design: 56b0220ede3a5ee02a188f279c68793c200bdd29.

This is a server-side detached plan contract, not a public endpoint, spell grant, payment operation, or persistence interface. Catalog publication remains reference-only. Workstream B supplies the completed cast context; an authenticated owner-side authority independently verifies the exact cast, definition, targets, rolls and current state. E commits the entire plan once, using current revisions and replay protection. D consumes persistent plans; no activation or maintenance occurs here. No plan may be committed on unresolved/unauthorized results.

The chosen scaling direction is actual-tier-first, explicit additive formulas and thresholds. Character level is separate (cantrips); an explicitly authored caster-level rationale is required for rare dependencies. Effective tier is a separate interaction value. Ascendant modifies only effective level and save DC; it never changes normal scaling. No implicit below-base form.

The pinned health engine has Heal and GrantTemporaryHitPoints but no damage operation. Damage outcomes are pre-mitigation inputs to the future authoritative damage boundary; they must not be subtracted directly from HP. Existing health authority must approve proposed healing/temporary HP events. Conditions and modifiers are typed plans, not a second condition engine. No default penetration formula; only independently adjudicated evidence can cross that boundary. Save-advantage is separate.

Definitions selected for review will be staged separately from the published corpus and require explicit review before production promotion. Comparative DC, attack critical, penetration and stacking proposals are not adopted as defaults.
