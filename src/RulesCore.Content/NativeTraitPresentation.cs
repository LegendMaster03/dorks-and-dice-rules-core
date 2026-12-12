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
    /// Render authored text against the effective mechanics supplied by the
    /// owner. A bound type is projected only through the existing typed
    /// damageTypeFrom component, never inferred from a trait ID or ancestry.
    /// The canonical/saved payload is left unchanged.
    /// </summary>
    public static NativeTraitDescription.Result? Describe(
        JsonElement effectiveTrait,
        IReadOnlyDictionary<string, JsonElement>? configuredParameters = null)
    {
        if (effectiveTrait.ValueKind != JsonValueKind.Object ||
            !effectiveTrait.TryGetProperty("description", out var description) ||
            description.ValueKind != JsonValueKind.String)
            return null;

        // These are the two existing resistance-component shapes. A fixed
        // damageType is already populated and is never overwritten here.
        // Unresolved bindings leave the effective field absent.
        var populated = JsonNode.Parse(effectiveTrait.GetRawText())!.AsObject();
        foreach (var componentName in new[] { "damageResistance", "damageResistanceOverride" })
        {
            if (populated[componentName] is not JsonObject component ||
                component.ContainsKey("damageType") ||
                component["damageTypeFrom"] is not JsonValue reference ||
                !reference.TryGetValue<string>(out var parameter) ||
                configuredParameters is null ||
                !configuredParameters.TryGetValue(parameter, out var bound) ||
                bound.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(bound.GetString()))
                continue;

            component["damageType"] = bound.GetString();
            component.Remove("damageTypeFrom");
        }

        return NativeTraitDescription.Render(description.GetString()!,
            JsonSerializer.SerializeToElement(populated));
    }
}
