using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeRecipeCookingTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "cooking-" + Guid.NewGuid().ToString("N"));
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");
    private static JsonElement Encode<T>(T value) => NativeCraftingRecipeDefinitionCodec.Encode(value);

    [Theory]
    [InlineData(-14, 0, 4)] [InlineData(-13, 0, 4)]
    [InlineData(-12, 0, 3)] [InlineData(-9, 0, 3)]
    [InlineData(-8, 0, 2)] [InlineData(-5, 0, 2)]
    [InlineData(-4, 0, 1)] [InlineData(-1, 0, 1)]
    [InlineData(0, 0, 0)] [InlineData(4, 0, 0)]
    [InlineData(5, 1, 0)] [InlineData(8, 1, 0)]
    [InlineData(9, 2, 0)] [InlineData(12, 2, 0)]
    [InlineData(13, 3, 0)] [InlineData(14, 3, 0)]
    public void CulinaryBandsDoNotDestroyMeals(int margin, int boons, int flaws)
    {
        var result = NativeCraftingOutcomes.Resolve(20 + margin, 20, NativeRecipeCookingPolicy.GraduatedOutcomes);
        Assert.NotNull(result);
        Assert.Equal(boons, result!.Boons);
        Assert.Equal(flaws, result.Flaws);
        Assert.False(result.Catastrophic);
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(1, 0)] [InlineData(2, 1)]
    [InlineData(3, 2)] [InlineData(4, 3)]
    public void CulinaryAllowanceIsSeparate(int potency, int allowance)
    {
        var result = NativeRecipeCookingPolicy.EvaluatePotency(potency == 0 ? null : new(Ref("essence"), "holding", potency), 0);
        Assert.NotNull(result);
        Assert.Equal(allowance, result!.TotalBoonAllowance);
    }

    [Fact]
    public void UnsupportedCulinaryPotencyIsNotExtrapolated()
    {
        Assert.Null(NativeRecipeCookingPolicy.EvaluatePotency(new(Ref("deific"), "holding", 5), 0));
        Assert.Null(NativeRecipeCookingPolicy.EvaluatePotency(null, 5));
    }

    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("culinary-exploration", NativeCraftingPlanStatus.Resolved)]
    [InlineData("knowledge-missing", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("knowledge-unresolved", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("destination-denied", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("destination-unresolved", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("insufficient", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("duplicate-operation", NativeCraftingPlanStatus.AlreadyCommitted)]
    [InlineData("unsupported", NativeCraftingPlanStatus.Unresolved)]
    public void OrdinaryMealThroughActualFoundation(string scenario, NativeCraftingPlanStatus expected)
    {
        var folder = Path.Combine(directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """{"id":"competency.cooking","name":"Cooking","kind":"competency"}""");
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(directory, "first-party-001"));
        var recipe = Ref("ordinary-meal");
        var grain = Ref("grain");
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint, "character", 0,
            Guid.NewGuid(), new(Definition: recipe));
        var actor = new NativeCraftingParticipant("character", 0,
            new(catalog.RulesetId, catalog.Fingerprint, new Dictionary<string,int>(), []),
            new Dictionary<string, NativeCompetencyTrainingState> { [NativeRecipeCookingProcedure.Cooking] = new(0, false) },
            "actor-evidence");
        var batchId = Guid.NewGuid();
        var parameters = new Dictionary<string, JsonElement> {
            ["materials"] = Encode(new NativeCraftingMaterialRequirement[] { new("grain", 2, new(Definitions: [grain])) }),
            ["products"] = Encode(new NativeCraftingRecipeProductDefinition[] {
                new("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
                    [new("creator", Ref("creator-level"), new("creator-level"))]) })
        };
        if (scenario == "unsupported") parameters["stages"] = Encode(new[] { "unknown" });
        var definition = new NativeCraftingRecipe(recipe, NativeRecipeCookingProcedure.ProcedureId, [], parameters);
        var context = new NativeCraftingVerifiedContext(catalog.RulesetId, catalog.Fingerprint, "character", 0, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["grain"] = new("grain", grain, scenario == "insufficient" ? 1 : 2) },
            scenario == "duplicate-operation" ? new HashSet<Guid> { request.OperationId } : new HashSet<Guid>(),
            [new("cook", "character")], Configuration: new Dictionary<string, JsonElement> {
                ["allocations"] = Encode(new NativeCraftingMaterialAllocation[] { new("grain", "consume-grain", "grain", 2) }),
                ["batchId"] = Encode(batchId.ToString("D"))
            });
        if (scenario == "culinary-exploration")
        {
            var spice = Ref("spice");
            context = context with {
                Holdings = new Dictionary<string, NativeCraftingHolding>(context.Holdings) {
                    ["spice"] = new("spice", spice, 1) },
                ExistingItems = [new("spice", 0, new("spice-product", spice, 1,
                    NativeCraftingProductKind.Final, [new("nutrition", Ref("nutrition"), "spice-product")], []))]
            };
        }
        var handler = new NativeRecipeCookingProcedure(new Evidence(scenario));
        var result = new NativeCraftingFramework(catalog, new Authority(context, definition), [handler]).Resolve(request);
        Assert.Equal(expected, result.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            return;
        }
        if (scenario == "culinary-exploration")
        {
            Assert.Equal(2, result.Resources.Count);
            Assert.Equal(1L, result.Resources.Single(x => x.HoldingId == "spice").ConsumedQuantity);
        }
        else Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal("meal-" + batchId.ToString("D"), product.ProductId);
        Assert.Equal(4L, product.Quantity);
        Assert.Empty(product.Quirks);
        Assert.Equal(0, product.Properties.Single(p => p.PropertyId == "creator").Value!.Value.GetInt32());
        if (scenario == "culinary-exploration")
            Assert.Equal(Ref("nutrition"), product.Properties.Single(p => p.PropertyId == "extra-nutrition").Definition);
        else Assert.Single(product.Properties);
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(request.OperationId, receipt.OperationId);
        Assert.Equal(recipe, receipt.Recipe);
        Assert.Empty(receipt.GeneratedOccurrenceIds);
        Assert.Empty(product.ApplicableAllowanceReceiptIds!);
        Assert.Null(result.NextActivity);
    }


    [Theory]
    [InlineData("ordinary", 10, 15, 0, false, 0)]
    [InlineData("alternative", 10, 17, 0, false, 0)]
    [InlineData("boundary", 20, 39, 4, true, 0)]
    [InlineData("boundary", 20, 38, 4, true, 0)]
    [InlineData("boundary", 20, 37, 3, true, 0)]
    [InlineData("boundary", 20, 34, 3, true, 0)]
    [InlineData("boundary", 20, 33, 2, true, 0)]
    [InlineData("boundary", 20, 30, 2, true, 0)]
    [InlineData("boundary", 20, 29, 1, true, 0)]
    [InlineData("boundary", 20, 26, 1, true, 0)]
    [InlineData("boundary", 20, 25, 0, true, 0)]
    [InlineData("boundary", 20, 21, 0, true, 0)]
    [InlineData("boundary", 20, 20, 1, true, 0)]
    [InlineData("boundary", 20, 17, 1, true, 0)]
    [InlineData("boundary", 20, 16, 2, true, 0)]
    [InlineData("boundary", 20, 13, 2, true, 0)]
    [InlineData("boundary", 20, 12, 3, true, 0)]
    [InlineData("boundary", 20, 11, 3, true, 0)]
    [InlineData("fake-essence", 20, 10, 0, true, 0)]
    [InlineData("insufficient-essence", 20, 10, 0, true, 0)]
    [InlineData("four-flaws", 1, 19, 4, false, 0)]
    [InlineData("magical", 20, 10, 1, true, 0)]
    [InlineData("magical-checkless", 20, 10, 0, true, 0)]
    [InlineData("magical-zero-quirks", 5, 10, 0, true, 0)]
    [InlineData("portion-only-eligibility", 20, 10, 0, true, 0)]
    [InlineData("additional-boons", 20, 10, 1, true, 0)]
    [InlineData("derived-final-denied", 20, 10, 1, true, 0)]
    [InlineData("derived-final-valid", 20, 10, 1, true, 0)]
    [InlineData("quality-consume-authorized", 10, 15, 0, false, 0)]
    [InlineData("quality-consume-denied", 10, 15, 0, false, 0)]
    [InlineData("quality-consume-unknown", 10, 15, 0, false, 0)]
    [InlineData("quality-consume-partial", 10, 15, 0, false, 0)]
    [InlineData("quality-consume-invalid-projection", 10, 15, 0, false, 0)]
    [InlineData("pending", 20, 10, 0, false, 0)]
    [InlineData("insufficient-potency", 20, 10, 0, true, 3)]
    public void CheckedMealThroughActualFoundation(string scenario, int die, int dc, int quirks,
        bool magical, int minimumOverride)
    {
        var folder = Path.Combine(directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """{"id":"competency.cooking","name":"Cooking","kind":"competency"}""");
        File.WriteAllText(Path.Combine(folder, "native", "essence.json"),
            """
            [
              {"id":"item.crafting-essence.robust","name":"Robust Essence","kind":"item","inventoryCategory":"essence","essenceGrade":"robust"},
              {"id":"item.crafting-essence.mythic","name":"Mythic Essence","kind":"item","inventoryCategory":"essence","essenceGrade":"mythic"},
              {"id":"item.crafting-essence.fake","name":"Robust Essence","kind":"item","inventoryCategory":"essence","essenceGrade":"robust"}
            ]
            """);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(directory, "first-party-001"));
        var recipe = Ref("checked-meal");
        var grain = Ref("grain");
        var essence = Ref(scenario == "boundary" ? "item.crafting-essence.mythic" :
            scenario == "fake-essence" ? "item.crafting-essence.fake" : "item.crafting-essence.robust");
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint, "character", 0,
            Guid.NewGuid(), new(Definition: recipe));
        var actor = new NativeCraftingParticipant("character", 0,
            new(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string,int> { ["constitution"] = 14, ["intelligence"] = 18 }, []),
            new Dictionary<string, NativeCompetencyTrainingState> { [NativeRecipeCookingProcedure.Cooking] = new(3, false) },
            "actor-evidence");
        var materials = new List<NativeCraftingMaterialRequirement> { new("grain", 2, new(Definitions: [grain])) };
        var allocations = new List<NativeCraftingMaterialAllocation> { new("grain", "consume-grain", "grain", 2) };
        var holdings = new Dictionary<string, NativeCraftingHolding> { ["grain"] = new("grain", grain, 2) };
        if (magical)
        {
            materials.Add(new("essence", 1, new(Definitions: [essence])));
            allocations.Add(new("essence", "consume-essence", "essence", 1));
            holdings["essence"] = new("essence", essence, scenario == "insufficient-essence" ? 0 : 1);
        }
        var checkParameters = new Dictionary<string, JsonElement> { ["dc"] = Encode(dc) };
        if (scenario == "alternative") checkParameters["ability"] = Encode("intelligence");
        var parameters = new Dictionary<string, JsonElement> {
            ["materials"] = Encode(materials.ToArray()),
            ["products"] = Encode(new NativeCraftingRecipeProductDefinition[] {
                new("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
                    [new("creator", Ref("creator-level"), new("creator-level"))]) }),
            ["checks"] = Encode(new NativeCraftingRecipeCheckDefinition[] {
                new("finish", "cooking-roll", "cook", new("cooking-outcome", checkParameters)) }),
            ["quirkPool"] = Encode("food")
        };
        if (scenario == "magical-checkless") { parameters.Remove("checks"); parameters.Remove("quirkPool"); }
        if (scenario == "portion-only-eligibility") parameters["products"] = Encode(
            new NativeCraftingRecipeProductDefinition[] {
                new("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
                    [new("creator", Ref("creator-level"), new("creator-level")),
                     new("garnish", Ref("garnish"), new("portion-value", new Dictionary<string, JsonElement> {
                         ["index"] = Encode(0), ["value"] = Encode(new { kind = "herb" }) }))]) });
        if (scenario is "derived-final-denied" or "derived-final-valid") parameters["products"] = Encode(
            new NativeCraftingRecipeProductDefinition[] {
                new("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
                    [new("nutrition", Ref("nutrition"), new("material-property", new Dictionary<string, JsonElement> {
                        ["useId"] = Encode("consume-grain"), ["propertyId"] = Encode("grain-nutrition") }))]) });
        if (magical) parameters["magic"] = Encode(new NativeRecipeCookingMagic("rare", "essence",
            minimumOverride == 0 ? 2 : minimumOverride));
        var definition = new NativeCraftingRecipe(recipe, NativeRecipeCookingProcedure.ProcedureId, [], parameters);
        var context = new NativeCraftingVerifiedContext(catalog.RulesetId, catalog.Fingerprint, "character", 0, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor }, holdings, new HashSet<Guid>(),
            [new("cook", "character")], Configuration: new Dictionary<string, JsonElement> {
                ["allocations"] = Encode(allocations.ToArray()), ["batchId"] = Encode(Guid.NewGuid().ToString("D"))
            });
        if (scenario is "derived-final-denied" or "derived-final-valid") context = context with {
            ExistingItems = [new("grain", 0, new("grain", grain, 2, NativeCraftingProductKind.Final,
                [new("grain-nutrition", Ref("nutrition"), "grain-source", Encode(2))], []))] };
        if (scenario.StartsWith("quality-consume-", StringComparison.Ordinal))
        {
            var quantity = scenario == "quality-consume-partial" ? 3L : 2L;
            holdings["grain"] = new("grain", grain, quantity);
            context = context with { ExistingItems = [new("grain", 0, new("grain", grain,
                quantity, NativeCraftingProductKind.Final, [],
                [new("source-quality", Ref("source-flaw"), "manufacturing", "source",
                    [new("source-effect", Ref("source-effect"), "source-quality")])]))] };
        }
        var handler = new NativeRecipeCookingProcedure(new Evidence(scenario));
        NativeCraftingPlan Run() => new NativeCraftingFramework(catalog, new Authority(context, definition), [handler]).Resolve(request);
        var result = Run();
        if (minimumOverride != 0 || scenario is "fake-essence" or "insufficient-essence")
        {
            Assert.Equal(scenario == "fake-essence" ? NativeCraftingPlanStatus.Unresolved :
                NativeCraftingPlanStatus.Ineligible, result.Status);
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            return;
        }
        for (var i = 0; i < 8 && result.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Empty(result.ConsumedInputs ?? []);
            if (scenario == "pending") return;
            var input = Assert.Single(result.RequiredInputs);
            var binding = input.Binding;
            var key = input.Key.Split('/').Last();
            var value = key == "cooking-roll" ?
                Encode(new NativeRecipeCookingRoll(NativeRollMode.Normal, die)) : Encode(1);
            var verified = new NativeCraftingVerifiedInput(input.InvocationId ?? "root", key,
                "proof-" + i, NativeCraftingInputOrigin.VerifiedEvent, value,
                binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                input.OccurrenceId, "event-" + i, binding?.Context);
            context = context with { Inputs = (context.Inputs ?? []).Append(verified).ToArray() };
            result = Run();
        }
        if (scenario is "portion-only-eligibility" or "derived-final-denied" or
            "quality-consume-denied" or "quality-consume-unknown" or "quality-consume-partial" or
            "quality-consume-invalid-projection")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Empty(result.ConsumedInputs ?? []);
            return;
        }
        Assert.True(result.Status == NativeCraftingPlanStatus.Resolved, result.Outcome);
        Assert.Equal(magical ? 2 : 1, result.Resources.Count);
        var product = Assert.Single(result.Products);
        Assert.Equal(4L, product.Quantity);
        Assert.Equal(quirks, product.Quirks.Count);
        if (scenario == "derived-final-valid")
        {
            var nutrition = Assert.Single(product.Properties);
            Assert.Equal("grain-source", nutrition.SourceOccurrenceId);
            Assert.Equal(2, nutrition.Value!.Value.GetInt32());
        }
        else Assert.Equal(3, Assert.Single(product.Properties).Value!.Value.GetInt32());
        Assert.Equal(quirks, product.Quirks.Select(q => q.OccurrenceId).Distinct().Count());
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(request.OperationId, receipt.OperationId);
        Assert.Equal(recipe, receipt.Recipe);
        Assert.Equal("root", receipt.InvocationId);
        Assert.Equal(NativeRecipeCookingProcedure.ProcedureId, receipt.ProcedureId);
        Assert.Equal(product.ProductId, receipt.ProducingProductId);
        Assert.Equal(product.Quirks.Select(q => q.OccurrenceId).Order(StringComparer.Ordinal), receipt.GeneratedOccurrenceIds);
        Assert.All(product.Quirks, q => Assert.Equal(receipt.ReceiptId, q.ProducerReceiptId));
        Assert.Equal(magical ? scenario == "boundary" ? 3 : 1 : 0, receipt.EffectiveBoonAllowance);
        if (magical)
        {
            Assert.Equal(receipt.ReceiptId, Assert.Single(product.ApplicableAllowanceReceiptIds!));
            Assert.NotNull(NativeCraftingProvenance.ApplicableAllowance(product, receipt.ReceiptId, NativeRecipeCookingProcedure.ProcedureId));
            Assert.Equal(scenario == "boundary" ? 4 : 2, receipt.Potency!.Potency);
            Assert.Equal(essence, receipt.Potency.Essence!.Definition);
            Assert.Equal("essence", receipt.Potency.Essence.HoldingId);
            Assert.Contains(result.Resources, u => u.HoldingId == "essence" && u.ConsumedQuantity == 1);
        }
        else Assert.Empty(product.ApplicableAllowanceReceiptIds!);
        var initial = NativeMealPortions.Initial(product)!;
        var split = NativeMealPortions.Split(product, initial, 2)!;
        var selection = NativeMealPortions.Select(product, split, [split[0]])!;
        Assert.Same(product, selection.Batch);
        Assert.Same(receipt, Assert.Single(selection.Batch.ProductionReceipts!));
        var forged = product with { ProductionReceipts = [receipt with { EffectiveBoonAllowance = receipt.EffectiveBoonAllowance + 1 }] };
        Assert.Null(NativeMealPortions.Initial(forged));
        Assert.Null(NativeMealPortions.Select(forged, split, [split[0]]));
        Assert.Null(NativeMealPortions.Select(product, selection.Remaining, [split[0]]));
    }


    [Theory]
    [InlineData("material-valid")]
    [InlineData("destination-denied")]
    [InlineData("destination-unresolved")]
    [InlineData("rarity-unqualified")]
    public void PersistentCookingUsesVerifiedAttendanceAndRecurringCosts(string scenario)
    {
        var folder = Path.Combine(directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """{"id":"competency.cooking","name":"Cooking","kind":"competency"}""");
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(directory, "first-party-001"));
        var recipe = Ref("staged-meal");
        var grain = Ref("grain");
        var dough = Ref("dough");
        var nutrition = Ref("nutrition");
        NativeCraftingRecipePropertyDefinition Derived(string id, string use, string source) =>
            new(id, nutrition, new("material-property", new Dictionary<string, JsonElement> {
                ["useId"] = Encode(use), ["propertyId"] = Encode(source) }));
        var batch = Guid.NewGuid().ToString("D");
        NativeCraftingParticipant Actor(string id) => new(id, 0,
            new(catalog.RulesetId, catalog.Fingerprint, new Dictionary<string,int>(), []),
            new Dictionary<string, NativeCompetencyTrainingState> { [NativeRecipeCookingProcedure.Cooking] = new(0, false) },
            "actor-" + id);
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint, "character", 0,
            Guid.NewGuid(), new(Definition: recipe), ActivityId: "meal-activity",
            ParticipantRevisions: [new("helper", 0)]);
        var stages = new NativeCraftingRecipeStageDefinition[] {
            new("prepare", [], Work: new(6, 6, AllowsUnattendedElapsed: true, AllowsCombinedLabor: true),
                Materials: [new("grain", 2, new(Definitions: [Ref("wheat")], Categories: ["food"],
                    ProvenanceIds: ["verified-farm"], RequiredProperties: [nutrition]), Alternatives: new Dictionary<string, NativeCraftingMaterialSelector> {
                        ["substitute"] = new(Definitions: [grain], Categories: ["food"], ProvenanceIds: ["verified-farm"], RequiredProperties: [nutrition]) })],
                Products: [new("dough", dough, 1, NativeCraftingProductKind.Intermediate,
                    [Derived("prepared-nutrition", "grain-use", "grain-nutrition")])],
                Pools: [new("fuel", "cook", "fuel", 1)],
                Attendance: new("preparer", ContributionKey: "prepare")),
            new("rest", ["prepare"])
        };
        var definition = new NativeCraftingRecipe(recipe, NativeRecipeCookingProcedure.ProcedureId,
            [new("recurring-facility", new("facility", "kitchen", "cook"),
                Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: "period"),
             new("prep-stage", new("facility", "station", "cook"),
                Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "prepare"),
             new("finish-gate", new("facility", "station", "cook"),
                Phase: NativeCraftingRequirementPhase.Completion)],
            new Dictionary<string, JsonElement> {
                ["materials"] = Encode(new NativeCraftingMaterialRequirement[] { new("dough", 1, new(Definitions: [dough])) }),
                ["products"] = Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
                        [Derived("meal-nutrition", "dough-use", "prepared-nutrition"),
                         new("portion-garnish", Ref("garnish"), new("portion-value", new Dictionary<string, JsonElement> {
                             ["index"] = Encode(2), ["value"] = Encode(new { garnish = "herb" }) }))]) }),
                ["stages"] = Encode(stages)
            });
        var context = new NativeCraftingVerifiedContext(catalog.RulesetId, catalog.Fingerprint, "character", 0, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = Actor("character"), ["helper"] = Actor("helper") },
            new Dictionary<string, NativeCraftingHolding> { ["grain"] = new("grain", grain, 2) },
            new HashSet<Guid>(), [new("cook", "character"), new("preparer", "character"), new("preparer", "helper")],
            ActivityId: "meal-activity",
            Contributions: [new("root", "prepare", "preparer", "character", "c1"),
                new("root", "prepare", "preparer", "helper", "c2")],
            ResourcePools: [new("character", new("fuel", 3, 3, "none"), "pool-proof")],
            ExistingItems: [new("grain", 0, new("grain-product", grain, 2, NativeCraftingProductKind.Final,
                [new("grain-nutrition", nutrition, "harvest-proof", Encode(new { quality = "verified" }))], []))]);
        if (scenario == "rarity-unqualified")
        {
            var parameters = definition.Parameters!.ToDictionary(p => p.Key, p => p.Value);
            parameters["magic"] = Encode(new NativeRecipeCookingMagic("rare", "essence", 2));
            definition = definition with { Parameters = parameters };
        }
        var handler = new NativeRecipeCookingProcedure(new Evidence(scenario));
        NativeCraftingPlan Run() => new NativeCraftingFramework(catalog, new Authority(context, definition), [handler]).Resolve(request);
        NativeCraftingPlan Execute(NativeRecipeCookingStageOperation operation, bool attend,
            NativeCraftingMaterialAllocation[]? final = null, bool provide = true)
        {
            request = request with { OperationId = Guid.NewGuid(), ActivityRevision = context.Activity?.Revision };
            context = context with { Inputs = [], Configuration = new Dictionary<string, JsonElement> {
                ["allocations"] = Encode(final ?? []), ["batchId"] = Encode(batch),
                ["stageOperation"] = Encode(operation) } };
            var plan = Run();
            for (var i = 0; provide && i < 5 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
            {
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.Products);
                Assert.Empty(plan.PoolChanges ?? []);
                Assert.Null(plan.NextActivity);
                var inputs = plan.RequiredInputs.Select(input => {
                    var key = input.Key.Split('/').Last();
                    var binding = input.Binding;
                    var value = key == "stage-window" ? Encode(true) : Encode(new NativeCraftingRecipeAttendanceEvidence(
                        attend ? [new(operation.Start, operation.End, true)] : []));
                    var eventId = Guid.NewGuid().ToString("D");
                    return new NativeCraftingVerifiedInput(input.InvocationId ?? "root", key, eventId,
                        NativeCraftingInputOrigin.VerifiedEvent, value, binding?.ParticipantRole,
                        binding?.CharacterId, binding?.ContributionKey, input.OccurrenceId, eventId, binding?.Context);
                }).ToArray();
                context = context with { Inputs = (context.Inputs ?? []).Concat(inputs).ToArray() };
                plan = Run();
            }
            return plan;
        }
        void Commit(NativeCraftingPlan plan)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            var holdings = context.Holdings.ToDictionary(p => p.Key, p => p.Value);
            foreach (var use in plan.Resources)
                holdings[use.HoldingId] = holdings[use.HoldingId] with {
                    AvailableQuantity = holdings[use.HoldingId].AvailableQuantity - use.ConsumedQuantity };
            var remaining = (plan.PoolChanges ?? []).LastOrDefault()?.Change.Current ?? context.ResourcePools!.Single().Resource.Current;
            var existing = (context.ExistingItems ?? []).Where(i => holdings[i.HoldingId].AvailableQuantity > 0)
                .Select(i => holdings[i.HoldingId].AvailableQuantity == i.Product.Quantity ? i :
                    i with { Revision = i.Revision + 1, Product = i.Product with { Quantity = holdings[i.HoldingId].AvailableQuantity } })
                .ToArray();
            context = context with { Activity = plan.NextActivity, Holdings = holdings, ExistingItems = existing,
                ResourcePools = [new("character", new("fuel", 3, remaining, "none"), "pool-proof")],
                CommittedOperations = context.CommittedOperations.Append(plan.Request.OperationId).ToHashSet(),
                PriorInputEventUses = (context.PriorInputEventUses ?? []).Concat(plan.InputEventUses ?? []).ToArray() };
        }

        if (scenario != "material-valid")
        {
            var rejected = Execute(new("prepare", "p1", 0, 2, [],
                [new("fuel", "fuel-p1", "character", 1)]), true);
            Assert.Equal(scenario == "destination-unresolved" ? NativeCraftingPlanStatus.Unresolved :
                NativeCraftingPlanStatus.Ineligible, rejected.Status);
            Assert.Empty(rejected.Resources);
            Assert.Empty(rejected.Products);
            Assert.Empty(rejected.PoolChanges ?? []);
            Assert.Empty(rejected.ConsumedInputs ?? []);
            Assert.Null(rejected.NextActivity);
            return;
        }
        var premature = Execute(new("rest", "p0", 0, 0, [], []), false);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, premature.Status);
        var first = Execute(new("prepare", "p1", 0, 2, [], [new("fuel", "fuel-p1", "character", 1)]), true);
        Assert.Single(first.PoolChanges!);
        Assert.Empty(first.Resources);
        Commit(first);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, Run().Status);

        var interrupted = Execute(new("prepare", "p1", 2, 4, [], []), false);
        Assert.Empty(interrupted.PoolChanges ?? []);
        Assert.Empty(interrupted.Resources);
        Commit(interrupted);
        var pending = Execute(new("prepare", "p2", 4, 6, [new("grain", "grain-use", "grain", 2, OptionId: "substitute")],
            [new("fuel", "fuel-p2", "character", 1)]), true, provide: false);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Resources);
        Assert.Empty(pending.PoolChanges ?? []);
        Assert.Null(pending.NextActivity);

        var invalidDefault = Execute(new("prepare", "p2", 4, 6, [new("grain", "grain-use", "grain", 2)],
            [new("fuel", "fuel-p2", "character", 1)]), true);
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, invalidDefault.Status);
        Assert.Empty(invalidDefault.Resources);
        Assert.Empty(invalidDefault.PoolChanges ?? []);
        Assert.Null(invalidDefault.NextActivity);

        var resumed = Execute(new("prepare", "p2", 4, 6, [new("grain", "grain-use", "grain", 2, OptionId: "substitute")],
            [new("fuel", "fuel-p2", "character", 1)]), true);
        Assert.Single(resumed.PoolChanges!);
        Assert.Single(resumed.Resources);
        Assert.Empty(resumed.Products);
        var intermediate = Assert.Single(resumed.NextActivity!.Intermediates);
        Assert.Equal("harvest-proof", Assert.Single(intermediate.Product.Properties).SourceOccurrenceId);
        Assert.Equal(resumed.Request.OperationId, Assert.Single(intermediate.Product.ProductionReceipts!).OperationId);
        Commit(resumed);
        var rest = Execute(new("rest", "p2", 6, 6, [], []), false);
        Commit(rest);

        var finish = Execute(new(null, "p2", 6, 6, [], []), false,
            [new("dough", "dough-use", intermediate.Product.ProductId, 1, ProducerInvocationId: "root")]);
        Assert.True(finish.Status == NativeCraftingPlanStatus.Resolved, finish.Outcome);
        var meal = Assert.Single(finish.Products);
        Assert.Equal(4L, meal.Quantity);
        var firstPortion = NativeMealPortions.PropertiesFor(meal, 0)!;
        var garnished = NativeMealPortions.PropertiesFor(meal, 2)!;
        Assert.Equal("harvest-proof", Assert.Single(firstPortion.Shared).SourceOccurrenceId);
        Assert.Equal("verified", Assert.Single(firstPortion.Shared).Value!.Value.GetProperty("quality").GetString());
        Assert.Empty(firstPortion.Individual);
        Assert.Equal("herb", Assert.Single(garnished.Individual).Value!.Value.GetProperty("garnish").GetString());
        Assert.Single(finish.IntermediateUses!);
        Assert.Empty(finish.NextActivity!.Intermediates);
        Assert.Equal("closed", finish.NextActivity.Lifecycle);
        Commit(finish);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, Run().Status);
        var duplicate = Execute(new(null, "p3", 6, 6, [], []), false);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, duplicate.Status);
        Assert.Empty(duplicate.Products);
    }


    [Theory]
    [InlineData("retain-inputs", true, "discard-intermediates", null)]
    [InlineData("consume-inputs", false, "discard-intermediates", null)]
    [InlineData("retain-inputs", false, "preserve-intermediates", null)]
    [InlineData("retain-inputs", false, "discard-intermediates", "retain-quality")]
    [InlineData("consume-inputs", false, "discard-intermediates", "deny-failure-quality")]
    [InlineData("consume-inputs", false, "discard-intermediates", "deny-success-quality")]
    [InlineData("consume-inputs", false, "discard-intermediates", "authorize-failure-quality")]
    [InlineData("consume-inputs", false, "discard-intermediates", "authorize-success-quality")]
    public void FailedStageCommitsDistinctAttemptAndHonorsDisposition(string failurePolicy, bool succeedOnRetry,
        string abandonPolicy, string? qualityScenario = null)
    {
        var folder = Path.Combine(directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """{"id":"competency.cooking","name":"Cooking","kind":"competency"}""");
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(directory, "first-party-001"));
        var recipe = Ref("retry-meal");
        var grain = Ref("grain");
        var batch = Guid.NewGuid().ToString("D");
        var actor = new NativeCraftingParticipant("character", 0, new(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string,int> { ["constitution"] = 10 }, []),
            new Dictionary<string, NativeCompetencyTrainingState> { [NativeRecipeCookingProcedure.Cooking] = new(0, false) }, "actor");
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint, "character", 0,
            Guid.NewGuid(), new(Definition: recipe), ActivityId: "retry-activity");
        var definition = new NativeCraftingRecipe(recipe, NativeRecipeCookingProcedure.ProcedureId, [
            new("gate", new("facility", "kitchen", "cook"), Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "bake")
        ], new Dictionary<string, JsonElement> {
            ["materials"] = Encode(Array.Empty<NativeCraftingMaterialRequirement>()),
            ["products"] = Encode(new NativeCraftingRecipeProductDefinition[] { new("meal", Ref("meal"), 2, NativeCraftingProductKind.Final) }),
            ["stages"] = Encode(new NativeCraftingRecipeStageDefinition[] {
                new("prep", [], Products: [new("dough", Ref("dough"), 1, NativeCraftingProductKind.Intermediate)]),
                new("bake", ["prep"], Materials: [new("grain", 1, new(Definitions: [grain]))],
                    Checks: [new("test", "cooking-roll", "cook", new("cooking-gate", new Dictionary<string, JsonElement> { ["dc"] = Encode(10) }))],
                    Failure: new(failurePolicy), Retry: new("bounded-retry", new Dictionary<string, JsonElement> {
                        ["maximumAttempts"] = Encode(2) }))
            }),
            ["abandonPolicy"] = Encode(abandonPolicy)
        });
        var context = new NativeCraftingVerifiedContext(catalog.RulesetId, catalog.Fingerprint, "character", 0, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["grain"] = new("grain", grain, 2) },
            new HashSet<Guid>(), [new("cook", "character")], ActivityId: "retry-activity");
        if (qualityScenario is not null) context = context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["grain"] = new("grain", grain, 1) },
            ExistingItems = [new("grain", 0, new("grain", grain, 1, NativeCraftingProductKind.Final, [],
                [new("source-quality", Ref("source-flaw"), "manufacturing", "source",
                    [new("source-effect", Ref("source-effect"), "source-quality")])]))]
        };
        var handler = new NativeRecipeCookingProcedure(new Evidence(qualityScenario ?? "valid"));
        NativeCraftingPlan Run() => new NativeCraftingFramework(catalog, new Authority(context, definition), [handler]).Resolve(request);
        NativeCraftingPlan Execute(NativeRecipeCookingStageOperation operation, int die)
        {
            request = request with { OperationId = Guid.NewGuid(), ActivityRevision = context.Activity?.Revision };
            context = context with { Inputs = [], Configuration = new Dictionary<string, JsonElement> {
                ["allocations"] = Encode(Array.Empty<NativeCraftingMaterialAllocation>()),
                ["batchId"] = Encode(batch), ["stageOperation"] = Encode(operation) } };
            var plan = Run();
            for (var i = 0; i < 4 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
            {
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.Products);
                Assert.Null(plan.NextActivity);
                var input = Assert.Single(plan.RequiredInputs);
                var key = input.Key.Split('/').Last();
                var binding = input.Binding;
                var value = key == "stage-window" ? Encode(true) : Encode(new NativeRecipeCookingRoll(NativeRollMode.Normal, die));
                var eventId = Guid.NewGuid().ToString("D");
                context = context with { Inputs = (context.Inputs ?? []).Append(new NativeCraftingVerifiedInput(
                    input.InvocationId ?? "root", key, eventId, NativeCraftingInputOrigin.VerifiedEvent, value,
                    binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                    input.OccurrenceId, eventId, binding?.Context)).ToArray() };
                plan = Run();
            }
            return plan;
        }
        void Commit(NativeCraftingPlan plan)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            var holdings = context.Holdings.ToDictionary(p => p.Key, p => p.Value);
            foreach (var use in plan.Resources) holdings[use.HoldingId] = holdings[use.HoldingId] with {
                AvailableQuantity = holdings[use.HoldingId].AvailableQuantity - use.ConsumedQuantity };
            context = context with { Activity = plan.NextActivity, Holdings = holdings,
                CommittedOperations = context.CommittedOperations.Append(plan.Request.OperationId).ToHashSet(),
                PriorInputEventUses = (context.PriorInputEventUses ?? []).Concat(plan.InputEventUses ?? []).ToArray() };
        }
        var prep = Execute(new("prep", "p1", 0, 0, [], []), 10);
        Assert.Single(prep.NextActivity!.Intermediates);
        Commit(prep);
        var first = Execute(new("bake", "p1", 0, 0, [new("grain", "attempt-one", "grain", 1)], []),
            qualityScenario?.EndsWith("success-quality", StringComparison.Ordinal) == true ? 20 : 1);
        if (qualityScenario is not null)
        {
            if (qualityScenario.StartsWith("deny-", StringComparison.Ordinal))
            {
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, first.Status);
                Assert.Empty(first.Resources);
                Assert.Empty(first.Products);
                Assert.Empty(first.ConsumedInputs ?? []);
                Assert.Null(first.NextActivity);
            }
            else
            {
                Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
                Assert.Equal(qualityScenario == "authorize-success-quality" ?
                    "cooking-stage-completed" : "cooking-stage-retry-available", first.Outcome);
                Assert.Equal(qualityScenario == "retain-quality" ? 0 : 1, first.Resources.Count);
                Assert.Empty(first.Products);
            }
            return;
        }
        Assert.Equal("cooking-stage-retry-available", first.Outcome);
        Assert.Equal(failurePolicy == "consume-inputs" ? 1 : 0, first.Resources.Count);
        Assert.Equal(2, first.ConsumedInputs!.Count);
        Assert.Empty(first.Products);
        Assert.DoesNotContain(first.RequirementOutcomes!, o => o.RequirementId == "gate");
        var firstRoll = first.ConsumedInputs!.Single(i => i.Key == "cooking-roll");
        Commit(first);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, Run().Status);
        var second = Execute(new("bake", "p1", 0, 0, [new("grain", "attempt-two", "grain", 1)], []), succeedOnRetry ? 20 : 1);
        Assert.Equal(succeedOnRetry ? "cooking-stage-completed" : "cooking-stage-attempts-exhausted", second.Outcome);
        Assert.NotEqual(firstRoll.OccurrenceId, second.ConsumedInputs!.Single(i => i.Key == "cooking-roll").OccurrenceId);
        if (succeedOnRetry) Assert.Contains(second.RequirementOutcomes!, o => o.RequirementId == "gate" && o.Satisfied == true);
        Commit(second);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Execute(new("bake", "p2", 1, 1, [], []), 20).Status);
        var abandoned = Execute(new(null, "p2", 1, 1, [], [], Abandon: true), 20);
        Assert.True(abandoned.Status == NativeCraftingPlanStatus.Resolved, abandoned.Outcome);
        Assert.Equal("closed", abandoned.NextActivity!.Lifecycle);
        Assert.Empty(abandoned.NextActivity.Intermediates);
        Assert.Equal(abandonPolicy == "preserve-intermediates" ? 1 : 0, abandoned.PublishedIntermediates?.Count ?? 0);
        Commit(abandoned);
    }

    private sealed record Authority(NativeCraftingVerifiedContext Context, NativeCraftingRecipe Definition)
        : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            reference == Definition.Reference ? Definition : null;
    }

    private sealed record Evidence(string Scenario) : INativeRecipeCookingEvidence
    {
        public NativeCraftingRequirementDecision Evaluate(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) =>
            Scenario == "knowledge-unresolved" ? new(null) :
                new(Scenario != "knowledge-missing", "knowledge-evidence");
        public bool? IsOrdinaryMeal(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition product) =>
            Scenario == "destination-unresolved" ? null : Scenario != "destination-denied";
        public bool? IsMagicalMeal(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition product,
            NativeCraftingItemRarity rarity) => true;
        public NativeRecipeCookingQuirkConfiguration? Quirks(NativeCraftingScope scope, string pool)
        {
            NativeCraftingQuirkRule Rule(string id, NativeCraftingQuirkKind kind) =>
                new(new(Ref(id), [Ref("effect-" + id)]), kind, 1, new HashSet<string> { "food" });
            var rules = Enumerable.Range(1, 4).Select(i => Rule("flaw-" + i, NativeCraftingQuirkKind.Flaw))
                .Concat(Enumerable.Range(1, 3).Select(i => Rule("boon-" + i, NativeCraftingQuirkKind.Boon) with {
                    AdditionalBoons = Scenario == "additional-boons" ? 2 : 0 })).ToArray();
            if (Scenario == "portion-only-eligibility") rules = rules.Select(rule => rule with {
                RequiredProperties = new HashSet<NativeCraftingReference> { Ref("garnish") } }).ToArray();
            return new(new("cooking-test", "recipe-cooking", pool, 8, 3), rules);
        }
        public bool? IsPreparationProduct(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition product) => true;
        public bool ValidateMaterialQuirks(NativeCraftingScope scope, NativeCraftingMaterialBinding source) =>
            Scenario != "quality-consume-invalid-projection" &&
            source.Product?.Quirks is { Count: 1 } quirks &&
            quirks[0].Definition == Ref("source-flaw") &&
            quirks[0].Properties is { Count: 1 } properties &&
            properties[0].Definition == Ref("source-effect") &&
            properties[0].SourceOccurrenceId == quirks[0].OccurrenceId;
        public bool? AuthorizeQualityConsumption(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            string checkpoint) => Scenario == "quality-consume-unknown" ? null :
            source.Allocation.RequirementId == "grain" &&
            ((Scenario == "quality-consume-authorized" && checkpoint == "production" && source.Allocation.Quantity == 2) ||
             (Scenario.StartsWith("authorize-", StringComparison.Ordinal) && checkpoint != "production" &&
              source.Allocation.Quantity == 1));
        public NativeBardCulinaryRecipeExtension? CulinaryExploration(NativeCraftingScope scope) =>
            Scenario != "culinary-exploration" ? null : new(
                new("character", 1, new("resolved", new(1, scope.Catalog.RulesetId,
                    scope.Catalog.Fingerprint, "partial", new Dictionary<string, NativeNumeric>(),
                    ["class-feature.bard.bardic-inspiration-level-1"], [], [], []),
                    NativeBardCulinary.ExpressionId, [], [])),
                scope.Recipe!.Reference, Ref("spice"),
                new("extra-spice", "consume-spice", "spice", 1), "nutrition", "extra-nutrition", Ref("nutrition"));
        public bool? MealPropertyApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            NativeCraftingProperty property, NativeCraftingRecipeProductDefinition destination) => Scenario is "material-valid" or "derived-final-denied" or "derived-final-valid" or "culinary-exploration";
        public bool? MaterialPropertyApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            NativeCraftingProperty property, NativeCraftingQuirkOccurrence? quirk) => Scenario is "material-valid" or "derived-final-denied" or "derived-final-valid" or "culinary-exploration";
        public bool? MealDerivedPropertyApplicable(NativeCraftingScope scope, NativeCraftingProperty property,
            NativeCraftingProduct destination) => (Scenario is "material-valid" or "derived-final-valid" or "culinary-exploration" ||
                (Scenario == "derived-final-denied" && destination.Quirks.Count == 0)) &&
                destination.Properties.All(p => p.PropertyId != property.PropertyId);
        public bool? MealMetadataApplicable(NativeCraftingScope scope, NativeCraftingRecipeProductDefinition destination,
            NativeCraftingProperty property) => Scenario is "material-valid" or "portion-only-eligibility";
        public NativeCraftingMaterialFacts? MaterialFacts(NativeCraftingScope scope,
            NativeCraftingMaterialAllocation allocation) => Scenario == "material-valid" && allocation.MaterialId == "grain"
                ? new("grain", null, Ref("grain"), "verified-grain", ["food"], ["verified-farm"], [Ref("nutrition")]) : null;
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}
