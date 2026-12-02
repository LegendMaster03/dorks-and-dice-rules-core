# Native magic effect contract — workstream C (draft)

Pinned baseline: cd9667c1fd1697b8b1249973bf2515ba2b9c0bc8. Design: 56b0220ede3a5ee02a188f279c68793c200bdd29.

This is a server-side detached plan contract, not a public endpoint, spell grant, payment operation, or persistence interface. Catalog publication remains reference-only. Workstream B supplies the staged completed-cast context before payment or terminal commit; an authenticated owner-side authority independently verifies the exact cast, definition, targets, rolls and current state. E commits the entire plan once, using current revisions and replay protection. D consumes persistent plans; no activation or maintenance occurs here. No plan may be committed on unresolved/unauthorized results.

The chosen scaling direction is actual-tier-first, explicit additive formulas and thresholds. Character level is separate (cantrips); an explicitly authored caster-level rationale is required for rare dependencies. Effective tier is a separate interaction value. Ascendant modifies only effective level and save DC; it never changes normal scaling. No implicit below-base form.

The pinned health engine has Heal and GrantTemporaryHitPoints but no damage operation. Damage outcomes are pre-mitigation inputs to the future authoritative damage boundary; they must not be subtracted directly from HP. Existing health authority must approve proposed healing/temporary HP events. Conditions and modifiers are typed plans, not a second condition engine. No default penetration formula; only independently adjudicated evidence can cross that boundary. Save-advantage is separate.

Definitions selected for review will be staged separately from the published corpus and require explicit review before production promotion. Comparative DC, attack critical, penetration and stacking proposals are not adopted as defaults.

## Transformation boundary

The completed-cast context carries the authorized Ascendant increment, mutually exclusive Twin/Expanded Targeting mode, and at most one selected initial numerical result for Amplified and/or Maximized. Class eligibility, combinations and payment remain outside C. Expanded Targeting evaluates only the target-count schedule at actual tier + 1, requiring exactly one additional target and an available tier; all effect magnitudes remain at the actual tier. Twin is gated by single-creature scope and independent source eligibility evidence. The initial numerical adapter supports a selected dice-only damage/healing result: amplified = rolled + floor(rolled / 2), maximized = maximum, combined = maximum + floor(independently rolled / 2). Flat-modifier, critical, partial-save, shared-area roll and other unusual compositions require additional reconciliation; they return unresolved, rather than inventing ordering. Widened and other property transforms must not be dropped or approximated by a caller; geometry/target authorization belongs in the B/E integration, and the candidate definitions have no continuous-area spell. Recurring dice are not initial dice. Save resistance consumes the verified pre-resistance roll mode: ordinary/advantage becomes advantage, disadvantage cancels to normal. Emphasis composition remains unresolved.

## Staged definition inventory

All values below are review candidates based on the existing native SRD 5.2.1 reference. No spell access or catalog executable flag is changed.

| Definition identity | Page | Exact candidate effect | Review / boundary |
|---|---:|---|---|
| effect.fire-bolt.srd52.creature.v1 | 132 | Normal AC attack; 1d10 fire; +1d10 at character levels 5, 11, 17 | Confirm AC; only creature damage. Objects and ignition not supported. Critical evidence must come from authority. |
| effect.sacred-flame.srd52.v1 | 159 | Dexterity save negates; 1d8 radiant; +1d8 at 5, 11, 17 | Confirm independent Dexterity save; partial cover exclusion must be reflected in verified save facts. |
| effect.cure-wounds.srd52.v1 | 121 | Automatic touch; 2d8 + casting ability, +2d8 per actual tier over 1 | Confirm source edition, eligibility including constructs/undead, minimum healing with negative ability; ordinary living subset only. |
| effect.false-life.srd52.v1 | 129 | Self; 2d4 + 4 temporary HP, +5 per actual tier over 1 | Confirm source edition and existing temporary HP lifetime/expiry policy. |
| effect.bless.srd52.v1 | 113 | Up to 3 creatures +1/actual tier; 60 s concentration; +1d4 on affected attack and save rolls | Confirm independent save coverage and stacking; D owns duration/maintenance and subsequent rolls. |

The canonical source release and page must match the active spell reference; exact cast, definition identity and catalog fingerprint are part of the authorized request. The implementation returns partial mechanical coverage only when the authority approves the particular candidate scope; no full-source executable claim is made. Missing native damage application, object state and ongoing effect execution remain explicit. No public endpoint or production authority is installed.

## Consumer handoff

- B: Construct `NativeCompletedMagicCast` from the verified completed casting context. Provide exact catalog, grant/source occurrence, actual tier, effective tier, casting ability and verified attack/DC values. BaseSaveDc excludes the Ascendant increment. Do not treat a payment event as proof of completed casting. Do not accept client-selected effect identifiers or arbitrary transformations without server-side authorization.
- D: Consume `NativeMagicPersistentPlan` grouped by cast, retaining target and source occurrence, definition identity, actual/effective tier, duration and concentration. Frozen component magnitudes describe future roll parameters (Bless d4), not an initial roll or separate concentration commitment per target. D must verify effect scope, stacking, termination and replay before application.
- E: Resolve using trusted target evidence and verified rolls. Target kind, geometry, partial cover, condition context, derived effective defense values and resistance are server-verified; do not infer those from client assertions. On resolved results, commit all authorized changes once against the same owner revisions. HealthResult is detached; do not replay it as a second heal. Damage amount is pre-mitigation and not an HP debit. The condition apply/remove and modifier outcomes require the owning condition/effect authority; exact source/occurrence ownership and existing conditions must be verified. No partial state mutation on failure.
- A: The candidate registry is not a repertoire or grant list; do not derive availability from it or promote spell access's Executable field.

## Validation

Added xUnit regression tests for real canonical catalog lookup, all AC profiles, exact independent save lookup, cap-aware healing, temporary HP replacement, actual vs effective tier, candidate/source identity, cantrip threshold behavior, resistance separation, scoped Metamagic, condition intents and persistent handoff. These are fixture-authorized tests, not proof of a live cast, owner approval or consumer integration. Local build is unavailable in the connector-only environment; draft PR CI must establish compilation and test results.
