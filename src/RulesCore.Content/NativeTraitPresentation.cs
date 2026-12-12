using System.Text.Json;
using System.Text.Json.Nodes;

namespace RulesCore.Content;

/// <summary>
/// Materialize already supplied, source-qualified values into existing
/// mechanical fields for presentation. This is not a grant, validation of
/// acquisition, mechanical receiver, or modifier calculation.
/// </summary>
public static class NativeTraitPresentation
{
    /// <summary>
    /// Render the root description against the effective mechanics supplied
    /// by the owner. The canonical/saved payload is left unchanged.
    /// </summary>
    public static NativeTraitDescription.Result? Describe(
        JsonElement effectiveTrait,
        IReadOnlyDictionary<string, JsonElement>? configuredParameters = null) =>
        DescribeAt(effectiveTrait, effectiveTrait, configuredParameters);

    /// <summary>
    /// Existing alternate strike modes share their parent trait's mechanical
    /// fields and resource. Their description paths are relative to that
    /// same populated trait, not to a separately acquired trait.
    /// </summary>
    public static NativeTraitDescription.Result? DescribeAlternateStrikeMode(
        JsonElement effectiveTrait,
        IReadOnlyDictionary<string, JsonElement>? configuredParameters = null) =>
        effectiveTrait.ValueKind == JsonValueKind.Object &&
        effectiveTrait.TryGetProperty("alternateStrikeMode", out var mode)
            ? DescribeAt(effectiveTrait, mode, configuredParameters) : null;

    private static NativeTraitDescription.Result? DescribeAt(
        JsonElement effectiveTrait, JsonElement descriptionOwner,
        IReadOnlyDictionary<string, JsonElement>? configuredParameters)
    {
        if (effectiveTrait.ValueKind != JsonValueKind.Object ||
            descriptionOwner.ValueKind != JsonValueKind.Object ||
            !descriptionOwner.TryGetProperty("description", out var description) ||
            description.ValueKind != JsonValueKind.String)
            return null;

        if (configuredParameters is null || configuredParameters.Count == 0)
            return NativeTraitDescription.Render(description.GetString()!, effectiveTrait);

        // Populate only currently authored, typed reference shapes. Existing
        // effective values take priority. No inferred defaults, modifier
        // calculation, ancestry lookup, or recursive parameter traversal.
        var populated = JsonNode.Parse(effectiveTrait.GetRawText())!.AsObject();
        foreach (var componentName in new[] { "damageResistance", "damageResistanceOverride" })
            if (populated[componentName] is JsonObject component)
                Bind(component, "damageTypeFrom", "damageType", JsonValueKind.String);
        if (populated["damage"] is JsonObject damage)
            Bind(damage, "typeFrom", "type", JsonValueKind.String);
        Bind(populated, "areaFrom", "area", JsonValueKind.Object);

        return NativeTraitDescription.Render(description.GetString()!,
            JsonSerializer.SerializeToElement(populated));

        void Bind(JsonObject component, string referenceField, string effectiveField, JsonValueKind expected)
        {
            if (component.ContainsKey(effectiveField) ||
                component[referenceField] is not JsonValue reference ||
                !reference.TryGetValue<string>(out var parameter) ||
                !configuredParameters.TryGetValue(parameter, out var bound) ||
                bound.ValueKind != expected ||
                expected == JsonValueKind.String && string.IsNullOrWhiteSpace(bound.GetString()))
                return;
            component[effectiveField] = JsonNode.Parse(bound.GetRawText());
            component.Remove(referenceField);
        }
    }
}
