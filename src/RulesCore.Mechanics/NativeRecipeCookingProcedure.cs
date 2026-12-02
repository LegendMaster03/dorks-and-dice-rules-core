using System.Text.Json;
using RulesCore.Content;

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

public sealed record NativeRecipeCookingMagic(string Rarity, string EssenceRequirementId, int MinimumPotency);
public sealed record NativeRecipeCookingRoll(NativeRollMode Mode, int First,
    int? Second = null, int AdditionalModifier = 0);
public sealed record NativeRecipeCookingQuirkConfiguration(NativeCraftingQuirkPolicy Policy,
    IReadOnlyList<NativeCraftingQuirkRule> Rules,
    IReadOnlySet<NativeCraftingReference>? Eligible = null,
    IReadOnlySet<NativeCraftingReference>? Excluded = null,
    IReadOnlyDictionary<string, bool>? Conditions = null);

public static class NativeRecipeCookingChecks
{
    public static bool ValidAbility(string? ability) => NativeCraftingCheckArithmetic.ValidAbility(ability);

    public static int? Total(NativeCatalogSnapshot catalog, NativeCraftingParticipant participant,
        string ability, NativeRecipeCookingRoll roll) =>
        NativeCraftingCheckArithmetic.Competency(catalog, participant, NativeRecipeCookingProcedure.Cooking,
            ability, roll.Mode, roll.First, roll.Second, roll.AdditionalModifier)?.Total;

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
    bool? IsMagicalMeal(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition product,
        NativeCraftingItemRarity rarity) => null;
    NativeRecipeCookingQuirkConfiguration? Quirks(NativeCraftingScope scope, string pool) => null;
    bool? MealPropertyApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
        NativeCraftingProperty property, NativeCraftingRecipeProductDefinition destination) => null;
    // Independent applicability of the derived attribute on the actual output
    // projection, excluding the incoming property itself.
    bool? MealDerivedPropertyApplicable(NativeCraftingScope scope, NativeCraftingProperty property,
        NativeCraftingProduct destination) => null;
    bool? MealMetadataApplicable(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition destination,
        NativeCraftingProperty property) => null;
    bool? MaterialPropertyApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
        NativeCraftingProperty property, NativeCraftingQuirkOccurrence? quirk) => null;
    bool ValidateMaterialQuirks(NativeCraftingScope scope, NativeCraftingMaterialBinding source) => false;
    // Independent exact recipe/checkpoint/source disposition. Ingredient
    // qualification does not imply permission to extinguish quality.
    bool? AuthorizeQualityConsumption(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
        string checkpoint) => null;
    bool? IsPreparationProduct(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition product) => null;
    NativeCraftingMaterialFacts? MaterialFacts(NativeCraftingScope scope, NativeCraftingMaterialAllocation allocation);

    // Optional trusted feature extension, selected before preparation and
    // independently bound to the exact qualified cook, recipe and holding.
    // For staged recipes the host must retain that selection across stages.
    NativeBardCulinaryRecipeExtension? CulinaryExploration(NativeCraftingScope scope) => null;
}

