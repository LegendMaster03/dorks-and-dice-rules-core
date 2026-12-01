using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeWildCookingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "wild-cooking-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly NativeCraftingRequest _request;
    private readonly Authority _authority;
    private readonly Evidence _evidence = new();
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    public NativeWildCookingTests()
    {
        var root = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(root, "native"));
        File.WriteAllText(Path.Combine(root, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(root, "native", "class.json"),
            """{"id":"class.demo","name":"Demo","kind":"class"}""");
        File.WriteAllText(Path.Combine(root, "native", "competency.json"),
            """{"id":"competency.cooking","name":"Cooking","kind":"competency","associatedAbilities":["constitution"]}""");
        File.WriteAllText(Path.Combine(root, "native", "skill.json"),
            """[{"id":"skill.athletics","name":"Athletics","kind":"skill","defaultAbility":"strength"},{"id":"skill.survival","name":"Survival","kind":"skill","defaultAbility":"wisdom"}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "cook", 4, Guid.NewGuid(),
            new(ProcedureId: NativeWildCookingProcedure.ProcedureId));
        var actor = new NativeCraftingParticipant("cook", 4,
            new(_catalog.RulesetId, _catalog.Fingerprint,
                new Dictionary<string, int> { ["strength"] = 14, ["dexterity"] = 10,
                    ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 10 },
                [], Skills: new Dictionary<string, NativeSkillTraining>()),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.cooking"] = new(2, false) },
            "cook-proof");
        _authority = new(new(_catalog.RulesetId, _catalog.Fingerprint, "cook", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["cook"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["cut"] = new("cut", Ref("item.cut"), 1) },
            new HashSet<Guid>(), [new("cook", "cook")],
            Inputs: Inputs(), Contributions: Contributions(),
            ExistingItems: [new("cut", 1, new("cut-product", Ref("item.cut"), 1,
                NativeCraftingProductKind.Final,
                [new("cut-attribute", Ref("property.cut-attribute"), "harvest-occurrence",
                    JsonSerializer.SerializeToElement("fixture-attribute"))], []))]));
    }

    [Theory]
    [InlineData(1, 1, 1, 0, NativeWildCookingQuality.NoBeneficialMeal)]
    [InlineData(12, 1, 1, 1, NativeWildCookingQuality.NoBeneficialMeal)]
    [InlineData(12, 12, 1, 2, NativeWildCookingQuality.Standard)]
    [InlineData(20, 1, 1, 2, NativeWildCookingQuality.Standard)]
    [InlineData(20, 12, 1, 3, NativeWildCookingQuality.Enhanced)]
    [InlineData(20, 20, 20, 6, NativeWildCookingQuality.Enhanced)]
    public void ApprovedCumulativeSuccessPolicy(int a, int b, int c, int successes, NativeWildCookingQuality quality)
    {
        var result = NativeWildCookingPolicy.Resolve([
            new("actor", "skill.a", a, a == 20 ? -100 : a, 12),
            new("actor", "skill.b", b, b == 20 ? -100 : b, 12),
            new("other", "skill.a", c, c == 20 ? -100 : c, 12)]);
        Assert.Equal(successes, result!.Successes);
        Assert.Equal(quality, result.Quality);
        Assert.Equal(12, NativeWildCookingPolicy.BaseDc(2));
        Assert.Null(NativeWildCookingPolicy.BaseDc(-1));
        Assert.Null(NativeWildCookingPolicy.BaseDc(int.MaxValue));
    }

    [Theory]
    [InlineData(1, "standard-monster-meal", NativeWildCookingQuality.Standard, 2)]
    [InlineData(20, "enhanced-monster-meal", NativeWildCookingQuality.Enhanced, 4)]
    public void RecipeFreeNativeExecutionUsesSelectedAbilitiesAndSharedMealBatch(int lastDie, string result,
        NativeWildCookingQuality quality, int successes)
    {
        _authority.Context = _authority.Context with { Inputs = Inputs(lastDie) };
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(result, plan.Outcome);
        Assert.Null(Assert.Single(plan.Invocations).Definition);
        Assert.Equal(0, _authority.RecipeReads);
        Assert.Equal(1L, Assert.Single(plan.Resources).ConsumedQuantity);
        var product = Assert.Single(plan.Products);
        Assert.Equal(3L, product.Quantity);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingOutcome>(
            product.Properties.Single(p => p.PropertyId == "wild-cooking-quality").Value!.Value, out var outcome));
        Assert.Equal(new NativeWildCookingOutcome(successes, quality), outcome);
        var originProperty = product.Properties.Single(p => p.PropertyId == "wild-cooking-source");
        Assert.Equal("harvest-occurrence", originProperty.SourceOccurrenceId);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealSource>(
            originProperty.Value!.Value, out var origin));
        Assert.Equal("creature.fixture", origin!.SourceCreatureId);
        Assert.Equal(Ref("item.cut"), origin.CutDefinition);
        Assert.Equal(NativeWildCookingCutQuality.Prime, origin.CutQuality);
        Assert.Equal(3, origin.PortionEntitlement);
        Assert.Equal("fixture-attribute", product.Properties.Single(p => p.PropertyId == "derived-cut-attribute").Value!.Value.GetString());
        Assert.Empty(product.Quirks);
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(NativeWildCookingProcedure.ProcedureId, receipt.ProcedureId);
        Assert.Equal(_request.OperationId, receipt.OperationId);
        Assert.Null(receipt.Recipe);
        Assert.Empty(receipt.GeneratedOccurrenceIds);
        Assert.Empty(product.ApplicableAllowanceReceiptIds!);
        Assert.True(NativeCraftingProvenance.Valid(product));
        Assert.Single(NativeMealPortions.PropertiesFor(product, 0)!.Individual);
        Assert.Empty(NativeMealPortions.PropertiesFor(product, 1)!.Individual);
        var initial = NativeMealPortions.Initial(product)!;
        var split = NativeMealPortions.Split(product, initial, 1)!;
        Assert.Equal(2, split.Count);
        Assert.Equal(3L, split.Sum(s => s.Quantity));
        var selection = NativeMealPortions.Select(product, split, [split[0]])!;
        Assert.Equal(product, selection.Batch);
        Assert.Null(NativeMealPortions.Select(product, [initial], [split[0], split[0]]));
        Assert.Equal(3, plan.ConsumedInputs!.Count(x => x.Key == "wild-check"));
    }

    [Fact]
    public void IndependentCollaboratorsMayUseSameMechanicWithDistinctActorRevisions()
    {
        var actor = _authority.Context.Participants["cook"];
        var helper = actor with { CharacterId = "other", StateRevision = 7, EvidenceId = "other-proof" };
        var inputs = Inputs().ToArray();
        inputs[3] = Check("check-2", "other", new("competency.cooking", "strength", NativeRollMode.Normal, 8, null, 12));
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["cook"] = actor, ["other"] = helper },
            Roles = [new("cook", "cook"), new("cook", "other")],
            Contributions = Contributions("other"), Inputs = inputs
        };
        var request = _request with { ParticipantRevisions = [new("other", 7)] };
        var plan = Run(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(2, plan.ParticipantRevisions!.Count);
        Assert.Equal("standard-monster-meal", plan.Outcome);
        var stale = Run(request with { ParticipantRevisions = [new("other", 6)] });
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, stale.Status);
        Assert.Empty(stale.Products);
    }

    [Theory]
    [InlineData("repeat-mechanic")]
    [InlineData("duplicate-event")]
    [InlineData("prior-event")]
    [InlineData("wrong-performer")]
    [InlineData("extra-check")]
    [InlineData("alternative-ability-fails")]
    [InlineData("insufficient-cut")]
    [InlineData("check-performer-assists")]
    [InlineData("missing-check")]
    [InlineData("unverified-roll")]
    [InlineData("wrong-window")]
    [InlineData("ineligible-cut")]
    [InlineData("wrong-source")]
    [InlineData("unknown-meal")]
    [InlineData("destination-denied")]
    [InlineData("derivation-denied")]
    [InlineData("failure-disposition-unresolved")]
    public void UnsupportedOrUnauthorizedAttemptsExposeNoCommittableConsequences(string scenario)
    {
        var inputs = Inputs().ToArray();
        switch (scenario)
        {
            case "repeat-mechanic":
                inputs[3] = Check("check-2", "cook", new("competency.cooking", "dexterity", NativeRollMode.Normal, 20, null, 12));
                break;
            case "duplicate-event": inputs[3] = inputs[3] with { EventId = inputs[2].EventId }; break;
            case "prior-event":
                _authority.Context = _authority.Context with { PriorInputEventUses = [new(inputs[2].EventId!, true)] };
                break;
            case "wrong-performer": inputs[3] = inputs[3] with { CharacterId = "outsider" }; break;
            case "extra-check":
                inputs = [.. inputs, Check("check-4", "cook", new("skill.athletics", "wisdom", NativeRollMode.Normal, 20, null, 12))];
                break;
            case "alternative-ability-fails":
                inputs[3] = Check("check-2", "cook", new("skill.athletics", "intelligence", NativeRollMode.Normal, 11, null, 12));
                break;
            case "insufficient-cut":
                _authority.Context = _authority.Context with {
                    Holdings = new Dictionary<string, NativeCraftingHolding> { ["cut"] = new("cut", Ref("item.cut"), 0) },
                    ExistingItems = [] };
                break;
            case "check-performer-assists":
                _authority.Context = _authority.Context with {
                    Roles = [new("cook", "cook"), new("assistant", "cook")],
                    Contributions = [.. Contributions(), new("root", "assist-1", "assistant", "cook", "assist-proof")] };
                break;
            case "missing-check": inputs = inputs.Take(4).ToArray(); break;
            case "unverified-roll": inputs[2] = inputs[2] with { Origin = NativeCraftingInputOrigin.VerifiedChoice }; break;
            case "wrong-window": inputs[1] = inputs[1] with {
                Value = NativeCraftingRecipeDefinitionCodec.Encode(new NativeWildCookingWindow(Start, Start.AddMinutes(59))) };
                break;
            case "ineligible-cut": _evidence.Eligible = false; break;
            case "wrong-source": _evidence.WrongSource = true; break;
            case "unknown-meal": _evidence.MealKnown = false; break;
            case "destination-denied": _evidence.Destination = false; break;
            case "derivation-denied": _evidence.Derivation = false; break;
            case "failure-disposition-unresolved":
                inputs[2] = Check("check-1", "cook", new("competency.cooking", "strength", NativeRollMode.Normal, 1, null, 12));
                inputs[3] = Check("check-2", "cook", new("skill.athletics", "wisdom", NativeRollMode.Normal, 1, null, 12));
                break;
        }
        _authority.Context = _authority.Context with { Inputs = inputs };
        var plan = Run();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Empty(plan.Resources);
        Assert.Empty(plan.Products);
        Assert.Null(plan.NextActivity);
        if (scenario == "missing-check") Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
    }

    [Fact]
    public void CommittedOperationCannotPublishAnotherBatch()
    {
        Assert.Equal(NativeCraftingPlanStatus.Resolved, Run().Status);
        _authority.Context = _authority.Context with { CommittedOperations = new HashSet<Guid> { _request.OperationId } };
        var replay = Run();
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, replay.Status);
        Assert.Empty(replay.Products);
        Assert.Empty(replay.Resources);
    }

    private NativeCraftingPlan Run(NativeCraftingRequest? request = null) =>
        new NativeCraftingFramework(_catalog, _authority, [new NativeWildCookingProcedure(_evidence)])
            .Resolve(request ?? _request);
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "v1");
    private static NativeCraftingVerifiedInput[] Inputs(int lastDie = 1) =>
        [new("root", "wild-cut", "cut-choice-proof", NativeCraftingInputOrigin.VerifiedChoice,
            JsonSerializer.SerializeToElement("cut"), EventId: "cut-choice"),
        new("root", "wild-window", "window-proof", NativeCraftingInputOrigin.VerifiedEvent,
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeWildCookingWindow(Start, Start.AddHours(1))), EventId: "window"),
        Check("check-1", "cook", new("competency.cooking", "strength", NativeRollMode.Normal, 8, null, 12)),
        Check("check-2", "cook", new("skill.athletics", "wisdom", NativeRollMode.Normal, 11, null, 12)),
        Check("check-3", "cook", new("skill.survival", "intelligence", NativeRollMode.Normal, lastDie, null, 12))];
    private static NativeCraftingVerifiedInput Check(string key, string actor, NativeWildCookingRoll roll) =>
        new("root", "wild-check", "proof-" + key, NativeCraftingInputOrigin.VerifiedEvent,
            NativeCraftingRecipeDefinitionCodec.Encode(roll), "cook", actor, key, key, "event-" + key);
    private static NativeCraftingContributionAssignment[] Contributions(string secondActor = "cook") =>
        [new("root", "check-1", "cook", "cook", "contribution-1"),
            new("root", "check-2", "cook", secondActor, "contribution-2"),
            new("root", "check-3", "cook", "cook", "contribution-3")];

    private sealed class Authority(NativeCraftingVerifiedContext context) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public int RecipeReads { get; private set; }
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference)
        { RecipeReads++; return null; }
    }
    private sealed class Evidence : INativeWildCookingEvidence
    {
        public bool Eligible { get; set; } = true;
        public bool WrongSource { get; set; }
        public bool MealKnown { get; set; } = true;
        public bool Destination { get; set; } = true;
        public bool Derivation { get; set; } = true;
        public NativeWildCookingCut? Cut(NativeCraftingScope scope, NativeCraftingVerifiedInput selection) =>
            new(WrongSource ? "other-cut" : "cut", Ref("item.cut"), "creature.fixture",
                "harvest-occurrence", NativeWildCookingCutQuality.Prime, 2, 3, "cut-proof", Eligible);
        public bool? Window(NativeCraftingScope scope, NativeCraftingVerifiedInput input,
            NativeWildCookingWindow window, IReadOnlyList<NativeCraftingParticipant> participants) => true;
        public bool? Check(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeCraftingVerifiedInput input, NativeWildCookingRoll roll, int baseDc,
            NativeWildCookingWindowContext context, NativeCraftingParticipant performer,
            IReadOnlyList<NativeCraftingParticipant> assistants) => baseDc == 12 && roll.Dc == baseDc;
        public NativeWildCookingMealDefinition? Meal(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeWildCookingOutcome outcome, string batchId) => MealKnown
            ? new(Ref("item.monster-meal"),
                Ref("property.meal-quality"), Ref("property.meal-source"),
                [new("portion-first", Ref("property.individual"), batchId,
                    JsonSerializer.SerializeToElement(new Dictionary<string, object> {
                        ["$mealPortionIndex"] = 0, ["value"] = new { fixture = true } }))],
                [new("wild-cut-use", "cut-attribute", "meal", "derived-cut-attribute", Ref("property.cut-attribute"))]) : null;
        public bool? MealDefinitionEligible(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeWildCookingOutcome outcome, NativeCraftingReference definition) => true;
        public bool? MetadataApplicable(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeWildCookingOutcome outcome, NativeCraftingProperty property) => true;
        public bool? DestinationEligible(NativeCraftingScope scope, NativeCraftingProperty property,
            NativeCraftingProduct destination) => Destination;
        public bool? SourceApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            NativeCraftingProperty property) => true;
        public bool? DerivationAuthorized(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            NativeCraftingProperty property, NativeCraftingProduct destination) => Derivation;
    }

    public void Dispose() => Directory.Delete(_directory, true);
}
