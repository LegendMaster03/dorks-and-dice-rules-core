using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>One complete bounded typed defense contribution. A character
/// level requirement is retained as a gate, not an acquisition.</summary>
public sealed record NativeAcquiredTypedDefenseTerm(NativeCreatureDamageDefense Defense,
    int? RequiredCharacterLevel = null);

public sealed record NativeCreaturePassiveTypedDefenseContribution(string GrantId,
    string TraitId, string SourceDefinitionId, string RecipientOccurrenceId,
    NativeCreatureDamageDefense Defense, JsonElement CompleteEffect,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeRecipientGrantIdentity? Acquisition = null);

internal static class NativePassiveTypedDefenseTrait
{
    // Reuse the ordinary typed damage-defense grammar. The canonical trait
    // identity is the nonrepeatable contribution ID, not an extra grant.
    internal static bool TryRead(string traitId, JsonElement effect,
        [NotNullWhen(true)] out NativeAcquiredTypedDefenseTerm? term)
    {
        term = null;
        if (effect.ValueKind != JsonValueKind.Object ||
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                effect.EnumerateObject().Count()) return false;

        if (traitId is "trait.born-of-flame" or "trait.born-of-ice")
        {
            var type = traitId == "trait.born-of-flame" ? "fire" : "cold";
            if (!effect.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or
                    "requiredCharacterLevel" or "damageResistance") ||
                !effect.TryGetProperty("requiredCharacterLevel", out var level) ||
                level.ValueKind != JsonValueKind.Number || !level.TryGetInt32(out var required) || required != 4 ||
                !effect.TryGetProperty("damageResistance", out var resistance) ||
                resistance.ValueKind != JsonValueKind.Object ||
                resistance.EnumerateObject().Count() != 2 ||
                !resistance.EnumerateObject().All(p => p.Name is "damageType" or "percent") ||
                !NativePassiveResistanceTrait.TryRead(resistance, null, out var components) ||
                components.Count != 1 || components[0].DamageTypeId != type || components[0].Percent != 50)
                return false;
            term = new(new(traitId, type, "resistance", 50), required);
            return true;
        }

        if (!effect.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or "damageDefense") ||
            !effect.TryGetProperty("damageDefense", out var d) || d.ValueKind != JsonValueKind.Object ||
            d.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                d.EnumerateObject().Count() ||
            !d.EnumerateObject().All(p => p.Name is "damageTypeId" or "kind" or "amount") ||
            !d.TryGetProperty("damageTypeId", out var typeId) || typeId.ValueKind != JsonValueKind.String ||
            !d.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String)
            return false;
        int? amount = null;
        if (d.TryGetProperty("amount", out var a))
        {
            if (a.ValueKind != JsonValueKind.Number || !a.TryGetInt32(out var n)) return false;
            amount = n;
        }
        var defense = new NativeCreatureDamageDefense(traitId, typeId.GetString()!, kind.GetString()!, amount);
        if (!NativeCreatureDamageDefenses.Valid([defense])) return false;
        term = new(defense);
        return true;
    }
}
