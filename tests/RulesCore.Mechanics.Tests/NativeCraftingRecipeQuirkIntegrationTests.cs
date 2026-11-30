using System.Text.Json;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>Combined-branch fixtures only: both actual workstreams are present.
/// No Quirk-owned implementation or shared Foundation contract is modified.</summary>
public sealed partial class NativeCraftingRecipeExecutionTests
{
    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("unmirrored", NativeCraftingPlanStatus.Resolved)]
    [InlineData("qualification-unknown", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("qualification-inapplicable", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("invalid-mirror", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("invalid-effect", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("destination-ineligible", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("nonrepeatable", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("allowance-exceeded", NativeCraftingPlanStatus.Unresolved)]
    public void PropagatedQuirkPassesActualQuirkValidationReworkingAndCharacterStacking(
        string scenario, NativeCraftingPlanStatus expected)
    {
        var effect = Ref("shared-effect");
        var rule = new NativeCraftingQuirkRule(new(Ref("preservable"), [effect]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "pool" },
            RequiredProperties: new HashSet<NativeCraftingReference> { Strength });
        var unrelated = new NativeCraftingQuirkRule(new(Ref("other-origin"), [Ref("independent-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "pool" });
        var flaw = new NativeCraftingQuirkRule(new(Ref("replacement"), [Ref("replacement-effect")]),
            NativeCraftingQuirkKind.Flaw, 1, new HashSet<string> { "pool" });
        var allRules = new[] { rule, unrelated, flaw };
        var quirk = new NativeCraftingQuirkOccurrence("selected-occurrence", rule.Definition.Reference,
            "manufacturing", "original-producer", [
                new("selected-effect", scenario == "invalid-effect" ? Ref("wrong-effect") : effect,
                    "selected-occurrence")
            ]);
        var otherOrigin = new NativeCraftingQuirkOccurrence("other-origin-occurrence",
            unrelated.Definition.Reference, "enchanting", "unrelated-producer",
            [new("other-origin-effect", Ref("independent-effect"), "other-origin-occurrence")]);
        var ordinary = new NativeCraftingProperty("hardness", Strength, "material-origin", Json(7));
        var mirror = scenario == "invalid-mirror" ? quirk.Properties[0] with { Value = Json(99) } : quirk.Properties[0];
        var source = new NativeCraftingProduct("blank", Blank, 1, NativeCraftingProductKind.Intermediate,
            scenario == "unmirrored" ? [ordinary] : [ordinary, mirror], [quirk]);
        var descriptor = Descriptor(["propagation"], []) with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            InputKeys = new HashSet<string> { "quirk-roll", "secondary" },
            Transitions = [new(null, "working"), new("working", "closed")],
            CompletionLifecycleStates = new HashSet<string> { "closed" }
        };
        var recipePolicy = new NativeCraftingRecipeDefinitionPolicy(descriptor, allowQuirkPropagation: true);
        var authored = new NativeCraftingRecipeQuirkPropagationRule[] {
            new("retain", "blank", rule.Definition.Reference, "finished")
        };
        _request = _request with { ActivityId = "quirk-integration" };
        _authority.Context = _authority.Context with { ActivityId = "quirk-integration" };
        _authority.Definition = new(Recipe, "manufacturing", [], new Dictionary<string, JsonElement> {
            ["propagation"] = NativeCraftingRecipeDefinitionCodec.Encode(authored)
        });
        var quirkPolicy = new NativeCraftingQuirkPolicy("policy", "manufacturing", "pool", 8, 8);
        var handler = new Procedure(descriptor, scope =>
        {
            if (scope.Context.Activity is null)
                return new(NativeCraftingPlanStatus.Resolved, "prepare", [], [source], [],
                    ActivityUpdate: new("working", 1, Json(new { stage = 1 })),
                    Completion: NativeCraftingCompletionKind.Stage);

            var config = NativeCraftingRecipeParameters.Resolve(scope, [recipePolicy.QuirkPropagationRule("propagation", true)]);
            if (!config.Resolved || !NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeQuirkPropagationRule[]>(
                    config.Values["propagation"], out var rules))
                return Stop(NativeCraftingPlanStatus.Unresolved, "propagation-config");
            var materials = NativeCraftingRecipeMaterials.Plan(scope,
                [new("blank", 1, new(Definitions: [Blank], PropertyRequirements: [
                    new(effect, NativeCraftingMaterialPropertyOrigin.Quirk, NativeCraftingMaterialPropertyQualification.Applicable)
                ]))],
                [new("blank", "material-use", "blank", 1, ProducerInvocationId: "root")],
                validateQuirkProjection: binding => binding.Product is not null && Valid(binding.Product),
                verifiedApplicability: (binding, property, occurrence) =>
                {
                    // Separate independently verified source applicability facts,
                    // not a deduction from the stored effect or checkless resolver.
                    Assert.Equal("root", binding.Allocation.ProducerInvocationId);
                    Assert.Equal(quirk.OccurrenceId, occurrence?.OccurrenceId);
                    Assert.Equal(effect, property.Definition);
                    Assert.Equal(quirk.OccurrenceId, property.SourceOccurrenceId);
                    return scenario == "qualification-unknown" ? (bool?)null :
                        scenario != "qualification-inapplicable";
                });
            if (materials.Status != NativeCraftingPlanStatus.Resolved) return Stop(materials.Status, materials.Issue!);
            Assert.Null(NativeCraftingRecipeMaterials.SelectProperty(materials, "material-use", mirror.PropertyId, "detached"));
            var property = NativeCraftingRecipeMaterials.SelectProperty(materials, "material-use", "hardness", "retained-hardness");
            Assert.NotNull(property);

            var resultProduct = new NativeCraftingProduct("finished", Ref("finished"), 1,
                NativeCraftingProductKind.Final,
                scenario == "destination-ineligible" ? [otherOrigin.Properties[0]] : [property, otherOrigin.Properties[0]],
                [otherOrigin]);
            if (scenario == "nonrepeatable")
                resultProduct = resultProduct with { Quirks = [.. resultProduct.Quirks,
                    quirk with { OccurrenceId = "already-present", Properties = [
                        new("already-present-effect", effect, "already-present")
                    ] }] };

            // Actual Quirk resolver performs exact saved-projection, repeatability
            // and scoped cap validation. Checkless introduces no new occurrences.
            bool Valid(NativeCraftingProduct product)
            {
                var currentPolicy = product.Kind == NativeCraftingProductKind.Final && scenario == "allowance-exceeded" ?
                    quirkPolicy with { TotalBoonAllowance = 0 } : quirkPolicy;
                var check = NativeCraftingQuirks.Resolve(scope, product, NativeCraftingOutcomes.Checkless(),
                    currentPolicy, allRules, "validate-" + product.ProductId, "quirk-roll", "secondary");
                return check.Status == NativeCraftingPlanStatus.Resolved && check.Product is not null;
            }

            // Synthetic compiled destination authorization uses the exact
            // authored rule's applicable required/forbidden property facts.
            // No new effect or arbitrary authored code is interpreted.
            bool Authorize(NativeCraftingMaterialBinding material, NativeCraftingQuirkOccurrence occurrence,
                NativeCraftingProduct target)
            {
                var refs = target.Properties.Concat(target.Quirks.SelectMany(q => q.Properties))
                    .Select(p => p.Definition).ToHashSet();
                return material.Allocation.ProducerInvocationId == "root" &&
                    occurrence.Definition == rule.Definition.Reference &&
                    rule.RequiredProperties!.All(refs.Contains) &&
                    (rule.ForbiddenProperties is null || !rule.ForbiddenProperties.Overlaps(refs));
            }

            var applied = NativeCraftingRecipeQuirkPropagation.Apply(materials, rules!,
                [new("retain", "material-use", quirk.OccurrenceId)],
                new Dictionary<string, NativeCraftingProduct> { ["finished"] = resultProduct },
                Valid, Authorize);
            if (applied.Status != NativeCraftingPlanStatus.Resolved) return Stop(applied.Status, applied.Issue!);
            return new(NativeCraftingPlanStatus.Resolved, "transformed", materials.Resources,
                applied.Products.Values.ToArray(), [],
                ActivityUpdate: new("closed", 1, Json(new { stage = 2 })),
                IntermediateUses: materials.IntermediateUses, Completion: NativeCraftingCompletionKind.Activity);
        }, _ => NativeCraftingExecutionKind.Persistent);
        var framework = new NativeCraftingFramework(_catalog, _authority, [handler]);
        var prepared = framework.Resolve(_request);
        Assert.True(prepared.Status == NativeCraftingPlanStatus.Resolved, prepared.Outcome);
        Commit(prepared);
        _request = _request with { OperationId = Guid.NewGuid(), ActivityRevision = prepared.NextActivity!.Revision };
        var result = framework.Resolve(_request);
        Assert.Equal(expected, result.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(result.Products);
            Assert.Empty(result.IntermediateUses ?? []);
            Assert.Null(result.NextActivity);
            return;
        }
        Assert.Empty(result.NextActivity!.Intermediates);
        Assert.Single(result.IntermediateUses!);
        var finished = Assert.Single(result.Products);
        var moved = Assert.Single(finished.Quirks, q => q.OccurrenceId == quirk.OccurrenceId);
        Assert.Equal(quirk.Definition, moved.Definition);
        Assert.Equal(quirk.OriginKind, moved.OriginKind);
        Assert.Equal(quirk.OriginId, moved.OriginId);
        Assert.Equal(quirk.Properties[0].PropertyId, moved.Properties[0].PropertyId);
        Assert.Equal(quirk.Properties[0].SourceOccurrenceId, moved.Properties[0].SourceOccurrenceId);
        if (scenario == "unmirrored")
            Assert.DoesNotContain(finished.Properties, p => p.SourceOccurrenceId == moved.OccurrenceId);
        else
            Assert.Contains(finished.Properties, p => p.PropertyId == "selected-effect" && p.SourceOccurrenceId == moved.OccurrenceId);

        // The transferred effect remains one canonical contribution even
        // though its exact mirror is also represented on the product.
        var secondItem = new NativeCraftingQuirkOccurrence("second-item-occurrence", rule.Definition.Reference,
            "manufacturing", "second-producer", [new("second-effect", effect, "second-item-occurrence")]);
        var selection = NativeCraftingQuirkStacking.Select([
            .. finished.Quirks.Select(q => new NativeCraftingApplicableQuirk(finished.ProductId, q)),
            new("other-item", secondItem)
        ]);
        Assert.True(selection.Resolved, selection.Reason);
        Assert.Single(selection.Selected, e => e.Property.Definition == effect);
        Assert.Single(selection.Suppressed);
        Assert.Single(selection.Selected, e => e.Property.Definition == Ref("independent-effect"));

        // Persist only the exact resolved output into an independent
        // synthetic holding; subsequent rework uses the original origin.
        Commit(result);
        _authority.Context = _authority.Context with {
            ActivityId = null, Activity = null, Inputs = null,
            Holdings = new Dictionary<string, NativeCraftingHolding> {
                ["finished-holding"] = new("finished-holding", finished.Definition, 1)
            },
            ExistingItems = [new("finished-holding", 7, finished)]
        };
        _request = _request with { Selection = new("manufacturing"), ActivityId = null,
            ActivityRevision = null, OperationId = Guid.NewGuid() };
        var reworkDescriptor = Descriptor([], []) with { InputKeys = new HashSet<string> { "quirk-roll", "secondary" } };
        var rework = new Procedure(reworkDescriptor, scope =>
        {
            var attempt = NativeCraftingQuirkReworking.Resolve(scope, "finished-holding", 7, "rework",
                NativeCraftingQuirkTransformation.Replace, new HashSet<string> { moved.OccurrenceId },
                new(-1, 0, 1, false), quirkPolicy, allRules, "rework-attempt", "quirk-roll", "secondary");
            return new(attempt.Status, attempt.Reason, [], [], attempt.RequiredInputs,
                ItemChanges: attempt.ItemChange is null ? [] : [attempt.ItemChange],
                Completion: attempt.Status == NativeCraftingPlanStatus.Resolved ?
                    NativeCraftingCompletionKind.Invocation : null);
        });
        var reworkFramework = new NativeCraftingFramework(_catalog, _authority, [rework]);
        var pending = reworkFramework.Resolve(_request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.ItemChanges ?? []);
        var requested = Assert.Single(pending.RequiredInputs);
        _authority.Context = _authority.Context with {
            Inputs = [new(requested.InvocationId ?? "root", requested.Key.Split('/').Last(),
                "rework-proof", NativeCraftingInputOrigin.VerifiedEvent, Json(1),
                requested.Binding?.ParticipantRole, requested.Binding?.CharacterId,
                requested.Binding?.ContributionKey, requested.OccurrenceId,
                "rework-event", requested.Binding?.Context)]
        };
        var changed = reworkFramework.Resolve(_request);
        Assert.True(changed.Status == NativeCraftingPlanStatus.Resolved, changed.Outcome);
        var itemChange = Assert.Single(changed.ItemChanges!);
        Assert.Equal(7L, itemChange.ExpectedRevision);
        Assert.Equal(finished.ProductId, itemChange.Result.ProductId);
        Assert.DoesNotContain(itemChange.Result.Quirks, q => q.OccurrenceId == moved.OccurrenceId);
        Assert.DoesNotContain(itemChange.Result.Properties, p => p.SourceOccurrenceId == moved.OccurrenceId);
        Assert.Contains(itemChange.Result.Properties, p => p.PropertyId == "retained-hardness" && p.SourceOccurrenceId == "material-origin");
        Assert.Contains(itemChange.Result.Quirks, q => q.OccurrenceId == otherOrigin.OccurrenceId);
        Assert.Contains(itemChange.Result.Properties, p => p.SourceOccurrenceId == otherOrigin.OccurrenceId);
        Assert.Single(itemChange.Result.Quirks, q => q.Definition == flaw.Definition.Reference);
    }
}
