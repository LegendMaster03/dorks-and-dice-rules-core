using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Possessed compound trait evidence. DamageDefenseId addresses the
/// existing effective damage-defense receiver. SavingThrowAdvantageAgainst
/// is a read dependency for the verified save owner, not a settled roll
/// modifier or permission to classify an event as a poison effect.</summary>
public sealed record NativeCreaturePassiveDefenseContribution(string GrantId,
    string TraitId, string SourceDefinitionId, string RecipientOccurrenceId,
    string DamageDefenseId, string DamageTypeId, int ResistancePercent,
    IReadOnlyList<string> SavingThrowAdvantageAgainst, JsonElement CompleteEffect,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeRecipientGrantIdentity? Acquisition = null);

internal sealed record NativePassiveResistanceComponent(string DamageTypeId, int Percent);

internal static class NativePassiveResistanceTrait
{
    // The caller establishes permanence and any source-bound type. This
    // reader interprets only the typed damage component, not an acquisition,
    // level unlock, whole-trait disposition, or event-specific defense.
    internal static bool TryRead(JsonElement resistance, string? verifiedBoundType,
        out IReadOnlyList<NativePassiveResistanceComponent> components)
    {
        components = [];
        if (resistance.ValueKind != JsonValueKind.Object ||
            resistance.TryGetProperty("scope", out _) ||
            resistance.TryGetProperty("duration", out _) ||
            resistance.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                resistance.EnumerateObject().Count())
            return false;
        if (resistance.TryGetProperty("percent", out var percent))
        {
            if (!TryPercent(percent, out var amount)) return false;
            string? type = null;
            if (resistance.TryGetProperty("damageType", out var fixedType) &&
                fixedType.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(fixedType.GetString()))
                type = fixedType.GetString();
            else if (resistance.TryGetProperty("damageTypeFrom", out var source) &&
                source.ValueKind == JsonValueKind.String)
                type = verifiedBoundType;
            if (string.IsNullOrWhiteSpace(type)) return false;
            components = [new(type, amount)];
            return true;
        }
        var result = new List<NativePassiveResistanceComponent>();
        foreach (var field in resistance.EnumerateObject())
        {
            if (string.IsNullOrWhiteSpace(field.Name) || !TryPercent(field.Value, out var amount))
                return false;
            result.Add(new(field.Name, amount));
        }
        if (result.Count == 0) return false;
        components = result.AsReadOnly();
        return true;
    }

    private static bool TryPercent(JsonElement value, out int amount)
    {
        amount = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out amount) &&
            amount is > 0 and <= 100;
    }

    internal static bool TryReadSaveAdvantageAgainst(JsonElement value, out IReadOnlyList<string> against)
    {
        against = [];
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 1 ||
            !value.TryGetProperty("advantageAgainst", out var effects) ||
            effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() == 0)
            return false;
        var result = new List<string>();
        foreach (var effect in effects.EnumerateArray())
        {
            if (effect.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(effect.GetString()))
                return false;
            result.Add(effect.GetString()!);
        }
        if (result.Distinct(StringComparer.Ordinal).Count() != result.Count) return false;
        against = result.AsReadOnly();
        return true;
    }

    // First compound receiving shape: the entire canonical Poison Resilience
    // effect must be understood. Do not silently drop save advantages or
    // activate a gated, source-bound, temporary or conditional resistance.
    internal static bool TryReadPoisonResilience(JsonElement effect,
        [NotNullWhen(true)] out NativePassiveResistanceComponent? resistance,
        out IReadOnlyList<string> against)
    {
        resistance = null;
        against = [];
        if (effect.ValueKind != JsonValueKind.Object ||
            effect.EnumerateObject().Any(p => p.Name is not
                ("id" or "name" or "description" or "damageResistance" or "savingThrows")) ||
            !effect.TryGetProperty("damageResistance", out var damage) ||
            !TryRead(damage, null, out var components) || components.Count != 1 ||
            components[0].DamageTypeId != "poison" || components[0].Percent != 50 ||
            damage.EnumerateObject().Count() != 1 ||
            !effect.TryGetProperty("savingThrows", out var saves) ||
            !TryReadSaveAdvantageAgainst(saves, out against) ||
            !against.SequenceEqual(["poison-effects"], StringComparer.Ordinal))
            return false;
        resistance = components[0];
        return true;
    }
}
