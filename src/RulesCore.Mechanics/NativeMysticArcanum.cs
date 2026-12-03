using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

internal static class NativeMysticArcanum
{
    internal static string SourceId(int tier) => "class-feature.warlock.mystic-arcanum-" + tier;
    internal static string ResourceId(int tier) => "resource.mystic-arcanum." + tier;

    internal static NativeSpellGrantScope? Scope(NativeCatalogSnapshot catalog, string occurrence, int tier)
    {
        var feature = SourceId(tier);
        if (!catalog.TryGetById(feature, out var entry) || entry?.Category != "classFeature" ||
            !entry.Definition.TryGetProperty("definition", out var definition) ||
            !definition.TryGetProperty("mysticArcanumSpellIds", out var list) ||
            list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > 100)
            return null;
        var ids = list.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String)
            .Select(value => value.GetString()!).ToArray();
        if (ids.Length != list.GetArrayLength() || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length ||
            ids.Any(id => NativeSpellCompatibility.Read(catalog, id).Facts?.Level != tier))
            return null;
        return new(catalog.RulesetId, catalog.Fingerprint, occurrence + ":" + feature, feature,
            occurrence, tier, "charisma", ids, [NativeCastingMethod.Component]);
    }
}
