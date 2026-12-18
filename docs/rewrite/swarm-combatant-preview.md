# Swarm combatant procedure: prototype

Standard, Advanced, and Swarm are separate procedures. Standard uses the baseline rules; Advanced adds individually targetable parts; Swarm represents several members as one combatant. The Swarm preview is a separate entry point, never requests Advanced components, and does not require a member-species flag.

## Authoring and state

Select one native member profile at its own level and an encounter formation. Author one group HP maximum, the threshold for the Bloodied attack, footprint, movement modes, and the two attack damage profiles. Do not derive group HP from a headcount or treat footprint as member size. The same member can use a different formation. The current group HP selects full, Bloodied, or defeated; a defeated group has no attack. The two active attacks share accuracy and the underlying member profile but differ in their authored damage.

Member size can determine clearance if the formation flows through an opening. The group still needs its full space to reform. Sharing an occupied destination is a separate DM choice for that formation. This preview takes measured clearances, not a proposed claim of actual map clearance.

An area covering several of the group's spaces selects the group HP owner once. The test sends one resulting hit to the existing health resolver. This does not create a new health ledger or allow damage without verified combat-owner evidence. Group healing and control, live placement, encounter turns, and attack payment still need receiving through the existing owners. A single-member effect must not be treated as a group-wide heal, grapple, or displacement without checking its scope. The Bloodied threshold is fixture data, not a new system-wide threshold or balance decision.

## Baseline: the 11 existing swarms

Test Bats, Beetles, Centipedes, Crawling Claws, Insects, Piranhas, Rats, Ravens, Spiders, Venomous Snakes, and Wasps before testing anything new. The source crosswalk lives in `tests/fixtures/swarm-existing-roster.json`. The fixtures preserve member size, group footprint, max HP, available movement, reach, and the full and Bloodied damage profiles. Tiny members do not imply a Medium group: the Bats entry is Large. Crawling Claws remains Undead; Swarm is not a Beast-only procedure.

The baseline exposed two important differences from the initial Rat/Piranha examples:

- Beetles, Centipedes, Spiders and Wasps author **0-foot reach**, representing attacks on a target in the swarm's space. Keep this on the group attack, not on every individual member. The preview preserves that reach; the actual overlap/attack owner is not wired here.
- Bloodied can change **die faces or a modifier**, not just die count. Ravens reduce faces and lose a flat modifier. Venomous Snakes reduce only the piercing die, leaving the poison dice unchanged. Each damage component keeps its type and may not increase its minimum, maximum, or expected damage; at least one component must be weaker.

The test uses a typed member stub to isolate these formation rules. It does not reconstruct inferred member stats, preserve every attack bonus, or execute Echolocation, Spider Climb, special zero-HP poison, Cacophony, Blood Frenzy, or Prone. The crosswalk notes which extra behaviors need a native owner. Insect movement picks one of the source's allowed modes rather than granting both as part of its alternative choice.

## Extension and controls

- **Rat Swarm:** a loose formation can pass through a rat-sized gap and share a destination, but cannot reform in that small gap. A tight formation using the same Rat profile exercises a new arrangement with group-sized clearance and no overlap.
- **Piranha Swarm:** the same flow and overlap rules work through native swim movement. A walk-only request fails in this swim-only formation fixture; this does not implement an environmental breathing check or remove the legacy swarm's limited land movement.
- **Standard Wolf control:** ordinary wolves retain separate positions, HP and turns in play. Pack Tactics depends on the state of other individual wolves and is not a Swarm rule. The Wolf fixture is unchanged, not replaced by a pack block.

No catalog creatures are promoted or changed. These are source-backed tests of the shared procedure and read-only previews, not published stat blocks or live combat execution.
