using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Bounded component readers; no trigger, entitlement, payment, effect
// lifetime, posture, geometry or equipment qualification is inferred.
internal static class NativeTraitActivityDefenseEffects
{
    private static bool Read(NativeCatalogSnapshot? catalog, string traitId,
        string field, string kind, int fields, out JsonElement effect)
    {
        effect = default;
        return catalog is not null && catalog.TryGetById(traitId, out var definition) &&
            NativeTraitDefinitionCatalog.IsTrait(definition) &&
            definition.Definition.EnumerateObject().Count(p => p.Name == field) == 1 &&
            definition.Definition.TryGetProperty(field, out effect) &&
            effect.ValueKind == JsonValueKind.Object &&
            effect.EnumerateObject().Count() == fields &&
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == fields &&
            effect.TryGetProperty("kind", out var name) && name.ValueKind == JsonValueKind.String &&
            name.GetString() == kind;
    }

    internal static NativeEquipmentTimedUseKind? Restriction(NativeCatalogSnapshot? catalog, string traitId) =>
        traitId switch
        {
            "trait.equipment.reeling-blow" when Read(catalog, traitId, "activityRestriction", "reaction", 1, out _) =>
                NativeEquipmentTimedUseKind.Reaction,
            "trait.equipment.pike-wall" when Read(catalog, traitId, "activityRestriction", "voluntary-movement", 1, out _) =>
                NativeEquipmentTimedUseKind.VoluntaryMovement,
            _ => null
        };

    private static int? Amount(NativeCatalogSnapshot catalog, string traitId,
        string kind, string field, int expected) =>
        Read(catalog, traitId, "defenseEffect", kind, 2, out var effect) &&
        effect.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var n) && n == expected ? n : null;

    internal static int? ArmorClass(NativeCatalogSnapshot catalog, string traitId) => traitId switch
    {
        "trait.equipment.parry" => Amount(catalog, traitId, "reaction-armor-class", "amount", 2),
        "trait.equipment.quick-parry" => Amount(catalog, traitId, "reaction-armor-class", "amount", 4),
        "trait.equipment.shield-wall" => Amount(catalog, traitId, "shield-armor-class", "amount", 1),
        "trait.equipment.nimble-duelist" => Amount(catalog, traitId, "dodge-armor-class", "amount", 1),
        "trait.equipment.fortified-position" => Amount(catalog, traitId, "brace-armor-class", "amount", 2),
        _ => null
    };

    // Ordinary Block remains the existing ordinary defense procedure,
    // not an equipment mastery or a newly manufactured trait definition.
    internal static int? BlockDieSides(NativeCatalogSnapshot catalog, bool improved) =>
        improved ? Amount(catalog, "trait.equipment.bulwark", "block-die-replacement", "sides", 10) : 6;

    internal static int? BlockReduction(int shieldArmorClass, int sides, int face)
    {
        if (shieldArmorClass < 0 || sides is not (6 or 10) || face < 1 || face > sides ||
            (long)shieldArmorClass + face > 1_000_000) return null;
        return shieldArmorClass + face;
    }
}
