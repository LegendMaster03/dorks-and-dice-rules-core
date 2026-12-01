using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCraftingDestinationEligibilityTests
{
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");
    private static NativeCraftingProduct Product(string id, NativeCraftingProductKind kind = NativeCraftingProductKind.Final,
        IReadOnlyList<NativeCraftingProperty>? properties = null, IReadOnlyList<NativeCraftingQuirkOccurrence>? quirks = null) =>
        new(id, Ref("item"), 1, kind, properties ?? [], quirks ?? []);
    private static NativeCraftingProperty Property(string id, string definition, string source) =>
        new(id, Ref(definition), source);

    [Theory]
    [InlineData("allowed", true)]
    [InlineData("source-unknown", false)]
    [InlineData("transfer-denied", false)]
    [InlineData("destination-denied", false)]
    [InlineData("duplicate", false)]
    [InlineData("batch", false)]
    [InlineData("reusable", false)]
    [InlineData("quirk-mirror", false)]
    [InlineData("retained-composition", true)]
    [InlineData("retained-mismatch", false)]
    [InlineData("missing-spend", false)]
    public void OrdinaryTransferSeparatesQualificationAuthorizationAndDestination(string mode, bool expected)
    {
        var property = Property("inherent", "material-effect", "material-occurrence");
        var source = Product("material", properties: [property]);
        if (mode == "quirk-mirror")
            source = source with { Quirks = [new("material-occurrence", Ref("quirk"), "manufacturing", "previous", [property])] };
        var retained = mode is "retained-composition" or "retained-mismatch" ? 1 : 0;
        var allocation = new NativeCraftingMaterialAllocation("material", "use", "holding", 1, retained);
        var plan = new NativeCraftingMaterialPlan(NativeCraftingPlanStatus.Resolved,
            mode == "missing-spend" ? [] : [new("use", "holding", 1, mode == "retained-mismatch" ? 0 : retained)], [],
            [new(allocation, source.Definition, mode == "reusable", source, null)]);
        var output = Product("output") with { Quantity = mode == "batch" ? 2 : 1 };
        var outputs = new Dictionary<string, NativeCraftingProduct> {
            ["first"] = output, ["second"] = Product("second")
        };
        NativeCraftingOrdinaryPropertyTransfer[] transfers = mode == "duplicate" ?
            [new("use", "inherent", "first", "copied"), new("use", "inherent", "second", "copied-again")] :
            [new("use", "inherent", "first", "copied")];
        var result = NativeCraftingDestinationEligibility.TransferOrdinaryProperties(plan, transfers, outputs,
            (_, _) => mode == "source-unknown" ? (bool?)null : true,
            (_, _, _) => mode != "transfer-denied",
            (_, _) => mode != "destination-denied");
        Assert.Equal(expected, result is not null);
        Assert.Empty(outputs["first"].Properties);
        if (result is not null)
        {
            var copied = Assert.Single(result["first"].Properties);
            Assert.Equal("copied", copied.PropertyId);
            Assert.Equal(property.Definition, copied.Definition);
            Assert.Equal(property.SourceOccurrenceId, copied.SourceOccurrenceId);
            Assert.Empty(result["second"].Properties);
        }
    }

    [Theory]
    [InlineData("allowed", true)]
    [InlineData("partial", true)]
    [InlineData("source-unknown", false)]
    [InlineData("derivation-denied", false)]
    [InlineData("destination-denied", false)]
    [InlineData("duplicate", false)]
    [InlineData("reusable", false)]
    [InlineData("retained", false)]
    [InlineData("missing-spend", false)]
    [InlineData("quirk-mirror", false)]
    [InlineData("wrong-definition", false)]
    public void BatchDerivationIsDistinctFromSingularTransfer(string mode, bool expected)
    {
        var property = Property("inherent", "material-effect", "material-occurrence") with {
            Value = JsonSerializer.SerializeToElement(new { quality = "verified" }) };
        var source = Product("material", properties: [property]) with { Quantity = 4 };
        if (mode == "quirk-mirror")
            source = source with { Quirks = [new("material-occurrence", Ref("quirk"), "manufacturing", "previous", [property])] };
        var retained = mode == "retained" ? 2 : 0;
        var quantity = mode == "partial" || mode == "retained" ? 2 : 4;
        var allocation = new NativeCraftingMaterialAllocation("material", "use", "holding", quantity, retained);
        var plan = new NativeCraftingMaterialPlan(NativeCraftingPlanStatus.Resolved,
            mode == "missing-spend" ? [] : [new("use", "holding", quantity, retained)], [],
            [new(allocation, source.Definition, mode == "reusable", source, null)]);
        var outputs = new Dictionary<string, NativeCraftingProduct> {
            ["first"] = Product("output") with { Quantity = 4 }, ["second"] = Product("second")
        };
        NativeCraftingOrdinaryPropertyDerivation[] derivations = mode == "duplicate" ?
            [new("use", "inherent", "first", "derived", property.Definition),
             new("use", "inherent", "second", "derived-again", property.Definition)] :
            [new("use", "inherent", "first", "derived", mode == "wrong-definition" ? Ref("wrong") : property.Definition)];
        var result = NativeCraftingDestinationEligibility.DeriveOrdinaryProperties(plan, derivations, outputs,
            (_, _) => mode == "source-unknown" ? (bool?)null : true,
            (_, _, _) => mode != "derivation-denied",
            (incoming, target) => mode != "destination-denied" &&
                target.Properties.All(p => p.PropertyId != incoming.PropertyId));
        Assert.Equal(expected, result is not null);
        Assert.Empty(outputs["first"].Properties);
        if (result is not null)
        {
            var derived = Assert.Single(result["first"].Properties);
            Assert.Equal(4L, result["first"].Quantity);
            Assert.Equal(property.SourceOccurrenceId, derived.SourceOccurrenceId);
            Assert.Equal(property.Definition, derived.Definition);
            Assert.Equal("verified", derived.Value!.Value.GetProperty("quality").GetString());
            Assert.Empty(result["first"].Quirks);
        }
        Assert.Null(NativeCraftingDestinationEligibility.TransferOrdinaryProperties(plan,
            [new("use", "inherent", "first", "copied")], outputs,
            (_, _) => true, (_, _, _) => true, (_, _) => true));
    }

    [Theory]
    [InlineData("allowed", true)]
    [InlineData("source-unknown", false)]
    [InlineData("transfer-denied", false)]
    [InlineData("history-unknown", false)]
    [InlineData("existing-allowance", true)]
    [InlineData("missing-property", false)]
    [InlineData("forbidden-property", false)]
    [InlineData("condition-unknown", false)]
    [InlineData("wrong-pool", false)]
    [InlineData("excluded", false)]
    [InlineData("potency-unknown", false)]
    [InlineData("repeat", false)]
    [InlineData("allowance", false)]
    public void IntactTransferUsesRecipeAndQuirkValidationWithinFoundation(string mode, bool expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "craft-destination-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = Path.Combine(directory, "first-party-001");
            Directory.CreateDirectory(Path.Combine(folder, "native"));
            File.WriteAllText(Path.Combine(folder, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(folder, "native", "class.json"),
                """{"id":"class.demo","name":"Demo","kind":"class"}""");
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(directory, "first-party-001"));
            var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint, "character", 4,
                Guid.NewGuid(), new(Definition: Ref("root")));
            var authority = new Authority(new(request.RulesetId, request.Fingerprint, "character", 4, "verified-context",
                new Dictionary<string, NativeCraftingParticipant> {
                    ["character"] = new("character", 4, new(request.RulesetId, request.Fingerprint,
                        new Dictionary<string,int>(), []), new Dictionary<string, NativeCompetencyTrainingState>(), "actor")
                }, new Dictionary<string, NativeCraftingHolding>(), new HashSet<Guid>(), [new("crafter", "character")]));
            var effect = Property("effect", "effect-definition", "source-quirk");
            var occurrence = new NativeCraftingQuirkOccurrence("source-quirk", Ref("quirk"), "manufacturing", "previous", [effect]);
            var source = Product("intermediate", NativeCraftingProductKind.Intermediate, [effect], [occurrence]);
            var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, _ =>
                new(NativeCraftingPlanStatus.Resolved, "fixture", [], [source], [],
                    Completion: NativeCraftingCompletionKind.Invocation));
            var root = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
            {
                var produced = scope.Invoke(new("producer", new(Definition: Ref("child"))));
                Assert.Equal(NativeCraftingPlanStatus.Resolved, produced.Status);
                var plan = NativeCraftingRecipeMaterials.Plan(scope,
                    [new("material", 1, new(Definitions: [source.Definition]))],
                    [new("material", "use", source.ProductId, 1, ProducerInvocationId: "producer")]);
                Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
                var target = Product("destination", properties: mode == "missing-property" ?
                    [] : [Property("required", "required-definition", "ordinary")]);
                if (mode == "forbidden-property")
                    target = target with { Properties = [.. target.Properties, Property("forbidden", "forbidden-definition", "ordinary")] };
                if (mode == "repeat")
                    target = target with { Quirks = [
                        new("existing", occurrence.Definition, "manufacturing", "earlier",
                            [Property("existing-effect", "effect-definition", "existing")])
                    ] };
                var rule = new NativeCraftingQuirkRule(new(occurrence.Definition, [effect.Definition]),
                    NativeCraftingQuirkKind.Boon, 1,
                    new HashSet<string> { mode == "wrong-pool" ? "other" : "manufacturing" },
                    RequiredProperties: new HashSet<NativeCraftingReference> { Ref("required-definition") },
                    ForbiddenProperties: new HashSet<NativeCraftingReference> { Ref("forbidden-definition") },
                    RequiredConditions: new HashSet<string> { "eligible" },
                    MinimumPotency: mode == "potency-unknown" ? 1 : null);
                var policy = new NativeCraftingQuirkPolicy("policy", "manufacturing", "manufacturing",
                    3, mode == "allowance" ? 0 : 3);
                NativeCraftingPotencyResult? potency = null;
                if (mode == "existing-allowance")
                {
                    potency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "essence-holding", 1),
                        1, [new(0, 0), new(1, 1)])!;
                    var original = NativeCraftingQuirks.Resolve(scope, target, NativeCraftingOutcomes.Checkless(),
                        policy, [rule], "original", "unused-roll", "unused-secondary", potency: potency);
                    Assert.Equal(NativeCraftingPlanStatus.Resolved, original.Status);
                    target = Assert.IsType<NativeCraftingProduct>(original.Product);
                    Assert.Single(target.ApplicableAllowanceReceiptIds!);
                }
                var result = NativeCraftingDestinationEligibility.TransferQuirks(scope, plan,
                    [new("transfer", "material", occurrence.Definition, "target")],
                    [new("transfer", "use", occurrence.OccurrenceId)],
                    new Dictionary<string, NativeCraftingProduct> { ["target"] = target },
                    policy,
                    [rule], (_, _) => mode == "source-unknown" ? (bool?)null : true,
                    (_, _, _) => mode != "transfer-denied",
                    _ => mode == "history-unknown" ? (bool?)null : true,
                    excluded: mode == "excluded" ? new HashSet<NativeCraftingReference> { occurrence.Definition } : null,
                    conditions: mode == "condition-unknown" ? null : new Dictionary<string, bool> { ["eligible"] = true },
                    potency: potency);
                if (result.Status == NativeCraftingPlanStatus.Resolved)
                {
                    var validated = result.Products["target"];
                    Assert.Equal(target.ProductionReceipts ?? [], validated.ProductionReceipts ?? []);
                    Assert.Equal(target.ApplicableAllowanceReceiptIds ?? [], validated.ApplicableAllowanceReceiptIds ?? []);
                }
                return result.Status == NativeCraftingPlanStatus.Resolved
                    ? new(NativeCraftingPlanStatus.Resolved, "completed", [], result.Products.Values.ToArray(), [],
                        IntermediateUses: plan.IntermediateUses, Completion: NativeCraftingCompletionKind.Invocation)
                    : new(NativeCraftingPlanStatus.Unresolved, result.Issue ?? "unresolved", [], [], []);
            }, ["enchanting"]);
            var result = new NativeCraftingFramework(catalog, authority, [root, child]).Resolve(request);
            Assert.Equal(expected ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, result.Status);
            if (expected)
            {
                var product = Assert.Single(result.Products);
                var retained = Assert.Single(product.Quirks);
                Assert.Equal(occurrence, retained);
                Assert.Contains(product.Properties, p => p == effect);
                Assert.Single(result.IntermediateUses!);
            }
            else
            {
                Assert.Empty(result.Products);
                Assert.Empty(result.IntermediateUses!);
                Assert.Empty(result.Resources);
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static FixtureProcedure Procedure(string id, NativeCraftingSubsystem subsystem,
        Func<NativeCraftingScope, NativeCraftingStep> resolve, string[]? children = null) =>
        new(new(id, subsystem, new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" }, new HashSet<string>(),
            new HashSet<string>(), new HashSet<string>(children ?? []), []), resolve);
    private sealed record FixtureProcedure(NativeCraftingProcedureDescriptor Descriptor,
        Func<NativeCraftingScope, NativeCraftingStep> Handler) : INativeCraftingProcedure
    {
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Immediate;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope) => Handler(scope);
    }
    private sealed class Authority(NativeCraftingVerifiedContext context) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext _, NativeCraftingReference reference) =>
            reference == Ref("root") ? new(reference, "manufacturing", [], new Dictionary<string, JsonElement>()) :
            reference == Ref("child") ? new(reference, "enchanting", [], new Dictionary<string, JsonElement>()) : null;
    }
}
