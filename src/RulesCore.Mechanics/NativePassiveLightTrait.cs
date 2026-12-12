using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Light perception only, not a range, visibility or detection result.</summary>
public sealed record NativeLightPerception(string Status, string? PerceivedLightLevel);

internal sealed record NativePassiveLightComponent(string ActualLightLevel, string PerceivedLightLevel);

internal static class NativePassiveLightTrait
{
    internal const string RuleId = "rule.low-light-vision";

    internal static bool IsLowLightRule(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Object } json &&
        json.TryGetProperty("id", out var name) &&
        name.ValueKind == JsonValueKind.String && name.GetString() == "low-light-vision" &&
        json.TryGetProperty("rule", out var reference) &&
        reference.ValueKind == JsonValueKind.String && reference.GetString() == RuleId;

    internal static bool TryRead(NativeCatalogSnapshot catalog, JsonElement value,
        [NotNullWhen(true)] out NativePassiveLightComponent? light,
        string expectedId = "low-light-vision")
    {
        light = null;
        if (!NativeTraitDefinitionCatalog.IsLowLightPayload(value, expectedId) ||
            !catalog.TryGetById(RuleId, out var rule) || rule?.Category != "rule" ||
            !rule.Definition.TryGetProperty("effects", out var effects) ||
            effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() != 1)
            return false;
        var effect = effects[0];
        if (effect.ValueKind != JsonValueKind.Object || effect.EnumerateObject().Count() != 2 ||
            !effect.TryGetProperty("actualLightLevel", out var start) ||
            !effect.TryGetProperty("perceivedLightLevel", out var end) ||
            start.ValueKind != JsonValueKind.String || end.ValueKind != JsonValueKind.String ||
            start.GetString() != "dim" || end.GetString() != "bright")
            return false;
        light = new(start.GetString()!, end.GetString()!);
        return true;
    }

    internal static NativeLightPerception Perceive(string actualLightLevel,
        string? affectedLightLevel, string? perceivedLightLevel)
    {
        if (actualLightLevel is not ("bright" or "dim" or "darkness"))
            return new("unresolved", null);
        return new("resolved", actualLightLevel == affectedLightLevel
            ? perceivedLightLevel : actualLightLevel);
    }
}
