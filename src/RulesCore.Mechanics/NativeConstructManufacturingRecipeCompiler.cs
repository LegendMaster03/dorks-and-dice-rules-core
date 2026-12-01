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
    NativeCraftingReference? RetainedCompositionProperty, bool InstantStagesAuthorized = false,
    IReadOnlyList<NativeCraftingRequirement>? AdditionalQualifications = null);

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
/// Translate a canonical Construct recipe into the existing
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
            component?.Category is not ("construct-component" or "construct-design" or "construct-enhancement" or "construct-power-source") ||
            ReferenceFor(componentId) is not { } componentReference)
            return Fail("construct-production-component-unresolved");

        // Material slot identities are validated independently of any
        // quotation price or component installation state.
        var raw = component.Definition;
        var expectedSlots = Array.Empty<string>();
        if (raw.TryGetProperty("materialSlots", out var slots))
        {
            if (slots.ValueKind != JsonValueKind.Array ||
                slots.EnumerateArray().Any(s => s.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(s.GetString())))
                return Fail("construct-production-slots-unresolved");
            expectedSlots = slots.EnumerateArray().Select(s => s.GetString()!).ToArray();
        }
        else if (component.Category == "construct-component")
            return Fail("construct-production-slots-unresolved");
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
            stages.ValueKind != JsonValueKind.Array || stages.GetArrayLength() is < 1 or > 2 ||
            stages.GetArrayLength() > 1 && !policy.InstantStagesAuthorized)
            return Fail("construct-production-stage-policy-unresolved");

        if (stages.EnumerateArray().Any(authoredStage => authoredStage.ValueKind != JsonValueKind.Object ||
            authoredStage.EnumerateObject().Any(p => p.Name is not
                ("stepId" or "competencyId" or "minimumRanks" or "dependencies" or "inputs" or "outputs"))))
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
            views[0].Stages is not { Count: >= 1 and <= 2 } quotedStages)
            return Fail("construct-production-recipe-structure-unresolved");

        var staged = quotedStages.Count == 2;
        // Current catalog has one two-stage, linear recipe. Support only an
        // exact fully consumed intermediate with no retained early material.
        // More complex stage topologies need their own approved disposition.
        var first = quotedStages[0];
        var last = quotedStages[^1];
        NativeCraftingReference? intermediate = null;
        if (first.Dependencies.Count != 0 || last.Outputs.Count != 0)
            return Fail("construct-production-stage-policy-unresolved");
        if (staged)
        {
            if (first.Outputs.Count != 1 || first.Inputs.Any(x => x.RetainedInProduct) ||
                last.Dependencies.Count != 1 || last.Dependencies[0] != first.StepId ||
                first.Inputs.Any(x => x.MaterialId == first.Outputs[0].MaterialId) ||
                last.Inputs.Count(x => x.MaterialId == first.Outputs[0].MaterialId &&
                    x.Amount == first.Outputs[0].Amount && !x.RetainedInProduct) != 1 ||
                ReferenceFor(first.Outputs[0].MaterialId) is not { } reference)
                return Fail("construct-production-intermediate-unresolved");
            intermediate = reference;
        }

        var requirements = new List<NativeCraftingRequirement>();
        var compiledStages = new List<NativeCraftingRecipeStageDefinition>();
        for (var stageIndex = 0; stageIndex < quotedStages.Count; stageIndex++)
        {
            var stage = quotedStages[stageIndex];
            var materials = new List<NativeCraftingMaterialRequirement>();
            for (var n = 0; n < stage.Inputs.Count; n++)
            {
                var input = stage.Inputs[n];
                if (ReferenceFor(input.MaterialId) is not { } materialReference)
                    return Fail("construct-production-material-unresolved");
                var fromIntermediate = staged && stageIndex == 1 && materialReference == intermediate;
                materials.Add(new("material-" + n, input.Amount,
                    new(Definitions: [materialReference],
                        ProvenanceIds: fromIntermediate ? [NativeConstructManufacturingExecutor.IntermediateProvenance] : null),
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
            NativeCraftingRecipeProductDefinition[] products = staged && stageIndex == 0
                ? [new("intermediate", intermediate!, stage.Outputs[0].Amount, NativeCraftingProductKind.Intermediate)]
                : [new("component", componentReference, 1, NativeCraftingProductKind.Final, properties)];
            requirements.Add(new(staged ? stage.StepId + "-competency" : "construct-stage-competency",
                new("competency", stage.CompetencyId, "crafter", stage.MinimumRanks,
                    Quantifier: NativeCraftingParticipantQuantifier.All),
                Phase: staged ? NativeCraftingRequirementPhase.Execution : NativeCraftingRequirementPhase.Initiation,
                PhaseKey: staged ? stage.StepId : null));
            compiledStages.Add(new(stage.StepId, stage.Dependencies, Materials: materials.ToArray(), Products: products));
        }
        var parameters = staged
            ? new Dictionary<string, JsonElement> {
                ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(compiledStages.ToArray())
            }
            : new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(compiledStages[0].Materials!),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(compiledStages[0].Products!)
            };
        // Recipe-specific tool, facility, or equipment restrictions may be
        // supplied by the independently authorized policy. Use the existing
        // Manufacturing qualification/evidence contract; no default gates.
        foreach (var gate in policy.AdditionalQualifications ?? [])
        {
            if (gate is null || gate.Default is null || gate.Default.MechanicKey is not ("tool" or "equipment" or "facility" or "verified-fact") ||
                gate.Alternatives is { Count: > 0 } || gate.ContextualSubstitutions is { Count: > 0 } ||
                gate.Phase != (staged ? NativeCraftingRequirementPhase.Execution : NativeCraftingRequirementPhase.Initiation) ||
                (staged ? !quotedStages.Any(x => x.StepId == gate.PhaseKey) : gate.PhaseKey is not null) ||
                requirements.Any(x => x.Id == gate.Id))
                return Fail("construct-production-qualification-policy-unresolved");
            requirements.Add(gate);
        }
        var result = new NativeCraftingRecipe(recipeReference, "manufacturing", requirements.ToArray(), parameters);
        return new(new(result, componentReference, variantId, assigned), null);
    }
}
