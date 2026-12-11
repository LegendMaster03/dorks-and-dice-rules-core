using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// A bounded spatial parameter reader. It does not authorize reach,
// contact, a contest, a path, movement or a condition consequence.
internal static class NativeTraitSpatialEffects
{
    internal static int? Feet(NativeCatalogSnapshot? catalog, string id, string kind)
    {
        var expected = (id, kind) switch
        {
            ("trait.equipment.long-tether", "reach-extension") => 5,
            ("trait.equipment.push" or "trait.equipment.battery-strike", "push") => 5,
            ("trait.equipment.pull", "pull") => 5,
            ("trait.equipment.shockwave", "push") => 10,
            ("trait.equipment.shield-slam", "push-and-prone") => 5,
            ("trait.equipment.redirect-strike", "reposition") => 5,
            _ => 0
        };
        if (expected == 0 || catalog is null || !catalog.TryGetById(id, out var definition) ||
            !NativeTraitDefinitionCatalog.IsTrait(definition) ||
            definition.Definition.EnumerateObject().Count(p => p.Name == "spatialEffect") != 1 ||
            !definition.Definition.TryGetProperty("spatialEffect", out var effect) ||
            effect.ValueKind != JsonValueKind.Object || effect.EnumerateObject().Count() != 2 ||
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 2 ||
            !effect.TryGetProperty("kind", out var k) || k.ValueKind != JsonValueKind.String ||
            k.GetString() != kind || !effect.TryGetProperty("feet", out var value) ||
            value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var feet) || feet != expected)
            return null;
        return feet;
    }

    internal static int? ReachExtension(NativeCatalogSnapshot catalog) =>
        Feet(catalog, "trait.equipment.long-tether", "reach-extension");

    internal static bool WithinExtendedReach(NativeCatalogSnapshot catalog, decimal reach, decimal distance) =>
        reach >= 0 && distance >= 0 && ReachExtension(catalog) is int extension &&
        distance - reach <= extension;
}
