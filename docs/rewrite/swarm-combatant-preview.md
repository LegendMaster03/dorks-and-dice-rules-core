# Swarm combatant procedure: prototype

Standard, Advanced, and Swarm are separate procedures. Standard uses the baseline rules; Advanced adds individually targetable parts; Swarm represents several members as one combatant. The Swarm preview is a separate entry point, never requests Advanced components, and does not require a member-species flag.

## Authoring and state

The normal path is to select one native member profile at its own level and use **Swarm**. The shared generator chooses the next larger actual footprint, retains resolved movement, and uses the member's one ordinary attack. If the member has more than one attack, the DM selects one already authored. The default formation is Cohesive; Loose permits member-sized flow and overlap. The DM can also choose a footprint or HP budget without authoring a creature.

The shared test policy in `rule.swarm-generation-preview` currently doubles member HP and uses half group HP as the Bloodied boundary. Full strength doubles damage dice (or a positive flat damage component); Bloodied uses the ordinary member damage. Accuracy does not change. These numbers are test defaults, not a literal headcount or a final balance rule. Existing source damage splits, save riders, recharge effects, or special reach do not have to be reproduced. A custom formation can still override group stats through the explicit preview.

Member size can determine clearance if the formation flows through an opening. The group still needs its full space to reform. Sharing an occupied destination is a separate DM choice for that formation. This preview takes measured clearances, not a proposed claim of actual map clearance.

An area covering several of the group's spaces selects the group HP owner once. The test sends one resulting hit to the existing health resolver. This does not create a new health ledger or allow damage without verified combat-owner evidence. Group healing and control, live placement, encounter turns, and attack payment still need receiving through the existing owners. A single-member effect must not be treated as a group-wide heal, grapple, or displacement without checking its scope. The Bloodied threshold is fixture data, not a new system-wide threshold or balance decision.

## Baseline: the 11 existing swarms

Bats, Beetles, Centipedes, Crawling Claws, Insects, Piranhas, Rats, Ravens, Spiders, Venomous Snakes, and Wasps supplied the starting cases before testing anything new. Their source rows test special inputs the explicit preview can represent; they are not required content for the generic path. The source crosswalk lives in `tests/fixtures/swarm-existing-roster.json`. The fixtures preserve member size, group footprint, max HP, available movement, reach, and the full and Bloodied damage profiles. Tiny members do not imply a Medium group: the Bats entry is Large. Crawling Claws remains Undead; Swarm is not a Beast-only procedure.

The baseline exposed two important differences from the initial Rat/Piranha examples:

- Beetles, Centipedes, Spiders and Wasps author **0-foot reach**, representing attacks on a target in the swarm's space. Keep this on the group attack, not on every individual member. The preview preserves that reach; the actual overlap/attack owner is not wired here.
- Bloodied can change **die faces or a modifier**, not just die count. Ravens reduce faces and lose a flat modifier. Venomous Snakes reduce only the piercing die, leaving the poison dice unchanged. Each damage component keeps its type and may not increase its minimum, maximum, or expected damage; at least one component must be weaker.

The test uses a typed member stub to isolate these formation rules. All eleven stubs also run through the shared generator without a hand-authored group definition; the resulting stats need not match the legacy swarm. It does not reconstruct inferred member stats, preserve every attack bonus, or execute Echolocation, Spider Climb, special zero-HP poison, Cacophony, Blood Frenzy, or Prone. The crosswalk notes which extra behaviors need a native owner. Insect movement picks one of the source's allowed modes rather than granting both as part of its alternative choice.

## Extension and controls

- **Rat Swarm:** a loose formation can pass through a rat-sized gap and share a destination, but cannot reform in that small gap. A tight formation using the same Rat profile exercises a new arrangement with group-sized clearance and no overlap.
- **Piranha Swarm:** the same flow and overlap rules work through native swim movement. A walk-only request fails in this swim-only formation fixture; this does not implement an environmental breathing check or remove the legacy swarm's limited land movement.
- **Owl extension:** an existing typed Owl can generate a Swarm without an Owl Swarm catalog entry. The same Owl still projects normally as a Standard creature.
- **Standard Wolf control:** ordinary wolves retain separate positions, HP and turns in play. Pack Tactics depends on the state of other individual wolves and is not a Swarm rule. The Wolf fixture is unchanged, not replaced by a pack block.

A native swarm can become an encounter preset referencing its member and the shared procedure, rather than a second creature definition. Retire a source-shaped first-party swarm entry only after a usable member profile, a runnable preset, and compatibility for existing references are in place. Keep imported SRD rulesets intact. This pass does not remove or migrate any stat block. Legacy-only creature prose with no resolved native damage profile is not automatically converted by the generator. These remain read-only previews, not live combat execution.
