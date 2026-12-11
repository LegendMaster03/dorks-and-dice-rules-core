using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Source evidence for a projected base movement mode. It records
/// possession and the original payload, not current movement authorization.
/// Current speed and availability remain the existing creature projection's
/// responsibility; a retained grant need not currently be usable.</summary>
public sealed record NativeCreaturePassiveMovementContribution(string GrantId,
    string TraitId, string SourceDefinitionId, string RecipientOccurrenceId,
    string Mode, int BaseSpeedFeet, JsonElement CompleteEffect,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeRecipientGrantIdentity? Acquisition = null);

internal sealed record NativePassiveMovementComponent(string Mode, int SpeedFeet);

internal static class NativePassiveMovementTrait
{
    // Decode the common authored movement fields without interpreting or
    // discarding the remaining payload. Source owners decide whether their
    // receiver can honor its complete limitations.
    internal static bool TryRead(JsonElement value, bool allowWalking,
        [NotNullWhen(true)] out NativePassiveMovementComponent? movement)
    {
        movement = null;
        if (value.ValueKind != JsonValueKind.Object) return false;
        var walking = allowWalking && value.TryGetProperty("walkingSpeedFeet", out _);
        var special = value.TryGetProperty("movementMode", out var mode);
        if (walking == special ||
            (special && (mode.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(mode.GetString()))) ||
            !value.TryGetProperty(walking ? "walkingSpeedFeet" : "speedFeet", out var speed) ||
            speed.ValueKind != JsonValueKind.Number || !speed.TryGetInt32(out var feet) ||
            feet is <= 0 or > 1_000_000)
            return false;
        movement = new(walking ? "walk" : mode.GetString()!, feet);
        return true;
    }

    // Only complete supported ordinary movement shapes enter the shared
    // receiver. Conditional burrowing, powered movement and limited flight
    // must retain their own applicability procedures.
    internal static bool TryReadOrdinary(JsonElement effect,
        [NotNullWhen(true)] out NativePassiveMovementComponent? movement)
    {
        movement = null;
        if (!TryRead(effect, false, out var candidate)) return false;
        if (candidate.Mode == "climb" && SupportsOrdinaryClimb(effect) ||
            candidate.Mode == "swim" && SupportsOrdinarySwim(effect))
        {
            movement = candidate;
            return true;
        }
        return false;
    }

    private static bool SupportsOrdinarySwim(JsonElement effect) =>
        effect.EnumerateObject().All(p => p.Name is "id" or "name" or
            "description" or "movementMode" or "speedFeet" or "grantsWaterBreathing") &&
        effect.TryGetProperty("grantsWaterBreathing", out var breathing) &&
        breathing.ValueKind == JsonValueKind.False;

    // Preserve the ordinary-climb exclusions; no additional climbing
    // permission follows from the base Speed contribution.
    internal static bool SupportsOrdinaryClimb(JsonElement effect)
    {
        if (!effect.EnumerateObject().All(p => p.Name is "id" or "name" or
            "description" or "movementMode" or "speedFeet" or "doesNotGrant") ||
            !effect.TryGetProperty("doesNotGrant", out var exclusions) ||
            exclusions.ValueKind != JsonValueKind.Array ||
            exclusions.GetArrayLength() != 3 ||
            exclusions.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String))
            return false;
        return exclusions.EnumerateArray().Select(x => x.GetString()).ToHashSet(StringComparer.Ordinal)
            .SetEquals(["spider-climb", "ceiling-traversal",
                "automatic-success-on-exceptionally-difficult-surfaces"]);
    }

}
