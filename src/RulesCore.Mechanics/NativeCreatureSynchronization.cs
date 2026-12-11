using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Exact external progression dependency. Source and subject
/// jointly identify the existing revision stream. The canonical read key
/// is deterministic identity only; not a signature, secret or permission.
/// Owners recheck the actual source/subject revision and value atomically.</summary>
public sealed record NativeCreatureSynchronizationDependency(string SourceId, string SubjectId,
    long Revision, int Value)
{
    public NativeCombatExecutionRevision ReadRevision => new("creature-progression",
        "sync:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { SourceId, SubjectId })))), Revision, Revision);
}

public enum NativeCreatureSynchronizedBindingOperation { Bind, Remove }

/// <summary>Explicit change of one already authorized external additive binding.
/// This is not a change to the external milestone or another acquisition ledger.</summary>
public sealed record NativeCreatureSynchronizedBindingChange(NativeCreatureSynchronizedBindingOperation Operation,
    string BindingOccurrenceId);

internal static class NativeCreatureSynchronization
{
    internal static bool TryBindingTransition(NativeCatalogSnapshot catalog, NativeCreatureAdvancementEvidence prior,
        NativeCreatureAdvancementEvidence next, NativeCreatureSynchronizedBindingChange change)
    {
        if (!Enum.IsDefined(change.Operation) || !NativeCreatureAdvancement.Id(change.BindingOccurrenceId) ||
            prior.Sources is null || next.Sources is null ||
            prior.Sources.Any(s => s is null) || next.Sources.Any(s => s is null) ||
            prior.Sources.Select(s => s.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != prior.Sources.Count ||
            next.Sources.Select(s => s.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != next.Sources.Count)
            return false;
        var old = prior.Sources.SingleOrDefault(s => s.OccurrenceId == change.BindingOccurrenceId);
        var later = next.Sources.SingleOrDefault(s => s.OccurrenceId == change.BindingOccurrenceId);
        bool bind = change.Operation == NativeCreatureSynchronizedBindingOperation.Bind;
        var target = bind ? later : old;
        if (target is null || (bind ? old is not null : later is not null) ||
            target.Suspension is not null || target.ElectiveReceipts is { Count: > 0 } ||
            NativeCreatureAdvancement.Read(catalog, target.DefinitionId) is not { } definition ||
            definition.Authority != NativeCreatureAdvancementAuthorityKind.SynchronizedProgression ||
            !NativeCreatureAdvancement.HasOnlyAdditiveContributions(definition))
            return false;
        if (!NativeCreatureElectives.RetainsInactive(prior.Sources, next.Sources)) return false;
        return TryTransition(catalog,
            prior with { Sources = prior.Sources.Where(s => s.OccurrenceId != change.BindingOccurrenceId).ToArray() },
            next with { Sources = next.Sources.Where(s => s.OccurrenceId != change.BindingOccurrenceId).ToArray() },
            out bool advanced) && !advanced;
    }

    internal static IReadOnlyList<NativeCreatureSynchronizationDependency>? Dependencies(
        NativeCatalogSnapshot catalog, IEnumerable<NativeCreatureAdvancementEvidence> evidence)
    {
        var dependencies = new Dictionary<(string Source, string Subject), NativeCreatureSynchronizationDependency>();
        foreach (var individual in evidence)
        {
            if (individual?.Sources is null) return null;
            foreach (var source in individual.Sources)
            {
                if (source is null || NativeCreatureAdvancement.Read(catalog, source.DefinitionId) is not { } definition)
                    return null;
                if (definition.Authority != NativeCreatureAdvancementAuthorityKind.SynchronizedProgression) continue;
                if (source.Milestone is not { } m || m.SourceId != definition.AuthoritySourceId ||
                    !NativeCreatureAdvancement.Id(m.SubjectId) || m.Revision < 0 || m.Value is < 1 or > 1000)
                    return null;
                var dependency = new NativeCreatureSynchronizationDependency(m.SourceId, m.SubjectId, m.Revision, m.Value);
                var key = (m.SourceId, m.SubjectId);
                if (dependencies.TryGetValue(key, out var prior) && prior != dependency) return null;
                dependencies[key] = dependency;
            }
        }
        return Array.AsReadOnly(dependencies.Values.OrderBy(d => d.SourceId, StringComparer.Ordinal)
            .ThenBy(d => d.SubjectId, StringComparer.Ordinal).ToArray());
    }

    internal static bool AddReads(NativeCatalogSnapshot catalog,
        IEnumerable<NativeCreatureAdvancementEvidence> evidence, List<NativeCombatExecutionRevision> revisions)
    {
        if (Dependencies(catalog, evidence) is not { } dependencies) return false;
        foreach (var dependency in dependencies.Select(d => d.ReadRevision))
        {
            var existing = revisions.SingleOrDefault(r => r.Domain == dependency.Domain && r.OwnerId == dependency.OwnerId);
            if (existing is null) revisions.Add(dependency);
            else if (existing != dependency) return false;
        }
        return true;
    }

    internal static IEnumerable<NativeCreatureAdvancementEvidence> RosterEvidence(NativeCompanionLifecycleReceivingState state) =>
        (state.OtherIndividuals ?? []).Append(state.Individual)
            .Concat(state.Replacement is { } replacement ? [replacement] : Array.Empty<NativeCompanionIndividualEvidence>())
            .Select(i => i.Advancement).OfType<NativeCreatureAdvancementEvidence>();

    internal static IEnumerable<NativeCreatureAdvancementEvidence> EncounterEvidence(NativeCompanionCooperativeSkillState state) =>
        (state.OtherCreatures ?? []).Select(i => i.Advancement).Append(state.Advancement)
            .OfType<NativeCreatureAdvancementEvidence>();

    // This operation reconciles exact already bound synchronized sources.
    // Acquisition/removal and independent development require their own
    // existing authorization. Revision increases without a new row still
    // matter: the applied source snapshot must be received exactly once.
    internal static bool TryTransition(NativeCatalogSnapshot catalog,
        NativeCreatureAdvancementEvidence prior, NativeCreatureAdvancementEvidence next, out bool advanced)
    {
        advanced = false;
        if (prior.Sources is null || next.Sources is null || prior.Sources.Count != next.Sources.Count ||
            prior.Sources.Any(s => s is null) || next.Sources.Any(s => s is null) ||
            prior.Sources.Select(s => s.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != prior.Sources.Count ||
            next.Sources.Select(s => s.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != next.Sources.Count)
            return false;
        foreach (var old in prior.Sources)
        {
            var later = next.Sources.SingleOrDefault(s => s.OccurrenceId == old.OccurrenceId);
            if (later is null || old.DefinitionId != later.DefinitionId || old.CharacterId != later.CharacterId ||
                old.CharacterAcquisition != later.CharacterAcquisition || old.Retirement != later.Retirement ||
                !NativeCreatureAdvancement.SameSuspension(old.Suspension, later.Suspension) ||
                !NativeCreatureElectives.SameReceipts(old.ElectiveReceipts, later.ElectiveReceipts) ||
                NativeCreatureAdvancement.Read(catalog, old.DefinitionId) is not { } definition)
                return false;
            if (definition.Authority is NativeCreatureAdvancementAuthorityKind.CharacterClass or
                NativeCreatureAdvancementAuthorityKind.CharacterFeature)
            {
                if (old.Milestone is not null || later.Milestone is not null) return false;
                continue;
            }
            if (old.Milestone is not { } a || later.Milestone is not { } b ||
                a.SourceId != b.SourceId || a.SubjectId != b.SubjectId) return false;
            if (definition.Authority == NativeCreatureAdvancementAuthorityKind.SynchronizedProgression)
            {
                if (b.Revision < a.Revision || b.Revision == a.Revision && b.Value != a.Value) return false;
                advanced |= b.Revision > a.Revision;
            }
            else if (a.Value != b.Value || a.Revision != prior.Scope.StateRevision ||
                b.Revision != next.Scope.StateRevision || a.SubjectId != prior.Scope.OccurrenceId)
                return false;
        }
        return true;
    }
}
