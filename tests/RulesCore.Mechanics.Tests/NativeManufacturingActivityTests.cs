using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeManufacturingActivityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "manufacturing-activity-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private NativeCraftingRequest _request;
    private readonly Authority _authority;
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    public NativeManufacturingActivityTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency","associatedAbilities":["strength"]}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(),
            new(Definition: Ref("recipe")), ActivityId: "activity",
            ParticipantRevisions: [new("helper", 5)]);
        NativeCraftingParticipant Actor(string id, long rev) => new(id, rev,
            new(_request.RulesetId, _request.Fingerprint, new Dictionary<string, int>(), []),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(2, false) },
            "actor-" + id);
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = Actor("character", 4), ["helper"] = Actor("helper", 5)
            },
            new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("ore"), 3) },
            new HashSet<Guid>(), [new("crafter", "character"), new("crafter", "helper")],
            ActivityId: "activity", ResourcePools: [
                new("character", new("fuel", 10, 10, "none"), "fuel-proof")
            ]), BuildRecipe());
    }

    private static NativeCraftingRecipe BuildRecipe(bool partial = true, bool continuous = false,
        bool unattended = false, bool timed = true)
    {
        NativeCraftingRecipeStageDefinition[] stages = [
            new("refine", [], Work: new(8, 4, AllowsUnattendedElapsed: unattended, AllowsCombinedLabor: true),
                Materials: [new("ore", 2, new(Definitions: [Ref("ore")]))],
                Products: [
                    new("metal", Ref("metal"), 1, NativeCraftingProductKind.Intermediate),
                    new("byproduct", Ref("byproduct"), 1, NativeCraftingProductKind.Final)
                ],
                Pools: [new("finish-fuel", "crafter", "fuel", 2)],
                Attendance: new("crafter", 2, RequireContinuous: continuous)),
            new("assemble", ["refine"],
                Materials: [new("metal", 1, new(Definitions: [Ref("metal")]))],
                Products: [new("finished", Ref("finished"), 1, NativeCraftingProductKind.Final)])
        ];
        var gate = new NativeCraftingRequirementOption("competency", "competency.smithing", "crafter",
            MinimumRanks: 2, Quantifier: NativeCraftingParticipantQuantifier.All);
        return new(Ref("recipe"), "manufacturing", timed ? [
            new("initiation", gate),
            new("live", gate, Phase: NativeCraftingRequirementPhase.Execution),
            new("refining", gate, Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "refine"),
            new("batch", gate, Phase: NativeCraftingRequirementPhase.Completion, CompletionBoundary: NativeCraftingCompletionKind.Batch),
            new("terminal", gate, Phase: NativeCraftingRequirementPhase.Completion, CompletionBoundary: NativeCraftingCompletionKind.Activity)
        ] : [], new Dictionary<string, JsonElement> {
            ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(stages),
            ["allow-partial-batches"] = JsonSerializer.SerializeToElement(partial),
            ["session-pools"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipePoolRequirement[] {
                new("session-fuel", "crafter", "fuel", 1)
            })
        });
    }

    private NativeCraftingPlan Resolve(NativeCraftingRequest? request = null) =>
        new NativeCraftingFramework(_catalog, _authority, [new NativeManufacturingProcedure()])
            .Resolve(request ?? _request);

    private void Supply(NativeCraftingPlan pending, NativeCraftingInput input, JsonElement value,
        NativeCraftingInputOrigin origin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Resources);
        Assert.Empty(pending.Products);
        Assert.Null(pending.NextActivity);
        Assert.Empty(pending.InputEventUses!);
        var binding = input.Binding!;
        var eventId = Guid.NewGuid().ToString("N");
        _authority.Context = _authority.Context with { Inputs = [
            .. (_authority.Context.Inputs ?? []),
            new("root", input.Key["root/".Length..], "proof-" + eventId, origin, value,
                binding.ParticipantRole, binding.CharacterId, binding.ContributionKey,
                input.OccurrenceId, eventId, binding.Context)
        ] };
    }

    private void Window(string stage, long start, long end)
    {
        var plan = Resolve();
        var input = Assert.Single(plan.RequiredInputs);
        Assert.Equal("root/manufacturing-work-window", input.Key);
        Supply(plan, input, NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingWorkWindow(stage, start, end)));
    }

    private void Attendance(long start, long end, bool helperActive = true, bool helperPresent = true)
    {
        var plan = Resolve();
        Assert.Equal(2, plan.RequiredInputs.Count);
        foreach (var input in plan.RequiredInputs)
        {
            Assert.Equal("root/manufacturing-attendance", input.Key);
            var helper = input.Binding!.CharacterId == "helper";
            Supply(plan, input, NativeCraftingRecipeDefinitionCodec.Encode(
                new NativeCraftingRecipeAttendanceEvidence(helper && !helperPresent ? [] :
                    [new(start, end, !helper || helperActive)])));
        }
    }

    private void Allocate(IReadOnlyList<NativeCraftingMaterialAllocation> materials,
        IReadOnlyList<NativeCraftingRecipePoolAllocation> pools)
    {
        var plan = Resolve();
        var input = Assert.Single(plan.RequiredInputs);
        Assert.Equal("root/manufacturing-stage-allocations", input.Key);
        Supply(plan, input, NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingStageAllocations(materials, pools)),
            NativeCraftingInputOrigin.VerifiedChoice);
    }

    // Simulated host atomic commit. The handler itself never changes state.
    private void Commit(NativeCraftingPlan plan)
    {
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        var next = Assert.IsType<NativeCraftingActivityState>(plan.NextActivity);
        var holdings = _authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
        foreach (var use in plan.Resources)
            holdings[use.HoldingId] = holdings[use.HoldingId] with {
                AvailableQuantity = holdings[use.HoldingId].AvailableQuantity - use.ConsumedQuantity
            };
        var pools = (_authority.Context.ResourcePools ?? []).ToArray();
        foreach (var change in plan.PoolChanges ?? [])
        {
            var index = Array.FindIndex(pools, p => p.CharacterId == change.Spend.CharacterId && p.Resource.Id == change.Spend.ResourceId);
            pools[index] = pools[index] with { Resource = pools[index].Resource with { Current = change.Change.Current } };
        }
        _authority.Context = _authority.Context with {
            Activity = next, Holdings = holdings, ResourcePools = pools, Inputs = null,
            CommittedOperations = new HashSet<Guid>(_authority.Context.CommittedOperations) { _request.OperationId },
            PriorInputEventUses = [.. (_authority.Context.PriorInputEventUses ?? []), .. (plan.InputEventUses ?? [])]
        };
        _request = _request with { ActivityRevision = next.Revision, OperationId = Guid.NewGuid() };
    }

    [Fact]
    public void StagedProductionResumesAndPublishesOnlyAtAuthorizedBoundaries()
    {
        Window("refine", 0, 2);
        Attendance(0, 2);
        Allocate([], [new("session-fuel", "fuel-first", "character", 1)]);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Equal(NativeCraftingCompletionKind.Operation, Assert.Single(first.Invocations).Completion);
        Assert.Empty(first.Products);
        Assert.Empty(first.Resources);
        Assert.Single(first.PoolChanges!);
        Assert.Equal(0L, first.NextActivity!.Revision);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(first.NextActivity.Progress, out var progress));
        Assert.Equal(new NativeCraftingWorkAmount(4, 2), Assert.Single(progress!.Stages).Work);
        var replay = _request;
        Commit(first);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, Resolve(replay).Status);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve(_request with { ActivityRevision = 7 }).Status);

        Window("refine", 3, 5); // noncontinuous recipe allows interruption
        Attendance(3, 5);
        Allocate([new("ore", "ore-use", "ore", 2)], [
            new("session-fuel", "fuel-second", "character", 1),
            new("finish-fuel", "finish", "character", 2)
        ]);
        var batch = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, batch.Status);
        Assert.Equal(NativeCraftingCompletionKind.Batch, Assert.Single(batch.Invocations).Completion);
        Assert.Equal(Ref("byproduct"), Assert.Single(batch.Products).Definition);
        Assert.Equal(Ref("metal"), Assert.Single(batch.NextActivity!.Intermediates).Product.Definition);
        Assert.Equal(2L, Assert.Single(batch.Resources).ConsumedQuantity);
        Assert.Equal(2, batch.PoolChanges!.Count);
        Assert.True(Assert.Single(batch.RequirementOutcomes!.Where(r => r.RequirementId == "initiation")).PreviouslyCommitted);
        Assert.Contains(batch.RequirementOutcomes!, r => r.RequirementId == "refining");
        Assert.Contains(batch.RequirementOutcomes!, r => r.RequirementId == "batch");
        Assert.DoesNotContain(batch.RequirementOutcomes!, r => r.RequirementId == "terminal");
        var intermediate = Assert.Single(batch.NextActivity.Intermediates);
        Commit(batch);

        Window("assemble", 5, 5);
        Allocate([new("metal", "metal-use", intermediate.Product.ProductId, 1, ProducerInvocationId: intermediate.InvocationId)], []);
        var final = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal(NativeCraftingCompletionKind.Activity, Assert.Single(final.Invocations).Completion);
        Assert.Equal("completed", final.NextActivity!.Lifecycle);
        Assert.Equal(Ref("finished"), Assert.Single(final.Products).Definition);
        Assert.Empty(final.NextActivity.Intermediates);
        Assert.Single(final.IntermediateUses!);
        Assert.Contains(final.RequirementOutcomes!, r => r.RequirementId == "terminal");
        Commit(final);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    [Fact]
    public void DependenciesAndActivityIdentityAreEnforced()
    {
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve(_request with { ActivityId = null }).Status);
        Window("assemble", 0, 0);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Null(result.NextActivity);
        Assert.Empty(result.Products);
    }

    [Fact]
    public void ContinuousAbsenceIsNotCreditedOrCommitted()
    {
        _authority.Recipe = BuildRecipe(continuous: true);
        Window("refine", 0, 2);
        Attendance(0, 2, helperPresent: false);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
        Assert.Null(result.NextActivity);
        Assert.Empty(result.Resources);
        Assert.Empty(result.PoolChanges!);
    }

    [Fact]
    public void PassivePresenceDoesNotMultiplyElapsedOrGrantActiveLabor()
    {
        Window("refine", 0, 2);
        Attendance(0, 2, helperActive: false);
        Allocate([], [new("session-fuel", "fuel", "character", 1)]);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(result.NextActivity!.Progress, out var progress));
        Assert.Equal(new NativeCraftingWorkAmount(2, 2), Assert.Single(progress!.Stages).Work);
    }

    [Fact]
    public void UnattendedElapsedRequiresExplicitPolicyAndGrantsNoLabor()
    {
        _authority.Recipe = BuildRecipe(unattended: true);
        Window("refine", 0, 2);
        Attendance(0, 2, helperPresent: false);
        Allocate([], [new("session-fuel", "fuel", "character", 1)]);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(result.NextActivity!.Progress, out var progress));
        Assert.Equal(new NativeCraftingWorkAmount(0, 2), Assert.Single(progress!.Stages).Work);
    }

    [Fact]
    public void PartialBatchCannotPublishWithoutAuthorization()
    {
        _authority.Recipe = BuildRecipe(partial: false, timed: false);
        Window("refine", 0, 4);
        Attendance(0, 4);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Null(result.NextActivity);
    }

    [Fact]
    public void FailedOngoingQualificationDoesNotCommitProgress()
    {
        Window("refine", 0, 2);
        Attendance(0, 2);
        Allocate([], [new("session-fuel", "fuel-first", "character", 1)]);
        Commit(Resolve());
        var participants = _authority.Context.Participants.ToDictionary(p => p.Key, p => p.Value);
        participants["helper"] = participants["helper"] with {
            StateRevision = 6,
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(1, false) }
        };
        _authority.Context = _authority.Context with { Participants = participants };
        _request = _request with { ParticipantRevisions = [new("helper", 6)] };
        Window("refine", 2, 4);
        Attendance(2, 4);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
        Assert.Null(result.NextActivity);
        Assert.Empty(result.PoolChanges!);
        Assert.Contains(result.RequirementOutcomes!, r => r.RequirementId == "live" && r.Satisfied == false);
        Assert.Contains(result.RequirementOutcomes!, r => r.RequirementId == "initiation" && r.PreviouslyCommitted);
    }

    [Fact]
    public void ResumptionRejectsOverlappingWindowAndInsufficientPoolWithoutEffects()
    {
        Window("refine", 0, 2);
        Attendance(0, 2);
        Allocate([], [new("session-fuel", "fuel-first", "character", 1)]);
        Commit(Resolve());
        Window("refine", 1, 3);
        var overlap = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, overlap.Status);
        Assert.Null(overlap.NextActivity);
        _authority.Context = _authority.Context with { Inputs = null, ResourcePools = [
            new("character", new("fuel", 10, 1, "none"), "fuel-proof")
        ] };
        Window("refine", 2, 4);
        Attendance(2, 4);
        Allocate([new("ore", "ore-use", "ore", 2)], [
            new("session-fuel", "fuel", "character", 1),
            new("finish-fuel", "finish", "character", 2)
        ]);
        var insufficient = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, insufficient.Status);
        Assert.Null(insufficient.NextActivity);
        Assert.Empty(insufficient.Resources);
        Assert.Empty(insufficient.Products);
        Assert.Empty(insufficient.PoolChanges!);
    }

    public void Dispose() => Directory.Delete(_directory, true);
    private sealed class Authority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingRecipe Recipe { get; set; } = recipe;
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            Recipe.Reference == reference ? Recipe : null;
    }
}
