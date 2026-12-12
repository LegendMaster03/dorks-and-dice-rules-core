using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Mechanics;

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
}