/// <summary>Ordinary and magical meal production. One shared
/// product is the batch; Quantity is the number of interchangeable portions.
/// Neither this handler nor the resulting product authorizes consumption.
/// Unsupported configuration is rejected rather than silently ignored.</summary>
public sealed partial class NativeRecipeCookingProcedure(INativeRecipeCookingEvidence evidence) : INativeCraftingProcedure
{
    private readonly INativeRecipeCookingEvidence _evidence = evidence;
    public const string ProcedureId = "recipe-cooking";
    public const string Cooking = "competency.cooking";
    private static readonly NativeCraftingProcedureDescriptor Definition = new(
        ProcedureId, NativeCraftingSubsystem.Cooking,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
        new HashSet<string> { "competency", "knowledge", "facility" },
        new HashSet<string> { "materials", "products", "checks", "magic", "quirkPool", "stages", "abandonPolicy", "outcomeBands", "allocations", "batchId", "stageOperation" },
        new HashSet<string> { "cook", "helper", "preparer" }, new HashSet<string> { "cooking-roll", "quirk-selection", "quirk-secondary", "stage-window", "stage-attendance" },
        new HashSet<string>(), new HashSet<string>(), [new(null, "working"), new("working", "working"), new("working", "closed")],
        RequiredParticipantRoles: new HashSet<string> { "cook" },
        MandatoryRequirements: [
            new("cooking-baseline", new("competency", Cooking, "cook", 0)),
            new("cooking-knowledge", new("knowledge", "selected-recipe", "cook"))
        ], ContributionKeys: new HashSet<string> { "prepare", "check" },
        SupportedRequirementPhases: new[] { "competency", "knowledge", "facility" }
            .ToDictionary(k => k, _ => (IReadOnlySet<NativeCraftingRequirementPhase>)new HashSet<NativeCraftingRequirementPhase> {
                NativeCraftingRequirementPhase.Execution, NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion }),
        CompletionLifecycleStates: new HashSet<string> { "closed" });

