# Frog and Badger size cutover

Frog and Badger each have one Creature-built identity with an authored level 1–4 progression. The Tiny starting blocks use level 1. Giant Frog suggests Medium at level 3; Giant Badger suggests Medium at level 2. These are editable presets, not separate creatures. Both sizes can use any authored level. The former first-party Giant records are removed; working and independent SRD source records remain available. Giant Toad is unchanged.

`GET /api/mechanics/v1/creatures/monster.frog?preset=giant-frog&level=1&size=size.small` previews a Small level 1 Frog. Explicit size overrides the preset, independent of level. At equal level, size changes the effective size and its defense contribution (one point of size AC per ordered step, preserving the authored offset), not HP, damage dice, attack reach, or Speed. Static imports cannot be resized through this native progression path.

The Anuran and Mustelid families do not require Beast as their graph parent. They acquire Beast through membership and provide shared traits. The Frog owns its particular jaw hold and short Swallow, not the whole Anuran family. The Badger owns its burrow Speed. A higher-level Badger can hit harder and burrow faster; those are progression steps, not automatic results of a larger footprint.

## Swallow procedure

1. A Bite can establish a jaw Grapple if the target is the frog's size or smaller and the mouth is free. Swallow separately takes an Action and requires that exact jaw hold and an eligible target at the frog's current size. Ordinary Grapple's size limit does not make a larger target eligible. The encounter owner verifies that the active jaw hold came from Bite. The hold occupies the jaw until released or replaced by Swallow.
2. Replace the jaw hold with one swallowed target; apply Blinded, Restrained, and Total Cover from outside. Do not reevaluate size after entry. The frog cannot Bite or Swallow with a target inside.
3. At the end of the frog's next turn, resolve the acid damage and release the target. On the frog's death, release it immediately without acid damage. Release Prone in the nearest legal space and clear only this Swallow's conditions, cover, and mouth occupancy.

Core tests check the actual hold relationship and relative size for entry from verified inputs. The shipped statblock gives the DM the Bite and Swallow procedure, including end and death cleanup. There is no live jaw-hold or containment settlement in this slice; the eligibility helper does not spend an Action, apply conditions, or move targets.
