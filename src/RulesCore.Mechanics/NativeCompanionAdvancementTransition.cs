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
                a.Retirement == b.Retirement &&
                NativeCreatureAdvancement.SameSuspension(a.Suspension, b.Suspension) &&
                NativeCreatureElectives.SameReceipts(a.ElectiveReceipts, b.ElectiveReceipts) &&
                (a.Milestone is null && b.Milestone is null ||
                    a.Milestone is { } x && b.Milestone is { } y &&
                    x.SourceId == y.SourceId && x.SubjectId == y.SubjectId && x.Value == y.Value &&
                    (NativeCreatureAdvancement.Read(catalog, a.DefinitionId)?.Authority !=
                        NativeCreatureAdvancementAuthorityKind.SynchronizedProgression || x.Revision == y.Revision));
            var retiredOccurrences = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in oldSources)
            {
                bool survives = source.Retirement is not null ||
                    source.CharacterAcquisition is not { } acquired || newIds.Contains(acquired);
                if (survives != nextSources.Any(n => Same(source, n))) return false;
                if (survives) continue;
                if (NativeCreatureAdvancement.Read(catalog, source.DefinitionId) is not { } definition) return false;
                var retained = nextSources.SingleOrDefault(n => n.OccurrenceId == source.OccurrenceId);
                if (retained is null)
                {
                    if (!NativeCreatureAdvancement.SupportsAdditiveBinding(definition) ||
                        source.Suspension is not null || source.ElectiveReceipts is { Count: > 0 }) return false;
                    continue;
                }
                // Explicit retirement is possible only on actual acquisition
                // loss. A previously suspended source keeps its exact retained
                // state. A live source must park its actual departing balances
                // and retain its applied foundation and intrinsic capability
                // terms in the same atomic loss procedure.
                if (!loss || prior is null ||
                    !NativeCreatureElectives.SameInactive(source.InactiveElectives, retained.InactiveElectives) ||
                    retained.DefinitionId != source.DefinitionId || retained.CharacterId != source.CharacterId ||
                    retained.CharacterAcquisition != source.CharacterAcquisition || retained.Milestone is not null ||
                    !NativeCreatureElectives.SameReceipts(source.ElectiveReceipts, retained.ElectiveReceipts))
                    return false;
                var applied = NativeCreatureAdvancement.ProjectEvidence(catalog, prior.Scope, prior);
                var historical = applied.Sources?.SingleOrDefault(s => s.OccurrenceId == source.OccurrenceId);
                if (applied.Status != "partial" || historical is null ||
                    retained.Retirement != new NativeCreatureAdvancementRetirement(request.EventId,
                        request.PreviousCharacterRevision, historical.CurrentMilestone))
                    return false;
                if (source.Suspension is { } suspension)
                {
                    if (!NativeCreatureAdvancement.SameSuspension(suspension, retained.Suspension)) return false;
                }
                else
                {
                    if (retained.Suspension is not { } parked ||
                        !NativeCreatureAdvancement.SupportsAdditiveBinding(definition) &&
                        !NativeCreatureAdvancement.SupportsRetainedSuspension(definition) ||
                        oldSources.Count(s => s.DefinitionId == source.DefinitionId) != 1)
                        return false;
                    int? retainedMilestone = NativeCreatureAdvancement.SupportsRetainedSuspension(definition)
                        ? historical.AppliedMilestone : null;
                    if (parked.ReceiptId != request.EventId || parked.RetainedMilestone != retainedMilestone)
                        return false;
                    var projected = NativeCreatureAdvancement.ProjectEvidence(catalog, next.Scope, next);
                    if (projected.Status != "partial" || projected.Creature is not { } after ||
                        applied.Creature is not { } before) return false;
                    var dice = before.HitDice.Where(p => p.SourceId == source.DefinitionId &&
                        !after.HitDice.Any(q => q.OccurrenceId == p.OccurrenceId)).ToArray();
                    var resources = before.Resources.Where(p => NativeCreatureAdvancement.DeclaresResource(definition, p.Id) &&
                        !after.Resources.Any(q => q.Id == p.Id)).ToArray();
                    var actualDice = individual.Health.HitDice.Where(p => dice.Contains(p.Entitlement)).ToArray();
                    var actualResources = individual.Resources.Where(p => resources.Contains(p with { Current = null })).ToArray();
                    if (actualDice.Length != dice.Length || actualResources.Length != resources.Length ||
                        !NativeCreatureAdvancement.SameSuspension(parked,
                            new NativeCreatureAdvancementSuspension(request.EventId, actualDice, actualResources, retainedMilestone)))
                        return false;
                }
                retiredOccurrences.Add(source.OccurrenceId);
            }
            // A new binding is possible only for a newly earned exact
            // acquisition. No silent transfer or late acquisition of a
            // previously earned source in this bounded character event.
            foreach (var source in nextSources.Where(n => !oldSources.Any(o => Same(o, n)) &&
                !retiredOccurrences.Contains(n.OccurrenceId)))
                if (loss || source.CharacterId != state.CharacterId ||
                    source.Retirement is not null || source.Suspension is not null || source.ElectiveReceipts is { Count: > 0 } ||
                    source.CharacterAcquisition is not { } acquisition || oldIds.Contains(acquisition) ||
                    !newIds.Contains(acquisition))
                    return false;

            // Compare the actual restored tracks for bound class sources.
            // Canonical projection later verifies the authored authority.
            if (!loss)
                foreach (var source in nextSources.Where(s => s.Retirement is null && s.CharacterAcquisition is { NonClass: null } &&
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
