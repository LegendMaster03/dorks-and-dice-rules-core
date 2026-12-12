# Biological Origination

This method owns biological usage metadata and Species/Ancestry presets that
refer to the shared canonical trait catalog:

- `genes/trait.<mechanical-gene-id>.json`: one flat canonical `trait` definition per JSON file, directly under `genes/`. The filename is the definition's
  stable ID plus `.json`, not an Ancestry-based category or an eligibility gate.
  Active IDs name the mechanic, not its original Species or Ancestry.
- `species/base/`: shared Species presets and foundations.
- `species/ancestry/`: Ancestry presets, including intermediate family
  presets. Explicit `parent` IDs establish their grouping and inheritance,
  not physical file or gene paths.

A preset's ordered `traitId` entries reference the same independent gene
definitions available to the Origin engine. Other currently authored preset
fields (for example, creature type, size, movement, source-provided damage
type and casting choice) have not all been modeled as canonical genes yet.
Those fields are part of the existing executable Source/Ancestry contract and
must not be dropped or silently turned into unrelated free genes. See
`docs/rewrite/character-origins/pillar2-biological-preset-intrinsic-audit-20261120.md`
for the separate migration analysis.

Biological gene usage follows the explicit map keyed by canonical trait ID in
`rule.creature-origination.biologicalTransmission.genes`. Source-local identity,
ancestry/contributor parameter binding, and recombination metadata belong to this
usage, not the canonical mechanical definition. Directory location does not confer
eligibility. A valid contributor and origination method must provide the offer;
usage alone does not manifest a gene or waive authored dependencies, resource
relationships, conflicts, and table authority. Previously manifested contributors
offer only verified current characteristics, not every gene of historical ancestors.

There is no separate gene definition engine or exclusive Origin family.
The current catalog contains **97**
active canonical biological gene IDs. The earlier 85-gene count was a historical
normalization snapshot before further consolidation and additions. Two of the
current genes represent the November 22 approved ordinary Dragonborn Natural
Weapons and Wings. They are inherited from the shared Dragonborn Species.
The three former Ancestry-specific Fire, Poison, and Necrotic Resistance genes
were consolidated into the source-configured `trait.damage-type-resistance`.
The complete Poison Resilience and Goliath Born of Flame/Ice genes remain
independent from this shared resistance trait.
Preset references and internal dependency pointers now use those IDs. It
preserves source occurrence positions and Ancestry links. The unified Powerful
Build combines carrying/pushing/dragging/lifting size equivalence with
advantage on ability checks to end Grappled for both source presets.
Drow and Infernal Darkness now share a spell grant without any prepared-spell
mode; both retain their source-scoped casting abilities, level-5 unlock,
one free casting per Long Rest and spell-slot casting.

Construct Assembly has separate owner usage and installed/operational source
references, not a second canonical trait category. A shared trait identity does
not make every Origin method eligible.

Saved development profiles from superseded catalogs are unsupported. Recreate
profiles against the current native catalog; no old gene ID or legacy ledger
fingerprint is accepted as a current identity. Current source occurrence,
contributor, authorization, and revision validation remain required.
