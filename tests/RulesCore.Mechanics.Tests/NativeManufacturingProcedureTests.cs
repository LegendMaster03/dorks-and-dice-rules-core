using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeManufacturingProcedureTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "manufacturing-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly NativeCraftingRequest _request;
    private readonly Authority _authority;
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    public NativeManufacturingProcedureTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency"},{"id":"competency.tinkering","name":"Tinkering","kind":"competency"}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(),
            new(Definition: Ref("recipe")));
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4, new(_request.RulesetId, _request.Fingerprint,
                    new Dictionary<string,int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.smithing"] = new(2, false), ["competency.tinkering"] = new(1, false)
                    }, "actor")
            },
            new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 3) },
            new HashSet<Guid>(), [new("crafter", "character")]),
            new(Ref("recipe"), "manufacturing", [], new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("ore", 2, new(Definitions: [Ref("material")]))
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("finished", Ref("product"), 4, NativeCraftingProductKind.Final)
                })
            }));
    }

    private NativeCraftingPlan Resolve(NativeCraftingRequest? request = null) =>
        new NativeCraftingFramework(_catalog, _authority, [new NativeManufacturingProcedure()])
            .Resolve(request ?? _request);

    private void Select(long quantity = 2, string eventId = "allocation-event",
        NativeCraftingInputOrigin origin = NativeCraftingInputOrigin.VerifiedChoice,
        NativeCraftingRequest? request = null)
    {
        var pending = Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/" + NativeManufacturingProcedure.SelectionKey, input.Key);
        Assert.Empty(pending.Resources);
        Assert.Empty(pending.Products);
        _authority.Context = _authority.Context with { Inputs = [
            new("root", NativeManufacturingProcedure.SelectionKey, "selection-proof", origin,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("ore", "selected-ore", "ore", quantity)
                }), OccurrenceId: input.OccurrenceId, EventId: eventId, Context: input.Binding!.Context)
        ] };
    }

    [Fact]
    public void ChecklessBatchUsesExactAllocationAndNoActivityOrQuirk()
    {
        Select();
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal(4L, product.Quantity);
        Assert.Equal(Ref("product"), product.Definition);
        Assert.Empty(product.Quirks);
        Assert.Null(result.NextActivity);
        Assert.Equal(NativeCraftingCompletionKind.Invocation, Assert.Single(result.Invocations).Completion);
        Assert.Equal("allocation-event", Assert.Single(result.InputEventUses!).EventId);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void WrongQuantityHasNoCommittableConsequences(long quantity)
    {
        Select(quantity);
        var result = Resolve();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Empty(result.Resources);
        Assert.Empty(result.Products);
        Assert.Empty(result.InputEventUses!);
    }

    [Fact]
    public void PriorExclusiveEventAndUnverifiedSelectionFailClosed()
    {
        Select(origin: NativeCraftingInputOrigin.ManualAdjudication);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
        _authority.Context = _authority.Context with { Inputs = null };
        Select();
        _authority.Context = _authority.Context with {
            PriorInputEventUses = [new("allocation-event", true)]
        };
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.Resources);
    }

    [Fact]
    public void CombinedCompetencyRequirementsUseEffectiveLevels()
    {
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("smith", new("competency", "competency.smithing", "crafter", MinimumRanks: 2)),
            new("tinker", new("competency", "competency.tinkering", "crafter", MinimumRanks: 1))
        ] };
        Select();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, Resolve().Status);
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("smith", new("competency", "competency.smithing", "crafter", MinimumRanks: 3))
        ] };
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
        Assert.Empty(result.Products);
    }

    [Fact]
    public void AlternativeCompetencyChoiceIsExplicit()
    {
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("method", new("competency", "competency.smithing", "crafter", MinimumRanks: 3),
                Alternatives: new Dictionary<string, NativeCraftingRequirementOption> {
                    ["tinker"] = new("competency", "competency.tinkering", "crafter", MinimumRanks: 1)
                })
        ] };
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, Resolve().Status);
        _authority.Context = _authority.Context with {
            QualificationChoices = [new("root", "method", "tinker", "choice-proof")]
        };
        Select();
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("tinker", Assert.Single(result.Invocations).QualificationChoices["method"]);
    }

    [Fact]
    public void MultipleParticipantsAreIndependentlyQualified()
    {
        var first = _authority.Context.Participants["character"];
        var second = first with {
            CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-proof",
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.smithing"] = new(2, false)
            }
        };
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = first, ["helper"] = second
            },
            Roles = [new("crafter", "character"), new("crafter", "helper")]
        };
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("workers", new("competency", "competency.smithing", "crafter", MinimumRanks: 2,
                Quantifier: NativeCraftingParticipantQuantifier.All, MinimumParticipants: 2))
        ] };
        var request = _request with { ParticipantRevisions = [new("helper", 7)] };
        Select(request: request);
        var result = Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2, Assert.Single(result.RequirementOutcomes!).ParticipantIds.Count);
        _authority.Context = _authority.Context with { Participants =
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = first, ["helper"] = second with {
                    Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.smithing"] = new(1, false)
                    }
                }
            } };
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, Resolve(request).Status);
    }

    [Fact]
    public void RealManufacturingChildReturnsProvisionalIntermediateToParent()
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 4, NativeCraftingProductKind.Intermediate)
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        _authority.ParentRecipe = new(Ref("parent"), "forging", [], new Dictionary<string, JsonElement>());
        var request = _request with { Selection = new(Definition: Ref("parent")) };
        var framework = new NativeCraftingFramework(_catalog, _authority,
            [new NativeManufacturingProcedure(), new ParentProcedure()]);
        var pending = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        var input = Assert.Single(pending.RequiredInputs);
        _authority.Context = _authority.Context with { Inputs = [
            new("physical", NativeManufacturingProcedure.SelectionKey, "selection-proof",
                NativeCraftingInputOrigin.VerifiedChoice,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("ore", "selected-ore", "ore", 2)
                }), OccurrenceId: input.OccurrenceId, EventId: "child-event", Context: input.Binding!.Context)
        ] };
        var result = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.Equal("parent-award", Assert.Single(result.Products).ProductId);
        Assert.Equal(4L, Assert.Single(result.Products).Quantity);
        Assert.Single(result.PublishedIntermediates!);
        Assert.Null(result.NextActivity);
    }

    [Fact]
    public void UnsupportedAuthoredMechanicAndActivityDoNotFallBackToCheckless()
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["checks"] = JsonSerializer.SerializeToElement(new[] { "unsupported" });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
        values.Remove("checks");
        _authority.Context = _authority.Context with { ActivityId = "activity" };
        var result = Resolve(_request with { ActivityId = "activity" });
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.Resources);
    }

    public void Dispose() => Directory.Delete(_directory, true);

    private sealed class ParentProcedure : INativeCraftingProcedure
    {
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "manufacturing" }, []);
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Immediate;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            var child = scope.Invoke(new("physical", new(Definition: Ref("recipe"))));
            if (child.Status != NativeCraftingPlanStatus.Resolved) return child;
            var product = Assert.Single(child.Products);
            Assert.Equal(NativeCraftingProductKind.Intermediate, product.Kind);
            return new(NativeCraftingPlanStatus.Resolved, "completed", [], [], [],
                Completion: NativeCraftingCompletionKind.Invocation,
                IntermediateTransfers: [new("publish-child", "physical", product.ProductId, product.Quantity, "parent-award")]);
        }
    }

    private sealed class Authority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingRecipe Recipe { get; set; } = recipe;
        public NativeCraftingRecipe? ParentRecipe { get; set; }
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            Recipe.Reference == reference ? Recipe : ParentRecipe?.Reference == reference ? ParentRecipe : null;
    }
}
