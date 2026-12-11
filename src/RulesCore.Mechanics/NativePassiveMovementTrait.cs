using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One authored inherent trait occurrence on a native creature
/// definition. This is not a player-submitted grant or a progression gate.</summary>
public sealed record NativeCreaturePassiveTraitGrant(string Id, string TraitId);

/// <summary>Source evidence for a projected base movement mode. It records
/// possession and the original payload, not current movement authorization.
/// Current speed and availability remain the existing creature projection's
/// responsibility; a retained grant need not currently be usable.</summary>
public sealed record NativeCreaturePassiveMovementContribution(string GrantId,
    string TraitId, string SourceDefinitionId, string RecipientOccurrenceId,
    string Mode, int BaseSpeedFeet, JsonElement CompleteEffect);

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

    // The existing creature receiver supports ordinary climb speed. Do not
    // flatten sand-only burrowing, powered constructs or limited wing flight
    // into unrestricted base speeds. Explicitly preserve the canonical
    // ordinary-climb exclusions; no additional climbing permission follows.
    private static bool SupportsOrdinaryClimb(JsonElement effect)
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

    internal static bool TryComposeCreature(NativeCatalogSnapshot catalog,
        string definitionId, string occurrenceId, NativeCreatureInnateProfile innate,
        [NotNullWhen(true)] out NativeCreatureInnateProfile? composed,
        out IReadOnlyList<NativeCreaturePassiveMovementContribution>? contributions)
    {
        composed = null;
        contributions = null;
        if (innate.PassiveTraitGrants is not { Count: > 0 } grants)
        {
            composed = innate;
            return true;
        }
        if (grants.Count > 100) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var speeds = innate.MovementSpeeds is null ? new Dictionary<string, int>(StringComparer.Ordinal) :
            new Dictionary<string, int>(innate.MovementSpeeds, StringComparer.Ordinal);
        var evidence = new List<NativeCreaturePassiveMovementContribution>();
        foreach (var grant in grants)
        {
            if (grant is null || string.IsNullOrWhiteSpace(grant.Id) ||
                grant.Id.Length > 160 || grant.Id != grant.Id.Trim() ||
                grant.Id.Any(char.IsControl) || !seen.Add(grant.Id) ||
                string.IsNullOrWhiteSpace(grant.TraitId) ||
                !catalog.TryGetById(grant.TraitId, out var definition) ||
                !NativeTraitDefinitionCatalog.IsTrait(definition) ||
                !definition.Definition.TryGetProperty("trait", out var effect) ||
                !TryRead(effect, false, out var movement) || movement.Mode != "climb" ||
                !SupportsOrdinaryClimb(effect))
                return false;
            // Equal grants can support the same mode, preserving every
            // occurrence. Unequal base speeds require an authored disposition.
            if (speeds.TryGetValue(movement.Mode, out var prior) && prior != movement.SpeedFeet)
                return false;
            speeds[movement.Mode] = movement.SpeedFeet;
            evidence.Add(new(grant.Id, grant.TraitId, definitionId, occurrenceId,
                movement.Mode, movement.SpeedFeet, effect.Clone()));
        }
        composed = innate with { MovementSpeeds = speeds };
        contributions = evidence.AsReadOnly();
        return true;
    }
}
