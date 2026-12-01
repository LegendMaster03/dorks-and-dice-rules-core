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
    public const string BenefitId = "item-property.monster-meal-benefits";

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

    public static NativeCraftingReference? BenefitProperty(NativeCatalogSnapshot catalog)
    {
        var reference = Resolve(catalog, BenefitId, "item-property", "valueContract", nameof(NativeWildCookingMealBenefits));
        return reference is not null && catalog.TryGetById(BenefitId, out var entity) && entity is not null &&
            Text(entity.Definition, "propertyScope") == "batch" ? reference : null;
    }

    // Only explicitly classified types are eligible. The native taxonomy
    // does not authorize a parent-type benefit merely by inheritance.
    public static NativeCraftingReference? TypeBenefit(NativeCatalogSnapshot catalog, string type)
    {
        if (!NativeCraftingQuirks.Id(type) ||
            !catalog.TryGetById("creature-type." + type, out var creatureType) ||
            creatureType?.Category != "creatureType") return null;
        var id = "item-property.monster-meal-type-" + type;
        var reference = Resolve(catalog, id, "item-property", "creatureTypeId", creatureType.Id);
        return reference is not null && catalog.TryGetById(id, out var entity) && entity is not null &&
            Text(entity.Definition, "propertyScope") == "batch" &&
            entity.Definition.TryGetProperty("benefitPolicy", out var policy) &&
            policy.ValueKind == JsonValueKind.Object && Text(policy, "kind") is not null ? reference : null;
    }

    public static NativeWildCookingMealDefinition? Meal(NativeCatalogSnapshot catalog)
    {
        var meal = Resolve(catalog, MealId, "item", "productionProcedure", NativeWildCookingProcedure.ProcedureId);
        var quality = Resolve(catalog, QualityId, "item-property", "valueContract", nameof(NativeWildCookingOutcome));
        var source = Resolve(catalog, SourceId, "item-property", "valueContract", nameof(NativeWildCookingMealSource));
        if (meal is null || quality is null || source is null || BenefitProperty(catalog) is null ||
            !catalog.TryGetById(MealId, out var entity) || entity is null ||
            Text(entity.Definition, "quantityUnit") != "portion" ||
            !catalog.TryGetById(QualityId, out var q) || q is null || Text(q.Definition, "propertyScope") != "batch" ||
            !catalog.TryGetById(SourceId, out var s) || s is null || Text(s.Definition, "propertyScope") != "batch")
            return null;
        return new(meal, quality, source, [], []);
    }
}
