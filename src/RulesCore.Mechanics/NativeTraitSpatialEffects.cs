using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// A bounded spatial parameter reader. It does not authorize reach,
// contact, a contest, a path, movement or a condition consequence.
internal static class NativeTraitSpatialEffects
{
    internal static int? Feet(NativeCatalogSnapshot? catalog, string id, string kind)
    {
        // Keep the existing receiver admission boundary, but the authored
        // component supplies the distance, not a second rule table.
        var supported = (id, kind) is
            ("trait.equipment.long-tether", "reach-extension") or
            ("trait.equipment.push" or "trait.equipment.battery-strike" or "trait.equipment.shockwave", "push") or
            ("trait.equipment.pull", "pull") or
            ("trait.equipment.shield-slam", "push-and-prone") or
            ("trait.equipment.redirect-strike", "reposition");
        if (!supported || catalog is null || !catalog.TryGetById(id, out var definition) ||
            !NativeTraitDefinitionCatalog.IsTrait(definition) ||
            definition.Definition.EnumerateObject().Count(p => p.Name == "spatialEffect") != 1 ||
            !definition.Definition.TryGetProperty("spatialEffect", out var effect) ||
            effect.ValueKind != JsonValueKind.Object || effect.EnumerateObject().Count() != 2 ||
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 2 ||
            !effect.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String ||
            k.GetString() != kind || !effect.TryGetProperty("feet", out var value) ||
            value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var feet) || feet <= 0)
            return null;
        return feet;
    }

    internal static int? ReachExtension(NativeCatalogSnapshot catalog) =>
        Feet(catalog, "trait.equipment.long-tether", "reach-extension");

    internal static bool WithinExtendedReach(NativeCatalogSnapshot catalog, decimal reach, decimal distance) =>
        reach >= 0 && distance >= 0 && ReachExtension(catalog) is int extension &&
        distance - reach <= extension;
}
