using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Recorded composition, not an inferred material conversion or an
/// independent inventory stack. The source allocation is already consumed.</summary>
public sealed record NativeManufacturingRetainedMaterial(string UseId, string MaterialId,
    string? ProducerInvocationId, NativeCraftingReference Definition, long Quantity, string? FactsEvidenceId);

public static class NativeManufacturingProductDerivations
{
    private const string Composition = "retained-composition";
    private const string Ability = "creator-ability-modifier";
    private const string Competency = "creator-competency-level";
    private const string Feature = "creator-feature-present";
    private const string Method = "authored-method";
    private const string Number = "authored-number";
    private const string Margin = "outcome-margin";

    private static NativeCraftingParameterRule Id(string key, bool required = true) =>
        new(key, JsonValueKind.String, Required: required, Validate: v => NativeCraftingQuirks.Id(v.GetString()));
    private static NativeCraftingParameterRule Role => new("role", JsonValueKind.String,
        DefaultValue: JsonSerializer.SerializeToElement("crafter"), Validate: v => v.GetString() == "crafter");
    private static NativeCraftingParameterRule Contribution => new("contribution", JsonValueKind.String,
        Validate: v => v.GetString() == "production");

    internal static IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>> CreatorMechanics { get; } =
        new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            [Ability] = [Role, Contribution, new("ability", JsonValueKind.String, Required: true,
                Validate: v => NativeManufacturingChecks.Ability(v.GetString()))],
            [Competency] = [Role, Contribution, Id("competency")],
            [Feature] = [Role, Contribution, Id("feature")]
        };

    internal static IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>> PropertyMechanics { get; } =
        new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>>(CreatorMechanics) {
            [Composition] = [NativeCraftingRecipeDefinitionCodec.Typed<string[]>("requirements", JsonValueKind.Array,
                ids => ids.Length is > 0 and <= 128 && ids.All(NativeCraftingQuirks.Id) &&
                    ids.Distinct(StringComparer.Ordinal).Count() == ids.Length, required: true)],
            [Method] = [Id("method")],
            [Number] = [new("value", JsonValueKind.Number, Required: true, Validate: v => v.TryGetInt32(out _))],
            [Margin] = []
        };

    // Exactly one singular destination for each authored retained quantity.
    // No unaccounted composition, batch division or extraction is inferred.
    internal static bool ValidComposition(IReadOnlyList<NativeCraftingMaterialRequirement> materials,
        IReadOnlyList<NativeCraftingRecipeProductDefinition> products, bool checkedProduction)
    {
        var required = materials.Where(m => m.RetainedQuantity > 0).Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var recorded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var product in products)
            foreach (var property in product.Properties ?? [])
            {
                if (property.Derivation.Key == Margin && !checkedProduction) return false;
                if (property.Derivation.Key != Composition) continue;
                if (product.Quantity != 1 || property.Dynamic ||
                    property.Derivation.Parameters?.TryGetValue("requirements", out var raw) != true ||
                    !NativeCraftingRecipeDefinitionCodec.TryRead<string[]>(raw, out var ids) ||
                    ids is null || ids.Any(id => !required.Contains(id) || !recorded.Add(id))) return false;
            }
        return recorded.SetEquals(required);
    }

    internal static NativeCraftingProduct? Build(NativeCraftingScope scope, NativeCraftingRecipeDefinitionPolicy policy,
        NativeCraftingRecipeProductDefinition definition, string occurrence, string operationEvidence,
        NativeCraftingMaterialPlan materials, NativeCraftingOutcome? outcome, string? checkAttempt)
    {
        return policy.BuildProduct(definition, occurrence, (property, parameters) => {
            var values = parameters.Values;
            switch (property.Derivation.Key)
            {
                case Composition:
                    if (!NativeCraftingRecipeDefinitionCodec.TryRead<string[]>(values["requirements"], out var requirements) ||
                        requirements is null) return null;
                    var entries = materials.Materials.Where(m => !m.Reusable && m.Allocation.RetainedQuantity > 0 &&
                        requirements.Contains(m.Allocation.RequirementId, StringComparer.Ordinal))
                        .Select(m => new NativeManufacturingRetainedMaterial(m.Allocation.UseId, m.Allocation.MaterialId,
                            m.Allocation.ProducerInvocationId, m.Definition, m.Allocation.RetainedQuantity, m.FactsEvidenceId))
                        .ToArray();
                    if (entries.Length == 0) return null;
                    return new(property.Id, property.Definition, operationEvidence,
                        NativeCraftingRecipeDefinitionCodec.Encode(entries));
                case Method:
                    return new(property.Id, property.Definition, operationEvidence,
                        JsonSerializer.SerializeToElement(new { recipe = scope.Recipe!.Reference, method = values["method"].GetString() }));
                case Number:
                    return new(property.Id, property.Definition, operationEvidence, values["value"]);
                case Margin:
                    return outcome?.Margin is long margin && checkAttempt is not null
                        ? new(property.Id, property.Definition, checkAttempt, JsonSerializer.SerializeToElement(margin)) : null;
                default:
                    if (!CreatorMechanics.ContainsKey(property.Derivation.Key)) return null;
                    var role = values["role"].GetString()!;
                    var contribution = values.TryGetValue("contribution", out var c) ? c.GetString() : null;
                    var actors = scope.ParticipantsForRole(role).Where(a => contribution is null ||
                        scope.Contributors(contribution).Any(x => x.Role == role && x.CharacterId == a.CharacterId)).ToArray();
                    if (actors.Length != 1) return null;
                    return NativeCraftingRecipeCreatorProperties.Create(scope, property, role, actors[0].CharacterId,
                        actor => CreatorValue(scope.Catalog, property.Derivation.Key, values, actor), contribution);
            }
        });
    }

    private static JsonElement? CreatorValue(RulesCore.Content.NativeCatalogSnapshot catalog,
        string mechanic, IReadOnlyDictionary<string, JsonElement> values, NativeCraftingParticipant creator)
    {
        if (mechanic == Competency)
        {
            var id = values["competency"].GetString()!;
            if (!catalog.TryGetById(id, out var entity) || entity?.Category != "competency") return null;
            var state = creator.Competencies.GetValueOrDefault(id);
            if (state is { Ranks: < 0 or > 1000000 }) return null;
            return JsonSerializer.SerializeToElement(NativeCompetencyRankNames.CapEffectiveLevel(state?.Ranks ?? 0));
        }
        var projection = new NativeCharacterProjector(catalog).Project(creator.Character with {
            IncludeProvisionalAbilityValues = false, IncludeManualConditionBaselines = false
        });
        if (projection.Status == "invalid") return null;
        if (mechanic == Ability &&
            projection.Values.TryGetValue("ability." + values["ability"].GetString() + ".modifier", out var value) &&
            value.Status == "resolved" && value.Value is int modifier)
            return JsonSerializer.SerializeToElement(modifier);
        if (mechanic == Feature)
        {
            var id = values["feature"].GetString()!;
            if (!catalog.TryGetById(id, out var entity) || entity is null) return null;
            if (projection.FeatureIds.Contains(id, StringComparer.Ordinal))
                return JsonSerializer.SerializeToElement(true);
            if (projection.Status == "resolved") return JsonSerializer.SerializeToElement(false);
        }
        return null;
    }

    /// <summary>Explicit dynamic creator property evaluation against the
    /// independently verified current creator and exact authorized recipe.
    /// No effect application or inventory mutation occurs here.</summary>
    public static JsonElement? ResolveDynamicCreatorProperty(RulesCore.Content.NativeCatalogSnapshot catalog,
        NativeCraftingProperty property, NativeCraftingRecipePropertyDefinition authored,
        NativeCraftingReference authorizedRecipe, NativeCraftingParticipant? verifiedCreator)
    {
        if (!CreatorMechanics.TryGetValue(authored.Derivation.Key, out var schema)) return null;
        var parameters = NativeCraftingRecipeParameters.Resolve(authored.Derivation.Parameters, null, schema);
        if (!parameters.Resolved) return null;
        return NativeCraftingRecipeCreatorProperties.ResolveDynamic(property, authored, authorizedRecipe, verifiedCreator,
            actor => CreatorValue(catalog, authored.Derivation.Key, parameters.Values, actor));
    }
}
