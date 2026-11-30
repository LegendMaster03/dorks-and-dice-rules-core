using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Recipe Cooking policy, separate from Manufacturing and Enchanting.
/// Potency ordinals 1–4 correspond to the existing frail through mythic
/// identities. Deific culinary balance is intentionally not defined here.</summary>
public static class NativeRecipeCookingPolicy
{
    public static IReadOnlyList<NativeCraftingOutcomeBand> GraduatedOutcomes { get; } =
        Array.AsReadOnly<NativeCraftingOutcomeBand>([
            new(long.MinValue, 0, 4), new(-12, 0, 3), new(-8, 0, 2),
            new(-4, 0, 1), new(0, 0, 0), new(5, 1, 0), new(9, 2, 0), new(13, 3, 0)]);

    private static IReadOnlyList<NativeCraftingPotencyBand> CulinaryPotency { get; } =
        Array.AsReadOnly<NativeCraftingPotencyBand>([
            new(0, 0), new(1, 0), new(2, 1), new(3, 2), new(4, 3)]);

    public static NativeCraftingPotencyResult? EvaluatePotency(NativeCraftingEssence? essence, int minimum) =>
        essence?.Potency > 4 || minimum > 4 ? null :
            NativeCraftingPotency.Evaluate(essence, minimum, CulinaryPotency);
}

/// <summary>Trusted application adapter. Decisions must be bound to the exact
/// authorized recipe, participant and occurrence, not user declarations.</summary>
public interface INativeRecipeCookingEvidence
{
    NativeCraftingRequirementDecision Evaluate(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence);
    // A recipe author cannot grant a magical item or arbitrary destination by
    // omitting magic-specific parameters. Confirm the exact ordinary meal output.
    // This temporary narrow boundary does not replace shared I-02 eligibility.
    bool? IsOrdinaryMeal(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition product);
    NativeCraftingMaterialFacts? MaterialFacts(NativeCraftingScope scope, NativeCraftingMaterialAllocation allocation);
}

/// <summary>Initial immediate ordinary-meal production slice. One shared
/// product is the batch; Quantity is the number of interchangeable portions.
/// Neither this handler nor the resulting product authorizes consumption.
/// Unsupported configuration is rejected rather than silently ignored.</summary>
public sealed class NativeRecipeCookingProcedure(INativeRecipeCookingEvidence evidence) : INativeCraftingProcedure
{
    public const string ProcedureId = "recipe-cooking";
    public const string Cooking = "competency.cooking";
    private static readonly NativeCraftingProcedureDescriptor Definition = new(
        ProcedureId, NativeCraftingSubsystem.Cooking,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
        new HashSet<string> { "competency", "knowledge", "facility" },
        new HashSet<string> { "materials", "products", "allocations", "batchId" },
        new HashSet<string> { "cook", "helper" }, new HashSet<string>(),
        new HashSet<string>(), new HashSet<string>(), [],
        RequiredParticipantRoles: new HashSet<string> { "cook" },
        MandatoryRequirements: [
            new("cooking-baseline", new("competency", Cooking, "cook", 0)),
            new("cooking-knowledge", new("knowledge", "selected-recipe", "cook"))
        ]);

