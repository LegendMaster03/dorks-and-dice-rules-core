using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>Original synthetic procedures exercising the recipe helpers through
/// Foundation v7; no production handler or third-party recipe is registered.</summary>
public sealed class NativeCraftingRecipeExecutionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "recipe-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly Authority _authority;
    private NativeCraftingRequest _request;
    private static NativeCraftingReference Ref(string id, string source = "fixture", string revision = "1") =>
        new(id, source, revision);
    private static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value);
    private static readonly NativeCraftingReference Recipe = Ref("recipe", "custom");
    private static readonly NativeCraftingReference Ore = Ref("ore");
    private static readonly NativeCraftingReference Alloy = Ref("alloy");
    private static readonly NativeCraftingReference Blank = Ref("blank-material");
    private static readonly NativeCraftingReference Fuel = Ref("fuel");
    private static readonly NativeCraftingReference Tool = Ref("tool");
    private static readonly NativeCraftingReference Strength = Ref("strength");
    private static readonly NativeCraftingReference Creator = Ref("creator-level");

    public NativeCraftingRecipeExecutionTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency"},{"id":"competency.tinkering","name":"Tinkering","kind":"competency"}]""");
        File.WriteAllText(Path.Combine(folder, "native", "skill.json"),
            """{"id":"skill.history","name":"History","kind":"skill","defaultAbility":"intelligence"}""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(),
            new(Definition: Recipe), ParticipantRevisions: [new("assistant", 2)]);
        NativeCraftingParticipant Actor(string id, long revision, string competency, int level) =>
            new(id, revision, new(_request.RulesetId, _request.Fingerprint, new Dictionary<string,int>(), []),
                new Dictionary<string, NativeCompetencyTrainingState> { [competency] = new(level) },
                "actor-" + id);
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "context",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = Actor("character", 4, "competency.smithing", 2),
                ["assistant"] = Actor("assistant", 2, "competency.tinkering", 3)
            },
            new Dictionary<string, NativeCraftingHolding> {
                ["ore"] = new("ore", Ore, 2), ["alloy"] = new("alloy", Alloy, 2),
                ["fuel"] = new("fuel", Fuel, 8), ["tool"] = new("tool", Tool, 1)
            }, new HashSet<Guid>(), [new("crafter", "character"), new("helper", "assistant")],
            ExistingItems: [new("alloy", 0, new("alloy-item", Alloy, 2, NativeCraftingProductKind.Final,
                [new("hardness", Strength, "material-origin", Json(7))], []))]));
    }

    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("native", NativeCraftingPlanStatus.Resolved)]
    [InlineData("no-choice", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("wrong-competency", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("wrong-provenance", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("unknown-facts", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("bad-substitution", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("overdraw", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("duplicate-use", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("stale", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unauthorized", NativeCraftingPlanStatus.Unresolved)]
    public void ExactRecipeQualificationMaterialAndProperties(string scenario, NativeCraftingPlanStatus expected)
    {
        var reference = scenario == "native" ? Ref("recipe") : Recipe;
        _request = _request with { Selection = new(Definition: reference) };
        var quantity = scenario == "overdraw" ? 3L : 2L;
        var descriptor = Descriptor(["quantity", "materials", "products"], ["competency", "knowledge"]);
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor,
            propertyMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
                ["material-property"] = [
                    new("useId", JsonValueKind.String, true),
                    new("propertyId", JsonValueKind.String, true)],
                ["creator-level"] = [
                    new("role", JsonValueKind.String, true),
                    new("competency", JsonValueKind.String, true)]
            });
        NativeCraftingMaterialRequirement[] authoredMaterials = [
            new("metal", quantity, new(Definitions: [Ore]), RetainedQuantity: quantity,
                Alternatives: new Dictionary<string, NativeCraftingMaterialSelector> {
                    ["alloy"] = new(Definitions: [Alloy], Categories: ["metal"], SourceIds: ["fixture"],
                        ProvenanceIds: ["mine-a"], RequiredProperties: [Strength])
                }),
            new("equipment", 1, new(Definitions: [Tool]), Reusable: true)
        ];
        NativeCraftingRecipeProductDefinition[] authoredProducts = [
            new("result", Ref("result"), 1, NativeCraftingProductKind.Final, [
                new("retained-hardness", Strength, new("material-property",
                    new Dictionary<string, JsonElement> {
                        ["useId"] = Json("use-metal"), ["propertyId"] = Json("hardness")
                    })),
                new("creator", Creator, new("creator-level", new Dictionary<string, JsonElement> {
                    ["role"] = Json("helper"), ["competency"] = Json("competency.tinkering")
                }))
            ])
        ];
        var definition = new NativeCraftingRecipe(reference, "manufacturing", [
            new("method", new("competency", "competency.smithing", "crafter", 3),
                Alternatives: new Dictionary<string, NativeCraftingRequirementOption> {
                    ["assistant-method"] = new("competency", "competency.tinkering", "helper", 2) }),
            new("minimum", new("competency", "competency.smithing", "crafter", 2)),
            new("knowledge", new("knowledge", "recipe", "crafter"))
        ], new Dictionary<string, JsonElement> {
            ["quantity"] = Json(quantity),
            ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(authoredMaterials),
            ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(authoredProducts)
        });
        _authority.Definition = scenario == "unauthorized" ? null :
            scenario == "stale" ? definition with { Reference = reference with { Revision = "2" } } : definition;
        _authority.Context = _authority.Context with {
            QualificationChoices = scenario == "no-choice" ? null : [
                new("root", "method", scenario == "wrong-competency" ? "default" : "assistant-method", "choice")]
        };

        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [
                new("quantity", JsonValueKind.Number, true,
                    Validate: value => value.TryGetInt64(out var n) && n is > 0 and <= 8),
                policy.MaterialRule("materials", true), policy.ProductRule("products", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                    parameters.Values["materials"], out var requirements) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(
                    parameters.Values["products"], out var outputs))
                return Stop(NativeCraftingPlanStatus.Unresolved, "parameter");
            var selectedQuantity = parameters.Values["quantity"].GetInt64();
            NativeCraftingMaterialAllocation[] allocations = [
                new("metal", "use-metal", "alloy", selectedQuantity, selectedQuantity,
                    OptionId: scenario == "bad-substitution" ? "unapproved" : "alloy"),
                new("equipment", scenario == "duplicate-use" ? "use-metal" : "tool-access", "tool", 1)
            ];
            var materials = NativeCraftingRecipeMaterials.Plan(scope, requirements!, allocations,
                allocation => scenario == "unknown-facts" ? null :
                    new(allocation.MaterialId, allocation.ProducerInvocationId, Alloy, "material-facts",
                        ["metal"], [scenario == "wrong-provenance" ? "mine-b" : "mine-a"]));
            if (materials.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(materials.Status, materials.Issue!);
            var product = policy.BuildProduct(outputs!.Single(), "finished", (authored, resolved) =>
            {
                if (authored.Derivation.Key == "material-property")
                    return NativeCraftingRecipeMaterials.SelectProperty(materials,
                        resolved.Values["useId"].GetString()!, resolved.Values["propertyId"].GetString()!, authored.Id);
                if (authored.Derivation.Key != "creator-level") return null;
                var creator = scope.ParticipantsForRole(resolved.Values["role"].GetString()!).SingleOrDefault();
                if (creator is null || !creator.Competencies.TryGetValue(resolved.Values["competency"].GetString()!, out var training))
                    return null;
                return new(authored.Id, authored.Definition, creator.EvidenceId, Json(training.Ranks));
            });
            if (product is null) return Stop(NativeCraftingPlanStatus.Unresolved, "property");
            return new(NativeCraftingPlanStatus.Resolved, "finished", materials.Resources,
                [product], [], Completion: NativeCraftingCompletionKind.Invocation);
        }, Requirement: (scope, option, participants, _) =>
        {
            if (option.MechanicKey != "knowledge") return new(null);
            var actor = participants.Single();
            var known = NativeCraftingRecipeKnowledge.Evaluate(scope.Recipe!.Reference,
                actor.CharacterId, actor.StateRevision,
                [new(actor.CharacterId, actor.StateRevision, reference, "learned")]);
            return new(known.Known, known.EvidenceId);
        });
        var plan = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, plan.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.Products);
            Assert.Null(plan.NextActivity);
            return;
        }
        Assert.Equal(7, plan.ContractVersion);
        Assert.Equal(reference, Assert.Single(plan.Invocations).Definition);
        var use = Assert.Single(plan.Resources);
        Assert.Equal("alloy", use.HoldingId);
        Assert.Equal(2L, use.ConsumedQuantity);
        Assert.Equal(2L, use.RetainedQuantity);
        var product = Assert.Single(plan.Products);
        Assert.Equal("material-origin", product.Properties[0].SourceOccurrenceId);
        Assert.Equal(7, product.Properties[0].Value!.Value.GetInt32());
        Assert.Equal("actor-assistant", product.Properties[1].SourceOccurrenceId);
        Assert.Equal(3, product.Properties[1].Value!.Value.GetInt32());
        Assert.Null(plan.NextActivity);
    }

    [Fact]
    public void ExactDiscoveryAndLearningNeverAcceptNewerOrUnauthorizedDefinition()
    {
        var request = new NativeRecipeLearningRequest("competency.smithing", Recipe.DefinitionId,
            2, 2, false, NativeRecipeAcquisitionKind.Discovery, true);
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement>());
        Assert.Equal(Recipe, NativeCraftingRecipeKnowledge.Discover(_authority, _authority.Context, Recipe)!.Reference);
        Assert.True(NativeCraftingRecipeKnowledge.EvaluateLearning(_authority, _authority.Context, Recipe, request).CanLearn);
        Assert.False(NativeCraftingRecipeKnowledge.EvaluateLearning(_authority, _authority.Context, Recipe,
            request with { HasAuthorizedSource = false }).CanLearn);
        Assert.Null(NativeCraftingRecipeKnowledge.EvaluateLearning(_authority, _authority.Context,
            Recipe with { Revision = "2" }, request).CanLearn);
        _authority.Definition = null;
        Assert.Null(NativeCraftingRecipeKnowledge.Discover(_authority, _authority.Context, Recipe));
    }

    [Fact]
    public void SimpleChecklessRecipeUsesNoPersistentState()
    {
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement>());
        var handler = new Procedure(Descriptor([], []), scope =>
        {
            var config = NativeCraftingRecipeParameters.Resolve(scope, []);
            if (!config.Resolved) return Stop(NativeCraftingPlanStatus.Unresolved, "parameter");
            var policy = new NativeCraftingRecipeDefinitionPolicy(Descriptor([], []));
            var product = policy.BuildProduct(new("simple", Ref("simple"), 1, NativeCraftingProductKind.Final),
                "simple-output", (_, _) => null);
            return new(NativeCraftingPlanStatus.Resolved, "checkless", [], [product!], [],
                Completion: NativeCraftingCompletionKind.Invocation);
        });
        var plan = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Single(plan.Products);
        Assert.Empty(plan.RequiredInputs);
        Assert.Null(plan.NextActivity);
    }

    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("missing", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("wrong-context", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("wrong-performer", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unsupported", NativeCraftingPlanStatus.Unresolved)]
    public void AuthoredCheckUsesExactVerifiedPerformerContextAndOccurrence(string scenario,
        NativeCraftingPlanStatus expected)
    {
        var descriptor = Descriptor(["checks"], []) with {
            InputKeys = new HashSet<string> { "roll" },
            ContributionKeys = new HashSet<string> { "finish" }
        };
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor,
            checkMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
                ["test-check"] = [new("dc", JsonValueKind.Number, true,
                    Validate: v => v.TryGetInt32(out var dc) && dc is >= 1 and <= 40)]
            });
        var check = new NativeCraftingRecipeCheckDefinition("finish", "roll", "helper",
            new(scenario == "unsupported" ? "unknown" : "test-check",
                new Dictionary<string, JsonElement> { ["dc"] = Json(12) }), "finish");
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new[] { check })
        });
        var mechanical = Json(new { check = "finish", dc = 12 });
        _authority.Context = _authority.Context with {
            Contributions = [new("root", "finish", "helper", "assistant", "assigned")],
            Inputs = scenario == "missing" ? null : [
                new("root", "roll", "roll-evidence", NativeCraftingInputOrigin.VerifiedEvent, Json(14),
                    ParticipantRole: "helper", CharacterId: scenario == "wrong-performer" ? "character" : "assistant",
                    ContributionKey: "finish", OccurrenceId: "finish-1", EventId: "roll-event",
                    Context: new(MechanicalContext: scenario == "wrong-context" ?
                        Json(new { check = "finish", dc = 10 }) : mechanical))
            ]
        };
        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.CheckRule("checks", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(
                    parameters.Values["checks"], out var checks))
                return Stop(NativeCraftingPlanStatus.Unresolved, "unsupported-check");
            var selected = checks!.Single();
            var resolved = policy.ResolveCheck(selected);
            if (resolved is null) return Stop(NativeCraftingPlanStatus.Unresolved, "unsupported-check");
            var expectedContext = Json(new { check = selected.Id, dc = resolved.Values["dc"].GetInt32() });
            var binding = NativeCraftingCheckEvidence.Binding(scope, selected.ParticipantRole, "assistant", selected.ContributionKey, expectedContext);
            var evidence = binding is null ? null : NativeCraftingCheckEvidence.Claim(scope, selected.InputKey, "finish-1", binding);
            if (evidence is null)
            {
                if (scope.InputOccurrences(selected.InputKey).Count != 0)
                    return Stop(NativeCraftingPlanStatus.Unresolved, "wrong-check-evidence");
                var request = binding is null ? null : NativeCraftingCheckEvidence.Request(selected.InputKey, "finish-1", binding);
                return request is null ? Stop(NativeCraftingPlanStatus.Unresolved, "check-performer") :
                    new(NativeCraftingPlanStatus.NeedsInput, "check-required", [], [], [request]);
            }
            if (!evidence.Value.TryGetInt32(out var total) || total < resolved.Values["dc"].GetInt32())
                return Stop(NativeCraftingPlanStatus.Unresolved, "invalid-test-result");
            return new(NativeCraftingPlanStatus.Resolved, "success", [],
                [new("checked", Ref("checked"), 1, NativeCraftingProductKind.Final, [], [])], [],
                Completion: NativeCraftingCompletionKind.Invocation);
        });
        var plan = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
            Assert.Single(plan.ConsumedInputs!);
        else Assert.Empty(plan.Products);
    }

    private sealed record Progress(string[] Completed, NativeCraftingWorkAmount Work, int Batches);
    private sealed record Operation(string Action, string Period, long Elapsed = 0,
        long Attended = 0, long[]? Labor = null);
    private static readonly NativeCraftingRecipeStageDefinition[] AuthoredStages = [
        new("refine", []), new("shape", []),
        new("assemble", ["refine", "shape"], Work: new(4, 5, true, true))];
    private static readonly NativeCraftingInputBinding WorkBinding = new("crafter", "character");

    [Theory]
    [InlineData("finish")]
    [InlineData("abandon")]
    [InlineData("failure")]
    public void PersistentStagesReceiptsAndExplicitDisposition(string terminal)
    {
        _authority.Definition = new(Recipe, "manufacturing", [
            new("setup", new("facility", "setup", "crafter")),
            new("fuel", new("facility", "fuel", "crafter"),
                Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: "period"),
            new("refine-check", new("facility", "stage", "crafter"),
                Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "refine"),
            new("shape-check", new("facility", "stage", "helper"),
                Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "shape"),
            new("assemble-check", new("facility", "stage", "crafter"),
                Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "assemble"),
            new("complete", new("facility", "completion", "crafter"),
                Phase: NativeCraftingRequirementPhase.Completion)
        ], new Dictionary<string, JsonElement> {
            ["persistent"] = Json(true),
            ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(AuthoredStages)
        });
        _request = _request with { ActivityId = "activity" };
        _authority.Context = _authority.Context with { ActivityId = "activity" };
        var descriptor = Descriptor(["persistent", "stages"], ["facility"]) with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            InputKeys = new HashSet<string> { "operation" },
            SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                ["facility"] = new HashSet<NativeCraftingRequirementPhase> {
                    NativeCraftingRequirementPhase.Execution, NativeCraftingRequirementPhase.Stage,
                    NativeCraftingRequirementPhase.Completion } },
            Transitions = [new(null, "working"), new("working", "working"), new("working", "closed")],
            CompletionLifecycleStates = new HashSet<string> { "closed" },
            AllowsPartialBatchOutputs = true
        };
        int setupChecks = 0;
        bool confirmedFailure = false;
        bool unknownRequirement = false;
        var handler = new Procedure(descriptor, ResolveOperation, scope =>
        {
            var config = ReadStageParameters(scope);
            return config.Resolved && config.Values["persistent"].GetBoolean()
                ? NativeCraftingExecutionKind.Persistent : null;
        }, PlanOperation, (_, option, _, occurrence) =>
        {
            if (option.SubjectId == "setup") setupChecks++;
            if (option.SubjectId == "fuel" && unknownRequirement) return new(null);
            if (option.SubjectId == "completion" && confirmedFailure)
                return new(false, "confirmed-failure-" + occurrence.OccurrenceId);
            return new(true, "verified-" + occurrence.OccurrenceId);
        });
        var framework = new NativeCraftingFramework(_catalog, _authority, [handler]);

        var first = RunOperation(new("refine", "period-1"), "one");
        Assert.Equal(2, first.Resources.Count(r => r.HoldingId == "fuel"));
        Assert.Single(first.Resources.Where(r => r.HoldingId == "ore"));
        Assert.Empty(first.Products);
        Assert.Equal(2L, Assert.Single(first.NextActivity!.Intermediates).Product.Quantity);
        Commit(first);

        var replay = framework.Resolve(first.Request);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, replay.Status);
        Assert.Empty(replay.Resources);
        Assert.Empty(replay.Products);

        var second = RunOperation(new("shape", "period-1"), "two");
        Assert.Empty(second.Resources);
        Assert.Contains(second.RequirementOutcomes!, o =>
            o.RequirementId == "fuel" && o.PreviouslyCommitted);
        Commit(second);

        var third = RunOperation(new("work", "period-2", 2, 2, [2]), "three");
        Assert.Single(third.Resources);
        Assert.Equal(new NativeCraftingWorkAmount(2, 2), ReadProgress(third.NextActivity).Work);
        Commit(third);

        unknownRequirement = true;
        var unknown = RunOperation(new("work", "period-3", 2, 0, []), "unknown",
            NativeCraftingPlanStatus.Unresolved);
        Assert.Empty(unknown.Resources);
        Assert.Empty(unknown.Products);
        Assert.Null(unknown.NextActivity);
        unknownRequirement = false;

        var interrupted = RunOperation(new("work", "period-3", 2, 0, []), "four");
        Assert.Equal(new NativeCraftingWorkAmount(2, 4), ReadProgress(interrupted.NextActivity).Work);
        Commit(interrupted);
        var resumed = RunOperation(new("work", "period-3", 2, 2, [2]), "five");
        Assert.Empty(resumed.Resources);
        Assert.Equal(new NativeCraftingWorkAmount(4, 5), ReadProgress(resumed.NextActivity).Work);
        Assert.Contains("assemble", ReadProgress(resumed.NextActivity).Completed);
        Commit(resumed);

        var batch = RunOperation(new("batch", "period-3"), "six");
        Assert.Equal(NativeCraftingCompletionKind.Batch, Assert.Single(batch.Invocations).Completion);
        Assert.Equal(1L, Assert.Single(batch.Products).Quantity);
        Assert.Equal(1L, Assert.Single(batch.NextActivity!.Intermediates).Product.Quantity);
        Commit(batch);

        confirmedFailure = terminal == "failure";
        var end = RunOperation(new(terminal, "period-3"), "seven");
        Assert.Equal(NativeCraftingCompletionKind.Activity, Assert.Single(end.Invocations).Completion);
        Assert.Empty(end.NextActivity!.Intermediates);
        Assert.Equal("closed", end.NextActivity.Lifecycle);
        Assert.Single(end.Products);
        Assert.Single(end.IntermediateUses!);
        if (terminal != "finish") Assert.Single(end.PublishedIntermediates!);
        else Assert.Empty(end.PublishedIntermediates ?? []);
        if (terminal == "failure")
            Assert.Contains(end.RequirementOutcomes!, o => o.RequirementId == "complete" && o.Satisfied == false);
        Assert.Equal(1, setupChecks);
        Commit(end);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(end.Request).Status);
        // A fresh operation identity is not permission to repeat a terminal completion.
        var repeatedCompletion = RunOperation(new(terminal, "period-4"), "after-close", NativeCraftingPlanStatus.Unresolved);
        Assert.Empty(repeatedCompletion.Resources);
        Assert.Empty(repeatedCompletion.Products);
        Assert.Null(repeatedCompletion.NextActivity);

        NativeCraftingPlan RunOperation(Operation operation, string occurrence,
            NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Resolved)
        {
            _request = _request with { OperationId = Guid.NewGuid(), ActivityRevision = _authority.Context.Activity?.Revision };
            _authority.Context = _authority.Context with {
                Inputs = [new("root", "operation", "proof-" + occurrence, NativeCraftingInputOrigin.VerifiedEvent,
                    Json(operation), ParticipantRole: "crafter", CharacterId: "character",
                    OccurrenceId: occurrence, EventId: "event-" + occurrence)]
            };
            var plan = framework.Resolve(_request);
            Assert.Equal(status, plan.Status);
            return plan;
        }
    }

    private static Progress ReadProgress(NativeCraftingActivityState? activity) =>
        activity is null ? new([], new(0, 0), 0) : activity.Progress.Deserialize<Progress>()!;

    private static (Operation Operation, string Occurrence)? ReadOperation(NativeCraftingScope scope, bool planning)
    {
        var occurrence = scope.InputOccurrences("operation").SingleOrDefault();
        if (occurrence is null) return null;
        var input = planning ? scope.InspectInput("operation", occurrence.OccurrenceId, WorkBinding)
            : scope.GetInput("operation", occurrence.OccurrenceId, WorkBinding);
        if (input is null || input.Origin != NativeCraftingInputOrigin.VerifiedEvent) return null;
        var operation = input.Value.Deserialize<Operation>();
        return operation is null ? null : (operation, occurrence.OccurrenceId);
    }

    private static NativeCraftingParameterResult ReadStageParameters(NativeCraftingScope scope)
    {
        var policy = new NativeCraftingRecipeDefinitionPolicy(Descriptor(["persistent", "stages"], ["facility"]));
        return NativeCraftingRecipeParameters.Resolve(scope,
            [new("persistent", JsonValueKind.True, true), policy.StageRule("stages", true)]);
    }

    private static NativeCraftingRecipeStageDefinition[]? ReadStages(NativeCraftingScope scope)
    {
        var parameters = ReadStageParameters(scope);
        return parameters.Resolved && NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(
            parameters.Values["stages"], out var stages) ? stages : null;
    }

    private static IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanOperation(NativeCraftingScope scope)
    {
        if (scope.Context.Activity?.Lifecycle == "closed") return null;
        var verified = ReadOperation(scope, true);
        var stages = ReadStages(scope);
        return verified is { } value && stages is not null ? Checkpoints(value.Operation, value.Occurrence,
            ReadProgress(scope.Context.Activity), stages) : null;
    }

    private static IReadOnlyList<NativeCraftingRequirementCheckpoint>? Checkpoints(
        Operation operation, string occurrence, Progress progress, NativeCraftingRecipeStageDefinition[] stages)
    {
        var ready = NativeCraftingRecipeStages.Ready(stages.Select(s =>
            new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), progress.Completed);
        if (!ready.Resolved) return null;
        var result = new List<NativeCraftingRequirementCheckpoint> {
            new(NativeCraftingRequirementPhase.Execution, operation.Period, "period") };
        if (operation.Action is "refine" or "shape")
        {
            if (!ready.Ready.Contains(operation.Action)) return null;
            result.Add(new(NativeCraftingRequirementPhase.Stage, "stage-" + operation.Action, operation.Action));
        }
        else if (operation.Action == "work")
        {
            if (!ready.Ready.Contains("assemble")) return null;
            var target = stages.SingleOrDefault(s => s.Id == "assemble")?.Work;
            if (target is null) return null;
            var work = NativeCraftingRecipeStages.Advance(target, progress.Work, operation.Elapsed,
                operation.Attended, operation.Labor ?? []);
            if (!work.Resolved) return null;
            if (work.TargetsMet) result.Add(new(NativeCraftingRequirementPhase.Stage, "stage-assemble", "assemble"));
        }
        else if (operation.Action is "batch" or "finish" or "abandon" or "failure")
        {
            if ((operation.Action is "batch" or "finish") && !progress.Completed.Contains("assemble"))
                return null;
            result.Add(new(NativeCraftingRequirementPhase.Completion, "complete-" + occurrence,
                CompletionBoundary: operation.Action == "batch" ?
                    NativeCraftingCompletionKind.Batch : NativeCraftingCompletionKind.Activity));
        }
        else return null;
        return result;
    }

    private static NativeCraftingStep ResolveOperation(NativeCraftingScope scope)
    {
        if (scope.Context.Activity?.Lifecycle == "closed")
            return Stop(NativeCraftingPlanStatus.Unresolved, "closed-activity");
        var verified = ReadOperation(scope, false);
        if (verified is not { } value) return Stop(NativeCraftingPlanStatus.Unresolved, "operation");
        var operation = value.Operation;
        var progress = ReadProgress(scope.Context.Activity);
        var stages = ReadStages(scope);
        var checkpoints = stages is null ? null : Checkpoints(operation, value.Occurrence, progress, stages);
        if (checkpoints is null) return Stop(NativeCraftingPlanStatus.Unresolved, "checkpoints");
        var outcomes = NativeCraftingRecipeRequirements.EvaluateDue(scope, checkpoints);
        if (outcomes.Any(o => o.Satisfied is null))
            return Stop(NativeCraftingPlanStatus.Unresolved, "requirement");
        if (outcomes.Any(o => o.Satisfied == false &&
            !(operation.Action == "failure" && o.RequirementId == "complete")))
            return Stop(NativeCraftingPlanStatus.Ineligible, "requirement");
        if (operation.Action == "failure" && !outcomes.Any(o => o.RequirementId == "complete" && o.Satisfied == false))
            return Stop(NativeCraftingPlanStatus.Unresolved, "failure-unconfirmed");
        var resources = new List<NativeCraftingResourceUse>();
        if (scope.InitiationOutcomes.Any(NativeCraftingRecipeRequirements.NewlySatisfied))
            resources.Add(new("setup-fuel", "fuel", 1));
        if (outcomes.Any(o => o.RequirementId == "fuel" && NativeCraftingRecipeRequirements.NewlySatisfied(o)))
            resources.Add(new("fuel-" + operation.Period, "fuel", 1));
        var products = new List<NativeCraftingProduct>();
        var intermediateUses = new List<NativeCraftingIntermediateUse>();
        var transfers = new List<NativeCraftingIntermediateTransfer>();
        var boundary = NativeCraftingCompletionKind.Operation;
        var closed = false;
        switch (operation.Action)
        {
            case "refine":
                var ore = NativeCraftingRecipeMaterials.Plan(scope, [new("ore", 2, new(Definitions: [Ore]))],
                    [new("ore", "refine-ore", "ore", 2)]);
                if (ore.Status != NativeCraftingPlanStatus.Resolved) return Stop(ore.Status, ore.Issue!);
                resources.AddRange(ore.Resources);
                products.Add(new("blank", Blank, 2, NativeCraftingProductKind.Intermediate,
                    [new("refined", Strength, "refining-event", Json(7))], []));
                progress = progress with { Completed = [.. progress.Completed, "refine"] };
                boundary = NativeCraftingCompletionKind.Stage;
                break;
            case "shape":
                progress = progress with { Completed = [.. progress.Completed, "shape"] };
                boundary = NativeCraftingCompletionKind.Stage;
                break;
            case "work":
                var target = stages!.SingleOrDefault(s => s.Id == "assemble")?.Work;
                if (target is null) return Stop(NativeCraftingPlanStatus.Unresolved, "work-target");
                var work = NativeCraftingRecipeStages.Advance(target, progress.Work,
                    operation.Elapsed, operation.Attended, operation.Labor ?? []);
                if (!work.Resolved) return Stop(NativeCraftingPlanStatus.Unresolved, "work");
                progress = progress with { Work = work.Amount! };
                if (work.TargetsMet)
                {
                    progress = progress with { Completed = [.. progress.Completed, "assemble"] };
                    boundary = NativeCraftingCompletionKind.Stage;
                }
                break;
            case "batch":
                transfers.Add(new("batch-use-" + value.Occurrence, "root", "blank", 1, "batch-" + value.Occurrence));
                progress = progress with { Batches = progress.Batches + 1 };
                boundary = NativeCraftingCompletionKind.Batch;
                break;
            case "finish":
                var remaining = scope.Intermediates.Single().Product.Quantity;
                var material = NativeCraftingRecipeMaterials.Plan(scope, [new("blank", remaining, new(Definitions: [Blank]))],
                    [new("blank", "assemble-blank", "blank", remaining, ProducerInvocationId: "root")]);
                if (material.Status != NativeCraftingPlanStatus.Resolved) return Stop(material.Status, material.Issue!);
                intermediateUses.AddRange(material.IntermediateUses);
                var property = NativeCraftingRecipeMaterials.SelectProperty(material, "assemble-blank", "refined", "result");
                if (property is null) return Stop(NativeCraftingPlanStatus.Unresolved, "property");
                products.Add(new("finished", Ref("finished"), 1, NativeCraftingProductKind.Final, [property], []));
                boundary = NativeCraftingCompletionKind.Activity;
                closed = true;
                break;
            case "abandon":
            case "failure":
                foreach (var stock in scope.Intermediates)
                    transfers.Add(new("salvage-" + stock.Product.ProductId, stock.InvocationId, stock.Product.ProductId,
                        stock.Product.Quantity, "preserved-" + stock.Product.ProductId));
                boundary = NativeCraftingCompletionKind.Activity;
                closed = true;
                break;
        }
        return new(NativeCraftingPlanStatus.Resolved, operation.Action, resources, products, [],
            ActivityUpdate: new(closed ? "closed" : "working", 1, Json(progress)),
            IntermediateUses: intermediateUses, Completion: boundary, IntermediateTransfers: transfers);
    }

    private void Commit(NativeCraftingPlan plan)
    {
        // Synthetic host persistence: apply only verified consequence plans.
        var holdings = _authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
        foreach (var use in plan.Resources)
            holdings[use.HoldingId] = holdings[use.HoldingId] with {
                AvailableQuantity = holdings[use.HoldingId].AvailableQuantity - use.ConsumedQuantity };
        _authority.Context = _authority.Context with {
            Activity = plan.NextActivity, Holdings = holdings,
            CommittedOperations = _authority.Context.CommittedOperations.Append(plan.Request.OperationId).ToHashSet(),
            PriorInputEventUses = (_authority.Context.PriorInputEventUses ?? []).Concat(plan.InputEventUses ?? []).ToArray()
        };
    }

    [Theory]
    [InlineData("success", NativeCraftingPlanStatus.Resolved, true)]
    [InlineData("failed-check", NativeCraftingPlanStatus.Resolved, false)]
    [InlineData("retry-blocked", NativeCraftingPlanStatus.Ineligible, null)]
    [InlineData("retry-unknown", NativeCraftingPlanStatus.Unresolved, null)]
    [InlineData("retry-permitted", NativeCraftingPlanStatus.Resolved, true)]
    [InlineData("wrong-origin", NativeCraftingPlanStatus.Ineligible, null)]
    [InlineData("unknown-origin", NativeCraftingPlanStatus.Unresolved, null)]
    public void RelicAssemblyUsesMatchingHoldingsAndConditionalRetry(
        string scenario, NativeCraftingPlanStatus expected, bool? assembled)
    {
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement>());
        var procedure = new Procedure(Descriptor([], []), scope =>
        {
            // Synthetic independently verified check and history evidence.
            // The helper must ignore the caller's legacy aggregate fragment list.
            var attempt = new NativeRelicAssemblyRequest(
                new("site-a", false, null, 2,
                    [new("unrelated-site", true, 100)], true, true, true, 2),
                HistoryCheckTotal: scenario == "failed-check" ? 10 : 16,
                PreviousAttemptFailed: scenario.StartsWith("retry-", StringComparison.Ordinal),
                AdditionalMatchingFragmentsSinceFailure: scenario == "retry-unknown" ? null :
                    scenario == "retry-permitted" ? 1 : 0);
            var relic = NativeCraftingRecipeRelic.Resolve(scope, attempt, [Ore],
                [new("fragments", "fragment-use", "ore", 2)], allocation =>
                    scenario == "unknown-origin" ? null : new(allocation.MaterialId,
                        allocation.ProducerInvocationId, Ore, "fragment-origin",
                        ProvenanceIds: [scenario == "wrong-origin" ? "site-b" : "site-a"]));
            Assert.Equal(assembled, relic.Assembled);
            if (relic.Status != NativeCraftingPlanStatus.Resolved)
            {
                Assert.Null(relic.Materials);
                return Stop(relic.Status, relic.Reasons.First());
            }
            // Authored fixture policy retains fragments on confirmed failure.
            return new(NativeCraftingPlanStatus.Resolved, relic.Assembled == true ? "restored" : "failed",
                relic.Assembled == true ? relic.Materials!.Resources : [],
                relic.Assembled == true ? [new("relic", Ref("relic"), 1, NativeCraftingProductKind.Final, [], [])] : [],
                [], Completion: NativeCraftingCompletionKind.Invocation);
        });
        var plan = new NativeCraftingFramework(_catalog, _authority, [procedure]).Resolve(_request);
        Assert.Equal(expected, plan.Status);
        if (assembled == true)
        {
            Assert.Equal(2L, Assert.Single(plan.Resources).ConsumedQuantity);
            Assert.Single(plan.Products);
        }
        else
        {
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.Products);
        }
    }

    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("overdraw", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("wrong-spell", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("wrong-actor", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("replayed-spell", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("missing-pool", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("prior-spend", NativeCraftingPlanStatus.Ineligible)]
    public void AuthoredPoolCostsUseVerifiedBalancesAndSpellIdentity(string scenario, NativeCraftingPlanStatus expected)
    {
        var spell = Ref("spell.test");
        var descriptor = Descriptor(["pools"], []);
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor);
        NativeCraftingRecipePoolRequirement[] costs = [
            new("fee", "crafter", "currency.copper", 3),
            new("labor", "crafter", "currency.copper", scenario == "overdraw" ? 5 : 2),
            new("ritual", "helper", "spell-slot.1", 1, Spell: spell)
        ];
        if (scenario == "replayed-spell")
            costs = [.. costs, new("ritual-again", "helper", "spell-slot.1", 1, Spell: spell)];
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["pools"] = NativeCraftingRecipeDefinitionCodec.Encode(costs)
        });
        _authority.Context = _authority.Context with {
            ResourcePools = scenario == "missing-pool" ? [] : [
                new("character", new("currency.copper", 10, 6, "unsupported"), "money"),
                new("assistant", new("spell-slot.1", 3, 3, "long-rest", 1), "slots")],
            SpellExpenditures = [new("cast", "assistant", "spell-slot.1", 1,
                scenario == "wrong-spell" ? Ref("spell.other") : spell, "spell-proof")]
        };
        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.PoolRule("pools", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipePoolRequirement[]>(
                    parameters.Values["pools"], out var authored))
                return Stop(NativeCraftingPlanStatus.Unresolved, "pool-parameters");
            if (scenario == "prior-spend" && !scope.RecordExpenditures(spends:
                [new("prior", "character", "currency.copper", 2)]))
                return Stop(NativeCraftingPlanStatus.Unresolved, "prior");
            NativeCraftingRecipePoolAllocation[] allocations = [
                new("fee", "pay", "character", 3),
                new("labor", "pay-labor", "character", scenario == "overdraw" ? 5 : 2),
                new("ritual", "ritual-slot", scenario == "wrong-actor" ? "character" : "assistant", 1, "cast")
            ];
            if (scenario == "replayed-spell")
                allocations = [.. allocations, new("ritual-again", "second-slot", "assistant", 1, "cast")];
            var plan = NativeCraftingRecipePools.Plan(scope, authored!, allocations);
            return plan.Status == NativeCraftingPlanStatus.Resolved ?
                new(NativeCraftingPlanStatus.Resolved, "complete", [], [], [], PoolSpends: plan.Spends,
                    Completion: NativeCraftingCompletionKind.Invocation) :
                Stop(plan.Status, plan.Issue!);
        });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(result.PoolChanges ?? []);
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            return;
        }
        Assert.Equal(3, result.PoolChanges!.Count);
        Assert.Equal(1, result.PoolChanges[1].Change.Current);
        Assert.Equal(2, result.PoolChanges[2].Change.Current);
        Assert.Equal(spell, result.PoolChanges[2].Spell!.Spell);
    }

    [Theory]
    [InlineData("valid", "eligible")]
    [InlineData("wrong-revision", "unresolved")]
    [InlineData("wrong-source", "ineligible")]
    [InlineData("stale-instructor", "unresolved")]
    [InlineData("unknown-instructor", "unresolved")]
    [InlineData("low-instructor-level", "ineligible")]
    [InlineData("replay", "ineligible")]
    [InlineData("unknown-history", "unresolved")]
    [InlineData("already-known", "ineligible")]
    [InlineData("unauthorized", "ineligible")]
    [InlineData("specialized-advancement", "ineligible")]
    [InlineData("unavailable-definition", "unresolved")]
    public void AcquisitionRequiresExactActorTrainerDefinitionAndEvent(string scenario, string expected)
    {
        _authority.Definition = scenario == "unavailable-definition" ? null :
            new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement>());
        var participants = _authority.Context.Participants.ToDictionary(p => p.Key, p => p.Value);
        var instructor = participants["assistant"];
        participants["assistant"] = instructor with {
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.smithing"] = new(scenario == "low-instructor-level" ? 1 : 3)
            }
        };
        _authority.Context = _authority.Context with { Participants = participants };
        var policy = new NativeCraftingRecipeLearningPolicy(Recipe, "competency.smithing", 2, false,
            [NativeRecipeAcquisitionKind.Trainer, NativeRecipeAcquisitionKind.FundamentalAdvancement]);
        bool advancement = scenario == "specialized-advancement";
        var evidence = new NativeCraftingRecipeAcquisitionEvidence(
            scenario == "wrong-revision" ? Recipe with { Revision = "2" } : Recipe,
            "character", 4, advancement ? NativeRecipeAcquisitionKind.FundamentalAdvancement :
                NativeRecipeAcquisitionKind.Trainer, "learn-event", "learning-proof",
            scenario != "unauthorized", advancement ? null : "assistant",
            advancement ? null : scenario == "stale-instructor" ? 1 : 2);
        NativeCraftingRecipeKnowledgeEvidence[]? trainerKnowledge = scenario == "unknown-instructor" ? null :
            [new("assistant", 2, scenario == "wrong-source" ? Recipe with { SourceId = "other" } : Recipe, "trainer-proof")];
        NativeCraftingRecipeKnowledgeEvidence[] learnerKnowledge = scenario == "already-known" ?
            [new("character", 4, Recipe, "prior-knowledge")] : [];
        IReadOnlySet<string>? events = scenario == "unknown-history" ? null :
            new HashSet<string>(scenario == "replay" ? ["learn-event"] : []);
        var result = NativeCraftingRecipeAcquisition.Evaluate(_catalog, _authority, _authority.Context,
            policy, evidence, learnerKnowledge, trainerKnowledge, committedAcquisitionEvents: events);
        Assert.Equal(expected, result.Status);
        if (expected == "eligible")
        {
            Assert.True(result.CanLearn);
            Assert.Equal(new NativeCraftingRecipeKnowledgeEvidence("character", 4, Recipe, "learning-proof"),
                result.KnowledgeCandidate);
            Assert.Equal("learn-event", result.EventId);
        }
        else
        {
            Assert.Null(result.KnowledgeCandidate);
            Assert.Null(result.EventId);
        }
    }

    [Theory]
    [InlineData("handoff", NativeCraftingPlanStatus.Resolved, true)]
    [InlineData("parallel", NativeCraftingPlanStatus.Resolved, true)]
    [InlineData("gap", NativeCraftingPlanStatus.Resolved, false)]
    [InlineData("unattended", NativeCraftingPlanStatus.Resolved, false)]
    [InlineData("missing", NativeCraftingPlanStatus.NeedsInput, null)]
    [InlineData("overlap", NativeCraftingPlanStatus.Unresolved, null)]
    [InlineData("stale-window", NativeCraftingPlanStatus.Unresolved, null)]
    [InlineData("wrong-context", NativeCraftingPlanStatus.Unresolved, null)]
    [InlineData("duplicate-event", NativeCraftingPlanStatus.Unresolved, null)]
    public void ContinuousAttendanceUsesBoundEvidenceAndRealElapsedCoverage(string scenario,
        NativeCraftingPlanStatus expected, bool? coverage)
    {
        var descriptor = Descriptor(["attendance"], []) with {
            InputKeys = new HashSet<string> { "attendance" }
        };
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor);
        var attendance = new NativeCraftingRecipeAttendancePolicy("crafter",
            MinimumConcurrentParticipants: 1, RequireContinuous: scenario != "unattended");
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["attendance"] = NativeCraftingRecipeDefinitionCodec.Encode(attendance)
        });
        NativeCraftingRecipeAttendanceSlice[] first = scenario switch {
            "parallel" => [new(0, 4, true)],
            "unattended" => [new(0, 2, true)],
            "overlap" => [new(0, 3, true), new(2, 4, true)],
            _ => [new(0, 3, true)]
        };
        NativeCraftingRecipeAttendanceSlice[] second = scenario switch {
            "parallel" => [new(2, 6, true)],
            "gap" => [new(4, 6, true)],
            "unattended" => [],
            _ => [new(3, 6, true)]
        };
        NativeCraftingVerifiedInput Input(string actor, string occurrence, string eventId,
            NativeCraftingRecipeAttendanceSlice[] slices, bool wrong = false) =>
            new("root", "attendance", "proof-" + occurrence, NativeCraftingInputOrigin.VerifiedEvent,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeAttendanceEvidence(slices)),
                ParticipantRole: "crafter", CharacterId: actor, OccurrenceId: occurrence, EventId: eventId,
                Context: new(MechanicalContext: Json(new { stage = "cure", start = 0L, end = wrong ? 5L : 6L })));
        _authority.Context = _authority.Context with {
            Roles = [new("crafter", "character"), new("crafter", "assistant")],
            Inputs = scenario == "missing" ? [Input("character", "a", "event-a", first)] : [
                Input("character", "a", "event-a", first),
                Input("assistant", "b", scenario == "duplicate-event" ? "event-a" : "event-b",
                    second, scenario == "wrong-context")]
        };

        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.AttendanceRule("attendance", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeAttendancePolicy>(
                    parameters.Values["attendance"], out var selected))
                return Stop(NativeCraftingPlanStatus.Unresolved, "attendance-parameters");
            var target = new NativeCraftingWorkTarget(scenario == "parallel" ? 8 : scenario == "unattended" ? 2 : 6,
                6, AllowsUnattendedElapsed: scenario == "unattended", AllowsCombinedLabor: true);
            var result = NativeCraftingRecipeAttendance.Claim(scope, selected!, target,
                new(0, 0), 0, 6, scenario == "stale-window" ? 1L : null,
                "attendance", "cure", [new("character", "a"), new("assistant", "b")]);
            if (result.Status == NativeCraftingPlanStatus.NeedsInput)
                return new(NativeCraftingPlanStatus.NeedsInput, "attendance", [], [], result.RequiredInputs);
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(result.Status, result.Issue!);
            Assert.Equal(coverage, result.ContinuousCoverage);
            if (scenario == "gap")
            {
                Assert.Null(result.Work);
                return new(NativeCraftingPlanStatus.Resolved, "confirmed-interruption", [], [], [],
                    Completion: NativeCraftingCompletionKind.Operation);
            }
            Assert.True(result.Work!.TargetsMet);
            Assert.Equal(6L, result.Work.Amount!.Elapsed);
            Assert.Equal(target.ActiveLabor, result.Work.Amount.ActiveLabor);
            return new(NativeCraftingPlanStatus.Resolved, "complete", [],
                [new("cured", Ref("cured"), 1, NativeCraftingProductKind.Final, [], [])], [],
                Completion: NativeCraftingCompletionKind.Invocation);
        });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (scenario is "handoff" or "parallel" or "unattended")
        {
            Assert.Single(result.Products);
            Assert.Equal(2, result.ConsumedInputs!.Count);
        }
        else Assert.Empty(result.Products);
        if (expected != NativeCraftingPlanStatus.Resolved) Assert.Empty(result.ConsumedInputs ?? []);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecipeSourceRejectsRetiredCompetencyProficiencyFlag(bool flag)
    {
        var recipe = new NativeCraftingRecipe(Recipe, "manufacturing",
            [new("qualification", new("competency", "competency.smithing", "crafter", 2))],
            new Dictionary<string, JsonElement>());
        var current = NativeCraftingRecipeDefinitionCodec.Encode(recipe);
        Assert.NotNull(NativeCraftingRecipeSources.ReadAuthorized(Recipe, current, _ => true));

        var obsolete = System.Text.Json.Nodes.JsonNode.Parse(current.GetRawText())!;
        obsolete["requirements"]![0]!["default"]!["requiresProficiency"] = flag;
        Assert.Null(NativeCraftingRecipeSources.ReadAuthorized(Recipe,
            JsonSerializer.SerializeToElement(obsolete), _ => true));
    }

    [Theory]
    [InlineData("native", NativeCraftingPlanStatus.Resolved)]
    [InlineData("table", NativeCraftingPlanStatus.Resolved)]
    [InlineData("foreign-scope", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("stale", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unauthorized", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unsupported", NativeCraftingPlanStatus.Unresolved)]
    public void NativeAndVerifiedTableRecipeDataResolveThroughSameRepresentation(
        string scenario, NativeCraftingPlanStatus expected)
    {
        var reference = scenario == "native" ? Ref("recipe") : Recipe;
        _request = _request with { Selection = new(Definition: reference) };
        var descriptor = Descriptor(["quantity"], []);
        NativeCraftingParameterRule[] rules = [new("quantity", JsonValueKind.Number, true,
            Validate: v => v.TryGetInt32(out var quantity) && quantity is > 0 and <= 4)];
        var authored = new NativeCraftingRecipe(scenario == "stale" ?
            reference with { Revision = "older" } : reference, "manufacturing", [],
            new Dictionary<string, JsonElement> { ["quantity"] = Json(scenario == "unsupported" ? 0 : 2) });
        var data = NativeCraftingRecipeDefinitionCodec.Encode(authored);
        bool ValidPolicy(NativeCraftingRecipe recipe) =>
            recipe.ProcedureId == descriptor.Id && NativeCraftingRecipeParameters.Resolve(recipe.Parameters, null, rules).Resolved;
        var trustedScope = new NativeTableDecisionScope("campaign", "campaign-a");
        var target = new NativeTableDecisionTarget("recipe", reference.DefinitionId);
        var decision = new NativeTableRuleDecision("decision-1", new("dm", "authorization"),
            scenario == "foreign-scope" ? new("campaign", "campaign-b") : trustedScope, target, data);
        _authority.Definition = scenario == "native" ?
            NativeCraftingRecipeSources.ReadAuthorized(reference, data, ValidPolicy) :
            NativeCraftingRecipeSources.ReadTableDecision(reference, trustedScope, target, decision,
                (loaded, scope, requested) => scenario != "unauthorized" &&
                    loaded == decision && scope == trustedScope && requested == reference, ValidPolicy);

        var handler = new Procedure(descriptor, scope =>
        {
            var configuration = NativeCraftingRecipeParameters.Resolve(scope, rules);
            if (!configuration.Resolved) return Stop(NativeCraftingPlanStatus.Unresolved, "parameters");
            return new(NativeCraftingPlanStatus.Resolved, "complete", [],
                [new("result", Ref("item"), configuration.Values["quantity"].GetInt32(),
                    NativeCraftingProductKind.Final, [], [])], [], Completion: NativeCraftingCompletionKind.Invocation);
        });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(reference, Assert.Single(result.Invocations).Definition);
            Assert.Equal(2L, Assert.Single(result.Products).Quantity);
        }
        else Assert.Empty(result.Products);
    }

    [Theory]
    [InlineData("captured", NativeCraftingPlanStatus.Resolved)]
    [InlineData("dynamic", NativeCraftingPlanStatus.Resolved)]
    [InlineData("unsupported-dynamic", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("wrong-contributor", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unknown-value", NativeCraftingPlanStatus.Unresolved)]
    public void CreatorPropertiesCaptureByDefaultAndExplicitlyBindDynamicValues(string scenario,
        NativeCraftingPlanStatus expected)
    {
        var descriptor = Descriptor(["products"], []) with { ContributionKeys = new HashSet<string> { "finish" } };
        var supported = new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            ["creator-level"] = []
        };
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor,
            propertyMechanics: supported,
            dynamicCreatorPropertyMechanics: scenario == "unsupported-dynamic" ? null : supported);
        var authored = new NativeCraftingRecipePropertyDefinition("creator", Creator,
            new("creator-level"), Dynamic: scenario is "dynamic" or "unsupported-dynamic");
        var product = new NativeCraftingRecipeProductDefinition("result", Ref("result"),
            1, NativeCraftingProductKind.Final, [authored]);
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new[] { product })
        });
        _authority.Context = _authority.Context with {
            Contributions = [new("root", "finish", "helper", "assistant", "contributor-proof")]
        };
        JsonElement? ResolveValue(NativeCraftingParticipant actor) =>
            scenario == "unknown-value" || !actor.Competencies.TryGetValue("competency.tinkering", out var level)
                ? null : Json(level.Ranks);
        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.ProductRule("products", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(
                    parameters.Values["products"], out var products))
                return Stop(NativeCraftingPlanStatus.Unresolved, "products");
            var built = policy.BuildProduct(products!.Single(), "result", (definition, _) =>
                NativeCraftingRecipeCreatorProperties.Create(scope, definition, "helper",
                    scenario == "wrong-contributor" ? "character" : "assistant", ResolveValue, "finish"));
            return built is null ? Stop(NativeCraftingPlanStatus.Unresolved, "creator-property") :
                new(NativeCraftingPlanStatus.Resolved, "created", [], [built], [],
                    Completion: NativeCraftingCompletionKind.Invocation);
        });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(result.Products);
            return;
        }
        var property = Assert.Single(Assert.Single(result.Products).Properties);
        var creator = _authority.Context.Participants["assistant"];
        var later = creator with {
            StateRevision = creator.StateRevision + 1, EvidenceId = "later-proof",
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.tinkering"] = new(5)
            }
        };
        Assert.Equal("actor-assistant", property.SourceOccurrenceId);
        if (scenario == "captured")
        {
            Assert.Equal(3, property.Value!.Value.GetInt32());
            Assert.Null(NativeCraftingRecipeCreatorProperties.ResolveDynamic(property, authored, Recipe, later, ResolveValue));
        }
        else
        {
            Assert.Equal("assistant", NativeCraftingRecipeCreatorProperties.ReadBinding(property, authored)!.CharacterId);
            Assert.Equal(5, NativeCraftingRecipeCreatorProperties.ResolveDynamic(property, authored, Recipe, later, ResolveValue)!.Value.GetInt32());
            Assert.Null(NativeCraftingRecipeCreatorProperties.ResolveDynamic(property, authored,
                Recipe with { Revision = "2" }, later, ResolveValue));
            Assert.Null(NativeCraftingRecipeCreatorProperties.ResolveDynamic(property, authored, Recipe,
                later with { CharacterId = "other" }, ResolveValue));
            Assert.Null(NativeCraftingRecipeCreatorProperties.ResolveDynamic(property, authored, Recipe, null, ResolveValue));
        }
    }

    [Theory]
    [InlineData("qualified", NativeCraftingPlanStatus.Resolved)]
    [InlineData("not-proficient", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("unknown-skill", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("missing-facility", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("no-facility", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("wrong-facility-context", NativeCraftingPlanStatus.Unresolved)]
    public void NativeSkillAndBoundFacilityQualificationsRemainIndependentOfPerformance(
        string scenario, NativeCraftingPlanStatus expected)
    {
        var descriptor = Descriptor([], ["skill-proficiency", "facility"]) with {
            InputKeys = new HashSet<string> { "access" }
        };
        var participants = _authority.Context.Participants.ToDictionary(p => p.Key, p => p.Value);
        var character = participants["character"];
        participants["character"] = character with {
            Character = character.Character with {
                Skills = new Dictionary<string, NativeSkillTraining> {
                    ["skill.history"] = new(Proficient: scenario != "not-proficient",
                        MiscModifier: scenario == "not-proficient" ? 20 : 0)
                },
                AbilityScores = new Dictionary<string,int> { ["intelligence"] = 10 }
            }
        };
        _authority.Definition = new(Recipe, "manufacturing", [
            new("history", new("skill-proficiency",
                scenario == "unknown-skill" ? "skill.missing" : "skill.history", "crafter")),
            new("facility", new("facility", "workshop", "crafter"))
        ], new Dictionary<string, JsonElement>());
        var mechanical = Json(new { facility = "workshop" });
        _authority.Context = _authority.Context with {
            Participants = participants,
            Inputs = scenario == "missing-facility" ? null : [
                new("root", "access", "facility-proof", NativeCraftingInputOrigin.VerifiedEvent,
                    Json(scenario != "no-facility"), ParticipantRole: "crafter",
                    CharacterId: "character", OccurrenceId: "access-1", EventId: "facility-event",
                    Context: new("facility", "gate", MechanicalContext:
                        scenario == "wrong-facility-context" ? Json(new { facility = "other" }) : mechanical))
            ]
        };
        var handler = new Procedure(descriptor, _ =>
            new(NativeCraftingPlanStatus.Resolved, "complete", [],
                [new("result", Ref("result"), 1, NativeCraftingProductKind.Final, [], [])], [],
                Completion: NativeCraftingCompletionKind.Invocation),
            Requirement: (scope, requirement, actors, occurrence) =>
                requirement.MechanicKey switch {
                    "skill-proficiency" => NativeCraftingRecipeQualifications.SkillProficiency(scope, requirement, actors),
                    "facility" => NativeCraftingRecipeQualifications.VerifiedFact(requirement, actors,
                        occurrence, "access", "access-1", mechanical, "character"),
                    _ => new(null)
                });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Single(result.Products);
            Assert.Single(result.ConsumedInputs!);
        }
        else
        {
            Assert.Empty(result.Products);
            Assert.Empty(result.Resources);
            Assert.Empty(result.ConsumedInputs ?? []);
        }
    }

    [Theory]
    [InlineData("full", 12, 6, true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("partial-overlap", 4, 2, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("continuous-gap", 0, 0, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("passive-presence", 6, 6, true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("single-present", 0, 0, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("unattended", 4, 6, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("unattended-alone", 0, 6, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("no-combined-labor", 0, 0, true, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("missing", 0, 0, false, NativeCraftingPlanStatus.NeedsInput)]
    public void MinimumConcurrentAttendanceGatesOnlyParticipationDependentProgress(
        string scenario, long labor, long elapsed, bool continuous, NativeCraftingPlanStatus expected)
    {
        var descriptor = Descriptor(["attendance"], []) with {
            InputKeys = new HashSet<string> { "attendance" }
        };
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor);
        var attendance = new NativeCraftingRecipeAttendancePolicy("crafter", 2,
            RequireContinuous: scenario == "continuous-gap");
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["attendance"] = NativeCraftingRecipeDefinitionCodec.Encode(attendance)
        });
        NativeCraftingRecipeAttendanceSlice[] first =
            scenario is "partial-overlap" or "continuous-gap" or "unattended" ? [new(0, 4, true)] : [new(0, 6, true)];
        NativeCraftingRecipeAttendanceSlice[] second = scenario switch {
            "partial-overlap" or "continuous-gap" or "unattended" => [new(2, 6, true)],
            "passive-presence" => [new(0, 6, false)],
            "single-present" or "unattended-alone" => [],
            _ => [new(0, 6, true)]
        };
        NativeCraftingVerifiedInput Input(string actor, string occurrence,
            NativeCraftingRecipeAttendanceSlice[] slices) =>
            new("root", "attendance", "proof-" + occurrence, NativeCraftingInputOrigin.VerifiedEvent,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeAttendanceEvidence(slices)),
                ParticipantRole: "crafter", CharacterId: actor, OccurrenceId: occurrence, EventId: "event-" + occurrence,
                Context: new(MechanicalContext: Json(new { stage = "work", start = 0L, end = 6L })));
        _authority.Context = _authority.Context with {
            Roles = [new("crafter", "character"), new("crafter", "assistant")],
            Inputs = scenario == "missing" ? [Input("character", "a", first)] :
                [Input("character", "a", first), Input("assistant", "b", second)]
        };
        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.AttendanceRule("attendance", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeAttendancePolicy>(
                    parameters.Values["attendance"], out var selected))
                return Stop(NativeCraftingPlanStatus.Unresolved, "attendance-parameters");
            var target = new NativeCraftingWorkTarget(20, 20,
                AllowsUnattendedElapsed: scenario is "unattended" or "unattended-alone",
                AllowsCombinedLabor: scenario is not ("no-combined-labor" or "passive-presence"));
            var result = NativeCraftingRecipeAttendance.Claim(scope, selected!, target,
                new(0, 0), 0, 6, null, "attendance", "work",
                [new("character", "a"), new("assistant", "b")]);
            if (result.Status == NativeCraftingPlanStatus.NeedsInput)
            {
                Assert.Null(result.ContinuousCoverage);
                Assert.Null(result.Work);
                return new(NativeCraftingPlanStatus.NeedsInput, "attendance", [], [], result.RequiredInputs);
            }
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(result.Status, result.Issue!);
            Assert.Equal(continuous, result.ContinuousCoverage);
            if (scenario == "continuous-gap")
            {
                Assert.Null(result.Work);
                Assert.Equal("continuous-attendance-unmet", result.Issue);
            }
            else
            {
                Assert.Equal(new NativeCraftingWorkAmount(labor, elapsed), result.Work!.Amount);
                Assert.False(result.Work.TargetsMet);
            }
            return new(NativeCraftingPlanStatus.Resolved, "work", [], [], [],
                Completion: NativeCraftingCompletionKind.Operation);
        });
        var plan = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, plan.Status);
        Assert.Empty(plan.Products);
        if (expected != NativeCraftingPlanStatus.Resolved)
            Assert.Empty(plan.ConsumedInputs ?? []);
    }

    [Theory]
    [InlineData("property", NativeCraftingPlanStatus.Resolved)]
    [InlineData("property-facts", NativeCraftingPlanStatus.Resolved)]
    [InlineData("property-missing", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("property-mismatch", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("provenance", NativeCraftingPlanStatus.Resolved)]
    [InlineData("provenance-missing", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("provenance-mismatch", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("source", NativeCraftingPlanStatus.Resolved)]
    [InlineData("combined", NativeCraftingPlanStatus.Resolved)]
    [InlineData("combined-mismatch", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("definition", NativeCraftingPlanStatus.Resolved)]
    [InlineData("category", NativeCraftingPlanStatus.Resolved)]
    [InlineData("alternative", NativeCraftingPlanStatus.Resolved)]
    [InlineData("unauthorized-alternative", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unrestricted", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("empty-dimension", NativeCraftingPlanStatus.Unresolved)]
    public void MaterialSelectorSupportsAnyVerifiedRestrictiveDimension(string scenario,
        NativeCraftingPlanStatus expected)
    {
        var descriptor = Descriptor(["materials"], []);
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor);
        var selector = scenario switch {
            "property" or "property-facts" or "property-missing" or "property-mismatch" =>
                new NativeCraftingMaterialSelector(RequiredProperties: [Strength]),
            "provenance" or "provenance-missing" or "provenance-mismatch" =>
                new(ProvenanceIds: ["mine-a"]),
            "source" => new(SourceIds: ["fixture"]),
            "combined" or "combined-mismatch" => new(Categories: ["metal", "stone"],
                SourceIds: ["fixture"], ProvenanceIds: ["mine-a"], RequiredProperties: [Strength]),
            "definition" or "alternative" or "unauthorized-alternative" => new(Definitions: [Ore]),
            "category" => new(Categories: ["metal"]),
            "empty-dimension" => new(RequiredProperties: []),
            _ => new()
        };
        var requirements = new NativeCraftingMaterialRequirement[] {
            new("metal", 1, selector, Alternatives: scenario is "alternative" or "unauthorized-alternative" ?
                new Dictionary<string, NativeCraftingMaterialSelector> {
                    ["other"] = new(RequiredProperties: [Strength])
                } : null)
        };
        var holding = scenario is "property-facts" or "property-missing" or "property-mismatch" or "definition" ? "ore" : "alloy";
        var definition = holding == "ore" ? Ore : Alloy;
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(requirements)
        });
        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.MaterialRule("materials", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                    parameters.Values["materials"], out var authored))
                return Stop(NativeCraftingPlanStatus.Unresolved, "materials");
            var plan = NativeCraftingRecipeMaterials.Plan(scope, authored!, [
                new("metal", "material-use", holding, 1, OptionId:
                    scenario == "alternative" ? "other" : scenario == "unauthorized-alternative" ? "unknown" : "default")
            ], a => new(a.MaterialId, a.ProducerInvocationId, definition, "facts",
                Categories: ["metal"],
                ProvenanceIds: scenario == "provenance-missing" ? null :
                    scenario is "provenance-mismatch" or "combined-mismatch" ? ["mine-b"] : ["mine-a"],
                Properties: scenario == "property-missing" ? null :
                    scenario == "property-mismatch" ? [] : [Strength]));
            return plan.Status == NativeCraftingPlanStatus.Resolved ?
                new(NativeCraftingPlanStatus.Resolved, "complete", plan.Resources, [], [],
                    Completion: NativeCraftingCompletionKind.Operation) :
                Stop(plan.Status, plan.Issue!);
        });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected == NativeCraftingPlanStatus.Resolved) Assert.Single(result.Resources);
        else Assert.Empty(result.Resources);
    }

    private sealed record AttendanceProgress(NativeCraftingWorkAmount Work, long End);

    [Fact]
    public void PersistentAttendanceResumesWithoutOverlappingOrReplayingCreditedIntervals()
    {
        var descriptor = Descriptor([], []) with {
            InputKeys = new HashSet<string> { "attendance" },
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "working")]
        };
        _request = _request with { ActivityId = "attendance-work" };
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement>());
        _authority.Context = _authority.Context with {
            ActivityId = "attendance-work",
            Roles = [new("crafter", "character"), new("crafter", "assistant")]
        };
        long start = 0, end = 4;
        string attempt = "first";
        var handler = new Procedure(descriptor, scope =>
        {
            var previous = scope.Context.Activity?.Progress.Deserialize<AttendanceProgress>();
            var result = NativeCraftingRecipeAttendance.Claim(scope, new("crafter", 2),
                new(20, 20, AllowsCombinedLabor: true),
                previous?.Work ?? new(0, 0), start, end, previous?.End,
                "attendance", "forge", [new("character", attempt + "-a"), new("assistant", attempt + "-b")]);
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(result.Status, result.Issue ?? "attendance-unresolved");
            return new(NativeCraftingPlanStatus.Resolved, "working", [], [], [],
                ActivityUpdate: new("working", 1, Json(new AttendanceProgress(result.Work!.Amount!, end))),
                Completion: NativeCraftingCompletionKind.Operation);
        }, _ => NativeCraftingExecutionKind.Persistent);
        var framework = new NativeCraftingFramework(_catalog, _authority, [handler]);
        NativeCraftingPlan Run(long from, long to, string occurrence, string eventPrefix,
            NativeCraftingRecipeAttendanceSlice[] first, NativeCraftingRecipeAttendanceSlice[] second)
        {
            start = from; end = to; attempt = occurrence;
            _request = _request with { OperationId = Guid.NewGuid(), ActivityRevision = _authority.Context.Activity?.Revision };
            NativeCraftingVerifiedInput Input(string actor, string suffix, NativeCraftingRecipeAttendanceSlice[] slices) =>
                new("root", "attendance", "proof-" + occurrence + suffix, NativeCraftingInputOrigin.VerifiedEvent,
                    NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeAttendanceEvidence(slices)),
                    ParticipantRole: "crafter", CharacterId: actor, OccurrenceId: occurrence + suffix,
                    EventId: eventPrefix + suffix, Context: new(MechanicalContext: Json(new { stage = "forge", start, end })));
            _authority.Context = _authority.Context with {
                Inputs = [Input("character", "-a", first), Input("assistant", "-b", second)]
            };
            return framework.Resolve(_request);
        }

        var first = Run(0, 4, "first", "event-first", [new(0, 4, true)], [new(2, 4, true)]);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Equal(new AttendanceProgress(new(4, 2), 4), first.NextActivity!.Progress.Deserialize<AttendanceProgress>());
        Commit(first);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(first.Request).Status);

        // An overlapping interval with fresh evidence is still not creditable.
        var overlap = Run(3, 5, "overlap", "event-overlap", [new(3, 5, true)], [new(3, 5, true)]);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, overlap.Status);
        Assert.Null(overlap.NextActivity);
        Assert.Empty(overlap.ConsumedInputs ?? []);

        // Gap between operations is interrupted time, not implicitly worked time.
        var resumed = Run(6, 9, "resumed", "event-resumed", [new(6, 9, true)], [new(6, 9, false)]);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, resumed.Status);
        Assert.Equal(new AttendanceProgress(new(7, 5), 9), resumed.NextActivity!.Progress.Deserialize<AttendanceProgress>());
        Commit(resumed);

        // A new occurrence cannot reuse a committed canonical event.
        var replay = Run(9, 10, "replay", "event-resumed", [new(9, 10, true)], [new(9, 10, true)]);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, replay.Status);
        Assert.Null(replay.NextActivity);
        Assert.Empty(replay.ConsumedInputs ?? []);
    }

    [Theory]
    [InlineData("explicit", NativeCraftingPlanStatus.Resolved)]
    [InlineData("ordinary-only", NativeCraftingPlanStatus.Resolved)]
    [InlineData("extract", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("denied", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("missing-selection", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("wrong-definition", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("split", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("multi-output-quantity", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unsupported", NativeCraftingPlanStatus.Unresolved)]
    public void RecipePropagationMovesOnlyExplicitIntactIntermediateOccurrences(string scenario,
        NativeCraftingPlanStatus expected)
    {
        var quirk = new NativeCraftingQuirkOccurrence("original-quirk", Ref("quirk"),
            "manufacturing", "producer", [new("original-effect", Ref("effect"), "original-quirk", Json("selected"))]);
        var ordinary = new NativeCraftingProperty("hardness", Strength, "material-origin", Json(7));
        var unrelated = new NativeCraftingQuirkOccurrence("unselected-quirk", Ref("other-quirk"),
            "manufacturing", "producer", []);
        var source = new NativeCraftingProduct("blank", Blank, scenario == "split" ? 2 : 1,
            NativeCraftingProductKind.Intermediate, [ordinary, .. quirk.Properties], [quirk, unrelated]);

        NativeCraftingRecipeQuirkPropagationRule[] rules = scenario is "ordinary-only" or "extract" ? [] :
            [new("keep", "blank", scenario == "wrong-definition" ? Ref("different") : quirk.Definition, "finished")];
        if (scenario == "duplicate") rules = [.. rules, new("again", "blank", quirk.Definition, "other")];
        var descriptor = Descriptor(["propagation"], []) with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "closed")],
            CompletionLifecycleStates = new HashSet<string> { "closed" }
        };
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor,
            allowQuirkPropagation: scenario != "unsupported");
        _request = _request with { ActivityId = "propagation" };
        _authority.Context = _authority.Context with { ActivityId = "propagation" };
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["propagation"] = NativeCraftingRecipeDefinitionCodec.Encode(rules)
        });
        var handler = new Procedure(descriptor, scope =>
        {
            if (scope.Context.Activity is null)
                return new(NativeCraftingPlanStatus.Resolved, "prepare", [], [source], [],
                    ActivityUpdate: new("working", 1, Json(new { stage = 1 })),
                    Completion: NativeCraftingCompletionKind.Stage);

            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.QuirkPropagationRule("propagation", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeQuirkPropagationRule[]>(
                    parameters.Values["propagation"], out var authored))
                return Stop(NativeCraftingPlanStatus.Unresolved, "propagation-parameters");
            var material = NativeCraftingRecipeMaterials.Plan(scope,
                [new("blank", 1, new(Definitions: [Blank]))],
                [new("blank", "use", "blank", 1, ProducerInvocationId: "root")]);
            if (material.Status != NativeCraftingPlanStatus.Resolved) return Stop(material.Status, material.Issue!);

            var property = NativeCraftingRecipeMaterials.SelectProperty(material, "use",
                scenario == "extract" ? "original-effect" : "hardness", "result-hardness");
            if (property is null) return Stop(NativeCraftingPlanStatus.Unresolved, "property-unavailable");
            Assert.Equal("material-origin", property.SourceOccurrenceId);
            Assert.Equal(7, property.Value!.Value.GetInt32());

            var outputs = new Dictionary<string, NativeCraftingProduct> {
                ["finished"] = new("finished-result", Ref("finished"), scenario == "multi-output-quantity" ? 2 : 1,
                    NativeCraftingProductKind.Final, [property], [])
            };
            NativeCraftingRecipeQuirkPropagationSelection[] selections = authored!.Length == 0 || scenario == "missing-selection" ? [] :
                [new("keep", "use", quirk.OccurrenceId)];
            if (scenario == "duplicate")
            {
                outputs["other"] = new("other-result", Ref("other"), 1, NativeCraftingProductKind.Final, [], []);
                selections = [.. selections, new("again", "use", quirk.OccurrenceId)];
            }
            // The independent integration branch exercises actual Quirk policy.
            // This fixture only verifies Recipe selection/accounting and the
            // invocation of the compiled authorization boundary.
            var propagated = NativeCraftingRecipeQuirkPropagation.Apply(material, authored!, selections,
                outputs, _ => true, (_, occurrence, _) => scenario != "denied" && occurrence == quirk);
            if (propagated.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(propagated.Status, propagated.Issue!);
            return new(NativeCraftingPlanStatus.Resolved, "finish", material.Resources,
                propagated.Products.Values.ToArray(), [],
                ActivityUpdate: new("closed", 1, Json(new { stage = 2 })),
                IntermediateUses: material.IntermediateUses, Completion: NativeCraftingCompletionKind.Activity);
        }, _ => NativeCraftingExecutionKind.Persistent);

        var framework = new NativeCraftingFramework(_catalog, _authority, [handler]);
        var prepared = framework.Resolve(_request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, prepared.Status);
        Assert.Single(prepared.NextActivity!.Intermediates);
        Commit(prepared);
        _request = _request with { OperationId = Guid.NewGuid(), ActivityRevision = prepared.NextActivity.Revision };
        var result = framework.Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Single(result.IntermediateUses!);
            Assert.Empty(result.NextActivity!.Intermediates);
            var product = Assert.Single(result.Products);
            Assert.Contains(product.Properties, p => p.PropertyId == "result-hardness" && p.SourceOccurrenceId == ordinary.SourceOccurrenceId);
            if (scenario == "explicit")
            {
                var retained = Assert.Single(product.Quirks);
                Assert.Equal(quirk.OccurrenceId, retained.OccurrenceId);
                Assert.Equal(quirk.Definition, retained.Definition);
                Assert.Equal(quirk.OriginKind, retained.OriginKind);
                Assert.Equal(quirk.OriginId, retained.OriginId);
                var effect = Assert.Single(retained.Properties);
                Assert.Equal("original-effect", effect.PropertyId);
                Assert.Equal(quirk.OccurrenceId, effect.SourceOccurrenceId);
                Assert.Equal("selected", effect.Value!.Value.GetString());
                Assert.Contains(product.Properties, p => p.PropertyId == effect.PropertyId && p.SourceOccurrenceId == effect.SourceOccurrenceId);
            }
            else
            {
                Assert.Empty(product.Quirks);
                Assert.Single(product.Properties);
            }
        }
        else
        {
            Assert.Empty(result.Products);
            Assert.Empty(result.IntermediateUses ?? []);
            Assert.Null(result.NextActivity);
        }
    }

    [Theory]
    [InlineData("ordinary", "ordinary-recorded", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("nested", "quirk-recorded", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("mirror", "quirk-recorded", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("nested", "ordinary-recorded", NativeCraftingPlanStatus.Ineligible, 0)]
    [InlineData("mirror", "ordinary-recorded", NativeCraftingPlanStatus.Ineligible, 0)]
    [InlineData("ordinary", "quirk-recorded", NativeCraftingPlanStatus.Ineligible, 0)]
    [InlineData("ordinary", "any-applicable", NativeCraftingPlanStatus.Resolved, 1)]
    [InlineData("nested", "any-applicable", NativeCraftingPlanStatus.Resolved, 1)]
    [InlineData("mirror", "any-applicable", NativeCraftingPlanStatus.Resolved, 1)]
    [InlineData("mirror", "not-applicable", NativeCraftingPlanStatus.Ineligible, 1)]
    [InlineData("nested", "unknown-applicability", NativeCraftingPlanStatus.Unresolved, 1)]
    [InlineData("ordinary", "unsupported-applicability", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("nested", "unknown-quirk", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("nested", "unknown-quirk-absence", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("conflicting-value", "quirk-recorded", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("conflicting-source", "ordinary-recorded", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("renamed-mirror", "quirk-recorded", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("duplicate-mirror", "any-applicable", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("ordinary", "legacy", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("nested", "legacy", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("mirror", "legacy", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("flat-facts", "legacy", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("flat-facts", "ordinary-recorded", NativeCraftingPlanStatus.Unresolved, 0)]
    public void MaterialPropertyQualificationUsesExactOriginAndIndependentApplicability(
        string projection, string requirement, NativeCraftingPlanStatus expected, int applicabilityCalls)
    {
        var ordinary = new NativeCraftingProperty("ordinary", Strength, "material-origin", Json(7));
        var effect = new NativeCraftingProperty("effect", Strength, "quirk-occurrence", Json(7));
        var quirk = new NativeCraftingQuirkOccurrence("quirk-occurrence", Ref("quirk"),
            "manufacturing", "producer", [effect]);
        NativeCraftingProperty[] top = projection switch {
            "ordinary" => [ordinary],
            "mirror" => [effect],
            "conflicting-value" => [effect with { Value = Json(8) }],
            "conflicting-source" => [effect with { SourceOccurrenceId = "material-origin" }],
            "renamed-mirror" => [effect with { PropertyId = "other" }],
            "duplicate-mirror" => [effect, effect],
            _ => []
        };
        var product = new NativeCraftingProduct("alloy-item", Alloy, 2, NativeCraftingProductKind.Final,
            top, projection == "ordinary" ? [] : [quirk]);
        _authority.Context = _authority.Context with {
            ExistingItems = projection == "flat-facts" ? [] : [new("alloy", 7, product)]
        };
        var origin = requirement switch {
            "ordinary-recorded" => NativeCraftingMaterialPropertyOrigin.Ordinary,
            "quirk-recorded" or "unknown-quirk" or "unknown-quirk-absence" => NativeCraftingMaterialPropertyOrigin.Quirk,
            _ => NativeCraftingMaterialPropertyOrigin.Any
        };
        var qualification = requirement is "ordinary-recorded" or "quirk-recorded" or "unknown-quirk" or "unknown-quirk-absence" ?
            NativeCraftingMaterialPropertyQualification.Recorded : NativeCraftingMaterialPropertyQualification.Applicable;
        var selector = requirement == "legacy" ?
            new NativeCraftingMaterialSelector(RequiredProperties: [Strength]) :
            new NativeCraftingMaterialSelector(PropertyRequirements: [
                new(requirement == "unknown-quirk-absence" ? Ref("different") : Strength, origin, qualification)
            ]);
        var authored = new NativeCraftingMaterialRequirement[] { new("material", 1, selector) };
        var descriptor = Descriptor(["materials"], []);
        var policy = new NativeCraftingRecipeDefinitionPolicy(descriptor);
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(authored)
        });
        int calls = 0;
        bool? VerifyApplicability(NativeCraftingMaterialBinding binding,
            NativeCraftingProperty property, NativeCraftingQuirkOccurrence? occurrence)
        {
            calls++;
            Assert.Equal("alloy", binding.Allocation.MaterialId);
            Assert.Equal(Alloy, binding.Definition);
            Assert.Equal(Strength, property.Definition);
            if (projection == "ordinary")
            {
                Assert.Null(occurrence);
                Assert.Equal("ordinary", property.PropertyId);
                Assert.Equal("material-origin", property.SourceOccurrenceId);
            }
            else
            {
                Assert.NotNull(occurrence);
                Assert.Equal(quirk.Definition, occurrence.Definition);
                Assert.Equal(quirk.OccurrenceId, property.SourceOccurrenceId);
                Assert.Equal(effect.PropertyId, property.PropertyId);
            }
            return requirement switch {
                "not-applicable" => false,
                "unknown-applicability" => null,
                _ => true
            };
        }
        var handler = new Procedure(descriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [policy.MaterialRule("materials", true)]);
            if (!parameters.Resolved ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                    parameters.Values["materials"], out var materials))
                return Stop(NativeCraftingPlanStatus.Unresolved, "parameters");
            var plan = NativeCraftingRecipeMaterials.Plan(scope, materials!, [new("material", "use", "alloy", 1)],
                a => new(a.MaterialId, a.ProducerInvocationId, Alloy, "facts", Properties: [Strength]),
                validateQuirkProjection: requirement is "unknown-quirk" or "unknown-quirk-absence" ? null :
                    b => b.Product == product,
                verifiedApplicability: requirement == "unsupported-applicability" ? null : VerifyApplicability);
            if (plan.Status != NativeCraftingPlanStatus.Resolved) return Stop(plan.Status, plan.Issue!);
            // Qualification is not a property extraction or propagation grant.
            Assert.Null(NativeCraftingRecipeMaterials.SelectProperty(plan, "use", "effect", "detached"));
            return new(NativeCraftingPlanStatus.Resolved, "finished", plan.Resources,
                [new("output", Ref("output"), 1, NativeCraftingProductKind.Final, [], [])], [],
                Completion: NativeCraftingCompletionKind.Invocation);
        });
        var result = new NativeCraftingFramework(_catalog, _authority, [handler]).Resolve(_request);
        Assert.Equal(expected, result.Status);
        Assert.Equal(applicabilityCalls, calls);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Single(result.Resources);
            var output = Assert.Single(result.Products);
            Assert.Empty(output.Properties);
            Assert.Empty(output.Quirks);
        }
        else
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Empty(result.ConsumedInputs ?? []);
        }
    }

    [Theory]
    [InlineData("""{"definition":{"definitionId":"strength","sourceId":"fixture","revision":"1"},"qualification":"recorded"}""")]
    [InlineData("""{"definition":{"definitionId":"strength","sourceId":"fixture","revision":"1"},"origin":"quirk"}""")]
    [InlineData("""{"definition":{"definitionId":"strength","sourceId":"fixture","revision":"1"},"origin":"unsupported","qualification":"recorded"}""")]
    public void ExplicitMaterialPropertyRequirementCannotDefaultMissingOrUnsupportedSemantics(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.False(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialPropertyRequirement>(
            document.RootElement, out _));
    }

    private static NativeCraftingProcedureDescriptor Descriptor(string[] parameters, string[] requirements) =>
        new("manufacturing", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            requirements.ToHashSet(), parameters.ToHashSet(), new HashSet<string> { "crafter", "helper" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string>(), []);
    private static NativeCraftingStep Stop(NativeCraftingPlanStatus status, string reason) =>
        new(status, reason, [], [], []);
    private sealed record Procedure(NativeCraftingProcedureDescriptor Descriptor,
        Func<NativeCraftingScope, NativeCraftingStep> Handler,
        Func<NativeCraftingScope, NativeCraftingExecutionKind?>? Mode = null,
        Func<NativeCraftingScope, IReadOnlyList<NativeCraftingRequirementCheckpoint>?>? Planner = null,
        Func<NativeCraftingScope, NativeCraftingRequirementOption, IReadOnlyList<NativeCraftingParticipant>,
            NativeCraftingRequirementOccurrenceContext, NativeCraftingRequirementDecision>? Requirement = null)
        : INativeCraftingProcedure
    {
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
            Mode is null ? NativeCraftingExecutionKind.Immediate : Mode(scope);
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
            Planner?.Invoke(scope);
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) =>
            Requirement?.Invoke(scope, requirement, participants, occurrence) ?? new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope) => Handler(scope);
    }
    private sealed class Authority(NativeCraftingVerifiedContext context) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingRecipe? Definition { get; set; }
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        // Deliberately return the wrong revision in the stale fixture; Core must reject it.
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) => Definition;
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
