namespace RulesCore.Mechanics;

/// <summary>Shared rule for extinguishing live quality on consumed materials.
/// Ordinary production history is not live quality. Whole-source conservation
/// and independent permission remain mandatory for quality-bearing sources.</summary>
public static class NativeCraftingMaterialDisposition
{
    public static bool AuthorizeConsumption(NativeCraftingMaterialPlan materials,
        Func<NativeCraftingMaterialBinding, bool> validateQuirks,
        Func<NativeCraftingMaterialBinding, bool?> authorizeQualityConsumption)
    {
        if (materials.Status != NativeCraftingPlanStatus.Resolved) return false;
        foreach (var material in materials.Materials.Where(m => !m.Reusable && m.Product is not null))
        {
            var product = material.Product!;
            if (!NativeCraftingQuirks.ValidProduct(product) || !NativeCraftingProvenance.Valid(product))
                return false;
            var quality = product.Quirks.Count != 0 ||
                (product.ApplicableAllowanceReceiptIds ?? []).Count != 0 ||
                (product.ProductionReceipts ?? []).Any(r => r.Potency?.Essence is not null ||
                    r.GeneratedOccurrenceIds.Count != 0);
            if (!quality) continue;
            if (!NativeCraftingRecipeMaterials.WholeConsumption(materials, material) ||
                (product.Quirks.Count != 0 && !validateQuirks(material)) ||
                authorizeQualityConsumption(material) != true)
                return false;
        }
        return true;
    }
}

/// <summary>Shared Cooking product projection. Authored recipe compilation,
/// Wild Cooking outcomes, ingredient qualification, and authorization remain
/// procedure-specific. No recipe, quirk generation, or consumption is implied.</summary>
public static class NativeCookingProduction
{
    public static NativeCraftingProduct SharedProjection(NativeCraftingProduct product) =>
        product with { Properties = product.Properties.Where(p =>
            p.Value is not { } value || !NativeMealPortions.HasPortionScope(value)).ToArray() };

    public static IReadOnlyList<NativeCraftingProperty> IndividualProperties(NativeCraftingProduct product) =>
        product.Properties.Where(p => p.Value is { } value && NativeMealPortions.HasPortionScope(value)).ToArray();

    // Applicability callbacks see a shared source view as well as a shared
    // destination. The underlying I-02 planner still uses the full product
    // for exact source, quantity and occurrence conservation checks.
    private static NativeCraftingMaterialBinding SharedSource(NativeCraftingMaterialBinding source) =>
        source.Product is { } product ? source with { Product = SharedProjection(product) } : source;

    public static IReadOnlyDictionary<string, NativeCraftingProduct>? DeriveProperties(
        NativeCraftingMaterialPlan materials,
        IReadOnlyList<NativeCraftingOrdinaryPropertyDerivation> derivations,
        IReadOnlyDictionary<string, NativeCraftingProduct> outputs,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, bool?> sourceApplicable,
        Func<NativeCraftingMaterialBinding, NativeCraftingProperty, NativeCraftingProduct, bool?> derivationAuthorized,
        Func<NativeCraftingProperty, NativeCraftingProduct, bool?> destinationApplicable) =>
        NativeCraftingDestinationEligibility.DeriveOrdinaryProperties(materials, derivations, outputs,
            (source, property) => (property.Value is not { } value ||
                !NativeMealPortions.HasPortionScope(value)) && sourceApplicable(SharedSource(source), property) == true,
            (source, property, target) => derivationAuthorized(SharedSource(source), property, SharedProjection(target)),
            (property, target) => destinationApplicable(property, SharedProjection(target)));

    public static bool DerivedPropertyApplicable(NativeCraftingProduct product, string propertyId,
        Func<NativeCraftingProperty, NativeCraftingProduct, bool?> authorize)
    {
        var shared = SharedProjection(product);
        var property = shared.Properties.SingleOrDefault(p => p.PropertyId == propertyId);
        return property is not null && authorize(property, shared with {
            Properties = shared.Properties.Where(p => p.PropertyId != propertyId).ToArray()
        }) == true;
    }

    public static bool ValidFinalMeal(NativeCraftingProduct product) =>
        NativeCraftingQuirks.ValidProduct(product) && NativeCraftingProvenance.Valid(product) &&
        NativeMealPortions.PropertiesFor(product, 0) is not null;

    // A shared property is evaluated against shared metadata only. Individual
    // metadata can see only shared properties and other properties of its
    // own portion. All property values remain in the authoritative product.
    public static bool ValidateDestinations(NativeCraftingProduct product,
        Func<NativeCraftingProperty, NativeCraftingProduct, bool?> authorize)
    {
        if (!ValidFinalMeal(product)) return false;
        foreach (var property in product.Properties)
        {
            var projection = NativeMealPortions.EligibilityProjection(product, property);
            if (authorize(property, projection) != true) return false;
        }
        return true;
    }
}
