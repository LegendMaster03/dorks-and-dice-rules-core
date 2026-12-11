using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Verify one exact committed native Origin trait and its configured
/// source fields. The existing Origin owner authenticates the baseline and
/// grant; saved offers and archived contributors are consistency evidence.
/// A descendant never depends on its parent's later current configuration.
/// No acquisition, form transition, resource or applicability is authorized here.</summary>
internal static class NativeConfiguredOriginTrait
{
    internal static bool TryReadCommitted(NativeCatalogSnapshot catalog,
        NativeOriginConstructionResult origin, string traitId, IReadOnlyList<string> keys,
        string characterId, INativeCharacterOriginBaselineAuthority? authority,
        out NativeOriginEffectiveGrant? verified)
    {
        verified = null;
        if (authority is null ||
            origin is not { Status: NativeOriginConstructionStatus.Authorized,
                Profile: { } profile, EvaluatedProposal: { } proposal, Issues: { Count: 0 } } ||
            proposal.Intent is not (NativeOriginIntent.Direct or NativeOriginIntent.Mixed) ||
            profile.ProposalId != proposal.Id ||
            profile.Adjudication?.Adjudication is not
                (NativeOriginAdjudication.Supported or NativeOriginAdjudication.DmAuthorized) ||
            profile.Underlying?.InherentGrants is null || profile.Current?.InherentGrants is null ||
            profile.ActiveTemporaryTransformation is not null ||
            profile.OtherActiveTemporaryTransformations is { Count: > 0 } ||
            !NativeOriginContractValidator.SameConfiguration(profile.Underlying, profile.Current) ||
            !authority.AuthorizesBaseline(characterId, profile))
            return false;

        var direct = proposal.Intent == NativeOriginIntent.Direct;
        if (direct && NativeOriginIntrinsicProjector.Project(origin).Status != "resolved")
            return false;
        var selected = profile.Current.InherentGrants.Where(g =>
            g.Identity.MechanicalDefinitionId == traitId).ToArray();
        if (selected.Length > 1) return false;
        if (selected.Length == 0) return true;
        var grant = selected[0];
        if (!authority.AuthorizesGrant(characterId, profile, grant) ||
            grant.Identity.Kind != NativeOriginCharacteristicKind.Trait ||
            grant.Identity.Occurrence.Source.Kind != NativeOriginSourceKind.Native ||
            grant.Authorization?.Adjudication is not
                (NativeOriginAdjudication.Supported or NativeOriginAdjudication.DmAuthorized) ||
            grant.SourceCandidateIds is not { Count: > 0 and <= 100 } sourceIds ||
            sourceIds.Distinct(StringComparer.Ordinal).Count() != sourceIds.Count ||
            direct && (sourceIds.Count != 1 || grant.InheritedFrom is { Count: > 0 } ||
                grant.Authorization.Adjudication != NativeOriginAdjudication.Supported) ||
            grant.ResourceOwners is { Count: > 0 } || grant.Synergy is not null ||
            grant.ResolvedChoices is { Count: > 0 } ||
            (grant.Parameters?.Count ?? 0) != keys.Count ||
            keys.Any(key => grant.Parameters?.ContainsKey(key) != true) ||
            !catalog.TryGetById(traitId, out var definition) ||
            !NativeTraitDefinitionCatalog.IsOriginTrait(definition) ||
            !definition.Definition.TryGetProperty("trait", out var canonical) ||
            grant.EffectiveValue is not { } effect || !JsonElement.DeepEquals(canonical, effect))
            return false;

        // Explicit recombination binds each field to its actual contributor.
        // Without a map every consolidated offer must agree on every field.
        var sources = grant.ParameterSources;
        if (sources is { Count: > 0 } && (sources.Count != keys.Count ||
            keys.Any(key => !sources.TryGetValue(key, out var from) ||
                !sourceIds.Contains(from, StringComparer.Ordinal))))
            return false;

        var (fresh, issues) = new NativeOriginSourceDeconstructor(catalog).Deconstruct(
            proposal with { Candidates = [] });
        if (issues.Any(i => i.Severity is NativeOriginIssueSeverity.Invalid or NativeOriginIssueSeverity.Conflict))
            return false;
        var rootMatched = false;
        foreach (var id in sourceIds)
        {
            var candidates = fresh.Candidates.Where(c => c.Id == id).ToArray();
            var saved = proposal.Candidates.Where(c => c.Id == id).ToArray();
            if (candidates.Length != 1 || saved.Length != 1 ||
                saved[0].SelectionBasis.Eligibility is not
                    (NativeOriginEligibility.Eligible or NativeOriginEligibility.DmAuthorized) ||
                candidates[0].Identity.Kind != NativeOriginCharacteristicKind.Trait ||
                candidates[0].Identity.MechanicalDefinitionId != traitId ||
                candidates[0].Identity.Occurrence.Source.Kind != NativeOriginSourceKind.Native ||
                candidates[0].Identity != saved[0].Identity ||
                (direct ? candidates[0].ContributorId is not null ||
                    candidates[0].SelectionBasis.Eligibility != NativeOriginEligibility.Eligible
                    : candidates[0].ContributorId is null) ||
                candidates[0].ContributorId != saved[0].ContributorId ||
                candidates[0].OfferedValue is not { } offered || !JsonElement.DeepEquals(offered, canonical) ||
                saved[0].OfferedValue is not { } savedValue || !JsonElement.DeepEquals(savedValue, canonical) ||
                !MatchesParameters(keys, grant.Parameters, sources, id,
                    candidates[0].OfferedParameters, saved[0].OfferedParameters) ||
                !proposal.Manifestations.Any(m => m.CandidateId == id))
                return false;
            if (candidates[0].Identity == grant.Identity &&
                proposal.Manifestations.Count(m => m.CandidateId == id && m.Id == grant.ManifestationId) == 1)
                rootMatched = true;
        }
        if (!rootMatched) return false;
        verified = grant;
        return true;
    }

    // A fixed trait has no bound fields; null and an empty parameter map
    // are equally empty. A configured trait still requires every exact
    // authored field and its source evidence.
    private static bool MatchesParameters(IReadOnlyList<string> keys,
        IReadOnlyDictionary<string, JsonElement>? bound, IReadOnlyDictionary<string, string>? sources,
        string candidateId, IReadOnlyDictionary<string, JsonElement>? offered,
        IReadOnlyDictionary<string, JsonElement>? saved)
    {
        if ((offered?.Count ?? 0) != keys.Count || (saved?.Count ?? 0) != keys.Count)
            return false;
        if (keys.Count == 0) return true;
        return offered is not null && saved is not null && bound is not null &&
            keys.All(key => offered.TryGetValue(key, out var value) &&
                saved.TryGetValue(key, out var previous) && JsonElement.DeepEquals(value, previous) &&
                ((sources is { Count: > 0 } && sources[key] != candidateId) ||
                    JsonElement.DeepEquals(value, bound[key])));
    }
}
