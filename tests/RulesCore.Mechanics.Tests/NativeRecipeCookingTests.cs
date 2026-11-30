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
        var handler = new NativeRecipeCookingProcedure(new Evidence(scenario));
        var result = new NativeCraftingFramework(catalog, new Authority(context, definition), [handler]).Resolve(request);
        Assert.Equal(expected, result.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            return;
        }
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal("meal-" + batchId.ToString("D"), product.ProductId);
        Assert.Equal(4L, product.Quantity);
        Assert.Empty(product.Quirks);
        Assert.Equal(0, Assert.Single(product.Properties).Value!.Value.GetInt32());
        Assert.Null(result.NextActivity);
    }


    [Theory]
    [InlineData("ordinary", 10, 15, 0, false, 0)]
    [InlineData("alternative", 10, 17, 0, false, 0)]
    [InlineData("four-flaws", 1, 19, 4, false, 0)]
    [InlineData("magical", 20, 10, 1, true, 0)]
    [InlineData("additional-boons", 20, 10, 1, true, 0)]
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
            """{"id":"item.crafting-essence.robust","name":"Robust Essence","kind":"item","inventoryCategory":"essence","essenceGrade":"robust"}""");
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(directory, "first-party-001"));
        var recipe = Ref("checked-meal");
        var grain = Ref("grain");
        var essence = Ref("item.crafting-essence.robust");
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
            holdings["essence"] = new("essence", essence, 1);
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
        if (magical) parameters["magic"] = Encode(new NativeRecipeCookingMagic("rare", "essence",
            minimumOverride == 0 ? 2 : minimumOverride));
        var definition = new NativeCraftingRecipe(recipe, NativeRecipeCookingProcedure.ProcedureId, [], parameters);
        var context = new NativeCraftingVerifiedContext(catalog.RulesetId, catalog.Fingerprint, "character", 0, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor }, holdings, new HashSet<Guid>(),
            [new("cook", "character")], Configuration: new Dictionary<string, JsonElement> {
                ["allocations"] = Encode(allocations.ToArray()), ["batchId"] = Encode(Guid.NewGuid().ToString("D"))
            });
        var handler = new NativeRecipeCookingProcedure(new Evidence(scenario));
        NativeCraftingPlan Run() => new NativeCraftingFramework(catalog, new Authority(context, definition), [handler]).Resolve(request);
        var result = Run();
        if (minimumOverride != 0)
        {
            Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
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
        Assert.True(result.Status == NativeCraftingPlanStatus.Resolved, result.Outcome);
        Assert.Equal(magical ? 2 : 1, result.Resources.Count);
        var product = Assert.Single(result.Products);
        Assert.Equal(4L, product.Quantity);
        Assert.Equal(quirks, product.Quirks.Count);
        Assert.Equal(3, Assert.Single(product.Properties).Value!.Value.GetInt32());
        Assert.Equal(quirks, product.Quirks.Select(q => q.OccurrenceId).Distinct().Count());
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
            return new(new("cooking-test", "recipe-cooking", pool, 8, 3), rules);
        }
        public NativeCraftingMaterialFacts? MaterialFacts(NativeCraftingScope scope,
            NativeCraftingMaterialAllocation allocation) => null;
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}
