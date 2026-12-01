using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeManufacturingActivityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "manufacturing-activity-" + Guid.NewGuid().ToString("N"));
    private NativeCatalogSnapshot _catalog;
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

    private NativeManufacturingQuirkConfiguration? _quirks;
    private NativeManufacturingMaterialAuthority? _materialAuthority;

    private NativeCraftingPlan Resolve(NativeCraftingRequest? request = null) =>
        new NativeCraftingFramework(_catalog, _authority, [new NativeManufacturingProcedure(_ => _quirks, verifiedMaterialAuthority: _ => _materialAuthority), new PersistentParent()])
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
            new(input.Key[..input.Key.IndexOf('/')], input.Key[(input.Key.IndexOf('/') + 1)..], "proof-" + eventId, origin, value,
                binding.ParticipantRole, binding.CharacterId, binding.ContributionKey,
                input.OccurrenceId, eventId, binding.Context)
        ] };
    }

    private void Window(string stage, long start, long end, IReadOnlyList<string>? cohort = null)
    {
        var plan = Resolve();
        var input = Assert.Single(plan.RequiredInputs);
        Assert.Equal((_request.Selection.Definition == Ref("parent") ? "physical/" : "root/") + "manufacturing-work-window", input.Key);
        Supply(plan, input, NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingWorkWindow(stage, start, end, cohort)));
    }

    private void Attendance(long start, long end, bool helperActive = true, bool helperPresent = true, int count = 2)
    {
        var plan = Resolve();
        Assert.Equal(count, plan.RequiredInputs.Count);
        foreach (var input in plan.RequiredInputs)
        {
            Assert.Equal((_request.Selection.Definition == Ref("parent") ? "physical/" : "root/") + "manufacturing-attendance", input.Key);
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
        Assert.Equal((_request.Selection.Definition == Ref("parent") ? "physical/" : "root/") + "manufacturing-stage-allocations", input.Key);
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
        var stageReceipts = new[] { Assert.Single(batch.Products), intermediate.Product }
            .Select(p => Assert.Single(p.ProductionReceipts!)).ToArray();
        Assert.All(stageReceipts, r => {
            Assert.Equal(_request.OperationId, r.OperationId);
            Assert.Equal(_authority.Recipe.Reference, r.Recipe);
            Assert.Empty(r.GeneratedOccurrenceIds);
        });
        Assert.NotEqual(stageReceipts[0].ReceiptId, stageReceipts[1].ReceiptId);
        Commit(batch);

        Window("assemble", 5, 5);
        Allocate([new("metal", "metal-use", intermediate.Product.ProductId, 1, ProducerInvocationId: intermediate.InvocationId)], []);
        var final = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal(NativeCraftingCompletionKind.Activity, Assert.Single(final.Invocations).Completion);
        Assert.Equal("completed", final.NextActivity!.Lifecycle);
        var finished = Assert.Single(final.Products);
        Assert.Equal(Ref("finished"), finished.Definition);
        var finalReceipt = Assert.Single(finished.ProductionReceipts!);
        Assert.Equal(_request.OperationId, finalReceipt.OperationId);
        Assert.NotEqual(stageReceipts[1].OperationId, finalReceipt.OperationId);
        Assert.Empty(finished.ApplicableAllowanceReceiptIds!);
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

    private void CheckedStage(int dc, bool retry)
    {
        var recipe = BuildRecipe(timed: false);
        var parameters = recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        var values = new Dictionary<string, JsonElement> {
            ["competency"] = JsonSerializer.SerializeToElement("competency.smithing"),
            ["dc"] = JsonSerializer.SerializeToElement(dc)
        };
        parameters["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
            new("refine", [], Work: new(4, 4), Attendance: new("crafter"),
                Materials: [new("ore", 1, new(Definitions: [Ref("ore")]))],
                Products: [new("finished", Ref("finished"), 1, NativeCraftingProductKind.Final)],
                Checks: [new("quality", "manufacturing-check", "crafter", new("competency-check", values), "production")],
                Failure: retry ? new("restart-stage") : null,
                Retry: retry ? new("fresh-attempt") : null)
        });
        var gate = new NativeCraftingRequirementOption("competency", "competency.smithing", "crafter",
            MinimumRanks: 2, Quantifier: NativeCraftingParticipantQuantifier.All);
        _authority.Recipe = recipe with { Parameters = parameters, Requirements = [
            new("live", gate, Phase: NativeCraftingRequirementPhase.Execution),
            new("quality-gate", gate, Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "refine"),
            new("terminal", gate, Phase: NativeCraftingRequirementPhase.Completion, CompletionBoundary: NativeCraftingCompletionKind.Activity)
        ] };
        var actors = _authority.Context.Participants.ToDictionary(p => p.Key, p => p.Value);
        var actor = actors["character"];
        actors["character"] = actor with { Character = actor.Character with {
            AbilityScores = new Dictionary<string, int> {
                ["strength"] = 16, ["dexterity"] = 10, ["constitution"] = 10,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10
            }
        } };
        _authority.Context = _authority.Context with { Participants = actors,
            Contributions = [new("root", "production", "crafter", "character", "production-proof")] };
        _quirks = new(new("manufacturing-quality", "manufacturing", "physical", 3, 3),
            [new(new(Ref("flaw"), [Ref("flaw-effect")]), NativeCraftingQuirkKind.Flaw, 1,
                new HashSet<string> { "physical" }, Repeatable: true)]);
    }

    private void CheckedWindow(long start, long end, int die)
    {
        Window("refine", start, end);
        Attendance(start, end, helperActive: false);
        Allocate([new("ore", "ore", "ore", 1)], [new("session-fuel", "fuel", "character", 1)]);
        var pending = Resolve();
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/manufacturing-check", input.Key);
        Assert.Equal("character", input.Binding!.CharacterId);
        Supply(pending, input, NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(die)));
    }

    [Fact]
    public void CheckedStageWaitsForFlawEvidenceAndPublishesFunctionalProduct()
    {
        CheckedStage(21, false);
        CheckedWindow(0, 4, 15);
        var pending = Resolve();
        var quirk = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/manufacturing-quirk", quirk.Key);
        Supply(pending, quirk, JsonSerializer.SerializeToElement(1));
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("completed", result.NextActivity!.Lifecycle);
        Assert.Equal(Ref("flaw"), Assert.Single(Assert.Single(result.Products).Quirks).Definition);
        Assert.Contains(result.RequirementOutcomes!, r => r.RequirementId == "quality-gate");
        Assert.Contains(result.RequirementOutcomes!, r => r.RequirementId == "terminal");
        Assert.Equal(1L, Assert.Single(result.Resources).ConsumedQuantity);
    }

    [Fact]
    public void CatastropheTerminatesWithoutProductAndConsumesDueMaterials()
    {
        CheckedStage(33, false);
        CheckedWindow(0, 4, 15);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("failed", result.NextActivity!.Lifecycle);
        Assert.DoesNotContain(result.RequirementOutcomes!, r => r.RequirementId == "quality-gate");
        Assert.Contains(result.RequirementOutcomes!, r => r.RequirementId == "terminal");
        Assert.Equal(NativeCraftingCompletionKind.Activity, Assert.Single(result.Invocations).Completion);
        Assert.Equal(1L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.Empty(result.Products);
        Commit(result);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    [Fact]
    public void AuthoredRestartConsumesFailedAttemptAndRequiresNewWorkAndEvidence()
    {
        CheckedStage(33, true);
        CheckedWindow(0, 4, 15);
        var failure = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, failure.Status);
        Assert.Equal("working", failure.NextActivity!.Lifecycle);
        Assert.Equal("manufacturing-stage-restart-required", failure.Outcome);
        Assert.DoesNotContain(failure.RequirementOutcomes!, r => r.RequirementId == "quality-gate" || r.RequirementId == "terminal");
        Assert.Equal(NativeCraftingCompletionKind.Operation, Assert.Single(failure.Invocations).Completion);
        Assert.Empty(failure.Products);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(failure.NextActivity.Progress, out var progress));
        Assert.Equal(new NativeCraftingWorkAmount(0, 0), Assert.Single(progress!.Stages).Work);
        Assert.Equal(1L, Assert.Single(failure.Resources).ConsumedQuantity);
        Commit(failure);
        CheckedWindow(4, 8, 20);
        for (int i = 0; i < 2; i++)
        {
            var pending = Resolve();
            Supply(pending, Assert.Single(pending.RequiredInputs), JsonSerializer.SerializeToElement(1));
        }
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("completed", result.NextActivity!.Lifecycle);
        Assert.Equal(2, Assert.Single(result.Products).Quirks.Count);
        Assert.Equal(1L, Assert.Single(result.Resources).ConsumedQuantity);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecurringFuelTracksOperatingPeriodsNotSessionCount(bool chargeStarted)
    {
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters.Remove("session-pools");
        parameters["period-pools"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingPeriodCost[] {
            new("refine", 3, chargeStarted, new("period-fuel", "crafter", "fuel", 2))
        });
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        Window("refine", 0, 1);
        Attendance(0, 1);
        if (chargeStarted) Allocate([], [new("period-fuel", "period-one", "character", 2)]);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Equal(chargeStarted ? 2 : 0, first.PoolChanges!.Sum(p => p.Spend.Amount));
        Commit(first);

        Window("refine", 3, 4); // an idle gap is not operating time
        Attendance(3, 4);
        var second = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Empty(second.PoolChanges!);
        Commit(second);

        Window("refine", 4, 6);
        Attendance(4, 6);
        Allocate([new("ore", "ore", "ore", 2)], [
            new("period-fuel", "period-two", "character", 2),
            new("finish-fuel", "finish", "character", 2)
        ]);
        var third = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, third.Status);
        Assert.Equal(4, third.PoolChanges!.Sum(p => p.Spend.Amount));
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(third.NextActivity!.Progress, out var progress));
        Assert.Equal(4L, Assert.Single(progress!.Stages).OperatingDuration);
        Assert.Equal(Ref("byproduct"), Assert.Single(third.Products).Definition);
    }

    [Theory]
    [InlineData("preserve")]
    [InlineData("destroy")]
    [InlineData("unlisted")]
    public void AbandonmentRequiresExplicitDispositionAndDoesNotRepublishCompletedAwards(string disposition)
    {
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters["abandonment"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingAbandonmentPolicy(
            disposition == "preserve" ? [Ref("metal")] : [],
            disposition == "destroy" ? [Ref("metal")] : []));
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        // Cannot abandon an activity that has not begun.
        _authority.Context = _authority.Context with { Configuration = new Dictionary<string, JsonElement> {
            ["activity-action"] = JsonSerializer.SerializeToElement("abandon")
        } };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
        _authority.Context = _authority.Context with { Configuration = null };
        Window("refine", 0, 4);
        Attendance(0, 4);
        Allocate([new("ore", "ore", "ore", 2)], [
            new("session-fuel", "fuel", "character", 1), new("finish-fuel", "finish", "character", 2)
        ]);
        var batch = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, batch.Status);
        var source = Assert.Single(batch.NextActivity!.Intermediates);
        Assert.Equal(Ref("byproduct"), Assert.Single(batch.Products).Definition);
        Commit(batch);
        _authority.Context = _authority.Context with { Configuration = new Dictionary<string, JsonElement> {
            ["activity-action"] = JsonSerializer.SerializeToElement("abandon")
        } };
        var pending = Resolve();
        if (disposition == "unlisted")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, pending.Status);
            Assert.Null(pending.NextActivity);
            Assert.Empty(pending.Products);
            Assert.Empty(pending.Resources);
            return;
        }
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/manufacturing-abandonment", input.Key);
        Supply(pending, input, JsonSerializer.SerializeToElement(true), NativeCraftingInputOrigin.VerifiedChoice);
        var final = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal("abandoned", final.NextActivity!.Lifecycle);
        Assert.Empty(final.NextActivity.Intermediates);
        Assert.Empty(final.Resources);
        Assert.Empty(final.PoolChanges!);
        Assert.DoesNotContain(final.Products, p => p.Definition == Ref("byproduct"));
        Assert.Single(final.IntermediateUses!);
        if (disposition == "preserve")
        {
            var product = Assert.Single(final.Products);
            Assert.Equal(source.Product.Definition, product.Definition);
            Assert.Equal(source.Product.Quantity, product.Quantity);
            Assert.Equal(NativeCraftingProductKind.Final, product.Kind);
            Assert.NotEqual(source.Product.ProductId, product.ProductId);
        }
        else Assert.Empty(final.Products);
        Commit(final);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    [Fact]
    public void IndependentStagesCanOverlapWithDisjointCohortsButNotDuplicateLabor()
    {
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters.Remove("session-pools");
        parameters["allow-concurrent-stages"] = JsonSerializer.SerializeToElement(true);
        parameters["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
            new("refine", [], Work: new(4, 4), Attendance: new("crafter"),
                Products: [new("metal", Ref("metal"), 1, NativeCraftingProductKind.Intermediate)]),
            new("carve", [], Work: new(3, 3), Attendance: new("crafter"),
                Products: [new("wood", Ref("wood"), 1, NativeCraftingProductKind.Intermediate)]),
            new("assemble", ["refine", "carve"],
                Materials: [new("metal", 1, new(Definitions: [Ref("metal")])),
                    new("wood", 1, new(Definitions: [Ref("wood")]))],
                Products: [new("finished", Ref("finished"), 1, NativeCraftingProductKind.Final)])
        });
        _authority.Recipe = _authority.Recipe with { Parameters = parameters, Requirements = [] };
        Window("refine", 0, 4, ["character"]);
        Attendance(0, 4, count: 1);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Equal(NativeCraftingCompletionKind.Stage, Assert.Single(first.Invocations).Completion);
        Commit(first);

        Window("carve", 0, 3, ["character"]); // would credit the same performer twice
        var conflict = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, conflict.Status);
        Assert.Null(conflict.NextActivity);
        _authority.Context = _authority.Context with { Inputs = null };
        Window("carve", 0, 3, ["helper"]);
        Attendance(0, 3, count: 1);
        var second = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Equal(2, second.NextActivity!.Intermediates.Count);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingProgress>(second.NextActivity.Progress, out var progress));
        Assert.Equal(4L, progress!.LastEnd);
        Assert.Equal(2, progress.Reservations!.Count);
        var metal = second.NextActivity.Intermediates.Single(i => i.Product.Definition == Ref("metal"));
        var wood = second.NextActivity.Intermediates.Single(i => i.Product.Definition == Ref("wood"));
        Commit(second);

        Window("assemble", 3, 3); // refine was not complete until time 4
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
        _authority.Context = _authority.Context with { Inputs = null };
        Window("assemble", 4, 4);
        Allocate([new("metal", "metal-use", metal.Product.ProductId, 1, ProducerInvocationId: metal.InvocationId),
            new("wood", "wood-use", wood.Product.ProductId, 1, ProducerInvocationId: wood.InvocationId)], []);
        var final = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal("completed", final.NextActivity!.Lifecycle);
        Assert.Equal(Ref("finished"), Assert.Single(final.Products).Definition);
        Assert.Equal(2, final.IntermediateUses!.Count);
    }

    private void SetupComposed()
    {
        var parameters = new Dictionary<string, JsonElement> {
            ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
                new("refine", [], Work: new(8, 4, AllowsCombinedLabor: true), Attendance: new("crafter", 2),
                    Materials: [new("ore", 2, new(Definitions: [Ref("ore")]))],
                    Products: [new("metal", Ref("metal"), 1, NativeCraftingProductKind.Intermediate)])
            })
        };
        var gate = new NativeCraftingRequirementOption("competency", "competency.smithing", "crafter",
            MinimumRanks: 2, Quantifier: NativeCraftingParticipantQuantifier.All);
        _authority.Recipe = _authority.Recipe with { Parameters = parameters, Requirements = [
            new("initiation", gate),
            new("live", gate, Phase: NativeCraftingRequirementPhase.Execution),
            new("terminal", gate, Phase: NativeCraftingRequirementPhase.Completion, CompletionBoundary: NativeCraftingCompletionKind.Invocation)
        ] };
        _authority.ParentRecipe = new(Ref("parent"), "forging", [], new Dictionary<string, JsonElement>());
        _request = _request with { Selection = new(Definition: Ref("parent")) };
    }

    [Fact]
    public void PersistentChildResumesFromParentProgressAndPublishesOnlyThroughRoot()
    {
        SetupComposed();
        Window("refine", 0, 2);
        Attendance(0, 2);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Empty(first.Products);
        Assert.Empty(first.Resources);
        Assert.Equal("forging", first.NextActivity!.ProcedureId);
        Assert.Equal(99, first.NextActivity.SchemaVersion); // unrelated parent schema
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingComposedState>(
            first.NextActivity.Progress, out var child));
        Assert.Equal("physical", child!.InvocationId);
        Assert.Equal("working", child.Lifecycle);
        Assert.Equal(0L, child.RootRevision);
        Assert.Equal(new NativeCraftingWorkAmount(4, 2), Assert.Single(child.Progress!.Stages).Work);
        Assert.DoesNotContain(first.RequirementOutcomes!, r => r.RequirementId == "terminal");
        Commit(first);

        Window("refine", 2, 4);
        Attendance(2, 4);
        Allocate([new("ore", "ore", "ore", 2)], []);
        var final = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal("forging", final.NextActivity!.ProcedureId);
        Assert.Equal("completed", final.NextActivity.Lifecycle);
        Assert.Equal(NativeCraftingCompletionKind.Invocation, final.Invocations.Single(i => i.InvocationId == "physical").Completion);
        Assert.Equal(NativeCraftingCompletionKind.Activity, final.Invocations.Single(i => i.InvocationId == "root").Completion);
        Assert.Equal(Ref("metal"), Assert.Single(final.Products).Definition);
        Assert.Single(final.PublishedIntermediates!);
        Assert.Empty(final.NextActivity.Intermediates);
        Assert.Equal(2L, Assert.Single(final.Resources).ConsumedQuantity);
        Assert.Contains(final.RequirementOutcomes!, r => r.RequirementId == "terminal" && r.InvocationId == "physical");
        Assert.Contains(final.RequirementOutcomes!, r => r.RequirementId == "initiation" && r.PreviouslyCommitted);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingComposedState>(
            final.NextActivity.Progress, out var completed));
        Assert.Equal("completed", completed!.Lifecycle);
        Assert.Equal(1L, completed.RootRevision);
        Commit(final);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    [Fact]
    public void ComposedStateCannotBeInjectedThroughRootConfiguration()
    {
        var parameters = new Dictionary<string, JsonElement> {
            ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
                new("refine", [], Products: [new("metal", Ref("metal"), 1, NativeCraftingProductKind.Final)])
            })
        };
        _authority.Recipe = _authority.Recipe with { Parameters = parameters, Requirements = [] };
        _authority.Context = _authority.Context with { Configuration = new Dictionary<string, JsonElement> {
            ["composed-state"] = NativeCraftingRecipeDefinitionCodec.Encode(
                NativeManufacturingComposedState.Begin("activity", "physical", Ref("recipe"), _catalog.Fingerprint))
        } };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    private sealed class PersistentParent : INativeCraftingProcedure
    {
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "manufacturing" },
            [new(null, "working"), new(null, "completed"), new("working", "working"), new("working", "completed")],
            CompletionLifecycleStates: new HashSet<string> { "completed" });
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Persistent;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            NativeCraftingStep Fail() => new(NativeCraftingPlanStatus.Unresolved, "parent-progress-invalid", [], [], []);
            if (scope.Context.ActivityId is not { } activityId) return Fail();
            var previous = scope.Context.Activity;
            var state = previous is null ? NativeManufacturingComposedState.Begin(activityId, "physical",
                Ref("recipe"), scope.Context.Fingerprint) : null;
            if (previous is not null &&
                (!NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingComposedState>(previous.Progress, out state) ||
                    state is null || previous.Lifecycle != "working")) return Fail();
            var child = scope.Invoke(new("physical", new(Definition: Ref("recipe")), Parameters:
                new Dictionary<string, JsonElement> {
                    ["composed-state"] = NativeCraftingRecipeDefinitionCodec.Encode(state!)
                }));
            if (child.Status != NativeCraftingPlanStatus.Resolved) return child;
            Assert.Null(child.ActivityUpdate);
            var progress = Assert.IsType<JsonElement>(child.ComposedProgress);
            Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingComposedState>(progress, out var next));
            if (next!.Lifecycle == "working")
                return new(NativeCraftingPlanStatus.Resolved, "parent-working", [], [], [],
                    ActivityUpdate: new("working", 99, progress), Completion: NativeCraftingCompletionKind.Operation);
            if (next.Lifecycle != "completed") return Fail();
            var product = Assert.Single(child.Products);
            return new(NativeCraftingPlanStatus.Resolved, "parent-completed", [], [], [],
                ActivityUpdate: new("completed", 99, progress), Completion: NativeCraftingCompletionKind.Activity,
                IntermediateTransfers: [new("publish-child", "physical", product.ProductId, product.Quantity, "parent-award")]);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ActualAssemblyTransfersIntactIntermediateQuirkAndInherentPropertyOnlyWithHistory(bool historyValid)
    {
        CheckedStage(21, false);
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(values["stages"], out var original));
        var propertyRef = Ref("property.inherent");
        var quirkRef = Ref("flaw");
        values["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
            Assert.Single(original!) with { Products = [new("metal", Ref("metal"), 1, NativeCraftingProductKind.Intermediate)] },
            new("assemble", ["refine"],
                Materials: [new("metal", 1, new(Definitions: [Ref("metal")])),
                    new("inherent", 1, new(Definitions: [Ref("material-inherent")]))],
                Products: [new("finished", Ref("finished"), 1, NativeCraftingProductKind.Final)],
                QuirkPropagation: [new("transfer-flaw", "metal", quirkRef, "finished")])
        });
        values["ordinary-transfers"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingOrdinaryTransferRule[] {
            new("inherent", "original-property", propertyRef, "finished", "inherited-property", "assemble")
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        var holdings = _authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
        holdings["inherent"] = new("inherent", Ref("material-inherent"), 1);
        _authority.Context = _authority.Context with {
            Holdings = holdings,
            ExistingItems = [new("inherent", 1, new("inherent", Ref("material-inherent"), 1,
                NativeCraftingProductKind.Final, [new("original-property", propertyRef, "original-source",
                    JsonSerializer.SerializeToElement(42))], []))]
        };
        _materialAuthority = new(ValidateQuirkProjection: _ => true, Applicable: (_, _, _) => true,
            AuthorizeOrdinaryTransfer: (_, _, _) => true, DestinationEligible: (_, _) => true,
            QuirkApplicable: (_, _) => true, AuthorizeQuirkTransfer: (_, _, _) => true,
            HistoricalAllowancesValid: _ => historyValid ? true : null);
        CheckedWindow(0, 4, 15);
        var pending = Resolve();
        Supply(pending, Assert.Single(pending.RequiredInputs), JsonSerializer.SerializeToElement(1));
        var refinement = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, refinement.Status);
        Assert.Empty(refinement.Products);
        var source = Assert.Single(refinement.NextActivity!.Intermediates);
        var quirk = Assert.Single(source.Product.Quirks);
        Commit(refinement);
        Window("assemble", 4, 4);
        Allocate([new("metal", "metal", source.Product.ProductId, 1, ProducerInvocationId: source.InvocationId),
            new("inherent", "inherent", "inherent", 1)], []);
        var result = Resolve();
        if (!historyValid)
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Null(result.NextActivity);
            return;
        }
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        var final = Assert.Single(result.Products);
        var inherited = Assert.Single(final.Properties.Where(p => p.PropertyId == "inherited-property"));
        Assert.Equal("original-source", inherited.SourceOccurrenceId);
        Assert.Equal(42, inherited.Value!.Value.GetInt32());
        var moved = Assert.Single(final.Quirks);
        Assert.Equal(quirk.OccurrenceId, moved.OccurrenceId);
        Assert.Equal(quirk.OriginId, moved.OriginId);
        Assert.Equal(quirk.Definition, moved.Definition);
        Assert.Empty(result.NextActivity!.Intermediates);
        Assert.Single(result.IntermediateUses!);
    }

    [Theory]
    [InlineData("preserve")]
    [InlineData("destroy")]
    [InlineData("unlisted")]
    public void CatastrophicTerminalStageAccountsForUnrelatedIntermediateStock(string disposition)
    {
        CheckedStage(33, false);
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(parameters["stages"], out var old));
        var checkedStage = Assert.Single(old!);
        parameters.Remove("session-pools");
        parameters["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
            new("refine", [], Products: [
                new("metal", Ref("metal"), 1, NativeCraftingProductKind.Intermediate),
                new("wood", Ref("wood"), 1, NativeCraftingProductKind.Intermediate)]),
            new("assemble", ["refine"], Materials: [new("metal", 1, new(Definitions: [Ref("metal")]))],
                Products: [new("finished", Ref("finished"), 1, NativeCraftingProductKind.Final)], Checks: checkedStage.Checks)
        });
        if (disposition != "unlisted")
            parameters["catastrophe-stock"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingAbandonmentPolicy(
                disposition == "preserve" ? [Ref("wood")] : [], disposition == "destroy" ? [Ref("wood")] : []));
        _authority.Recipe = _authority.Recipe with { Parameters = parameters, Requirements = [] };
        Window("refine", 0, 0);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        var stock = first.NextActivity!.Intermediates;
        var metal = stock.Single(i => i.Product.Definition == Ref("metal"));
        var wood = stock.Single(i => i.Product.Definition == Ref("wood"));
        Commit(first);
        Window("assemble", 0, 0);
        Allocate([new("metal", "metal", metal.Product.ProductId, 1, ProducerInvocationId: metal.InvocationId)], []);
        Supply(Resolve(), Assert.Single(Resolve().RequiredInputs), NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)));
        var final = Resolve();
        if (disposition == "unlisted")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, final.Status);
            Assert.Empty(final.Products);
            Assert.Empty(final.IntermediateUses!);
            Assert.Null(final.NextActivity);
            return;
        }
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal("failed", final.NextActivity!.Lifecycle);
        Assert.Empty(final.NextActivity.Intermediates);
        Assert.Equal(2, final.IntermediateUses!.Count);
        Assert.Contains(final.IntermediateUses!, u => u.ProductId == metal.Product.ProductId);
        Assert.Contains(final.IntermediateUses!, u => u.ProductId == wood.Product.ProductId);
        if (disposition == "preserve")
            Assert.Equal(Ref("wood"), Assert.Single(final.Products).Definition);
        else Assert.Empty(final.Products);
    }

    [Fact]
    public void PersistentMappedChecksPublishIndividuallyQualifiedBatchAtStageCompletion()
    {
        CheckedStage(15, false);
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(parameters["stages"], out var original));
        var stage = Assert.Single(original!);
        var check = Assert.Single(stage.Checks!);
        parameters["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
            stage with {
                Products = [new("one", Ref("finished"), 1, NativeCraftingProductKind.Final),
                    new("two", Ref("finished"), 1, NativeCraftingProductKind.Final)],
                Checks = [check with { Id = "first" }, check with { Id = "second" }]
            }
        });
        parameters["check-destinations"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingCheckDestination[] {
            new("first", "one", "refine"), new("second", "two", "refine")
        });
        _authority.Recipe = _authority.Recipe with { Parameters = parameters, Requirements = [] };
        // Use two ordinary check results (DC 15, total 15 and 16).
        Window("refine", 0, 4);
        Attendance(0, 4, helperActive: false);
        Allocate([new("ore", "ore", "ore", 1)], [new("session-fuel", "fuel", "character", 1)]);
        var pending = Resolve();
        Supply(pending, Assert.Single(pending.RequiredInputs), NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(10)));
        pending = Resolve();
        Supply(pending, Assert.Single(pending.RequiredInputs), NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(11)));
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("completed", result.NextActivity!.Lifecycle);
        Assert.Equal(2, result.Products.Count);
        Assert.All(result.Products, p => Assert.Empty(p.Quirks));
        Assert.Equal(1L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.Equal(1, Assert.Single(result.PoolChanges!).Spend.Amount);
    }

    [Fact]
    public void CanonicalAlchemicalActuatorRecipeTopologyConservesIntermediateAndRetainedMaterial()
    {
        // This is a compatibility fixture, not approval of candidate Construct
        // costs or a migration of the existing quotation procedure.
        NativeCatalogSnapshot? real = null;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var root = Path.Combine(folder.FullName, "data", "rulesets");
            if (!File.Exists(Path.Combine(root, "first-party-001", "native", "origination",
                "construct-assembly", "crafting-recipes.json"))) continue;
            real = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            break;
        }
        Assert.NotNull(real);
        _catalog = real;
        NativeCraftingReference Canonical(string id)
        {
            Assert.True(real.TryGetById(id, out var entity));
            return new(id, entity!.RulesetId, real.Fingerprint);
        }
        var recipeRef = Canonical("crafting-recipe.construct-component.alchemical-actuator");
        var reagent = Canonical("crafting-material.alchemical-reagent");
        var medium = Canonical("crafting-material.activated-medium");
        var material = Canonical("construct-material.steel");
        var actuator = Canonical("construct-component.alchemical-actuator");
        Assert.True(real.TryGetById(recipeRef.DefinitionId, out var source));
        var steps = source!.Definition.GetProperty("stages").EnumerateArray().ToArray();
        Assert.Equal(2, steps.Length);
        var prepare = steps[0];
        var assemble = steps[1];
        Assert.Equal("prepare-medium", prepare.GetProperty("stepId").GetString());
        Assert.Equal("assemble", assemble.GetProperty("stepId").GetString());
        Assert.Equal("prepare-medium", Assert.Single(assemble.GetProperty("dependencies").EnumerateArray()).GetString());
        var firstInput = Assert.Single(prepare.GetProperty("inputs").EnumerateArray());
        var firstOutput = Assert.Single(prepare.GetProperty("outputs").EnumerateArray());
        var secondInputs = assemble.GetProperty("inputs").EnumerateArray().ToArray();
        Assert.Equal(reagent.DefinitionId, firstInput.GetProperty("materialId").GetString());
        Assert.Equal(medium.DefinitionId, firstOutput.GetProperty("materialId").GetString());
        var slot = secondInputs.Single(i => i.TryGetProperty("materialSlot", out _));
        Assert.Equal("actuator", slot.GetProperty("materialSlot").GetString());
        Assert.True(slot.GetProperty("retainedInProduct").GetBoolean());
        var firstQuantity = firstInput.GetProperty("amount").GetInt64();
        var intermediateQuantity = firstOutput.GetProperty("amount").GetInt64();
        var secondQuantity = secondInputs.Single(i => i.TryGetProperty("materialId", out var id) &&
            id.GetString() == reagent.DefinitionId).GetProperty("amount").GetInt64();
        var retainedQuantity = slot.GetProperty("amount").GetInt64();
        Assert.Equal(intermediateQuantity, secondInputs.Single(i => i.TryGetProperty("materialId", out var id) &&
            id.GetString() == medium.DefinitionId).GetProperty("amount").GetInt64());
        var propertyRef = new NativeCraftingReference("fixture.composition", "fixture", "1");
        var stages = new NativeCraftingRecipeStageDefinition[] {
            new("prepare-medium", [], Materials: [new("reagent", firstQuantity, new(Definitions: [reagent]))],
                Products: [new("medium", medium, intermediateQuantity, NativeCraftingProductKind.Intermediate)]),
            new("assemble", ["prepare-medium"], Materials: [
                new("medium", intermediateQuantity, new(Definitions: [medium])),
                new("reagent", secondQuantity, new(Definitions: [reagent])),
                new("actuator-material", retainedQuantity, new(Definitions: [material]), RetainedQuantity: retainedQuantity)
            ], Products: [new("actuator", actuator, 1, NativeCraftingProductKind.Final, [
                new("composition", propertyRef, new("retained-composition", new Dictionary<string, JsonElement> {
                    ["requirements"] = JsonSerializer.SerializeToElement(new[] { "actuator-material" })
                }))
            ])])
        };
        var gates = steps.Select(step => new NativeCraftingRequirement(
            step.GetProperty("stepId").GetString()! + "-qualification",
            new("competency", step.GetProperty("competencyId").GetString()!, "crafter",
                MinimumRanks: step.GetProperty("minimumRanks").GetInt32(),
                Quantifier: NativeCraftingParticipantQuantifier.All),
            Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: step.GetProperty("stepId").GetString())).ToArray();
        _authority.Recipe = new(recipeRef, "manufacturing", gates, new Dictionary<string, JsonElement> {
            ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(stages)
        });
        _request = new(real.RulesetId, real.Fingerprint, "character", 4, Guid.NewGuid(),
            new(Definition: recipeRef), ActivityId: "activity");
        var actor = new NativeCraftingParticipant("character", 4,
            new(real.RulesetId, real.Fingerprint, new Dictionary<string,int>(), []),
            new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.alchemy"] = new(2, false)
            }, "actor-proof");
        _authority.Context = new(real.RulesetId, real.Fingerprint, "character", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor },
            new Dictionary<string, NativeCraftingHolding> {
                ["reagent"] = new("reagent", reagent, firstQuantity + secondQuantity),
                ["material"] = new("material", material, retainedQuantity)
            }, new HashSet<Guid>(), [new("crafter", "character")], ActivityId: "activity");
        Window("prepare-medium", 0, 0);
        Allocate([new("reagent", "first", "reagent", firstQuantity)], []);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Empty(first.Products);
        Assert.Equal(firstQuantity, Assert.Single(first.Resources).ConsumedQuantity);
        var intermediate = Assert.Single(first.NextActivity!.Intermediates);
        Assert.Equal(medium, intermediate.Product.Definition);
        Commit(first);
        Window("assemble", 0, 0);
        Allocate([
            new("medium", "medium-use", intermediate.Product.ProductId, intermediateQuantity, ProducerInvocationId: intermediate.InvocationId),
            new("reagent", "second", "reagent", secondQuantity),
            new("actuator-material", "material-use", "material", retainedQuantity, RetainedQuantity: retainedQuantity)
        ], []);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("completed", result.NextActivity!.Lifecycle);
        Assert.Empty(result.NextActivity.Intermediates);
        Assert.Equal(intermediate.Product.ProductId, Assert.Single(result.IntermediateUses!).ProductId);
        Assert.Equal(secondQuantity, result.Resources.Single(r => r.HoldingId == "reagent").ConsumedQuantity);
        var debit = result.Resources.Single(r => r.HoldingId == "material");
        Assert.Equal(retainedQuantity, debit.ConsumedQuantity);
        Assert.Equal(retainedQuantity, debit.RetainedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal(actuator, product.Definition);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRetainedMaterial[]>(
            Assert.Single(product.Properties).Value!.Value, out var composition));
        var retained = Assert.Single(composition!);
        Assert.Equal(material, retained.Definition);
        Assert.Equal(retainedQuantity, retained.Quantity);
        Assert.Equal(debit.UseId, retained.UseId);
    }

    [Fact]
    public void CheckedPersistentChildKeepsPhysicalQualityAndCommitsOnlyThroughParent()
    {
        CheckedStage(21, false);
        SetupComposed();
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(
            parameters["stages"], out var stages));
        var stage = Assert.Single(stages!);
        var values = new Dictionary<string, JsonElement> {
            ["competency"] = JsonSerializer.SerializeToElement("competency.smithing"),
            ["dc"] = JsonSerializer.SerializeToElement(21)
        };
        var check = new NativeCraftingRecipeCheckDefinition("physical-check", "manufacturing-check",
            "crafter", new("competency-check", values), "production");
        parameters["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new[] {
            stage with { Checks = [check] }
        });
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        _authority.Context = _authority.Context with {
            Contributions = [new("physical", "production", "crafter", "character", "physical-proof")]
        };
        Assert.Equal("strength", NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, check));
        Window("refine", 0, 2);
        Attendance(0, 2);
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Empty(first.Products);
        Commit(first);
        Window("refine", 2, 4);
        Attendance(2, 4);
        Allocate([new("ore", "ore", "ore", 2)], []);
        var pending = Resolve();
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("physical/manufacturing-check", input.Key);
        Assert.Equal("character", input.Binding!.CharacterId);
        Supply(pending, input, NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)));
        pending = Resolve();
        input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("physical/manufacturing-quirk", input.Key);
        Supply(pending, input, JsonSerializer.SerializeToElement(1));
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        var product = Assert.Single(result.Products);
        var quirk = Assert.Single(product.Quirks);
        Assert.Equal("manufacturing", quirk.OriginKind);
        Assert.Equal(Ref("flaw"), quirk.Definition);
        Assert.Single(result.PublishedIntermediates!);
        Assert.Equal("forging", result.NextActivity!.ProcedureId);
        Assert.Equal("completed", result.NextActivity.Lifecycle);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.Equal(NativeCraftingCompletionKind.Invocation,
            result.Invocations.Single(i => i.InvocationId == "physical").Completion);
        Commit(result);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    public void Dispose() => Directory.Delete(_directory, true);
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
