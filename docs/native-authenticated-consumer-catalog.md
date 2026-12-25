# Live native catalogs for authenticated tools

The authoritative native ruleset is continuously edited and is served to authorized Site users without a per-content-update approval.

## Authentication and access

The browser calls the existing Site registration gateway at:

`/tool-host/registrations/rules-core/api/upstream/api/consumer/v1/rulesets`

The Site gateway already issues a user-scoped, short-lived target ticket for authenticated users who can access the Rules Core service in the Dorks & Dice mode. Rules Core redeems that ticket through the existing Site introspection contract. Anonymous requests, mismatched Site modes, missing users, and tickets issued for a different purpose are rejected. There is no bypass to the private Wiki ingress and no new frontend secret. Access is governed by the existing Site account and Tool visibility controls.

`GET /api/consumer/v1/rulesets`, `GET /api/consumer/v1/rulesets/{id}/rules`, and `GET /api/consumer/v1/rulesets/{id}/rules/{ruleId}` use the same search, validation, pagination, and data DTOs as the native read-only public catalog, but require the authenticated Site ticket instead of anonymous distribution authorization. They serve only the authoritative `native/` snapshot; `working/`, `reference/`, and `conversions/` are not loaded.

The same package-level reference policy applies to the separate private Wiki reference endpoints after their own Site ticket validation. First-party access is preserved. `RulesCore:AuthenticatedReferenceAccess:AdditionalRulesetsCsv` explicitly grants additional package IDs to authenticated reference users, independently of catalog registration and fingerprint changes. The shipped Compose configuration sets `RULES_CORE_AUTHENTICATED_REFERENCE_RULESETS` to `dnd-5e,dnd-5-5e,fate-condensed`; set it to an empty string to retain first-party-only grants. Unknown, unregistered or unavailable packages are not served. Future registered packages without a reference grant remain denied unless separately approved for public distribution.

The public anonymous `/api/rulesets` endpoints retain the independent explicit distribution gate. Publicly approved packages remain readable through authenticated routes. Internal reference access does not imply public API redistribution approval, mechanics authorization or account-specific entitlements.

## Fingerprints

The catalog fingerprint remains a version identifier. It is returned in responses to support caching, diagnostics, encounter provenance, and explicit version-dependent mechanics calculations. It does **not** authorize access. An ordinary edit to native JSON changes the fingerprint but does not disconnect authorized tools.

Clients loading ordinary monster and condition references should accept the current definition by native ID rather than rejecting a recently updated fingerprint. Operations that require repeatable, exact-snapshot calculations may still use version checks, but those checks must not be confused with permissions.

## Scope and rollout

This change makes native monster and condition reference lookup work for authenticated Block Initiative users through an existing Site route. It does not authorize anonymous publication or change Site ticket authentication, mechanics authorization, or campaign writes.

Rollout order: Rules Core first, then Block Initiative. Verify a signed-in tool gateway request, an anonymous denied request, a current native monster and a condition, and a lookup after a content-only update. No Site database migration is required.

## Pact of the Chain familiar reference

`GET /api/consumer/v1/rulesets/first-party-001/familiar-reference/{monsterId}?fingerprint={catalogFingerprint}&warlockLevel={1–20}&warlockSize={sizeId}`
previews the standard Pact of the Chain familiar. The catalog advertises it with
`familiarReferenceContractVersion: 1`. The request requires a direct Site ticket
and an exact catalog fingerprint. Pass the Warlock class level, not total level.
The monster must have a native level-1 statblock and its level-1 size must not
exceed the Warlock's size. Static imports and DM exceptions are not part of this
standard preview.

`warlockLevel` drives the familiar foundation; `nativeCreatureLevel` in the
response shows the level used to project anatomy and native traits. The latter
stops at the creature's authored maximum. The `preview` object is the effective
creature projection, including projected HP, Hit Dice, saves, movement and
attacks. `deepenedPact` indicates the class-level unlock, not a combat permission.

This reference neither creates a familiar nor equips, stores, commands, or
revives one. A consumer must verify the actual Pact selection and individual
binding, and own an atomic transaction for live commands, shared Reaction and
resource use, Combo Attack, and long-rest revival. The core defeat reward
planner stages normal temporary-HP replacement for both recipients and
identifies the exact defeat that suppresses Dark One's Blessing. Command and
Combo Attack payment candidates share the same familiar Action; the shared
Reaction pays from the Warlock's existing Reaction budget. Revival stages the
same individual's restored health only from a verified Long Rest and available
soul. None of these candidates commits a saved record or settles an attack on
its own. Character Sheet and Block Initiative do not yet receive these
transactions.
