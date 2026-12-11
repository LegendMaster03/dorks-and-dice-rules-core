using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Character acquisition transition staging for the existing
/// complete roster receiver. The individual snapshots carry prior applied
/// progression; the existing owner supplies complete next evidence, verifies
/// earned application and accepts the candidate atomically with all costs.
/// No new receipt ledger or persistence authority.</summary>
internal static class NativeCompanionAdvancementTransition
{
    internal static bool TryStage(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
        NativeCompanionAdvancementReceivingRequest request,
        IReadOnlyDictionary<string, NativeCompanionIndividualEvidence> individuals,
        IReadOnlySet<NativeFeatureAcquisitionIdentity> oldIds, IReadOnlySet<NativeFeatureAcquisitionIdentity> newIds,
        bool loss, out Dictionary<string, NativeCompanionIndividualEvidence> nextIndividuals, out bool progressed)
    {
        nextIndividuals = new(StringComparer.Ordinal);
        progressed = false;
        var proposed = request.NextAdvancements ?? [];
        if (proposed.Count > individuals.Count || proposed.Any(a => a is null || a.Scope is null ||
                !individuals.ContainsKey(a.Scope.OccurrenceId)) ||
            proposed.Select(a => a.Scope.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != proposed.Count)
            return false;
        var nextById = proposed.ToDictionary(a => a.Scope.OccurrenceId, StringComparer.Ordinal);
        if (request.IncreasedHitDice is { } increases && (loss || increases.Any(p =>
            !nextById.ContainsKey(p.Key) || p.Value is null || p.Value.Count == 0)))
            return false;
        foreach (var (id, individual) in individuals)
        {
            var prior = individual.Advancement;
            var next = nextById.GetValueOrDefault(id);
            if (prior is null && next is null)
            {
                nextIndividuals.Add(id, individual);
                continue;
            }
            // Even an empty ordinary source list is an explicit next
            // snapshot; omission cannot erase an established foundation.
            if (next is null || individual.StateRevision is < 0 or >= long.MaxValue - 1 ||
                next.Scope.StateRevision != individual.StateRevision + 1 ||
                next.Projection != individual.Projection ||
                prior is not null && next.Scope != prior.Scope with { StateRevision = individual.StateRevision + 1 } ||
                next.Establishment != (prior?.Establishment ?? NativeCreatureFoundationEstablishment.Ordinary) ||
                next.Sources is null || prior is not null && prior.Sources is null)
                return false;
            if (!NativeCreatureAdvancementBinding.ValidateIndividuals(null,
                    [(individual.Projection, individual.StateRevision + 1, next)]) ||
                !NativeCreatureAdvancementBinding.ValidateRoster(catalog, state.CharacterId, state.CharacterRevision,
                    state.Acquisitions, [individual.Projection], [next]))
                return false;
            if (prior is not null && (!NativeCreatureAdvancementBinding.ValidateIndividuals(null,
                    [(individual.Projection, individual.StateRevision, prior)]) ||
                !NativeCreatureAdvancementBinding.ValidateRoster(catalog, state.CharacterId, request.PreviousCharacterRevision,
                    request.PriorAcquisitions, [individual.Projection], [prior])))
                return false;

            var oldSources = prior?.Sources ?? [];
            var nextSources = next.Sources;
            if (oldSources.Any(s => s is null) || nextSources.Any(s => s is null)) return false;
            // Independently earned milestones are not changed by the
            // character event. Their read revisions follow the individual.
            bool Same(NativeCreatureAdvancementSource a, NativeCreatureAdvancementSource b) =>
                a.DefinitionId == b.DefinitionId && a.OccurrenceId == b.OccurrenceId &&
                a.CharacterId == b.CharacterId && a.CharacterAcquisition == b.CharacterAcquisition &&
                NativeCreatureAdvancement.SameSuspension(a.Suspension, b.Suspension) &&
                NativeCreatureElectives.SameReceipts(a.ElectiveReceipts, b.ElectiveReceipts) &&
                (a.Milestone is null && b.Milestone is null ||
                    a.Milestone is { } x && b.Milestone is { } y &&
                    x.SourceId == y.SourceId && x.SubjectId == y.SubjectId && x.Value == y.Value &&
                    (NativeCreatureAdvancement.Read(catalog, a.DefinitionId)?.Authority !=
                        NativeCreatureAdvancementAuthorityKind.SynchronizedProgression || x.Revision == y.Revision));
            foreach (var source in oldSources)
            {
                bool survives = source.CharacterAcquisition is not { } acquired || newIds.Contains(acquired);
                if (survives != nextSources.Any(n => Same(source, n))) return false;
                if (!survives && (NativeCreatureAdvancement.Read(catalog, source.DefinitionId) is not { } definition ||
                    !NativeCreatureAdvancement.SupportsAdditiveBinding(definition) ||
                    source.Suspension is not null || source.ElectiveReceipts is { Count: > 0 })) return false;
            }
            // A new binding is possible only for a newly earned exact
            // acquisition. No silent transfer or late acquisition of a
            // previously earned source in this bounded character event.
            foreach (var source in nextSources.Where(n => !oldSources.Any(o => Same(o, n))))
                if (loss || source.CharacterId != state.CharacterId ||
                    source.Suspension is not null || source.ElectiveReceipts is { Count: > 0 } ||
                    source.CharacterAcquisition is not { } acquisition || oldIds.Contains(acquisition) ||
                    !newIds.Contains(acquisition))
                    return false;

            // Compare the actual restored tracks for bound class sources.
            // Canonical projection later verifies the authored authority.
            if (!loss)
                foreach (var source in nextSources.Where(s => s.CharacterAcquisition is { NonClass: null } &&
                    NativeCreatureAdvancement.Read(catalog, s.DefinitionId)?.Authority ==
                        NativeCreatureAdvancementAuthorityKind.CharacterClass))
                {
                    var identity = source.CharacterAcquisition!;
                    var before = request.PriorAcquisitions.SingleOrDefault(v =>
                        v.ClassId == identity.SourceId && v.ClassOccurrenceId == identity.ClassOccurrenceId);
                    var after = state.Acquisitions.SingleOrDefault(v =>
                        v.ClassId == identity.SourceId && v.ClassOccurrenceId == identity.ClassOccurrenceId);
                    if (before is not null && after is not null && after.ClassLevel > before.ClassLevel)
                        progressed = true;
                }
            nextIndividuals.Add(id, individual with { StateRevision = next.Scope.StateRevision, Advancement = next });
        }
        return true;
    }
}
