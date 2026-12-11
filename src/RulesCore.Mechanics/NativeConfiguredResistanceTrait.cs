using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Owner-restored authorized native Origin and the exact
/// applicable subset of its configured resistance occurrences. The owner
/// verifies the character's current Origin, form and suppression and includes
/// their dependency revisions in the existing damage evidence.</summary>
public sealed record NativePersonalConfiguredResistanceEvidence(
    NativeOriginConstructionResult Origin, IReadOnlyList<string> ApplicableGrantIds);

internal static class NativeConfiguredResistanceTrait
{
    internal const string TraitId = "trait.damage-type-resistance";

    // Verify the selected source configuration from the same native
    // deconstructor that authored the offers. Neither the stored parameter
    // nor the evaluated proposal's copied offer is independent authority.
    // This bounded receiver deliberately excludes recombined/inherited
    // contributor parameter sources, which require their own verification.
    internal static bool TryReadDirect(NativeCatalogSnapshot catalog,
        NativePersonalConfiguredResistanceEvidence evidence,
        out IReadOnlyList<NativeCreatureDamageDefense> defenses)
    {
        defenses = [];
        if (evidence is not { Origin: { } origin, ApplicableGrantIds: { Count: <= 100 } applicable } ||
            NativeOriginIntrinsicProjector.Project(origin).Status != "resolved" ||
            origin.Profile is not { } profile ||
            applicable.Any(id => !NativeCreatureAdvancement.Id(id)) ||
            applicable.Distinct(StringComparer.Ordinal).Count() != applicable.Count)
            return false;
        var selected = profile.Current.InherentGrants.Where(g =>
            g.Identity.MechanicalDefinitionId == TraitId).ToArray();
        if (selected.Length > 1 || applicable.Any(id => !selected.Any(g => g.Id == id)))
            return false;
        if (selected.Length == 0) return true;
        var grant = selected[0];
        if (grant.Identity.Kind != NativeOriginCharacteristicKind.Trait ||
            grant.Identity.Occurrence.Source.Kind != NativeOriginSourceKind.Native ||
            grant.Authorization?.Adjudication != NativeOriginAdjudication.Supported ||
            grant.SourceCandidateIds is not { Count: 1 } ||
            grant.InheritedFrom is { Count: > 0 } || grant.ResourceOwners is { Count: > 0 } ||
            grant.Synergy is not null ||
            grant.Parameters is not { Count: 1 } || !grant.Parameters.TryGetValue("damageType", out var bound) ||
            bound.ValueKind != JsonValueKind.String || !NativeCreatureAdvancement.Id(bound.GetString()) ||
            grant.ParameterSources is { Count: > 0 } sources &&
                (sources.Count != 1 || !sources.TryGetValue("damageType", out var sourceId) ||
                 sourceId != grant.SourceCandidateIds[0]) ||
            !catalog.TryGetById(TraitId, out var definition) ||
            !NativeTraitDefinitionCatalog.IsOriginTrait(definition) ||
            !definition.Definition.TryGetProperty("trait", out var canonical) ||
            grant.EffectiveValue is not { ValueKind: JsonValueKind.Object } effect ||
            !JsonElement.DeepEquals(canonical, effect) ||
            !TryReadComponent(effect, bound.GetString()!, out var resistance))
            return false;

        // Clear supplied candidates so only freshly discovered native offers
        // can satisfy the binding. Keep the actual selected lineage and
        // verify that the current grant corresponds to its selected offer.
        var proposal = origin.EvaluatedProposal;
        var (fresh, issues) = new NativeOriginSourceDeconstructor(catalog).Deconstruct(
            proposal with { Candidates = [] });
        var id = grant.SourceCandidateIds[0];
        var candidates = fresh.Candidates.Where(c => c.Id == id).ToArray();
        var saved = proposal.Candidates.Where(c => c.Id == id).ToArray();
        if (candidates.Length != 1 || saved.Length != 1 ||
            issues.Any(i => i.Severity is NativeOriginIssueSeverity.Invalid or NativeOriginIssueSeverity.Conflict) ||
            !Matches(candidates[0]) || !Matches(saved[0]) ||
            proposal.Manifestations.Count(m => m.CandidateId == id && m.Id == grant.ManifestationId) != 1)
            return false;
        bool Matches(NativeOriginCandidate candidate) =>
            candidate.ContributorId is null && candidate.Identity == grant.Identity &&
            candidate.SelectionBasis.Eligibility == NativeOriginEligibility.Eligible &&
            candidate.OfferedValue is { } offered && JsonElement.DeepEquals(offered, canonical) &&
            candidate.OfferedParameters is { Count: 1 } parameters &&
            parameters.TryGetValue("damageType", out var parameter) && JsonElement.DeepEquals(parameter, bound) &&
            candidate.UnresolvedEvidence is not { Count: > 0 };

        if (applicable.Count == 1)
            defenses = [new(TraitId, resistance.DamageTypeId, "resistance", resistance.Percent)];
        return true;
    }