    private static readonly NativeCraftingRecipeDefinitionPolicy ProductPolicy = new(Definition,
        propertyMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            ["authored-reference"] = [],
            ["material-property"] = [new("useId", JsonValueKind.String, true),
                new("propertyId", JsonValueKind.String, true)],
            ["creator-level"] = []
        });

    private static readonly IReadOnlyList<NativeCraftingParameterRule> AuthoredSchema =
        [ProductPolicy.MaterialRule("materials", true), ProductPolicy.ProductRule("products", true)];
    private static readonly IReadOnlyList<NativeCraftingParameterRule> SelectionSchema = [
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingMaterialAllocation[]>("allocations",
            JsonValueKind.Array, a => a.Length <= 128 && a.All(x => x is not null), true),
        new("batchId", JsonValueKind.String, true, Validate: v =>
            Guid.TryParseExact(v.GetString(), "D", out var id) && id != Guid.Empty)
    ];

    public NativeCraftingProcedureDescriptor Descriptor => Definition;

    private static NativeCraftingParameterResult? Authored(NativeCraftingScope scope) =>
        scope.Recipe is { ProcedureId: ProcedureId } recipe
            ? NativeCraftingRecipeParameters.Resolve(recipe.Parameters, null, AuthoredSchema) : null;

    private static NativeCraftingParameterResult Selected(NativeCraftingScope scope) =>
        NativeCraftingRecipeParameters.Resolve(scope.Configuration, null, SelectionSchema);

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        Authored(scope)?.Resolved == true && Selected(scope).Resolved
            ? NativeCraftingExecutionKind.Immediate : null;

    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];

    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence) =>
        requirement.MechanicKey is "knowledge" or "facility" && scope.Recipe is not null
            ? evidence.Evaluate(scope, requirement, participants, occurrence) : new(null);

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        static NativeCraftingStep Stop(string reason, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, reason, [], [], []);
        var authored = Authored(scope);
        var selected = Selected(scope);
        if (authored?.Resolved != true || !selected.Resolved ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                authored.Values["materials"], out var requirements) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(
                authored.Values["products"], out var products) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialAllocation[]>(
                selected.Values["allocations"], out var allocations))
            return Stop("cooking-configuration-unresolved");

        // No implicit recipe, magic, independent portion generation, or
        // intermediate production in this first slice.
        if (products is not { Length: 1 } || products[0].Kind != NativeCraftingProductKind.Final ||
            products[0].RecoverySourceId is not null || products[0].Quantity > int.MaxValue ||
            allocations!.Any(a => a.ProducerInvocationId is not null))
            return Stop("unsupported-cooking-product");
        var ordinary = evidence.IsOrdinaryMeal(scope, products[0]);
        if (ordinary != true) return Stop("ordinary-meal-destination-unverified",
            ordinary == false ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
        var cooks = scope.ParticipantsForRole("cook");
        if (cooks.Count != 1 || !cooks[0].Competencies.TryGetValue(Cooking, out var training) ||
            NativeCompetencyRankNames.ForRank(training.Ranks) is null)
            return Stop("cooking-competency-unresolved");
        var materials = NativeCraftingRecipeMaterials.Plan(scope, requirements!, allocations,
            allocation => evidence.MaterialFacts(scope, allocation));
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(materials.Issue ?? "cooking-materials-unresolved", materials.Status);
        // A magical recipe must wait for the authorized essence/quirk boundary.
        // Do not consume an essence as an ordinary ingredient as a workaround.
        if (materials.Materials.Any(m => m.Definition.DefinitionId.StartsWith("item.crafting-essence.", StringComparison.Ordinal)))
            return Stop("cooking-essence-integration-required");

        var batchId = "meal-" + selected.Values["batchId"].GetString();
        var product = ProductPolicy.BuildProduct(products[0], batchId, (property, values) =>
            property.Derivation.Key switch {
                "authored-reference" => new(property.Id, property.Definition, batchId),
                "material-property" => NativeCraftingRecipeMaterials.SelectProperty(materials,
                    values.Values["useId"].GetString()!, values.Values["propertyId"].GetString()!, property.Id),
                "creator-level" => new(property.Id, property.Definition, cooks[0].EvidenceId,
                    JsonSerializer.SerializeToElement(NativeCompetencyRankNames.CapEffectiveLevel(training.Ranks))),
                _ => null
            });
        if (product is null) return Stop("cooking-property-unresolved");
        return new(NativeCraftingPlanStatus.Resolved, "meal-produced", materials.Resources,
            [product], [], Completion: NativeCraftingCompletionKind.Invocation);
    }
}
