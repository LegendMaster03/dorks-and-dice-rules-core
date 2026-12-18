# First-party Swarm cutover

The 11 standalone Swarm monster definitions are removed from the first-party development catalog. Encounter builders can use the Swarm procedure instead of authoring a second creature definition. This development branch does not preserve the retired monster IDs as aliases or redirects. Original source evidence stays in the working corpus, and the independent SRD rulesets are unchanged.

The first generated encounter example is `swarm-preset.rats`, fetched from the authenticated mechanics `/api/mechanics/v1/swarm-presets/{presetId}` read endpoint. It takes its movement, size and simple Bite from the real first-party Rat, chooses a loose Medium formation and 14 HP, and generates full and Bloodied damage through the shared rule. The fixed Rat has no invented native level, and the preview does not issue an encounter action or HP receipt.

The 11 historical entries remain fixtures for testing the shared mechanics, not active creatures. Named encounter presets are optional. The following are gaps in available first-party **content**, not reasons to reintroduce duplicate swarm creatures:

| Historical source | Work before authoring an equivalent encounter |
| --- | --- |
| Bats | Establish a native member attack and connect echolocation to deafness. |
| Beetles, Centipedes, Insects, Wasps, Crawling Claws | Author or choose individual member profiles. Centipedes and Crawling Claws also have separate on-hit or zero-HP consequences. The Insect formation needs its climb-or-fly choice. |
| Piranhas | Route Blood Frenzy through a typed attack condition; the fixed-member adapter does not silently omit it. |
| Ravens | Author the optional recharge Cacophony separately from the group Beak. |
| Spiders, Venomous Snakes | Use a typed multi-component bite or an approved native replacement, not a partially parsed poison tail. Spider formations can author a same-space attack. |

Tests verify the real Rat preset on the authenticated surface, the absence of the old first-party monster IDs, and read-only preview behavior. They do not claim that those other encounters are complete or that the encounter runtime and Wiki already use the Swarm procedure.
