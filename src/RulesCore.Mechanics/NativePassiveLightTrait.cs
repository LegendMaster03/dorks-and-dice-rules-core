using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Light perception only, not a range, visibility or detection result.</summary>
public sealed record NativeLightPerception(string Status, string? PerceivedLightLevel);

public sealed record NativeCreaturePassiveLightContribution(string GrantId,
    string TraitId, string SourceDefinitionId, string RecipientOccurrenceId,
    string RuleId, string ActualLightLevel, string PerceivedLightLevel, JsonElement CompleteEffect,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeRecipientGrantIdentity? Acquisition = null);

internal sealed record NativePassiveLightComponent(string ActualLightLevel, string PerceivedLightLevel);

internal static class NativePassiveLightTrait
{
    internal const string RuleId = "rule.low-light-vision";
    internal const string SenseId = "sense.low-light-vision";

    internal static bool IsLowLightRule(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Object } json &&
        json.TryGetProperty("id", out var name) &&
        name.ValueKind == JsonValueKind.String && name.GetString() == "low-light-vision" &&
        json.TryGetProperty("rule", out var reference) &&
        reference.ValueKind == JsonValueKind.String && reference.GetString() == RuleId;

    internal static bool TryRead(NativeCatalogSnapshot catalog, JsonElement value,
        [NotNullWhen(true)] out NativePassiveLightComponent? light)
    {
        light = null;
        if (!IsLowLightRule(value) ||
            value.EnumerateObject().Any(p => p.Name is not ("id" or "name" or "description" or "rule")) ||
            value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                value.EnumerateObject().Count() ||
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

    // Also used with the already owner-loaded, gated effective projection.
    // Retained possession alone is not permission to apply the light mapping.
    internal static NativeLightPerception PerceiveCreature(
        NativeEffectiveCreatureProjection creature, string actualLightLevel)
    {
        if (creature.Status != "partial" ||
            creature.PassiveLightTraits is not { Count: > 0 } traits ||
            creature.CapabilityFacts?.States.SingleOrDefault(s =>
                s.Kind == NativeCreatureCapabilityKind.Sense && s.TargetId == SenseId)?.Availability !=
                NativeCreatureCapabilityAvailability.Available)
            return new("unresolved", null);
        return Perceive(actualLightLevel, traits[0].ActualLightLevel, traits[0].PerceivedLightLevel);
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
