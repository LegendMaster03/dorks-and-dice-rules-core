using System.Collections.Frozen;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Trusted execution-policy selection for the exact source recipe. The
/// quotation corpus does not establish a universal gameplay check, duration,
/// facility or procedure. A host must independently authorize the applicable
/// policy; this record is not evidence of authorization from a client.
/// </summary>
public sealed record NativeConstructManufacturingPolicy(
    NativeCraftingReference Recipe, string ProcedureId, bool ChecklessAuthorized,
    NativeCraftingReference? RetainedCompositionProperty);

/// <summary>
/// An executable recipe definition plus its canonical Construct configuration.
/// It is neither a production receipt nor an installation authorization.
/// </summary>
public sealed record NativeConstructManufacturingDefinition(
    NativeCraftingRecipe Recipe, NativeCraftingReference Component,
    string? ConstructionVariantId, IReadOnlyDictionary<string, string> MaterialSlots);

public sealed record NativeConstructManufacturingCompilation(
    NativeConstructManufacturingDefinition? Definition, string? Issue);

/// <summary>
/// Translate a single-stage canonical Construct recipe into the existing
/// Manufacturing contract. This is an in-process trusted definition adapter,
/// not a fourth procedure or a public endpoint. The host must authorize the
/// exact configuration, recipe revision and policy before returning the
/// compiled definition from INativeCraftingAuthority.GetRecipe.
/// </summary>
public sealed class NativeConstructManufacturingRecipeCompiler(NativeCatalogSnapshot catalog)
{
    // Source path and immutable snapshot fingerprint bind native references.
    // Never turn a caller's definition ID into a current-version substitution.
    public NativeCraftingReference? ReferenceFor(string definitionId)
    {
        if (string.IsNullOrWhiteSpace(definitionId) ||
            !catalog.TryGetById(definitionId, out var entity) || entity is null)
            return null;
        var reference = new NativeCraftingReference(entity.Id,
            entity.RulesetId + ":" + entity.SourcePath, catalog.Fingerprint);
        return NativeCraftingQuirks.ValidReference(reference) ? reference : null;
    }

