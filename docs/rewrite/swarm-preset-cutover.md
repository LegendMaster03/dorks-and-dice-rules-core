# Swarm preview and source cutover

Swarm is an encounter procedure, not a creature identity, a species eligibility flag, or an Advanced option. Select an individual creature directly at the authenticated read-only endpoint:

`GET /api/mechanics/v1/creatures/monster.rat/swarm?formation=loose&footprint=size.medium&maximumHitPoints=14`

That request replaces the named Rat recipe. The same Loose, Medium and 14 HP setup keeps the original movement (Walk 20, Climb 20), Tiny member size, Bite at +2 to hit, and 2 piercing damage at full strength or 1 when Bloodied. The former recipe lives only in `tests/fixtures/swarm-rat-preset.json`. Retired source blocks remain in the separate source archives.

Fixed creatures with complete ordinary attack inputs use their exact source attack and have no editable level or size. For a native member, the same endpoint accepts an authored level (or uses the default level) and optional member size. For example, `/api/mechanics/v1/creatures/monster.wolf/swarm?level=2` uses the native Wolf progression. Both cases use the shared Swarm generator. With more than one eligible attack use `attack` to select it. Optional `currentHitPoints` lets the DM preview reduced strength. Cohesive is the default formation; `footprint` edits the group's space, not member size. Advanced options are not accepted on this route.

The preview does not create an encounter, settle movement or attacks, or store group HP or initiative.
