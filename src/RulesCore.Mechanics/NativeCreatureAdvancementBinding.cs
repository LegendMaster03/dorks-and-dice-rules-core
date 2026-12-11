using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Internal adapter for the existing roster and encounter owners.
/// The ordinary projection remains available for ordinary individuals. When
/// an individual has an advancement binding, no ordinary fallback is allowed.</summary>
internal static class NativeCreatureAdvancementBinding
{
    internal static bool ValidateIndividuals(Guid? ownerId,
        IEnumerable<(NativeEffectiveCreatureRequest Projection, long Revision, NativeCreatureAdvancementEvidence? Advancement)> individuals)
    {
        foreach (var (request, revision, evidence) in individuals)
        {
            if (evidence is null) continue;
            if (request is null || evidence.Scope is not { } scope || scope.OwnerId == Guid.Empty ||
                ownerId is Guid id && scope.OwnerId != id || scope.StateRevision != revision ||
                evidence.Projection != request ||
                scope.RulesetId != request.RulesetId || scope.Fingerprint != request.Fingerprint ||
                scope.DefinitionId != request.DefinitionId || scope.OccurrenceId != request.OccurrenceId)
                return false;
        }
        return true;
    }

    // The existing atomic receiving read set covers this character and its
    // individuals. Cross-character and external synchronization dependencies
    // require additional owner revisions; withhold those in this adapter
    // until the integrated transaction can recheck them.
    internal static bool ValidateRoster(NativeCatalogSnapshot catalog, Guid character, long revision,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified,
        IReadOnlyList<NativeEffectiveCreatureRequest> requests,
        IReadOnlyList<NativeCreatureAdvancementEvidence>? advancements)
    {
        if (advancements is null) return true;
        if (advancements.Count > requests.Count ||
            advancements.Any(a => a is null || a.Scope is null ||
                !requests.Any(q => q == a.Projection && q.OccurrenceId == a.Scope.OccurrenceId) ||
                a.Sources is null || a.Characters is null) ||
            advancements.Select(a => a.Scope.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != advancements.Count)
            return false;
        foreach (var evidence in advancements)
        {
            if (evidence.Characters.Any(c => c is null || c.CharacterId != character || c.CharacterRevision != revision) ||
                evidence.Sources.Any(s => s is null || s.CharacterId is Guid id && id != character ||
                    NativeCreatureAdvancement.Read(catalog, s.DefinitionId)?.Authority ==
                        NativeCreatureAdvancementAuthorityKind.SynchronizedProgression ||
                    s.Milestone is { } m && (m.SubjectId != evidence.Scope.OccurrenceId ||
                        m.Revision != evidence.Scope.StateRevision)))
                return false;
            foreach (var characterEvidence in evidence.Characters)
            {
                var actual = NativeRecipientFeatAcquisition.Combine(catalog, character, revision,
                    characterEvidence.ClassAcquisitions, characterEvidence.RestoredFeats);
                if (actual is null || actual.Count != verified.Count ||
                    actual.Any(a => !verified.Any(v =>
                        a.CharacterId == v.CharacterId && a.CharacterRevision == v.CharacterRevision &&
                        a.RulesetId == v.RulesetId && a.Fingerprint == v.Fingerprint &&
                        a.ClassId == v.ClassId && a.ClassOccurrenceId == v.ClassOccurrenceId &&
                        a.ClassLevel == v.ClassLevel && a.NonClass == v.NonClass &&
                        a.Acquisitions is not null && v.Acquisitions is not null &&
                        a.Acquisitions.All(x => x is not null && x.Identity is not null) &&
                        v.Acquisitions.All(x => x is not null && x.Identity is not null) &&
                        a.Acquisitions.Select(x => x.Identity).ToHashSet().SetEquals(v.Acquisitions.Select(x => x.Identity)))))
                    return false;
            }
        }
        return true;
    }
}
