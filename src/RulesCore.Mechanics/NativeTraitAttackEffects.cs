using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Bounded canonical attack components, independent of source
/// acquisition, triggering, declaration, payment and receipt settlement.
/// These readers admit only the reviewed mechanical shapes. The ordinary
/// attack/damage/critical owners retain applicability and settlement.</summary>
internal static class NativeTraitAttackEffects
{
    private static bool Read(NativeCatalogSnapshot catalog, string id,
        string kind, int fields, out JsonElement effect)
    {
        effect = default;
        return catalog.TryGetById(id, out var definition) &&
            NativeTraitDefinitionCatalog.IsTrait(definition) &&
            definition.Definition.EnumerateObject().Count(p => p.Name == "attackEffect") == 1 &&
            definition.Definition.TryGetProperty("attackEffect", out effect) &&
            effect.ValueKind == JsonValueKind.Object &&
            effect.EnumerateObject().Count() == fields &&
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == fields &&
            Text(effect, "kind", kind);
    }

    private static bool Text(JsonElement effect, string field, string value) =>
        effect.TryGetProperty(field, out var p) && p.ValueKind == JsonValueKind.String && p.GetString() == value;
    private static int? Integer(JsonElement effect, string field) =>
        effect.TryGetProperty(field, out var p) && p.ValueKind == JsonValueKind.Number &&
        p.TryGetInt32(out var n) ? n : null;

    internal static int? FlatBypassLimit(NativeCatalogSnapshot catalog, string traitId) =>
        traitId == "trait.equipment.weak-spot" &&
        Read(catalog, traitId, "flat-reduction-bypass", 2, out var effect) &&
        Integer(effect, "maximum") is int maximum && maximum > 0 ? maximum : null;

    // Allocate against actual applicable flat reductions only. The owning
    // receiver must independently verify eligibility and enforce the one
    // total budget across all groups and defensive grants.
    internal static bool TryAllocateFlatBypass(IReadOnlyList<int> original,
        IReadOnlyList<int>? allocated, out IReadOnlyList<int> remaining)
    {
        remaining = [];
        if (allocated is null || original.Count > 100 || original.Count != allocated.Count ||
            original.Any(v => v < 0) || allocated.Where((v, i) => v < 0 || v > original[i]).Any())
            return false;
        remaining = Array.AsReadOnly(original.Select((v, i) => v - allocated[i]).ToArray());
        return true;
    }

    internal static int? CriticalThreshold(NativeCatalogSnapshot catalog, string traitId, int current) =>
        traitId == "trait.equipment.deadeye" && current is >= 2 and <= 20 &&
        Read(catalog, traitId, "critical-threshold", 2, out var effect) &&
        Integer(effect, "minimumFace") is int minimum && minimum is >= 2 and <= 20
            ? Math.Min(current, minimum) : null;

    internal static int? OrdinaryMissDamage(NativeCatalogSnapshot catalog, string traitId, int abilityModifier) =>
        traitId == "trait.equipment.graze" && abilityModifier > 0 &&
        Read(catalog, traitId, "ordinary-miss-damage", 2, out var effect) &&
        Text(effect, "basis", "positive-governing-ability-modifier") ? abilityModifier : null;

    internal static int? SupplementalDieSides(NativeCatalogSnapshot catalog, string traitId, int baseDieSides) =>
        traitId == "trait.equipment.vicious-strike" && baseDieSides >= 2 &&
        Read(catalog, traitId, "supplemental-critical-die", 4, out var effect) &&
        // The existing receiver accepts one supplemental die, not a dice pool.
        Integer(effect, "count") == 1 && Text(effect, "basis", "base-die-size") &&
        Text(effect, "escalation", "none") ? baseDieSides : null;

    internal static int? AddSupplementalDie(int verifiedSubtotal, int sides, int face)
    {
        if (verifiedSubtotal < 0 || sides < 2 || face < 1 || face > sides) return null;
        long total = (long)verifiedSubtotal + face;
        return total <= int.MaxValue ? (int)total : null;
    }
}
