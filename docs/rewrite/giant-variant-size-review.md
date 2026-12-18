# Giant variants: native size rules and roster review

Reviewed the 29 first-party Bestiary entries with IDs beginning `monster.giant-` at Rules Core `35def61c52c210bde7a5aac9adc11208e93e3215`. This covers named Giant variants, not all creatures with the Giant Type. It records the native treatment and exceptions; it does not rename, consolidate, or change any imported record.

## Native authoring rule

- **Size and level are independent.** Size affects the rules that actually consume it. It does not automatically grant a move, a new damage die, more HP, or a higher level. A larger encounter preset can choose a size and leave the creature at the same level.
- Put shared actions on the creature or Family, and express size-sensitive targeting relative to the actor. A Frog can use Swallow against a grappled target of its current size or smaller. Do not blindly use that comparison for every ability: Constrict, Grapple, Charge and other abilities can have their own relative limits and prerequisites.
- When two blocks share an identity and encounter loop, aim for one native definition with editable size presets. Keep an authored difference when the larger form gains an action or changes tactics. If the difference is learned behavior, anatomy, magic, or a different species, do not imply that size alone grants it.
- Swarm remains a DM-selected encounter procedure, not an eligible-species flag and not a Giant size change.

## Entry-by-entry treatment

| Existing Giant entry | Native treatment | Mechanical distinction to preserve or adjudicate |
|---|---|---|
| Ape | Ape size preset plus authored activity difference | Ordinary Rock is a ranged hit; Giant Boulder Toss affects an area, and Leap is separate. Do not turn every enlarge effect into an area attack. |
| Badger | Badger size preset | Same bite and keen smell. |
| Bat | Bat size preset | Same bite, keen hearing, and echolocation; do not lose deafness gating. |
| Boar | Boar size preset | Gore knockdown can use relative target size. Relentless uses a distinct damage threshold; choose its scaling explicitly. |
| Centipede | Centipede definition with size-aware abilities | No ordinary Centipede entry to consolidate. Preserve venom. |
| Constrictor Snake | Constrictor Snake size preset plus authored attack capacity | Relative Constrict targeting; the imported limits are one category below the actor, not the Frog's same-size rule. Bite plus Constrict in one turn is a separate action-economy distinction. |
| Crab | Crab size preset plus size/anatomy-aware claw effects | Only the imported Giant version grapples and tracks which claw is occupied. Size can alter legal targets; the grasp and its release still need their own rules. |
| Crocodile | Crocodile size preset plus authored Tail option | Keep relative bite and tail targeting, the bite's continued restraint, and the restriction against using Tail on the grappled target. |
| Eagle | Separate Celestial family member or overlay | Celestial classification and language are not caused by size. Ordinary Eagle enlargement does not recreate this imported entry. |
| Elk | Separate Celestial family member or overlay | The larger Ram can scale with size; Celestial classification and language do not. |
| Fire Beetle | Fire Beetle definition with size-aware abilities | No ordinary Fire Beetle entry to consolidate. Light and fire damage are intrinsic features, not benefits of being larger. |
| Frog | Frog size preset | Shared leap and bite; native Swallow uses grappled targets of the Frog's current size or smaller. Keep containment and release independent of the initiation size check. |
| Goat | Goat size preset plus authored charge rider | The larger source Ram can knock targets prone. Preserve the run-up and author who can be knocked down; size alone does not pay the movement requirement. |
| Hyena | Hyena family option; not a pure resize | The sources exchange Pack Tactics for Rampage. Decide which behavior is selectable before consolidating. |
| Insect | Spell-generated, not an ordinary size preset | The spell determines form and attack scaling; keep its caster and spell-level inputs separate. |
| Lizard | Lizard size preset | Shared Spider Climb and Bite; no new behavior is implied by size. |
| Octopus | Octopus size preset with authored Compression behavior | Both have underwater traits and ink. The ordinary source includes Compression and the Giant does not; decide what effective size or form means for squeezing. |
| Owl | Separate Celestial family member or overlay | Preserve its Celestial nature and spellcasting; an enlarged ordinary Owl is not this entry. |
| Rat | Rat family option; not a pure resize | Agile and Pack Tactics are different behaviors. |
| Scorpion | Scorpion size preset plus authored Claw activities | The source upgrade adds two claw attacks and their grasp, not just a larger sting. |
| Seahorse | Seahorse size preset plus authored Ram and movement | Both use Bubble Dash, but the distance fractions differ. Ram is a new option in the Giant source. |
| Shark | Share Shark family mechanics; choose species identity separately | Hunter Shark is the closest larger ordinary comparison, not proof of identical species. Share Blood Frenzy, and author bite capacity instead of deriving it from size. |
| Spider | Spider size preset plus authored Web activity | The Giant source creates a destructible web that restrains. Web sensing and walking do not automatically confer that action. |
| Toad | Distinct Toad in the amphibian family | Share the relative Grapple/Swallow machinery with Frog; Toad's venom and longer containment distinguish its role. No ordinary Toad entry is staged. |
| Venomous Snake | Venomous Snake size preset | Share the venom bite; reach and damage remain authored size terms. |
| Vulture | Keep distinct until its Type conversion is decided | Monstrosity classification, language comprehension, and poisoning Gouge are not consequences of size. Share ordinary Vulture traits where applicable. |
| Wasp | Wasp definition with size-aware abilities | No ordinary Wasp entry to consolidate. Flyby and Sting remain explicit. |
| Weasel | Weasel size preset | Shared bite and keen senses. |
| Wolf Spider | Distinct Spider family member unless identity is explicitly unified | Share climbing, web senses, and venomous bite. Do not give it the Giant Spider's destructible Web attack by size alone. |

## Acceptance gate

First project the same Frog at the same level at two sizes; change the target size boundary without changing level, then test release from Swallow. Compare a mostly numerical pair (Bat), a behavior change (Spider or Ape), and a Type exception (Celestial Owl). This is selection and authoring guidance, not evidence that any of those active encounters have been executed.
