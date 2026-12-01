using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Current native production identities for the narrow Monster Cut
/// and Monster Meal catalog. Resolves definitions, not ownership, ingredient
/// eligibility, effect authorization, or permission to consume a meal.</summary>
public static class NativeWildCookingCatalog
{
    public const string CutId = "item.monster-cut";
    public const string MealId = "item.monster-meal";
    public const string QualityId = "item-property.monster-meal-quality";
    public const string SourceId = "item-property.monster-meal-source";

    private static string? Text(JsonElement value, string key) =>
        value.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;

    private static NativeCraftingReference? Resolve(NativeCatalogSnapshot catalog, string id,
        string category, string field, string expected)
    {
        if (!catalog.TryGetById(id, out var entity) || entity is null ||
            entity.Category != category || Text(entity.Definition, field) != expected ||
            Text(entity.Definition, "status") != "production-metadata-only")
            return null;
        return new(id, entity.RulesetId, catalog.Fingerprint);
    }

    public static NativeCraftingReference? Cut(NativeCatalogSnapshot catalog) =>
        Resolve(catalog, CutId, "item", "acquisition", "verified-cut-preparation");

    public static NativeWildCookingMealDefinition? Meal(NativeCatalogSnapshot catalog)
    {
        var meal = Resolve(catalog, MealId, "item", "productionProcedure", NativeWildCookingProcedure.ProcedureId);
        var quality = Resolve(catalog, QualityId, "item-property", "valueContract", nameof(NativeWildCookingOutcome));
        var source = Resolve(catalog, SourceId, "item-property", "valueContract", nameof(NativeWildCookingMealSource));
        if (meal is null || quality is null || source is null ||
            !catalog.TryGetById(MealId, out var entity) || entity is null ||
            Text(entity.Definition, "quantityUnit") != "portion" ||
            !catalog.TryGetById(QualityId, out var q) || q is null || Text(q.Definition, "propertyScope") != "batch" ||
            !catalog.TryGetById(SourceId, out var s) || s is null || Text(s.Definition, "propertyScope") != "batch")
            return null;
        return new(meal, quality, source, [], []);
    }
}