    public NativeConstructManufacturingCompilation Compile(string componentId,
        string? variantId, IReadOnlyDictionary<string, string>? materialSlots,
        NativeConstructManufacturingPolicy? policy)
    {
        static NativeConstructManufacturingCompilation Fail(string issue) => new(null, issue);
        if (string.IsNullOrWhiteSpace(componentId) ||
            !catalog.TryGetById(componentId, out var component) ||
            component?.Category != "construct-component" ||
            ReferenceFor(componentId) is not { } componentReference)
            return Fail("construct-production-component-unresolved");

        // Material slot identities are validated independently of any
        // quotation price or component installation state.
        var raw = component.Definition;
        if (!raw.TryGetProperty("materialSlots", out var slots) ||
            slots.ValueKind != JsonValueKind.Array ||
            slots.EnumerateArray().Any(s => s.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(s.GetString())))
            return Fail("construct-production-slots-unresolved");
        var expectedSlots = slots.EnumerateArray().Select(s => s.GetString()!).ToArray();
        var assigned = (materialSlots ?? new Dictionary<string, string>())
            .ToFrozenDictionary(StringComparer.Ordinal);
        if (expectedSlots.Distinct(StringComparer.Ordinal).Count() != expectedSlots.Length ||
            expectedSlots.Length != assigned.Count ||
            expectedSlots.Any(s => !assigned.TryGetValue(s, out var materialId) ||
                string.IsNullOrWhiteSpace(materialId) ||
                !catalog.TryGetById(materialId, out var material) ||
                material?.Category != "construct-material"))
            return Fail("construct-production-slots-unresolved");

        var issues = new List<NativeOriginContractIssue>();
        var variant = NativeConstructRecipeVariantResolver.Resolve(catalog, componentId,
            variantId, "production", (code, path, severity, message) =>
                issues.Add(new(code, path, severity, message)));
        if (variant is null || issues.Count != 0 ||
            ReferenceFor(variant.RecipeId) is not { } recipeReference ||
            !catalog.TryGetById(variant.RecipeId, out var source) || source is null)
            return Fail("construct-production-recipe-unresolved");

        if (policy is null || policy.Recipe != recipeReference)
            return Fail("construct-production-policy-unresolved");
        if (policy.ProcedureId != "manufacturing")
            return Fail("construct-production-procedure-unavailable");
        if (!policy.ChecklessAuthorized)
            return Fail("construct-production-check-policy-unresolved");

        // Explicitly reject unsupported new recipe fields, rather than
        // accidentally ignoring a newly authored execution restriction.
        var recipe = source.Definition;
        if (recipe.EnumerateObject().Any(p => p.Name is not
                ("id" or "kind" or "name" or "rulesStatus" or "producesDefinitionId" or
                 "stages" or "physicalMassAccounting" or "procedureId")) ||
            recipe.TryGetProperty("procedureId", out var procedure) &&
                (procedure.ValueKind != JsonValueKind.String || procedure.GetString() != policy.ProcedureId) ||
            !recipe.TryGetProperty("stages", out var stages) ||
            stages.ValueKind != JsonValueKind.Array || stages.GetArrayLength() != 1)
            return Fail("construct-production-stage-policy-unresolved");

        var authoredStage = stages[0];
        if (authoredStage.ValueKind != JsonValueKind.Object ||
            authoredStage.EnumerateObject().Any(p => p.Name is not
                ("stepId" or "competencyId" or "minimumRanks" or "dependencies" or "inputs" or "outputs")))
            return Fail("construct-production-stage-policy-unresolved");

        var method = new NativeOriginContractValidator(catalog).FindMethod(
            new("rule.creature-origination", "construct-assembly"));
        if (method is null) return Fail("construct-production-source-unresolved");

        // Reuse the canonical quote's already validated stage presentation
        // (including the existing dependency planner). Quotation prices are
        // immaterial to actual production, and no allowance is consulted.
        var quote = NativeCraftingResourceQuoter.Evaluate(catalog, method.AuthoredDefinition,
            [new(componentId, assigned, variantId)]);
        if (quote.Issues.Any(i => i.Code is not
                ("crafting-quote-prices-unresolved" or "crafting-quote-price-invalid" or
                 "crafting-quote-resource-unknown" or "crafting-quote-resource-price-unresolved" or
                 "crafting-quote-price-overflow")) ||
            quote.Presentation?.Recipes is not { Count: 1 } views ||
            views[0].RecipeId != variant.RecipeId ||
            views[0].Stages is not { Count: 1 } quotedStages)
            return Fail("construct-production-recipe-structure-unresolved");

        var stage = quotedStages[0];
        if (stage.Dependencies.Count != 0 || stage.Outputs.Count != 0)
            return Fail("construct-production-stage-policy-unresolved");

        var materials = new List<NativeCraftingMaterialRequirement>();
        for (var i = 0; i < stage.Inputs.Count; i++)
        {
            var input = stage.Inputs[i];
            if (ReferenceFor(input.MaterialId) is not { } materialReference)
                return Fail("construct-production-material-unresolved");
            materials.Add(new("material-" + i, input.Amount,
                new(Definitions: [materialReference]),
                input.RetainedInProduct ? input.Amount : 0));
        }
        var retained = materials.Where(m => m.RetainedQuantity > 0).Select(m => m.Id).ToArray();
        NativeCraftingRecipePropertyDefinition[] properties = [];
        if (retained.Length > 0)
        {
            if (policy.RetainedCompositionProperty is not { } composition ||
                !NativeCraftingQuirks.ValidReference(composition))
                return Fail("construct-production-composition-policy-unresolved");
            properties = [new("construct-retained-composition", composition,
                new("retained-composition", new Dictionary<string, JsonElement> {
                    ["requirements"] = NativeCraftingRecipeDefinitionCodec.Encode(retained)
                }))];
        }

        var result = new NativeCraftingRecipe(recipeReference, "manufacturing",
            [new("construct-stage-competency", new("competency", stage.CompetencyId,
                "crafter", stage.MinimumRanks))],
            new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(materials.ToArray()),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("component", componentReference, 1, NativeCraftingProductKind.Final, properties)
                })
            });
        return new(new(result, componentReference, variantId, assigned), null);
    }
}
