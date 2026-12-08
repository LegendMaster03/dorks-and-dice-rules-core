using System.Runtime.CompilerServices;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Trusted owner read only. The caller must verify the current
/// persisted Origin, primary snapshot, and any earned class-decision history.
/// The ordinary public projector never calls this receiver.</summary>
public static class NativeOrdinaryArmorOwnerProjection
{
    private sealed record CatalogCoverage(bool Complete);
    private static readonly ConditionalWeakTable<NativeCatalogSnapshot, CatalogCoverage> Coverage = new();

    public static NativeCharacterProjection? Complete(NativeCatalogSnapshot catalog,
        NativeCharacterRequest primary, NativeCharacterProjection projection, JsonElement origin,
        bool attackInputsComplete = false)
    {
        // This scope is deliberately limited to native, unchanged ordinary
        // Origins and one independently verified class track. Other source
        // categories need their own actual ownership/composition adapter.
        if (primary.RulesetId != catalog.RulesetId || primary.Fingerprint != catalog.Fingerprint ||
            projection.RulesetId != catalog.RulesetId || projection.Fingerprint != catalog.Fingerprint ||
            primary.Advancements.Count != 1 ||
            primary.SavedLifeExperiences is not { UpbringingSelectionId: not null, BackgroundSelectionId: not null } life ||
            !NativeLifeExperienceResolver.ValidProposal(life.Proposal) ||
            projection.ArmorPreview is not ({ Status: "resolved" or "training-unresolved", HoldingId: not null } or
                { Status: "no-armor", HoldingId: null }) ||
            projection.EarnedClassEquipment is not { Status: "resolved" } features ||
            projection.Values.GetValueOrDefault("advancement.total-level")?.Status != "resolved" ||
            projection.RequiredChoices.Any(key => (projection.ClassDecisionTracks ?? [])
                .Any(track => track.RequiredChoiceKeys.Contains(key))) ||
            projection.Issues.Any(i => i.Code is "class-feature-provenance-invalid" or
                "class-feature-ancestry-invalid" or "grant-definition-unavailable" or
                "class-derived-results-withheld" or "option-not-native" or "option-parent-unavailable" or
                "option-advancement-unresolved" or "option-evaluation-unavailable" or
                "option-occurrence-unresolved" or "prerequisite-failed" or
                "exclusive-selection-conflict" or "invocation-budget-exceeded" or "invocation-cost-unresolved") ||
            !OrdinaryOrigin(origin) || ReferencesGrantSource(catalog, origin) ||
            !Coverage.GetValue(catalog, snapshot => new(CatalogHasOnlySupportedSources(snapshot))).Complete)
            return null;

        // Options with a grant block are not yet independently composed by
        // the ordinary class projector. The catalog guard also rejects
        // unsupported grant-bearing source categories, including Origin,
        // items, conditions and acquired feats, even when not selected.
        if ((primary.SelectedOptions ?? []).Any(id => !catalog.TryGetById(id, out var entity) ||
            entity is null || CountGrantBlocks(entity.Definition) != 0))
            return null;
        var composed = NativeCharacterEquipmentProjection.ProjectKnown(catalog, primary, features, true, true);
        if (composed is not { Status: "resolved", CoverageScope: "composed", Equipment: { } equipment } ||
            composed.Issues.Count != 0 || composed.RequiredChoices.Count != 0)
            return null;
        var result = NativeInventoryResolver.WithVerifiedCharacterEquipmentCoverage(catalog,
            projection with { EffectiveEquipment = composed }, equipment);
        if (result.ArmorPreview?.Status is not ("resolved" or "no-armor")) return null;
        attackInputsComplete &= NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, primary, result);
        return result with
        {
            ActionProjection = !attackInputsComplete || result.ActionProjection is null ? result.ActionProjection :
                NativeOrdinaryAttackProjection.Attach(catalog, result.ActionProjection,
                    result.Inventory, result.ArmorPreview, result.Values, primary.ConditionIds ?? [], true, result.Encumbrance),
            OrdinarySpellAccuracy = attackInputsComplete
                ? NativeOrdinaryAttackProjection.SpellBasis(catalog, result, primary.ConditionIds ?? []) : null
        };
    }

    private static bool OrdinaryOrigin(JsonElement profile)
    {
        bool Empty(string field, bool required = false) => profile.TryGetProperty(field, out var value)
            ? value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0 ||
                !required && value.ValueKind == JsonValueKind.Null
            : !required;
        bool Absent(string field) => !profile.TryGetProperty(field, out var value) ||
            value.ValueKind == JsonValueKind.Null;
        return profile.ValueKind == JsonValueKind.Object &&
            profile.TryGetProperty("underlying", out var underlying) && underlying.ValueKind == JsonValueKind.Object &&
            profile.TryGetProperty("current", out var current) && JsonElement.DeepEquals(underlying, current) &&
            underlying.TryGetProperty("speciesId", out var species) && species.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(species.GetString()) &&
            underlying.TryGetProperty("inherentGrants", out var grants) && grants.ValueKind == JsonValueKind.Array &&
            grants.GetArrayLength() > 0 && Empty("independentGrants", true) &&
            Empty("persistentInfluences") && Empty("otherActiveTemporaryTransformations") &&
            Empty("independentGrantApplicability") && Absent("activeTemporaryTransformation") &&
            Absent("effectiveConfigurationBasis") && Absent("temporaryTransformationPrecedence");
    }

    // The profile may reference an otherwise supported grant-bearing feature
    // as an independently manifested Origin trait. Such a source is not part
    // of the class receipt composition and cannot be silently omitted.
    private static bool ReferencesGrantSource(NativeCatalogSnapshot catalog, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
            return value.GetString() is { Length: > 0 } id && catalog.TryGetById(id, out var entity) &&
                entity is not null && CountGrantBlocks(entity.Definition) != 0;
        if (value.ValueKind == JsonValueKind.Object)
            return value.EnumerateObject().Any(p => ReferencesGrantSource(catalog, p.Value));
        return value.ValueKind == JsonValueKind.Array &&
            value.EnumerateArray().Any(item => ReferencesGrantSource(catalog, item));
    }

    // One scan per immutable catalog. Future source kinds must opt into an
    // actual receiver instead of silently inheriting a negative training result.
    private static bool CatalogHasOnlySupportedSources(NativeCatalogSnapshot catalog)
    {
        for (var offset = 0; offset < catalog.Count; offset += 100)
        {
            var page = catalog.Search(offset: offset, limit: 100);
            foreach (var entity in page.Items)
            {
                var count = CountGrantBlocks(entity.Definition);
                if (count == 0) continue;
                if (entity.Category is "background" or "upbringing")
                {
                    // The source-local resolver consumes top-level grants and
                    // explicitly selected direct benefit-choice option blocks.
                    // A new nested authoring shape is not silently covered.
                    var supported = entity.Definition.TryGetProperty("equipmentTrainingGrants", out _) ? 1 : 0;
                    if (entity.Definition.TryGetProperty("benefits", out var benefits) && benefits.ValueKind == JsonValueKind.Array)
                        foreach (var benefit in benefits.EnumerateArray())
                            if (benefit.ValueKind == JsonValueKind.Object &&
                                benefit.TryGetProperty("grantType", out var kind) && kind.ValueKind == JsonValueKind.String &&
                                kind.GetString() == "benefit-choice" &&
                                benefit.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array)
                                supported += options.EnumerateArray().Count(option => option.ValueKind == JsonValueKind.Object &&
                                    option.TryGetProperty("equipmentTrainingGrants", out _));
                    if (supported != count) return false;
                    continue;
                }
                if (entity.Category is not ("class" or "classFeature" or "subclassFeature") &&
                    !(entity.Category == "artistic-specialization" &&
                        entity.Id.StartsWith("artistic-specialization.bard.", StringComparison.Ordinal)))
                    return false;
                // Class and earned-feature resolvers consume root or definition
                // grant blocks only, never arbitrary nested grants.
                if (count != 1 || !(entity.Definition.TryGetProperty("equipmentTrainingGrants", out _) ||
                    entity.Definition.TryGetProperty("definition", out var body) &&
                    body.ValueKind == JsonValueKind.Object && body.TryGetProperty("equipmentTrainingGrants", out _)))
                    return false;
            }
        }
        return true;
    }

    private static int CountGrantBlocks(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
            return value.EnumerateObject().Sum(p => (p.Name == "equipmentTrainingGrants" ? 1 : 0) + CountGrantBlocks(p.Value));
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Sum(CountGrantBlocks) : 0;
    }
}