    private static readonly IReadOnlyList<NativeCraftingParameterRule> CheckSchema = [
        new("dc", JsonValueKind.Number, true, Validate: v => v.TryGetInt32(out var dc) && dc is >= 1 and <= 1000),
        new("ability", JsonValueKind.String, DefaultValue: JsonSerializer.SerializeToElement("constitution"),
            Validate: v => NativeRecipeCookingChecks.ValidAbility(v.GetString()))
    ];
    private static readonly NativeCraftingRecipeDefinitionPolicy ProductPolicy = new(Definition,
        checkMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            ["cooking-outcome"] = CheckSchema, ["cooking-gate"] = CheckSchema
        },
        failureMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            ["retain-inputs"] = [], ["consume-inputs"] = []
        },
        retryMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            ["bounded-retry"] = [new("maximumAttempts", JsonValueKind.Number, true,
                Validate: v => v.TryGetInt32(out var count) && count is >= 1 and <= 32)]
        },
        propertyMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            ["authored-reference"] = [],
            ["authored-value"] = [new("value", JsonValueKind.Object, true, Validate: v => v.EnumerateObject().Any())],
            ["portion-value"] = [new("index", JsonValueKind.Number, true, Validate: v => v.TryGetInt32(out var index) && index >= 0),
                new("value", JsonValueKind.Object, true, Validate: v => v.EnumerateObject().Any())],
            ["material-property"] = [new("useId", JsonValueKind.String, true),
                new("propertyId", JsonValueKind.String, true)],
            ["creator-level"] = []
        });

    private static readonly IReadOnlyList<NativeCraftingParameterRule> AuthoredSchema =
        [
            ProductPolicy.MaterialRule("materials", true), ProductPolicy.ProductRule("products", true),
            ProductPolicy.StageRule("stages", defaultValue: NativeCraftingRecipeDefinitionCodec.Encode(Array.Empty<NativeCraftingRecipeStageDefinition>())),
            ProductPolicy.CheckRule("checks", defaultValue: NativeCraftingRecipeDefinitionCodec.Encode(
                Array.Empty<NativeCraftingRecipeCheckDefinition>())),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeRecipeCookingMagic>("magic", JsonValueKind.Object,
                m => NativeCraftingQualification.TryParseRarity(m.Rarity, out _) &&
                    NativeCraftingQuirks.Id(m.EssenceRequirementId) && m.MinimumPotency is >= 1 and <= 4),
            new("quirkPool", JsonValueKind.String, Validate: v => NativeCraftingQuirks.Id(v.GetString())),
            new("abandonPolicy", JsonValueKind.String, Validate: v => v.GetString() is "discard-intermediates" or "preserve-intermediates"),
            NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingOutcomeBand[]>("outcomeBands", JsonValueKind.Array,
                bands => NativeCraftingOutcomes.Resolve(0, 0, bands) is not null && bands.All(b => !b.Catastrophic))
        ];
    private static readonly IReadOnlyList<NativeCraftingParameterRule> SelectionSchema = [
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingMaterialAllocation[]>("allocations",
            JsonValueKind.Array, a => a.Length <= 128 && a.All(x => x is not null), true),
        new("batchId", JsonValueKind.String, true, Validate: v =>
            Guid.TryParseExact(v.GetString(), "D", out var id) && id != Guid.Empty),
        NativeCraftingRecipeDefinitionCodec.Typed<NativeRecipeCookingStageOperation>("stageOperation", JsonValueKind.Object, ValidOperation)
    ];

    public NativeCraftingProcedureDescriptor Descriptor => Definition;

    private static NativeCraftingParameterResult? Authored(NativeCraftingScope scope) =>
        scope.Recipe is { ProcedureId: ProcedureId } recipe
            ? NativeCraftingRecipeParameters.Resolve(recipe.Parameters, null, AuthoredSchema) : null;

    private static NativeCraftingParameterResult Selected(NativeCraftingScope scope) =>
        NativeCraftingRecipeParameters.Resolve(scope.Configuration, null, SelectionSchema);

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope)
    {
        var authored = Authored(scope);
        var selected = Selected(scope);
        if (authored?.Resolved != true || !selected.Resolved || ReadStages(authored) is not { } stages)
            return null;
        return stages.Length == 0
            ? selected.Values.ContainsKey("stageOperation") ? null : NativeCraftingExecutionKind.Immediate
            : selected.Values.ContainsKey("stageOperation") && scope.Invocation.Id == "root"
                ? NativeCraftingExecutionKind.Persistent : null;
    }

    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope)
    {
        var authored = Authored(scope);
        if (authored?.Resolved != true || ReadStages(authored) is not { } stages) return null;
        if (stages.Length == 0)
            return Checkpoints(scope, "immediate", null, false, NativeCraftingCompletionKind.Invocation);
        var operation = ReadOperation(scope, stages);
        if (operation is null) return null;
        var work = Work(scope, operation, true);
        if (work.Status == NativeCraftingPlanStatus.Unresolved) return null;
        var checks = work.Met && operation.Stage is not null ? StageChecks(scope, operation, true) : new CheckResult(null, null);
        if (checks.Failure?.Status == NativeCraftingPlanStatus.Unresolved) return null;
        var completed = work.Met && checks.Failure is null;
        var boundary = operation.Operation.StageId is null ? NativeCraftingCompletionKind.Activity :
            completed ? NativeCraftingCompletionKind.Stage : NativeCraftingCompletionKind.Operation;
        return Checkpoints(scope, operation.Operation.PeriodId, operation.Operation.StageId, completed, boundary);
    }

    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence) =>
        requirement.MechanicKey is "knowledge" or "facility" && scope.Recipe is not null
            ? _evidence.Evaluate(scope, requirement, participants, occurrence) : new(null);

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        var authored = Authored(scope);
        if (authored?.Resolved != true || ReadStages(authored) is not { } stages)
            return new(NativeCraftingPlanStatus.Unresolved, "cooking-stages-unresolved", [], [], []);
        if (stages.Length != 0) return ResolveStage(scope, stages);
        var gate = EvaluateCheckpoints(scope, Checkpoints(scope, "immediate", null, false, NativeCraftingCompletionKind.Invocation));
        return gate ?? ResolveProduction(scope, null);
    }

    private NativeCraftingStep ResolveProduction(NativeCraftingScope scope, NativeCraftingOutcome? savedOutcome)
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
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(
                authored.Values["checks"], out var checks) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialAllocation[]>(
                selected.Values["allocations"], out var allocations))
            return Stop("cooking-configuration-unresolved");

        // No implicit recipe, independent portion generation, or intermediate
        // production in this immediate slice.
        if (products is not { Length: 1 } || products[0].Kind != NativeCraftingProductKind.Final ||
            products[0].RecoverySourceId is not null || products[0].Quantity > int.MaxValue ||
            (scope.Context.ActivityId is null && allocations!.Any(a => a.ProducerInvocationId is not null)))
            return Stop("unsupported-cooking-product");

        var qualification = QualifyMeal(scope, authored, products[0], out var magic);
        if (qualification is not null) return qualification;
        var extension = _evidence.CulinaryExploration(scope);
        if (extension is not null)
        {
            var cooks = scope.ParticipantsForRole("cook");
            if (cooks.Count != 1 || !NativeBardCulinaryExploration.Valid(extension,
                cooks[0].CharacterId, scope.Recipe!.Reference, scope.Catalog.Fingerprint) ||
                requirements!.Any(r => r.Id == extension.Requirement.Id) ||
                allocations!.Any(a => a.UseId == extension.Allocation.UseId))
                return Stop("culinary-exploration-unresolved");
            requirements = [.. requirements!, extension.Requirement];
            allocations = [.. allocations!, extension.Allocation];
        }
        var materials = NativeCraftingRecipeMaterials.Plan(scope, requirements!, allocations,
            allocation => _evidence.MaterialFacts(scope, allocation),
            binding => _evidence.ValidateMaterialQuirks(scope, binding),
            (binding, property, quirk) => _evidence.MaterialPropertyApplicable(scope, binding, property, quirk));
        if (materials.Status != NativeCraftingPlanStatus.Resolved)
            return Stop(materials.Issue ?? "cooking-materials-unresolved", materials.Status);
        if (!QualityConsumptionAuthorized(scope, materials, "production"))
            return Stop("cooking-quality-material-disposition-unresolved");
        var essenceBindings = materials.Materials.Where(m => m.Definition.DefinitionId
            .StartsWith("item.crafting-essence.", StringComparison.Ordinal)).ToArray();
        NativeCraftingEssence? essence = null;
        if (magic is null)
        {
            if (essenceBindings.Length != 0) return Stop("ordinary-meal-essence-not-authorized");
        }
        else
        {
            if (essenceBindings is not { Length: 1 } || essenceBindings[0].Reusable ||
                essenceBindings[0].Allocation.RequirementId != magic.EssenceRequirementId ||
                essenceBindings[0].Allocation.RetainedQuantity != 0 ||
                essenceBindings[0].Allocation.ProducerInvocationId is not null)
                return Stop("exact-cooking-essence-required");
            var binding = essenceBindings[0];
            var requirement = requirements!.Single(r => r.Id == magic.EssenceRequirementId);
            var selector = binding.Allocation.OptionId == "default" ? requirement.Default :
                requirement.Alternatives![binding.Allocation.OptionId];
            if (selector.Definitions?.Contains(binding.Definition) != true)
                return Stop("exact-cooking-essence-definition-required");
            // Material planning already binds the exact authorized reference
            // and quantity. Native catalog identity validates the grade.
            var grade = NativeCraftingEssenceIdentity.NativePotency(scope.Catalog, binding.Definition);
            if (grade is null) return Stop("cooking-essence-grade-unresolved");
            essence = new(binding.Definition, binding.Allocation.MaterialId, grade.Value);
        }
        var potency = NativeRecipeCookingPolicy.EvaluatePotency(essence, magic?.MinimumPotency ?? 0);
        if (potency is null) return Stop("cooking-potency-unresolved");
        if (!potency.Eligible) return Stop("cooking-essence-below-minimum", NativeCraftingPlanStatus.Ineligible);

        if (checks!.Any(c => c.InputKey != "cooking-roll") ||
            (savedOutcome is not null && checks.Any(c => c.Mechanic.Key == "cooking-outcome")) ||
            (savedOutcome is null && checks.Count(c => c.Mechanic.Key == "cooking-outcome") > 1))
            return Stop("cooking-check-boundary-unresolved");
        var outcome = savedOutcome ?? NativeCraftingOutcomes.Checkless();
        foreach (var check in checks)
        {
            var result = ResolveCheck(scope, check, "production", 0);
            if (result.Failure is not null) return result.Failure;
            if (result.Outcome is not null) outcome = result.Outcome;
        }

        var batchId = "meal-" + selected.Values["batchId"].GetString();
        var projected = BuildCookingProducts(scope, materials, products, _ => batchId);
        if (projected is null) return Stop("cooking-property-unresolved");
        var product = projected[products[0].Id];
        // Validate the additional ordinary property against the original
        // product before resolving quirks. It cannot qualify its own boon
        // or alter the ordinary recipe's generated allowance.
        NativeCraftingProduct? extended = null;
        if (extension is not null)
        {
            var source = materials.Materials.SingleOrDefault(m => m.Allocation.UseId == extension.Allocation.UseId);
            if (source is null || source.Definition != extension.Ingredient ||
                source.Definition.DefinitionId.StartsWith("item.crafting-essence.", StringComparison.Ordinal))
                return Stop("culinary-exploration-ingredient-unresolved");
            var derived = NativeCookingProduction.DeriveProperties(materials,
                [new(extension.Allocation.UseId, extension.SourcePropertyId, products[0].Id,
                    extension.DestinationPropertyId, extension.PropertyDefinition)], projected,
                (binding, property) => _evidence.MaterialPropertyApplicable(scope, binding, property, null),
                (binding, property, target) => _evidence.MealPropertyApplicable(scope, binding, property, products[0]),
                (property, target) => _evidence.MealDerivedPropertyApplicable(scope, property, target));
            if (derived is null) return Stop("culinary-exploration-property-unresolved");
            extended = derived[products[0].Id];
        }
        NativeRecipeCookingQuirkConfiguration configuration;
        if (authored.Values.TryGetValue("quirkPool", out var poolValue))
        {
            var pool = poolValue.GetString()!;
            var authorized = _evidence.Quirks(scope, pool);
            if (authorized is null || authorized.Policy.Pool != pool)
                return Stop("cooking-quirk-policy-unresolved");
            configuration = authorized;
        }
        else
        {
            if (outcome.Margin is not null) return Stop("cooking-quirk-pool-required");
            // Checkless production needs a durable receipt even though no
            // selection is possible. The culinary allowance is independent
            // of Enchanting; no invented pool contents or roll are required.
            configuration = new(new("cooking.checkless.provisional-v1", ProcedureId,
                "checkless", potency.TotalBoonAllowance, potency.TotalBoonAllowance), []);
        }
        // The shared quirk resolver determines batch-wide quirks. An individual
        // portion's metadata is neither a shared ingredient property nor a
        // qualification for a batch-wide boon. Attach it once at publication.
        var individual = NativeCookingProduction.IndividualProperties(product);
        var shared = NativeCookingProduction.SharedProjection(product);
        var resolved = NativeCraftingQuirks.Resolve(scope, shared, outcome,
            configuration.Policy with { RequiresPotencyEvidence = true }, configuration.Rules,
            batchId, "quirk-selection", "quirk-secondary", configuration.Eligible,
            configuration.Excluded, configuration.Conditions, potency: potency,
            establishAllowance: magic is not null);
        if (resolved.Status != NativeCraftingPlanStatus.Resolved || resolved.Product is null)
            return new(resolved.Status == NativeCraftingPlanStatus.Resolved
                ? NativeCraftingPlanStatus.Unresolved : resolved.Status, resolved.Reason,
                [], [], resolved.RequiredInputs);
        // Derived batch properties must remain eligible after generated quirks.
        // Keep individual portion metadata and the evaluated property itself
        // out of the eligibility projection.
        foreach (var definition in (products[0].Properties ?? [])
            .Where(p => p.Derivation.Key == "material-property"))
        {
            if (!NativeCookingProduction.DerivedPropertyApplicable(resolved.Product, definition.Id,
                (property, destination) => _evidence.MealDerivedPropertyApplicable(scope, property, destination)))
                return Stop("cooking-final-derived-property-unresolved");
        }
        product = resolved.Product with { Properties = [.. resolved.Product.Properties, .. individual] };
        if (extension is not null && extended is not null &&
            NativeBardCulinaryExploration.Successful(outcome))
        {
            var property = extended.Properties.Single(p => p.PropertyId == extension.DestinationPropertyId);
            var candidate = product with { Properties = [.. product.Properties, property] };
            // A failed bonus does not undo the ordinary outcome or ingredient
            // consumption. Post-quirk applicability remains authoritative.
            if (NativeCookingProduction.ValidFinalMeal(candidate) &&
                !product.Properties.Concat(product.Quirks.SelectMany(q => q.Properties))
                    .Any(p => p.SourceOccurrenceId == property.SourceOccurrenceId && p.Definition == property.Definition) &&
                NativeCookingProduction.DerivedPropertyApplicable(candidate, property.PropertyId,
                    (p, destination) => _evidence.MealDerivedPropertyApplicable(scope, p, destination)))
                product = candidate;
        }
        if (!NativeCookingProduction.ValidFinalMeal(product))
            return Stop("cooking-batch-projection-unresolved");
        return new(NativeCraftingPlanStatus.Resolved, "meal-produced", materials.Resources,
            [product], [], IntermediateUses: materials.IntermediateUses, Completion: NativeCraftingCompletionKind.Invocation);
    }

    private bool QualityConsumptionAuthorized(NativeCraftingScope scope,
        NativeCraftingMaterialPlan materials, string checkpoint) =>
        NativeCraftingMaterialDisposition.AuthorizeConsumption(materials,
            material => _evidence.ValidateMaterialQuirks(scope, material),
            material => _evidence.AuthorizeQualityConsumption(scope, material, checkpoint));

    private NativeCraftingStep? QualifyMeal(NativeCraftingScope scope,
        NativeCraftingParameterResult authored, NativeCraftingRecipeProductDefinition product,
        out NativeRecipeCookingMagic? magic)
    {
        magic = null;
        if (product.Kind != NativeCraftingProductKind.Final ||
            product.RecoverySourceId is not null || product.Quantity > int.MaxValue)
            return Stop("unsupported-cooking-product");
        var cooks = scope.ParticipantsForRole("cook");
        if (cooks.Count != 1 || !cooks[0].Competencies.TryGetValue(Cooking, out var training) ||
            NativeCompetencyRankNames.ForRank(training.Ranks) is null)
            return Stop("cooking-competency-unresolved");
        if (authored.Values.TryGetValue("magic", out var magicValue) &&
            !NativeCraftingRecipeDefinitionCodec.TryRead(magicValue, out magic))
            return Stop("invalid-cooking-magic");
        if (magic is null)
        {
            var ordinary = _evidence.IsOrdinaryMeal(scope, product);
            if (ordinary != true) return Stop("ordinary-meal-destination-unverified",
                ordinary == false ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
        }
        else
        {
            if (!NativeCraftingQualification.TryParseRarity(magic.Rarity, out var rarity))
                return Stop("unknown-meal-rarity");
            var destination = _evidence.IsMagicalMeal(scope, product, rarity);
            if (destination != true) return Stop("magical-meal-destination-unverified",
                destination == false ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
            var gate = NativeCraftingQualification.Evaluate(new(magic.Rarity, training.Ranks, true, true));
            if (gate.Eligible != true) return Stop("cooking-rarity-qualification",
                gate.Eligible == false ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved);
        }
        return null;
    }

    private IReadOnlyDictionary<string, NativeCraftingProduct>? BuildCookingProducts(NativeCraftingScope scope,
        NativeCraftingMaterialPlan materials, IReadOnlyList<NativeCraftingRecipeProductDefinition> destinations,
        Func<string, string> occurrence)
    {
        var cooks = scope.ParticipantsForRole("cook");
        if (cooks.Count != 1 || !cooks[0].Competencies.TryGetValue(Cooking, out var training) ||
            NativeCompetencyRankNames.ForRank(training.Ranks) is null ||
            !ProductPolicy.ValidateProducts(destinations)) return null;
        var outputs = new Dictionary<string, NativeCraftingProduct>(StringComparer.Ordinal);
        var authoredByProduct = new Dictionary<string, NativeCraftingRecipeProductDefinition>(StringComparer.Ordinal);
        var derivations = new List<NativeCraftingOrdinaryPropertyDerivation>();
        foreach (var destination in destinations)
        {
            var id = occurrence(destination.Id);
            var baseProduct = ProductPolicy.BuildProduct(destination with {
                Properties = (destination.Properties ?? []).Where(p => p.Derivation.Key != "material-property").ToArray()
            }, id, (property, values) => property.Derivation.Key switch {
                "authored-reference" => new(property.Id, property.Definition, id),
                "authored-value" => AuthorizedMetadata(scope, destination, property, values, id),
                "portion-value" => AuthorizedPortionMetadata(scope, destination, property, values, id),
                "creator-level" => new(property.Id, property.Definition, cooks[0].EvidenceId,
                    JsonSerializer.SerializeToElement(NativeCompetencyRankNames.CapEffectiveLevel(training.Ranks))),
                _ => null
            });
            if (baseProduct is null || !outputs.TryAdd(destination.Id, baseProduct) ||
                !authoredByProduct.TryAdd(id, destination)) return null;
            foreach (var property in (destination.Properties ?? []).Where(p => p.Derivation.Key == "material-property"))
            {
                // The complete authored definition has already been checked
                // by the shared Recipe definition policy.
                var values = property.Derivation.Parameters!;
                derivations.Add(new(values["useId"].GetString()!, values["propertyId"].GetString()!,
                    destination.Id, property.Id, property.Definition));
            }
        }
        return NativeCookingProduction.DeriveProperties(materials, derivations, outputs,
            (source, property) => _evidence.MaterialPropertyApplicable(scope, source, property, null),
            (source, property, target) => _evidence.MealPropertyApplicable(scope, source, property,
                authoredByProduct[target.ProductId]),
            (property, target) => _evidence.MealDerivedPropertyApplicable(scope, property, target));
    }

    private NativeCraftingProperty? AuthorizedPortionMetadata(NativeCraftingScope scope,
        NativeCraftingRecipeProductDefinition destination, NativeCraftingRecipePropertyDefinition authored,
        NativeCraftingParameterResult parameters, string occurrence)
    {
        var index = parameters.Values["index"].GetInt32();
        if (destination.Kind != NativeCraftingProductKind.Final || index >= destination.Quantity ||
            NativeMealPortions.HasPortionScope(parameters.Values["value"])) return null;
        var value = NativeMealPortions.EncodeIndividual(index, parameters.Values["value"]);
        var property = new NativeCraftingProperty(authored.Id, authored.Definition, occurrence, value);
        return _evidence.MealMetadataApplicable(scope, destination, property) == true ? property : null;
    }

    private NativeCraftingProperty? AuthorizedMetadata(NativeCraftingScope scope,
        NativeCraftingRecipeProductDefinition destination, NativeCraftingRecipePropertyDefinition authored,
        NativeCraftingParameterResult parameters, string occurrence)
    {
        if (NativeMealPortions.HasPortionScope(parameters.Values["value"])) return null;
        var property = new NativeCraftingProperty(authored.Id, authored.Definition, occurrence,
            parameters.Values["value"].Clone());
        return _evidence.MealMetadataApplicable(scope, destination, property) == true ? property : null;
    }

}
