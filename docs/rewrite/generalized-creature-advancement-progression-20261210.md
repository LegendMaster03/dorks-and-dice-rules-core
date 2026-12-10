# Generalized creature advancement — authored progression increment

Date: 2026-12-10. Continues foundation commit 23ebe6191e961422b7fed672129f40353c4ace92 (full CI passed, run 48648237284). Phase 2 increment, not integrated acceptance.

## Native declaration and evidence

A native entity of kind creature-advancement has a definition with authority (characterClass, characterFeature, independentCreature, synchronizedProgression), authoritySourceId and ordered progression rows beginning at milestone 1. A row is the complete current authored contribution, not an additional award per previous milestone. No implied creature level or XP. Rows support bounded foundation replacement of HD pools, ability scores, BAB and PM, plus additive/minimum ability scores, additional HD and HP. Pool IDs are stable across rows; base gains are explicit, and omitted faces require unambiguous ordinary die type. No published numerical class progression is authored.

Character sources name an exact earned acquisition with a canonical creatureAdvancementIds reference. This is an opt-in extension of the existing recipient-aware feature reader, including feature-only declarations. Restore existing class/feat receipts through existing acquisition boundaries; the actual class occurrence's earned level drives characterClass, and a characterFeature has one entitlement row. IndependentCreature uses the existing individual scope and revision; synchronizedProgression supplies verified actual source/subject/revision/milestone through the existing owner. This read does not itself earn progression or create an elective budget. No new service, receipt ledger or authentication.

The owner must verify current binding, establishment, full source and receipt coverage before loading evidence. Different definitions compose through shared arithmetic; the same definition is nonrepeatable on an individual, with compatible peer bindings retaining provenance and conflicting selected rows rejected. Existing ordinary individuals refuse replacement foundation rows; ordinary additive development retains innate and personal pools. The governed-creation path refuses a missing foundation rather than reverting to adult innate statistics. This is a projection, not a creation or advancement commit. Synthetic fixtures test late projection at earned class level, independently governed growth, synchronized peer rows, feat scope and ordinary preservation.

## Remaining implementation

- Connect canonical source resolution to actual roster/lifecycle/encounter owner-loaded evidence and shared state settlement. Existing owner must preserve the foundation establishment on every read and transition; do not pass a governed individual through the unmodified ordinary projection.
- Expand typed foundation characteristic coverage, explicit eligibility reference points and capability availability/effectiveness. No unsupported trait inferred or activated.
- Independent/synchronized milestone receipt creation, feature-specific elective opportunities, source suspension/return and explicit transformation need further owner/receipt integration. No new acquisition or recovery policy is implied.
- Extend the consumer handoff and acceptance matrix. No actual Chain, Blade, Sidekick, Trainer or other class content has changed.
