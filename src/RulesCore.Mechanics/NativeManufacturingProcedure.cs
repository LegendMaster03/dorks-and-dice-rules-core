using System.Security.Cryptography;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>
/// Native Manufacturing procedure, initial immediate-production increment.
/// Only explicitly authored, checkless material-to-product recipes are supported.
/// No inventory, activity or event persistence is performed here.
/// </summary>
public sealed class NativeManufacturingProcedure : INativeCraftingProcedure
{
    public const string SelectionKey = "manufacturing-materials";
    private static IReadOnlySet<string> Keys(params string[] keys) =>
        new HashSet<string>(keys, StringComparer.Ordinal);

    public NativeCraftingProcedureDescriptor Descriptor { get; } = new(
        "manufacturing", NativeCraftingSubsystem.Manufacturing,
        new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
        Keys("competency", "skill-proficiency"),
        Keys("materials", "products"),
        Keys("crafter"), Keys(SelectionKey), Keys("competency"), Keys(), [],
        RequiredParticipantRoles: Keys("crafter"),
        ContributionKeys: Keys("production"),
        InheritableParticipantRoles: Keys("crafter"));

    private NativeCraftingRecipeDefinitionPolicy Policy => new(Descriptor);

    private (NativeCraftingMaterialRequirement[] Materials, NativeCraftingRecipeProductDefinition[] Products)?
        Definition(NativeCraftingScope scope)
    {
        if (scope.Recipe is not { Kind: NativeCraftingDefinitionKind.Recipe } recipe ||
            recipe.ProcedureId != Descriptor.Id ||
            scope.Requirements.Any(r => r.Phase != NativeCraftingRequirementPhase.Initiation))
            return null;

        var policy = Policy;
        var resolved = NativeCraftingRecipeParameters.Resolve(scope,
            [policy.MaterialRule("materials", required: true), policy.ProductRule("products", required: true)]);
        if (!resolved.Resolved ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                resolved.Values["materials"], out var materials) || materials is null ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(
                resolved.Values["products"], out var products) || products is not { Length: > 0 })
            return null;

        // Do not silently drop authored mechanics. Intermediate stock is
        // available to a composing parent; an immediate root cannot leave it.
        if (products.Any(p => p.Kind == NativeCraftingProductKind.Recovery ||
                p.RecoverySourceId is not null || p.Properties is { Count: > 0 }))
            return null;
        // Until exact composition/property resolution is enabled, retained
        // composition must not be accepted and then lost in the product.
        if (materials.Any(m => m.RetainedQuantity != 0))
            return null;
        return (materials, products);
    }

    public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
        Definition(scope) is not null ? NativeCraftingExecutionKind.Immediate : null;

    public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
        Definition(scope) is not null ? [] : null;

    public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
        NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
        NativeCraftingRequirementOccurrenceContext occurrence) =>
        requirement.MechanicKey == "skill-proficiency"
            ? NativeCraftingRecipeQualifications.SkillProficiency(scope, requirement, participants)
            : new(null); // Individual competency gates are handled by Foundation.

    public NativeCraftingStep Resolve(NativeCraftingScope scope)
    {
        NativeCraftingStep Fail(string issue, NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) =>
            new(status, issue, [], [], []);

        if (Definition(scope) is not { } definition || scope.Recipe is not { } recipe)
            return Fail("manufacturing-recipe-unresolved");

        // The authority must verify this operation-bound allocation event,
        // including the exact recipe, invocation and selected material uses.
        // It is not a check roll. Even a checkless operation needs a unique
        // occurrence to distinguish successive legitimate production attempts.
        var binding = new NativeCraftingInputBinding(Context: new(
            MechanicalContext: JsonSerializer.SerializeToElement(new {
                recipe = recipe.Reference, invocation = scope.Invocation.Id, mechanic = SelectionKey
            })));
        var input = scope.GetInput(SelectionKey, "allocation", binding);
        if (input is null)
        {
            if (scope.IsInputOccurrenceCommitted(SelectionKey, "allocation") ||
                scope.InputOccurrences(SelectionKey).Any(i => i.OccurrenceId == "allocation"))
                return Fail("manufacturing-selection-unresolved");
            return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-material-selection-required", [], [],
                [new(SelectionKey, "material-selection", OccurrenceId: "allocation", Binding: binding)]);
        }
        if (input.Origin != NativeCraftingInputOrigin.VerifiedChoice ||
            string.IsNullOrWhiteSpace(input.EventId) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialAllocation[]>(input.Value,
                out var allocations) || allocations is null)
            return Fail("manufacturing-selection-invalid");

        // Use IDs are derived from the exclusive authority event and index, not
        // trusted as globally unique names supplied by an interaction.
        if (allocations.Length > 128 || allocations.Any(a => a is null) ||
            allocations.Select(a => a.UseId).Distinct(StringComparer.Ordinal).Count() != allocations.Length ||
            allocations.Any(a => string.IsNullOrWhiteSpace(a.UseId)))
            return Fail("manufacturing-allocation-invalid");
        var normalized = allocations.Select((a, i) => a with {
            UseId = Identity("use", input.EventId!, scope.Invocation.Id, i.ToString(System.Globalization.CultureInfo.InvariantCulture))
        }).ToArray();
        var plan = NativeCraftingRecipeMaterials.Plan(scope, definition.Materials, normalized);
        if (plan.Status != NativeCraftingPlanStatus.Resolved)
            return Fail(plan.Issue ?? "manufacturing-materials-unresolved", plan.Status);

        // No automatic material-property or quirk propagation. A selected item
        // with such properties is not silently stripped by this increment.
        if (plan.Materials.Any(m => !m.Reusable && m.Product is { } p &&
                (p.Properties.Count != 0 || p.Quirks.Count != 0)))
            return Fail("manufacturing-property-disposition-unresolved");

        var products = new List<NativeCraftingProduct>();
        foreach (var authored in definition.Products)
        {
            var product = Policy.BuildProduct(authored,
                Identity("product", input.EventId!, scope.Invocation.Id, authored.Id),
                (_, _) => null);
            if (product is null) return Fail("manufacturing-product-unresolved");
            products.Add(product);
        }
        return new(NativeCraftingPlanStatus.Resolved, "manufacturing-completed",
            plan.Resources, products, [], IntermediateUses: plan.IntermediateUses,
            Completion: NativeCraftingCompletionKind.Invocation);
    }

    private static string Identity(string kind, params string[] parts) =>
        "manufacturing-" + kind + "-" +
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
}