    // A constructed descendant's committed baseline is the acquisition authority.
    // Do not rerun inheritance using a parent's later current state or authorize
    // a historical table ruling again during damage. The existing character
    // Origin owner must verify the exact baseline and complete effective grant.
    // Saved offers and archived contributor snapshots are consistency evidence,
    // never independent permission to grant or change a parameter.
    internal static bool TryRead(NativeCatalogSnapshot catalog,
        NativePersonalConfiguredResistanceEvidence evidence, string characterId,
        INativeCharacterOriginBaselineAuthority? authority,
        out IReadOnlyList<NativeCreatureDamageDefense> defenses)
    {
        defenses = [];
        if (evidence.Origin?.EvaluatedProposal?.Intent == NativeOriginIntent.Direct)
            return TryReadDirect(catalog, evidence, out defenses);
        if (evidence.ApplicableGrantIds is not { Count: <= 100 } applicable ||
            applicable.Any(id => !NativeCreatureAdvancement.Id(id)) ||
            applicable.Distinct(StringComparer.Ordinal).Count() != applicable.Count ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, evidence.Origin, TraitId,
                ["damageType"], characterId, authority, out var grant))
            return false;
        if (grant is null) return applicable.Count == 0;
        if (applicable.Any(id => id != grant.Id) ||
            grant.Parameters!["damageType"] is not { ValueKind: JsonValueKind.String } bound ||
            !NativeCreatureAdvancement.Id(bound.GetString()) ||
            !TryReadComponent(grant.EffectiveValue!.Value, bound.GetString()!, out var resistance))
            return false;
        if (applicable.Count == 1)
            defenses = [new(TraitId, resistance.DamageTypeId, "resistance", resistance.Percent)];
        return true;
    }

    private static bool TryReadComponent(JsonElement effect, string type,
        out NativePassiveResistanceComponent resistance)
    {
        resistance = null!;
        if (effect.ValueKind != JsonValueKind.Object ||
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                effect.EnumerateObject().Count() ||
            !effect.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or
                "damageResistance" or "originBindings") ||
            !effect.TryGetProperty("damageResistance", out var damage) ||
            damage.ValueKind != JsonValueKind.Object || damage.EnumerateObject().Count() != 2 ||
            !damage.TryGetProperty("damageTypeFrom", out var from) ||
            from.ValueKind != JsonValueKind.String || from.GetString() != "selected-dragonborn-leaf" ||
            !effect.TryGetProperty("originBindings", out var bindings) ||
            bindings.ValueKind != JsonValueKind.Object || bindings.EnumerateObject().Count() != 1 ||
            !bindings.TryGetProperty("damageType", out var binding) ||
            binding.ValueKind != JsonValueKind.Object || binding.EnumerateObject().Count() != 2 ||
            !binding.TryGetProperty("lookup", out var lookup) || lookup.ValueKind != JsonValueKind.String ||
            lookup.GetString() != "nearest" ||
            !binding.TryGetProperty("sourceField", out var field) || field.ValueKind != JsonValueKind.String ||
            field.GetString() != "damageType" ||
            !NativePassiveResistanceTrait.TryRead(damage, type, out var components) ||
            components.Count != 1 || components[0].Percent != 50 || components[0].DamageTypeId != type)
            return false;
        resistance = components[0];
        return true;
    }
}
