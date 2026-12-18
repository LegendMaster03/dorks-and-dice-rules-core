# Band 1 Dragon consolidation

The active Bestiary has ten native Dragon progressions. The 30 imported wyrmling, young, and adult records were compared to those progressions for encounter behavior rather than numeric parity with SRD CR. The ten Ancient imports and unrelated Dragon entries are out of scope. Source records remain in the working archive and independent SRD catalogs.

| Comparison | Disposition | Reason |
| --- | --- | --- |
| Five chromatic wyrmlings and five young chromatics | Replace with the Wyrmling (level 3) and Young (level 5) presets of each native Dragon | All have native claw, flight, and their species' damaging breath by these levels. Preserve swimming for Black and Green, burrowing for Blue, climbing for Red, and swimming plus burrowing for White. Amphibious (Black/Green) and Ice Walk (White) are visible reference traits. |
| Five metallic wyrmlings and five young metallics | Replace with the Wyrmling (level 3) and Young (level 5) presets of each native Dragon | All ten now have their species' signature secondary breath. Its early form affects one chosen creature in the 15-foot cone; it does not add a separate use. |
| Ten adults | Retain for now | Spellcasting or special feared/area effects and distinct action patterns are not carried by the current standard preview. The red wing impairment fixture tests one Advanced component, not a replacement encounter for every adult. |

Hatchling remains level 1 with a claw, not a renamed Wyrmling. Flight and breath are both present by the new Wyrmling preset; Young, Adult and Veteran retain their earlier defaults. The native sizes, speeds and forms of breath follow the native progression; the preset names do not recreate SRD categories or CR. Swimming, climbing, and burrowing scale at authored breakpoints; reference traits do not imply automated movement or breathing effects.

This is a catalog cutover for twenty redundant imports with native counterparts, not proof of durable live combat. The checks run both native and source-side assertions on all 30 comparisons, and HTTP tests prove the new presets and removal of the retired first-party IDs. There are no compatibility redirects. Adult encounter handling is the coverage gap to address before retiring the ten adult imports.


## Native Metallic refinements

The preserved source blocks informed five native secondary breath identities, not a copy of their charges, timing, or D&D progression. At level 3, Brass gains Sleep, Bronze gains Repulsion, Copper gains Slowing, Gold gains Weakening, and Silver gains Paralyzing Breath. The early secondary breath chooses one eligible creature anywhere in its 15-foot cone; Bronze pushes that target at most 5 feet. Starting at level 7, the secondary breath can affect every eligible target in its authored area, and Bronze pushes up to 10 feet. The primary breath is unaffected. Both versions share one encounter allowance with the primary breath. This gives young dragons their signature effect without the mature area control.

Brass also gains burrowing, Copper climbing, and Bronze and Gold swimming with the Amphibious reference trait. These belong to the species, not the Metallic family as a whole. Adult spellcasting and legendary actions remain separate authoring decisions; this pass does not translate them automatically.

## Verified secondary-breath consequence candidates

The shared breath planner can now stage the four timed control effects with an independently verified action, area, recipient saves, shared use revision and authorized effect receiver. Each failed save needs the actual target's next logical end boundary and an unused effect occurrence, or verified suppression. The candidate uses the existing effect timeline, condition roots (Sleep and Paralyzing), movement adjustments (Slowing), and a Strength-based weapon attack roll grant (Weakening). Damage and a verified adjacent wake Action are alternate termination criteria for Sleep; they remove only that source's Unconscious root, leaving an independent source and any ordinary persistent Prone in place. A failed authority or missing recipient blocks the whole candidate, including the shared spend.

This remains an owner-commit contract. No production combat host has been wired to store or consume it. The younger cutover reflects authored tabletop capability and verified Core candidates, not live encounter acceptance. The preserved SRD blocks remain available independently.
