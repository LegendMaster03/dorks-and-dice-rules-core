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

    // The existing native taxonomy owns identity and type-specific policy.
    // This is a projection of a policy attached to a canonical creature type,
    // not a second creature-type record or a synthetic benefit definition.
    public static NativeCraftingReference? TypeBenefit(NativeCatalogSnapshot catalog, string creatureTypeId)
    {
        if (!NativeCraftingQuirks.Id(creatureTypeId) ||
            !catalog.TryGetById(creatureTypeId, out var creatureType) ||
            creatureType?.Category != "creatureType" ||
            !creatureType.Definition.TryGetProperty("wildCookingMealBenefit", out var policy) ||
            policy.ValueKind != JsonValueKind.Object || Text(policy, "kind") is null ||
            Text(policy, "execution") != "deferred-consumer") return null;
        return new(creatureType.Id, creatureType.RulesetId, catalog.Fingerprint);
    }

    // Return the authored dice count for the supported source-dependent
    // temporary-HP descriptor. Static/deferred policies need no such facts.
    // A partial or unsupported dynamic descriptor must not masquerade as
    // an ordinary reference-only benefit.
    internal static bool TrySourceHitDieCount(NativeCatalogSnapshot catalog,
        NativeCraftingReference type, out int? count)
    {
        count = null;
        if (TypeBenefit(catalog, type.DefinitionId) != type ||
            !catalog.TryGetById(type.DefinitionId, out var creatureType) || creatureType is null ||
            !creatureType.Definition.TryGetProperty("wildCookingMealBenefit", out var policy))
            return false;
        var hasDice = policy.TryGetProperty("dice", out var dice);
        if (hasDice && dice.ValueKind != JsonValueKind.Object) return false;
        var dynamic = (hasDice && dice.TryGetProperty("sidesFrom", out _)) ||
            policy.TryGetProperty("modifierFrom", out _);
        if (!dynamic) return true;
        if (!hasDice || Text(policy, "kind") != "temporary-hit-points" ||
            Text(dice, "sidesFrom") != "verified-source-hit-die" ||
            Text(policy, "modifierFrom") != "verified-source-constitution-modifier" ||
            !dice.TryGetProperty("count", out var authored) || authored.ValueKind != JsonValueKind.Number ||
            !authored.TryGetInt32(out var value) || value is < 1 or > 128)
            return false;
        count = value;
        return true;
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
