# Band 1 Dragon consolidation

The active Bestiary has ten native Dragon progressions. The 30 imported wyrmling, young, and adult records were compared to those progressions for encounter behavior rather than numeric parity with SRD CR. The ten Ancient imports and unrelated Dragon entries are out of scope. Source records remain in the working archive and independent SRD catalogs.

| Comparison | Disposition | Reason |
| --- | --- | --- |
| Five chromatic wyrmlings and five young chromatics | Replace with the Wyrmling (level 3) and Young (level 5) presets of each native Dragon | All have native claw, flight, and their species' damaging breath by these levels. Preserve swimming for Black and Green, burrowing for Blue, climbing for Red, and swimming plus burrowing for White. Amphibious (Black/Green) and Ice Walk (White) are visible reference traits. |
| Five metallic wyrmlings and five young metallics | Replace with the Wyrmling (level 3) and Young (level 5) presets of each native Dragon | All ten now have their species' signature secondary breath. Its early form affects one chosen creature in the 15-foot cone; it does not add a separate use. |
| Ten adults | Replace with the Adult preset (level 10) of each native Dragon | Retain signature breath and movement. Add shared mature fear and follow-through attacks plus one distinct species maneuver. Use the native Action and Bonus Action budget, not SRD legendary turns, save overrides, or a copied spell list. |

Hatchling remains level 1 with a claw, not a renamed Wyrmling. Flight and breath are both present by the new Wyrmling preset; Young, Adult and Veteran retain their earlier defaults. The native sizes, speeds and forms of breath follow the native progression; the preset names do not recreate SRD categories or CR. Swimming, climbing, and burrowing scale at authored breakpoints; reference traits do not imply automated movement or breathing effects.

This is a catalog cutover for all 30 in-band imports with native counterparts, not proof of durable live combat. Checks cover both native and source counterparts, and HTTP tests exercise the native presets and retirement of former first-party IDs. The independent SRD package still serves the original rules and statblocks. There are no first-party compatibility redirects.


## Native Metallic refinements

The preserved source blocks informed five native secondary breath identities, not a copy of their charges, timing, or D&D progression. At level 3, Brass gains Sleep, Bronze gains Repulsion, Copper gains Slowing, Gold gains Weakening, and Silver gains Paralyzing Breath. The early secondary breath chooses one eligible creature anywhere in its 15-foot cone; Bronze pushes that target at most 5 feet. Starting at level 7, the secondary breath can affect every eligible target in its authored area, and Bronze pushes up to 10 feet. The primary breath is unaffected. Both versions share one encounter allowance with the primary breath. This gives young dragons their signature effect without the mature area control.

Brass also gains burrowing, Copper climbing, and Bronze and Gold swimming with the Amphibious reference trait. These belong to the species, not the Metallic family as a whole. The Adult pass below uses native alternatives rather than translating SRD spellcasting or legendary actions.

## Verified secondary-breath consequence candidates

The shared breath planner can now stage the four timed control effects with an independently verified action, area, recipient saves, shared use revision and authorized effect receiver. Each failed save needs the actual target's next logical end boundary and an unused effect occurrence, or verified suppression. The candidate uses the existing effect timeline, condition roots (Sleep and Paralyzing), movement adjustments (Slowing), and a Strength-based weapon attack roll grant (Weakening). Damage and a verified adjacent wake Action are alternate termination criteria for Sleep; they remove only that source's Unconscious root, leaving an independent source and any ordinary persistent Prone in place. A failed authority or missing recipient blocks the whole candidate, including the shared spend.

This remains an owner-commit contract. No production combat host has been wired to store or consume it. The younger cutover reflects authored tabletop capability and verified Core candidates, not live encounter acceptance. The preserved SRD blocks remain available independently.

## Adult encounter procedures

At level 10, every Dragon inherits **Dread Display** (one Action, once per encounter; up to two visible enemies that can see the Dragon) and **Rending Assault** (one Action for exactly two individual Claw attacks, one of which can become a Tail attack when available at level 11). Rending Assault is not a standard Attack Action and does not grant another Action or inherit an extra attack entitlement. The DM chooses between it, a breath, Dread Display, and other Actions. Frightened uses the native condition, with an explicit fear source and target turn boundary. The breath allowance is unchanged.

Each species adds one **Bonus Action** it can use once per encounter. These are intentionally modest: a Standard Dragon should remain runnable without a spell list, extra initiative windows, or blanket condition immunity. They use the same primary breath DC where a save applies, and are not another use of breath. For Black, Blue, and White, a small area adds an immediate positioning choice; Red protects other targets by drawing attacks; Green gives a single target a short Poisoned condition. Brass defends itself at range, Bronze interferes with nearby Reactions, Copper opens a target for an allied attack, Gold protects an ally, and Silver repositions a creature. An Adult preset edited below level 10 loses these traits; it does not carry special mechanics from its name.

These are tabletop procedures surfaced as reference traits in the Core preview. They are not live combat receipts or new permission to spend an Action. Ordinary combat, native breath candidates, and optional Advanced components are distinct. The corresponding SRD blocks retain their legendary resistance, lair bonuses, legendary actions and spellcasting. The native [Legendary Action type](../../data/rulesets/first-party-001/native/rules/action-economy.json) is available for explicit grants independently of the combatant setting, but this cutover does not grant any Dragon a Legendary Action pool or option. The Red wing fixture remains the one Advanced example in this slice, not a solo encounter design for every species. Ancient reference entries are outside Band 1 and intentionally retained.

## Pressure diagnostic

Run `dotnet run --project tools/DragonPressureProbe` from the repository root. It reads the same projected statblocks and the authored Bard and Warlock Hit Dice, then enumerates d20 faces for two explicit defensive profiles at each level (400 rows). It estimates one breath against one target followed by three melee rounds, or four melee rounds if no breath exists. The diagnostic assumes simplified critical dice, fixed equipment and save progression, uninterrupted attacks against one target, and no target damage, mobility, control, spell choices, allies, or ongoing effects. It is not an encounter win-rate simulation.

For Red and Gold, the light target's four-round mean rises from 34% of its HP at level 9 to 50% at level 10 and 64% at level 11; the armored target rises from 25% to 36% to 47%. Rending Assault and the following claw and Strength upgrades make this a real power breakpoint. Level 1 also reaches 95% against the light target if a Hatchling attacks the same character for four uninterrupted rounds. Review both in future party balance tests. Treat the solo target calculation as concentrated pressure, not as an encounter rating or a recommendation to raise lower-level damage.
