using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCraftingFrameworkTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "craft-framework-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly NativeCraftingRequest _request;
    private readonly Authority _authority;

    public NativeCraftingFrameworkTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "class.json"),
            """{"id":"class.demo","name":"Demo","kind":"class"}""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(), "root-recipe", "v1");
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "verified-context",
            new Dictionary<string, NativeCraftingParticipant> {
                ["crafter"] = new("character", 4, new(_request.RulesetId, _request.Fingerprint,
                    new Dictionary<string,int>(), []), new Dictionary<string, NativeCompetencyTrainingState>())
            },
            new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 2) },
            new HashSet<Guid>()));
    }

    [Theory]
    [InlineData("manufacturing", NativeCraftingSubsystem.Cooking)]
    [InlineData("salvaging", NativeCraftingSubsystem.Manufacturing)]
    public void DeferredOrMismatchedRoutesRemainUnresolved(string id, NativeCraftingSubsystem subsystem)
    {
        Recipe("root-recipe", id);
        var plan = Run(Procedure(id, subsystem, _ => Done([], [Product("final")])));
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void ImmediateResolutionReturnsIndependentProductAndResourceConsequences()
    {
        Recipe("root-recipe", "manufacturing");
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([new("use-ore", "ore", 1, 1)], [Product("finished")])));
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(_request, plan.Request);
        Assert.Equal("verified-context", plan.AuthorityEvidenceId);
        Assert.Equal("root-recipe", Assert.Single(plan.Invocations).Recipe.DefinitionId);
        Assert.Equal(1L, Assert.Single(plan.Resources).ConsumedQuantity);
        Assert.Equal(1L, Assert.Single(plan.Resources).RetainedQuantity);
        Assert.Equal("finished", Assert.Single(plan.Products).ProductId);
    }

    [Fact]
    public void AdditionalInteractionReturnsNoCommittableConsequences()
    {
        Recipe("root-recipe", "manufacturing");
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => new(NativeCraftingPlanStatus.NeedsInput, "roll-required", [], [], [new("roll", "check")])));
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
        Assert.Equal("root/roll", Assert.Single(plan.RequiredInputs).Key);
        Assert.Empty(plan.Resources);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void CrossSubsystemCompositionUsesOnlyExplicitAlternativeAndRootPublishesProduct()
    {
        Recipe("root-recipe", "forging");
        Recipe("child-recipe", "enchanting", [
            new("qualification", new("technique", "default", "crafter"),
                new Dictionary<string, NativeCraftingRequirementOption> {
                    ["forge-context"] = new("technique", "forge", "crafter")
                })
        ]);
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting,
            _ => Done([new("child-use", "ore", 1)], [Product("child-intermediate", NativeCraftingProductKind.Intermediate)]));
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var result = scope.Invoke(new("enchant", "child-recipe", "v1",
                new Dictionary<string, string> { ["qualification"] = "forge-context" }));
            Assert.Equal("child-intermediate", Assert.Single(result.Products).ProductId);
            return Done([new("root-use", "ore", 1)], [Product("final")]);
        }, ["enchanting"]);
        var plan = Run(root, child);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(2, plan.Resources.Count);
        Assert.Equal("final", Assert.Single(plan.Products).ProductId);
        Assert.Equal("forge-context", plan.Invocations.Single(i => i.InvocationId == "enchant").Substitutions["qualification"]);
    }

    [Theory]
    [InlineData("unknown", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("default", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("forge", NativeCraftingPlanStatus.Resolved)]
    public void RecipeRequirementIsResolvedBeforeProcedureExecution(string subject, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing", [new("technique", new("technique", subject, "crafter"))]);
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([], [Product("final")])));
        Assert.Equal(expected, plan.Status);
        Assert.Equal(expected == NativeCraftingPlanStatus.Resolved ? 1 : 0, plan.Products.Count);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("duplicate")]
    [InlineData("overdraw")]
    [InlineData("duplicate-use")]
    [InlineData("unapproved-substitution")]
    public void CompositionFailsClosedWithoutPartialConsequences(string mode)
    {
        Recipe("root-recipe", "forging");
        Recipe("child-recipe", "enchanting");
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, scope =>
        {
            if (mode == "cycle") scope.Invoke(new("cycle", "root-recipe", "v1"));
            return Done([new("shared-use", "ore", 1)], []);
        }, ["forging"]);
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            scope.Invoke(new("child", "child-recipe", "v1", mode == "unapproved-substitution"
                ? new Dictionary<string, string> { ["unknown"] = "unknown" } : null));
            if (mode == "duplicate") scope.Invoke(new("child", "child-recipe", "v1"));
            return Done([new(mode == "duplicate-use" ? "shared-use" : "root-use", "ore",
                mode == "overdraw" ? 2 : 1)], [Product("final")]);
        }, ["enchanting"]);
        var plan = Run(root, child);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Empty(plan.Resources);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void StaleOrPreviouslyCommittedOperationsCannotProduceConsequences()
    {
        Recipe("root-recipe", "manufacturing");
        var framework = new NativeCraftingFramework(_catalog, _authority, [
            Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ => Done([], [Product("final")]))
        ]);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            framework.Resolve(_request with { Fingerprint = "stale" }).Status);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            framework.Resolve(_request with { StateRevision = 3 }).Status);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            framework.Resolve(_request with { RecipeRevision = "stale" }).Status);
        _authority.Context = _authority.Context with { CommittedOperations = new HashSet<Guid> { _request.OperationId } };
        var replay = framework.Resolve(_request);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, replay.Status);
        Assert.Empty(replay.Products);
        Assert.Empty(replay.Resources);
    }

    [Theory]
    [InlineData("prepared", NativeCraftingPlanStatus.Resolved)]
    [InlineData("arbitrary", NativeCraftingPlanStatus.Unresolved)]
    public void PersistentTransitionMustBeDeclared(string next, NativeCraftingPlanStatus expected)
    {
        _authority.Context = _authority.Context with { ActivityState = "started", ActivityId = "activity" };
        Recipe("root-recipe", "manufacturing");
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([], []) with { NextState = next });
        procedure = procedure with { Descriptor = procedure.Descriptor with {
            Execution = NativeCraftingExecutionKind.Persistent,
            Transitions = [new("started", "prepared")]
        }};
        var result = new NativeCraftingFramework(_catalog, _authority, [procedure])
            .Resolve(_request with { ActivityId = "activity" });
        Assert.Equal(expected, result.Status);
        Assert.Equal(expected == NativeCraftingPlanStatus.Resolved ? next : null, result.NextState);
    }

    [Fact]
    public void ResumedCheckUsesNativeRollResolutionAndDistinguishesManualEvidence()
    {
        Recipe("root-recipe", "manufacturing");
        _authority.Context = _authority.Context with { Inputs = [new("root", "roll", "manual-die", NativeCraftingInputOrigin.ManualAdjudication, JsonSerializer.SerializeToElement(12))] };
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var input = scope.GetInput("roll");
            Assert.NotNull(input);
            Assert.Equal(NativeCraftingInputOrigin.ManualAdjudication, input.Origin);
            Assert.Null(scope.GetInput("unsupported"));
            var roll = NativeRolls.Resolve(NativeRollMode.Normal, input.Value.GetInt32());
            Assert.Equal(12, roll.Selected);
            return Done([], [Product("final")]);
        }));
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
    }

    private void Recipe(string id, string procedure, IReadOnlyList<NativeCraftingRequirement>? requirements = null) =>
        _authority.Recipes.Add(id, new(Ref(id), procedure, requirements ?? [], new Dictionary<string, JsonElement>()));
    private NativeCraftingPlan Run(params INativeCraftingProcedure[] procedures) =>
        new NativeCraftingFramework(_catalog, _authority, procedures).Resolve(_request);
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "v1");
    private static NativeCraftingProduct Product(string id, NativeCraftingProductKind kind = NativeCraftingProductKind.Final) =>
        new(id, Ref("item"), 1, kind, [], []);
    private static NativeCraftingStep Done(IReadOnlyList<NativeCraftingResourceUse> resources,
        IReadOnlyList<NativeCraftingProduct> products) =>
        new(NativeCraftingPlanStatus.Resolved, "completed", resources, products, []);
    private static FixtureProcedure Procedure(string id, NativeCraftingSubsystem subsystem,
        Func<NativeCraftingScope, NativeCraftingStep> resolve, string[]? children = null) =>
        new(new(id, subsystem, NativeCraftingExecutionKind.Immediate, new HashSet<string> { "technique" },
            new HashSet<string>(), new HashSet<string> { "crafter" }, new HashSet<string> { "roll" },
            new HashSet<string> { "technique" }, new HashSet<string>(children ?? []), []), resolve);
    private sealed record FixtureProcedure(NativeCraftingProcedureDescriptor Descriptor,
        Func<NativeCraftingScope, NativeCraftingStep> Handler) : INativeCraftingProcedure
    {
        public NativeCraftingStep Resolve(NativeCraftingScope scope) => Handler(scope);
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement) => requirement.SubjectId switch
            {
                "forge" => new(true, "verified-technique"),
                "default" => new(false, "verified-technique"),
                _ => new(null)
            };
    }
    private sealed class Authority(NativeCraftingVerifiedContext context) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public Dictionary<string, NativeCraftingRecipe> Recipes { get; } = new();
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, string recipeId) =>
            Recipes.GetValueOrDefault(recipeId);
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
