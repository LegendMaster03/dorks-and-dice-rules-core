using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>Integration-only acceptance probes; normative expectations at the stabilized Recipe revision.</summary>
public sealed class NativeCraftingIntegratedAcceptanceTests : IDisposable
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

    public NativeCraftingIntegratedAcceptanceTests()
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
                new Dictionary<string, NativeCompetencyTrainingState> { [competency] = new(level, false) },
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


    private NativeCraftingPlan Run(params Procedure[] handlers) =>
        new NativeCraftingFramework(_catalog, _authority, handlers).Resolve(_request);

    private void Add(NativeCraftingInput input, object value, string eventId,
        NativeCraftingInputOrigin origin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        var binding = input.Binding;
        _authority.Context = _authority.Context with { Inputs = (_authority.Context.Inputs ?? []).Append(
            new NativeCraftingVerifiedInput(input.InvocationId ?? "root", input.Key.Split('/').Last(),
                "proof-" + Guid.NewGuid().ToString("N"), origin, Json(value),
                binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                input.OccurrenceId, eventId, binding?.Context)).ToArray() };
    }

    private static NativeCraftingQuirkRule Quirk(string id) =>
        new(new(Ref(id), [Ref("effect-" + id)]), NativeCraftingQuirkKind.Boon,
            1, new HashSet<string> { "pool" });
    private static NativeCraftingQuirkPolicy QuirkPolicy(string procedure, int cap = 8, bool essence = false) =>
        new("fixture-policy", procedure, "pool", 8, cap, RequiresPotencyEvidence: essence);

    [Theory]
    [InlineData("interrupted", false, 0, 4, 2, 6, 4, 2)]
    [InlineData("sequential", false, 0, 3, 3, 6, 0, 0)]
    [InlineData("unattended", true, 0, 2, 4, 6, 0, 6)]
    [InlineData("collaborative", false, 0, 6, 0, 6, 12, 6)]
    public void R01_ConcurrentCoverageGatesLaborAndElapsed(string scenario, bool unattended,
        long aStart, long aEnd, long bStart, long bEnd, long observedLabor, long observedElapsed)
    {
        _request = _request with { Selection = new("manufacturing") };
        _authority.Context = _authority.Context with { Roles = [new("crafter", "character"), new("crafter", "assistant")] };
        var descriptor = Descriptor([], []) with { InputKeys = new HashSet<string> { "attendance" } };
        NativeCraftingRecipeAttendanceResult? observation = null;
        var handler = new Procedure(descriptor, scope =>
        {
            observation = NativeCraftingRecipeAttendance.Claim(scope,
                new("crafter", 2), new(20, 20, unattended, true), new(0, 0),
                0, 6, null, "attendance", "stage", [new("character", "a"), new("assistant", "b")]);
            return observation.Status == NativeCraftingPlanStatus.Resolved
                ? new(observation.Status, "observed", [], [], [], Completion: NativeCraftingCompletionKind.Operation)
                : new(observation.Status, observation.Issue ?? "pending", [], [], observation.RequiredInputs);
        });
        var pending = Run(handler);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.ConsumedInputs ?? []);
        foreach (var request in pending.RequiredInputs)
        {
            var slice = request.Binding!.CharacterId == "character" ? new NativeCraftingRecipeAttendanceSlice(aStart, aEnd, true)
                : new NativeCraftingRecipeAttendanceSlice(bStart, bEnd, true);
            Add(request, NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeAttendanceEvidence([slice])),
                "event-" + request.OccurrenceId);
        }
        var plan = Run(handler);
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal(observedLabor, observation!.Work!.Amount!.ActiveLabor);
        Assert.Equal(observedElapsed, observation.Work.Amount.Elapsed);
        Assert.Equal(scenario == "collaborative", observation.ContinuousCoverage);
        Assert.Equal(2, plan.ConsumedInputs!.Count);
    }

    [Theory]
    [InlineData("property", NativeCraftingPlanStatus.Resolved)]
    [InlineData("provenance", NativeCraftingPlanStatus.Resolved)]
    [InlineData("combined", NativeCraftingPlanStatus.Resolved)]
    [InlineData("exact", NativeCraftingPlanStatus.Resolved)]
    [InlineData("category", NativeCraftingPlanStatus.Resolved)]
    [InlineData("category-missing", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("category-denied", NativeCraftingPlanStatus.Ineligible)]
    public void R02_IndependentSelectors(string scenario, NativeCraftingPlanStatus observed)
    {
        _request = _request with { Selection = new("manufacturing") };
        var selector = scenario switch {
            "property" => new NativeCraftingMaterialSelector(RequiredProperties: [Strength]),
            "provenance" => new NativeCraftingMaterialSelector(ProvenanceIds: ["mine"]),
            "combined" => new NativeCraftingMaterialSelector(ProvenanceIds: ["mine"], RequiredProperties: [Strength]),
            "exact" => new NativeCraftingMaterialSelector(Definitions: [Alloy]),
            _ => new NativeCraftingMaterialSelector(Categories: ["metal"]) };
        var handler = new Procedure(Descriptor([], []), scope =>
        {
            var result = NativeCraftingRecipeMaterials.Plan(scope, [new("material", 1, selector)],
                [new("material", "use", "alloy", 1)], a => scenario == "category-missing" ? null :
                    new(a.MaterialId, a.ProducerInvocationId, Alloy, "facts",
                        [scenario == "category-denied" ? "wood" : "metal"], ["mine"], [Strength]));
            return result.Status == NativeCraftingPlanStatus.Resolved
                ? new(result.Status, "selected", result.Resources, [], [], Completion: NativeCraftingCompletionKind.Operation)
                : Stop(result.Status, result.Issue!);
        });
        var plan = Run(handler);
        Assert.Equal(observed, plan.Status);
        if (observed != NativeCraftingPlanStatus.Resolved) Assert.Empty(plan.Resources);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Q01_HistoricalFactRetryDependsOnReusableDescriptor(bool reusable)
    {
        var old = Quirk("old");
        var newer = Quirk("new");
        var existing = new NativeCraftingQuirkOccurrence("old-occ", old.Definition.Reference, "enchanting", "original",
            [new("old-prop", old.Definition.EffectDefinitions[0], "old-occ")]);
        var item = _authority.Context.ExistingItems!.Single().Product with { Quirks = [existing] };
        _authority.Context = _authority.Context with { ExistingItems = [new("alloy", 0, item)] };
        _request = _request with { Selection = new("enchanting") };
        var priorPotency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "historic-essence", 2), 1, [new(0, 0), new(2, 1)])!;
        var fresh = NativeCraftingPotency.Evaluate(new(Ref("essence"), "fresh-essence", 2), 1, [new(0, 0), new(2, 8)])!;
        var prior = new NativeCraftingPriorQuirkAllowance(Recipe, "original", "original-policy", priorPotency, 1);
        var descriptor = Descriptor([], []) with { Id = "enchanting", Subsystem = NativeCraftingSubsystem.Enchanting,
            InputKeys = new HashSet<string> { "history", "selection", "secondary", "check" },
            ReusableEvidenceInputKeys = reusable ? new HashSet<string> { "history" } : null };
        Procedure Attempt(string attempt, bool failed) => new(descriptor, scope =>
        {
            var check = scope.GetInput("check", attempt);
            if (check is null)
                return new(NativeCraftingPlanStatus.NeedsInput, "check", [], [], [new("check", "roll", OccurrenceId: attempt)]);
            var outcome = NativeCraftingOutcomes.Resolve(check.Value.GetInt32(), 20, NativeCraftingOutcomes.ProvisionalManufacturing)!;
            var result = NativeCraftingQuirkReworking.Resolve(scope, "alloy", 0, "change-" + attempt,
                NativeCraftingQuirkTransformation.Replace, new HashSet<string> { "old-occ" },
                outcome, QuirkPolicy("enchanting", 8, true), [old, newer], attempt,
                "selection", "secondary", recipeEligible: new HashSet<NativeCraftingReference> { newer.Definition.Reference },
                potency: fresh, priorAllowanceInputKey: "history");
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return new(result.Status, result.Reason, [], [], result.RequiredInputs);
            Assert.Equal(failed, result.Catastrophic);
            return new(result.Status, result.Reason, [new("fuel-" + attempt, "fuel", 1)], [], [],
                ItemChanges: result.ItemChange is null ? [] : [result.ItemChange],
                Completion: result.ItemChange is null ? NativeCraftingCompletionKind.Operation : NativeCraftingCompletionKind.Invocation);
        });
        var first = Attempt("first", true);
        var plan = Run(first);
        Add(Assert.Single(plan.RequiredInputs), 7, "check-first");
        plan = Run(first);
        Add(Assert.Single(plan.RequiredInputs), prior, "same-historical-fact");
        plan = Run(first);
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal("catastrophic", plan.Outcome);
        Assert.Empty(plan.ItemChanges ?? []);
        Assert.Single(plan.Resources);
        var eventUses = plan.InputEventUses!.ToArray();
        Assert.Equal(!reusable, Assert.Single(eventUses, e => e.EventId == "same-historical-fact").Exclusive);
        _authority.Context = _authority.Context with { Inputs = [], PriorInputEventUses = eventUses,
            CommittedOperations = new HashSet<Guid> { _request.OperationId } };
        _request = _request with { OperationId = Guid.NewGuid() };
        var second = Attempt("second", false);
        plan = Run(second);
        Add(Assert.Single(plan.RequiredInputs), 33, "check-second");
        plan = Run(second);
        Add(Assert.Single(plan.RequiredInputs), prior, "same-historical-fact");
        plan = Run(second);
        if (!reusable)
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
            Assert.Empty(plan.ItemChanges ?? []);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
            return;
        }
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
        Add(Assert.Single(plan.RequiredInputs), 1, "new-selection");
        plan = Run(second);
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var output = Assert.Single(plan.ItemChanges!).Result;
        Assert.Equal(newer.Definition.Reference, Assert.Single(output.Quirks).Definition);
        Assert.Equal(item.Properties[0], Assert.Single(output.Properties));
        Assert.Single(plan.Resources);
    }

    [Theory]
    [InlineData("propagate")]
    [InlineData("omit")]
    [InlineData("extract")]
    [InlineData("repeat")]
    [InlineData("choice")]
    [InlineData("denied")]
    [InlineData("preinsert")]
    [InlineData("duplicate")]
    public void I01_CombinedManufacturingIntermediateAndAuthoredProduct(string scenario)
    {
        var rule = Quirk("mundane") with { RequiredProperties = new HashSet<NativeCraftingReference> { Strength } };
        var reference = Recipe;
        _request = _request with { Selection = new("forging") };
        var childDescriptor = Descriptor(["materials"], []) with {
            InputKeys = new HashSet<string> { "check", "selection", "secondary" } };
        var childPolicy = new NativeCraftingRecipeDefinitionPolicy(childDescriptor);
        var authored = new NativeCraftingRecipe(reference, "manufacturing", [],
            new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(
                    new NativeCraftingMaterialRequirement[] { new("raw", 1, new(Definitions: [Alloy]), RetainedQuantity: 1) })
            });
        _authority.Definition = NativeCraftingRecipeSources.ReadAuthorized(reference,
            NativeCraftingRecipeDefinitionCodec.Encode(authored), recipe => recipe.ProcedureId == "manufacturing");
        Assert.NotNull(_authority.Definition);
        var child = new Procedure(childDescriptor, scope =>
        {
            var parameters = NativeCraftingRecipeParameters.Resolve(scope, [childPolicy.MaterialRule("materials", true)]);
            if (!parameters.Resolved || !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                parameters.Values["materials"], out var requirements))
                return Stop(NativeCraftingPlanStatus.Unresolved, "materials");
            var material = NativeCraftingRecipeMaterials.Plan(scope, requirements!, [new("raw", "raw-use", "alloy", 1, 1)]);
            if (material.Status != NativeCraftingPlanStatus.Resolved) return Stop(material.Status, material.Issue!);
            var inherited = NativeCraftingRecipeMaterials.SelectProperty(material, "raw-use", "hardness", "inherent");
            Assert.NotNull(inherited);
            var check = new NativeCraftingRecipeCheckDefinition("check", "check", "crafter", new("fixture"));
            var context = Json(new { dc = 20 });
            var evidence = NativeCraftingRecipeChecks.Claim(scope, check, "check", "character", context);
            if (evidence is null)
                return new(NativeCraftingPlanStatus.NeedsInput, "check", [], [],
                    [NativeCraftingRecipeChecks.Request(scope, check, "check", "character", context)!]);
            var outcome = NativeCraftingOutcomes.Resolve(evidence.Value.GetInt32(), 20, NativeCraftingOutcomes.ProvisionalManufacturing)!;
            var product = new NativeCraftingProduct("blank", Blank, 1, NativeCraftingProductKind.Intermediate, [inherited], []);
            var result = NativeCraftingQuirks.Resolve(scope, product, outcome, QuirkPolicy("manufacturing"), [rule],
                "attempt", "selection", "secondary");
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return new(result.Status, result.Reason, [], [], result.RequiredInputs);
            var output = result.Product!;
            // Test an exact valid projection of a quirk property into the
            // top-level property list. The whole occurrence remains present.
            if (scenario is "extract" or "propagate")
                output = output with { Properties = [.. output.Properties, output.Quirks[0].Properties[0]] };
            return new(result.Status, "blank", material.Resources, [output], [],
                Completion: NativeCraftingCompletionKind.Invocation);
        });
        var rootDescriptor = Descriptor([], []) with { Id = "forging",
            ChildProcedures = new HashSet<string> { "manufacturing" } };
        var outputPolicy = new NativeCraftingRecipeDefinitionPolicy(rootDescriptor,
            propertyMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> { ["copy"] = [] }, allowQuirkPropagation: true);
        var root = new Procedure(rootDescriptor, scope =>
        {
            var blank = scope.Invoke(new("make", new(Definition: reference)));
            if (blank.Status != NativeCraftingPlanStatus.Resolved) return blank;
            var materials = NativeCraftingRecipeMaterials.Plan(scope, [new("blank", 1, new(Definitions: [Blank]))],
                [new("blank", "consume", "blank", 1, ProducerInvocationId: "make")]);
            if (materials.Status != NativeCraftingPlanStatus.Resolved) return Stop(materials.Status, materials.Issue!);
            var selected = Assert.Single(materials.Materials).Product!;
            var quirk = Assert.Single(selected.Quirks);
            NativeCraftingRecipePropertyDefinition[] properties = scenario == "extract"
                ? [new("extracted", quirk.Properties[0].Definition, new("copy")), new("inherent-final", Strength, new("copy"))]
                : [new("inherent-final", Strength, new("copy"))];
            var output = outputPolicy.BuildProduct(new("output", Ref("final"), 1, NativeCraftingProductKind.Final, properties),
                "final", (p, _) => NativeCraftingRecipeMaterials.SelectProperty(materials, "consume",
                    p.Id == "extracted" ? quirk.Properties[0].PropertyId : "inherent", p.Id),
                scenario == "repeat" ? [quirk, quirk with { OccurrenceId = "duplicate", Properties = [
                    quirk.Properties[0] with { PropertyId = "duplicate-prop", SourceOccurrenceId = "duplicate" } ] }]
                    : scenario == "preinsert" ? [quirk] : null);
            if (output is null) return Stop(NativeCraftingPlanStatus.Unresolved, "product");
            bool Valid(NativeCraftingProduct candidate) =>
                NativeCraftingQuirks.Resolve(scope, candidate, NativeCraftingOutcomes.Checkless(),
                    QuirkPolicy("forging"), [rule], "validate", "selection", "secondary").Status ==
                        NativeCraftingPlanStatus.Resolved;
            var authoredRules = scenario is "propagate" or "denied" or "duplicate"
                ? new NativeCraftingRecipeQuirkPropagationRule[] { new("prop", "blank", rule.Definition.Reference, "output") }
                : [];
            if (scenario == "duplicate")
                authoredRules = [.. authoredRules, new("prop2", "blank", rule.Definition.Reference, "output")];
            Assert.True(outputPolicy.ValidateQuirkPropagation(authoredRules));
            var serialized = NativeCraftingRecipeDefinitionCodec.Encode(authoredRules);
            Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeQuirkPropagationRule[]>(
                serialized, out var verifiedRules));
            var selections = authoredRules.Select(r => new NativeCraftingRecipeQuirkPropagationSelection(
                r.Id, "consume", quirk.OccurrenceId)).ToArray();
            var transferred = NativeCraftingRecipeQuirkPropagation.Apply(materials, verifiedRules!, selections,
                new Dictionary<string, NativeCraftingProduct> { ["output"] = output }, Valid,
                (_, q, destination) => scenario != "denied" && q.Definition == rule.Definition.Reference &&
                    rule.RequiredProperties!.All(p => destination.Properties.Any(x => x.Definition == p)));
            if (transferred.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(transferred.Status, transferred.Issue!);
            output = transferred.Products["output"];
            var validated = NativeCraftingQuirks.Resolve(scope, output, NativeCraftingOutcomes.Checkless(),
                QuirkPolicy("forging"), [rule], "validate", "selection", "secondary");
            if (validated.Status != NativeCraftingPlanStatus.Resolved)
                return Stop(validated.Status, validated.Reason);
            return new(NativeCraftingPlanStatus.Resolved, "finished", [], [validated.Product!], [],
                IntermediateUses: materials.IntermediateUses, Completion: NativeCraftingCompletionKind.Invocation);
        });
        var plan = Run(root, child);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
        Assert.Empty(plan.Resources);
        Add(Assert.Single(plan.RequiredInputs), 25, "check-event");
        plan = Run(root, child);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
        Assert.Empty(plan.Products);
        Add(Assert.Single(plan.RequiredInputs), scenario == "choice" ? NativeCraftingQuirks.ChoiceId(rule.Definition.Reference) : 1,
            "selection-event", scenario == "choice" ? NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent);
        plan = Run(root, child);
        if (scenario is "repeat" or "choice" or "extract" or "denied" or "preinsert" or "duplicate")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            return;
        }
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal(1, Assert.Single(plan.Resources).ConsumedQuantity);
        Assert.Single(plan.IntermediateUses!);
        var final = Assert.Single(plan.Products);
        Assert.Equal("material-origin", final.Properties.Single(p => p.PropertyId == "inherent-final").SourceOccurrenceId);
        Assert.Equal(reference, plan.Invocations.Single(i => i.ProcedureId == "manufacturing").Definition);
        if (scenario == "propagate")
        {
            var quirk = Assert.Single(final.Quirks);
            Assert.Equal("manufacturing", quirk.OriginKind);
            Assert.Equal("make", quirk.OriginId);
            Assert.Equal(quirk.OccurrenceId, Assert.Single(quirk.Properties).SourceOccurrenceId);
            Assert.Contains(final.Properties, p => p.PropertyId == quirk.Properties[0].PropertyId && p.SourceOccurrenceId == quirk.OccurrenceId);
        }
        else Assert.Empty(final.Quirks);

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
