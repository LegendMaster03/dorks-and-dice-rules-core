using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Descriptive sidecar for one existing offer or grant. Occurrence IDs retain
/// source identity; a rendered description is not evidence of acquisition,
/// current applicability, level unlock, power, or a successful activation.
/// </summary>
public sealed record NativeOriginTraitDescriptionEntry(
    string OccurrenceId, string TraitId,
    NativeTraitDescription.Result? DescriptionPresentation,
    NativeTraitDescription.Result? AlternateStrikeModeDescriptionPresentation);

public sealed record NativeOriginTraitProfilePresentation(
    IReadOnlyList<NativeOriginTraitDescriptionEntry> Underlying,
    IReadOnlyList<NativeOriginTraitDescriptionEntry> Current,
    IReadOnlyList<NativeOriginTraitDescriptionEntry> Independent);

public sealed record NativeOriginTraitEvaluationPresentation(
    IReadOnlyList<NativeOriginTraitDescriptionEntry> Offers,
    NativeOriginTraitProfilePresentation? Manifested);

/// <summary>
/// Read the evaluated owner's existing offer/grant values. Keep the preview,
/// underlying, current and independent scopes distinct. Do not write into the
/// proposal, profile, canonical payload, or any persisted equality evidence.
/// Consumers still use construction status and existing applicability views.
/// </summary>
public static class NativeOriginTraitPresentation
{
    public static NativeOriginTraitEvaluationPresentation Project(NativeOriginConstructionResult result) =>
        new(result.EvaluatedProposal.Candidates
            .Where(candidate => candidate.Identity.Kind == NativeOriginCharacteristicKind.Trait &&
                candidate.Identity.MechanicalDefinitionId is not null && candidate.OfferedValue is not null)
            .Select(candidate => Describe(candidate.Id, candidate.Identity.MechanicalDefinitionId!,
                candidate.OfferedValue!.Value, candidate.OfferedParameters)).ToArray(),
            result.Profile is { } profile ? Project(profile) : null);

    public static NativeOriginTraitProfilePresentation Project(NativeOriginProfile profile) =>
        new(DescribeGrants(profile.Underlying.InherentGrants),
            DescribeGrants(profile.Current.InherentGrants), DescribeGrants(profile.IndependentGrants));

    private static IReadOnlyList<NativeOriginTraitDescriptionEntry> DescribeGrants(
        IReadOnlyList<NativeOriginEffectiveGrant> grants) => grants
        .Where(grant => grant.Identity.Kind == NativeOriginCharacteristicKind.Trait &&
            grant.Identity.MechanicalDefinitionId is not null && grant.EffectiveValue is not null)
        .Select(grant => Describe(grant.Id, grant.Identity.MechanicalDefinitionId!,
            grant.EffectiveValue!.Value, grant.Parameters)).ToArray();

    private static NativeOriginTraitDescriptionEntry Describe(string id, string traitId,
        JsonElement value, IReadOnlyDictionary<string, JsonElement>? parameters) =>
        new(id, traitId, NativeTraitPresentation.Describe(value, parameters),
            NativeTraitPresentation.DescribeAlternateStrikeMode(value, parameters));
}
