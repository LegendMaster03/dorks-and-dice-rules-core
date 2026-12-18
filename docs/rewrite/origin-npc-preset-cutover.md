# Origin-built NPC preset cutover

Twenty-one agreed first-party source blocks are replaced by native Origin-built encounter recipes: 15 Warrior and six Magic-User. They use new `npc-preset.*` IDs, not aliases of the old creature identities. The authenticated read-only mechanics route is `GET /api/mechanics/v1/npc-presets/{presetId}`, with optional `origin` (a direct Species or Ancestry) and `level` (1–20). Test fixtures and working evidence still describe the old content; independent SRD catalogs are unchanged.

Each preset supplies an editable Origin and level, one class, a catalog-resolved loadout, and an encounter tactic. Levels are draft encounter choices, not derived from Challenge Rating. Origins with unresolved mandatory selections fail through the existing Origin evaluator rather than being silently completed. The class owns all levels. For ordinary armor, the preview projects the native physical AC contributions and walking-speed adjustment using the existing equipment reference owner. It assumes a properly sized suit for preview only. The rest of the loadout is declared, not granted, equipped, or paid for. The Bandit Captain, Gladiator, and Druid use Studded Leather Armor, an authored variant of ordinary Leather Armor. Other encounter essentials use existing items: bows carry arrows, crossbows carry bolts, pistols carry firearm bullets, and the divine casters and Druid carry an Emblem or Sprig of Mistletoe as appropriate. These are starting quantities and declared foci, not a new ammunition rule or casting entitlement.

The presets are **catalog conversions and statblock previews**, not evidence of a complete encounter runtime. Active Talents and reactions, shield and weapon qualification, weapon action and ammo settlement, casting payment, and per-role special actions still need their owners. Spell tiers are checked but do not create slots. The Priest's legacy Divine Eminence slot pool remains in historical evidence and is not automatically awarded by its new preset. Authored tactics are guidance, not hidden mechanics.

## Roles that do not need standalone creature definitions

- **Noble:** use the existing `background.noble`; `upbringing.aristocratic` is available independently when it describes the upbringing.
- **Cultist:** use an appropriate Life Experience. `background.acolyte` can fit some cultists; it is not a blanket Cultist Background. No dedicated native Cultist Background or Upbringing was found. Cultist Fanatic is a separate, classed Magic-User preset.
- **Commoner:** ordinary NPCs can use an Origin and a suitable existing Background or Upbringing, or no specialized Life Experience where none is warranted. No mandatory Commoner Background was found or added.

The three standalone entries above are removed. Assassin and Spy remain unchanged while the Rogue-like NPC progression question is open. This cutover adds no classes, changes no Origins, and does not migrate other Bestiary creatures.

## Spy and Assassin Warrior prototype

Two additional editable encounter presets use the same Warrior progression and its single Talent choice. They are side-by-side tests, not replacements for the current `monster.spy` and `monster.assassin` entries.

- **Spy** (default level 4): Escape Artist allows the Spy to use its Bonus Action to Disengage on its turn. The primary Action remains available and retreat uses ordinary movement. Ordinary constraints still apply. It grants no Hide, extra movement, or automatic escape from a hold. The existing Spy Background is suggested for investigation and tradecraft; it does not mechanically apply in this preview.
- **Assassin** (default level 9): Ambush gives Advantage to one ordinary weapon attack on its first turn against a target that has not started its first turn. Declare before rolling and spend the once-per-encounter use even on a miss. This does not grant an attack, add damage, bypass ordinary roll-mode composition, or bring over built-in poison or Evasion.

A DM can run both directly from the Talent descriptions. A stat block preview and hypothetical eligibility checks do not establish live initiative ownership, atomic use consumption, or permitted combat spending. The shared activity planner supports Bonus Action Disengage with explicit verification from an activity owner. It pays from the existing budget and sets the same turn-local Disengage state as the ordinary Action; this preset preview does not register a live source authority. For Ambush, a live owner must bind initiative facts, declaration and use to one actor, target and attack. Do not remove the existing entries on the strength of previews. Reconsider a separate progression only if several roles need a common level-scaled trade-off against Warrior, rather than a single encounter behavior each.
