using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeConstructManufacturingIntegrationTests
{
    private const string Component = "construct-component.external-casing";
    private const string Wood = "construct-material.wood";
    // Explicit verified policy fixture. The canonical recipe does not yet
    // author a general gameplay check or a composition property definition.
    private static readonly NativeCraftingReference Composition =
        new("property.retained-composition", "verified-test-policy", "1");

    private static NativeCatalogSnapshot Catalog()
    {
        for (var location = new DirectoryInfo(AppContext.BaseDirectory);
             location is not null; location = location.Parent)
        {
            var root = Path.Combine(location.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("First-party native catalog missing.");
    }

    private static NativeConstructManufacturingPolicy Policy(
        NativeConstructManufacturingRecipeCompiler compiler, string recipeId) =>
        new(compiler.ReferenceFor(recipeId)!, "manufacturing", true, Composition);

    [Fact]
    public void CanonicalCasingExecutesWithExactMaterialAndProductionReceipt()
    {
        var catalog = Catalog();
        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        var policy = Policy(compiler, "crafting-recipe.construct-component.external-casing");
        var compiled = Assert.IsType<NativeConstructManufacturingDefinition>(
            compiler.Compile(Component, null, new Dictionary<string, string> { ["casing"] = Wood },
                policy).Definition);
        var material = compiler.ReferenceFor(Wood)!;
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint,
            "character", 4, Guid.NewGuid(), new(Definition: compiled.Recipe.Reference));
        var authority = new Authority(new(request.RulesetId, request.Fingerprint,
            request.CharacterId, request.StateRevision, "verified-fixture",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4,
                    new(request.RulesetId, request.Fingerprint, new Dictionary<string, int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.woodworking"] = new(1, false)
                    }, "verified-actor")
            },
            new Dictionary<string, NativeCraftingHolding> { ["wood"] = new("wood", material, 4) },
            new HashSet<Guid>(), [new("crafter", "character")]), compiled.Recipe);
        NativeCraftingPlan Resolve() => new NativeCraftingFramework(catalog, authority,
            [new NativeManufacturingProcedure()]).Resolve(request);

        var pending = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/" + NativeManufacturingProcedure.SelectionKey, input.Key);
        authority.Context = authority.Context with { Inputs = [
            new("root", NativeManufacturingProcedure.SelectionKey, "verified-allocation",
                NativeCraftingInputOrigin.VerifiedChoice,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("material-0", "wood-use", "wood", 4, RetainedQuantity: 4)
                }), OccurrenceId: input.OccurrenceId, EventId: "allocation-event",
                Context: input.Binding!.Context)
        ] };

        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        var debit = Assert.Single(result.Resources);
        Assert.Equal("wood", debit.HoldingId);
        Assert.Equal(4L, debit.ConsumedQuantity);
        Assert.Equal(4L, debit.RetainedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal(compiled.Component, product.Definition);
        Assert.Equal(1L, product.Quantity);
        var property = Assert.Single(product.Properties);
        Assert.Equal(Composition, property.Definition);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRetainedMaterial[]>(
            property.Value!.Value, out var retained));
        var entry = Assert.Single(retained!);
        Assert.Equal(material, entry.Definition);
        Assert.Equal(4L, entry.Quantity);
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(policy.Recipe, receipt.Recipe);
        Assert.Equal(request.OperationId, receipt.OperationId);
        Assert.True(NativeCraftingProvenance.Valid(product));
        // No origin or installation service is invoked.
        Assert.Null(result.NextActivity);
    }

    [Fact]
    public void SelectedVariantAndPolicyAreExactAndUnsupportedRoutesFailClosed()
    {
        var compiler = new NativeConstructManufacturingRecipeCompiler(Catalog());
        var slots = new Dictionary<string, string> { ["casing"] = Wood };
        var policy = Policy(compiler, "crafting-recipe.construct-component.external-casing.small");
        var compiled = Assert.IsType<NativeConstructManufacturingDefinition>(
            compiler.Compile(Component, "small", slots, policy).Definition);
        Assert.Equal("small", compiled.ConstructionVariantId);
        Assert.Equal(policy.Recipe, compiled.Recipe.Reference);
        Assert.Null(compiler.Compile(Component, "medium", slots, policy).Definition);
        Assert.Null(compiler.Compile(Component, "small", slots, policy with {
            ProcedureId = "forging" }).Definition);
        Assert.Null(compiler.Compile(Component, "small", slots, policy with {
            ChecklessAuthorized = false }).Definition);
        Assert.Null(compiler.Compile(Component, "small", slots, policy with {
            RetainedCompositionProperty = null }).Definition);
        Assert.Null(compiler.Compile(Component, "small", new Dictionary<string, string>(), policy).Definition);
        Assert.Null(compiler.Compile(Component, "small", new Dictionary<string, string> {
            ["casing"] = "crafting-material.alchemical-reagent" }, policy).Definition);
    }

    [Fact]
    public void MultiStageRecipeDoesNotSilentlyBecomeImmediateProduction()
    {
        var compiler = new NativeConstructManufacturingRecipeCompiler(Catalog());
        var policy = Policy(compiler, "crafting-recipe.construct-component.alchemical-actuator");
        var result = compiler.Compile("construct-component.alchemical-actuator", null,
            new Dictionary<string, string> { ["actuator"] = "construct-material.steel" }, policy);
        Assert.Null(result.Definition);
        Assert.Equal("construct-production-stage-policy-unresolved", result.Issue);
    }

    [Fact]
    public void CanonicalActuatorConsumesOnlyItsOwnIntermediateAndPinsConfiguration()
    {
        var catalog = Catalog();
        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        var policy = Policy(compiler, "crafting-recipe.construct-component.alchemical-actuator")
            with { InstantStagesAuthorized = true };
        const string component = "construct-component.alchemical-actuator";
        const string steel = "construct-material.steel";
        var slots = new Dictionary<string, string> { ["actuator"] = steel };
        var reagent = compiler.ReferenceFor("crafting-material.alchemical-reagent")!;
        var medium = compiler.ReferenceFor("crafting-material.activated-medium")!;
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint,
            "character", 4, Guid.NewGuid(), new(Definition: policy.Recipe), ActivityId: "actuator-activity");
        var context = new NativeCraftingVerifiedContext(request.RulesetId, request.Fingerprint,
            request.CharacterId, request.StateRevision, "verified-fixture",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4,
                    new(request.RulesetId, request.Fingerprint, new Dictionary<string, int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.alchemy"] = new(2, false)
                    }, "verified-actor")
            },
            new Dictionary<string, NativeCraftingHolding> {
                ["reagent"] = new("reagent", reagent, 2),
                ["steel"] = new("steel", compiler.ReferenceFor(steel)!, 3),
                ["external-medium"] = new("external-medium", medium, 1)
            }, new HashSet<Guid>(), [new("crafter", "character")], ActivityId: request.ActivityId);
        var authority = new ExecutionAuthority(new(context, component, null, slots, policy));
        var executor = new NativeConstructManufacturingExecutor(catalog);
        NativeConstructManufacturingExecutionResult Resolve() => executor.Resolve(request, authority);
        void Supply(string key, System.Text.Json.JsonElement value, NativeCraftingInputOrigin origin)
        {
            var pending = Resolve().Plan;
            Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
            Assert.Empty(pending.Resources);
            Assert.Empty(pending.Products);
            var input = Assert.Single(pending.RequiredInputs);
            Assert.Equal("root/" + key, input.Key);
            var current = authority.Authorization.Context;
            authority.Authorization = authority.Authorization with { Context = current with { Inputs = [
                .. (current.Inputs ?? []),
                new("root", key, "proof-" + Guid.NewGuid().ToString("N"), origin, value,
                    OccurrenceId: input.OccurrenceId, EventId: Guid.NewGuid().ToString("N"),
                    Context: input.Binding!.Context)
            ] } };
        }
        void Window(string stage) => Supply("manufacturing-work-window",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingWorkWindow(stage, 0, 0)),
            NativeCraftingInputOrigin.VerifiedEvent);
        void Allocate(params NativeCraftingMaterialAllocation[] materials) =>
            Supply("manufacturing-stage-allocations",
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingStageAllocations(materials, [])),
                NativeCraftingInputOrigin.VerifiedChoice);

        Window("prepare-medium");
        Allocate(new NativeCraftingMaterialAllocation("material-0", "reagent-first", "reagent", 1));
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Plan.Status);
        Assert.NotNull(first.CompilationId);
        Assert.Empty(first.Plan.Products);
        var next = Assert.IsType<NativeCraftingActivityState>(first.Plan.NextActivity);
        var intermediate = Assert.Single(next.Intermediates);
        Assert.Equal(medium, intermediate.Product.Definition);
        var holdings = context.Holdings.ToDictionary(x => x.Key, x => x.Value);
        holdings["reagent"] = holdings["reagent"] with { AvailableQuantity = 1 };
        authority.Authorization = authority.Authorization with {
            SavedCompilationId = first.CompilationId,
            Context = context with { Activity = next, Holdings = holdings,
                CommittedOperations = new HashSet<Guid> { request.OperationId },
                PriorInputEventUses = first.Plan.InputEventUses }
        };
        request = request with { ActivityRevision = next.Revision, OperationId = Guid.NewGuid() };

        var saved = authority.Authorization;
        authority.Authorization = saved with { MaterialSlots = new Dictionary<string, string> {
            ["actuator"] = "construct-material.wood"
        } };
        Assert.Equal("construct-production-compilation-mismatch", Resolve().Plan.Outcome);
        authority.Authorization = saved;

        Window("assemble");
        var beforeAllocation = authority.Authorization;
        Allocate(new("material-0", "steel-use", "steel", 3, RetainedQuantity: 3),
            new("material-1", "medium-use", "external-medium", 1),
            new("material-2", "reagent-second", "reagent", 1));
        var rejected = Resolve().Plan;
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, rejected.Status);
        Assert.Empty(rejected.Resources);
        Assert.Empty(rejected.Products);
        Assert.Null(rejected.NextActivity);
        authority.Authorization = beforeAllocation;

        Allocate(new("material-0", "steel-use", "steel", 3, RetainedQuantity: 3),
            new("material-1", "medium-use", intermediate.Product.ProductId, 1, ProducerInvocationId: "root"),
            new("material-2", "reagent-second", "reagent", 1));
        var final = Resolve().Plan;
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal("completed", final.NextActivity!.Lifecycle);
        Assert.Empty(final.NextActivity.Intermediates);
        Assert.Equal(intermediate.Product.ProductId, Assert.Single(final.IntermediateUses!).ProductId);
        Assert.Equal(3L, final.Resources.Single(r => r.HoldingId == "steel").RetainedQuantity);
        Assert.Equal(1L, final.Resources.Single(r => r.HoldingId == "reagent").ConsumedQuantity);
        Assert.Equal(compiler.ReferenceFor(component), Assert.Single(final.Products).Definition);
    }

    private sealed class ExecutionAuthority(NativeConstructManufacturingAuthorization authorization)
        : INativeConstructManufacturingAuthority
    {
        public NativeConstructManufacturingAuthorization Authorization { get; set; } = authorization;
        public NativeConstructManufacturingAuthorization? Load(NativeCraftingRequest request) => Authorization;
    }

    private sealed class Authority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe)
        : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context,
            NativeCraftingReference reference) => recipe.Reference == reference ? recipe : null;
    }
}
