using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCraftingQuirkTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "quirk-fixture-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly Authority _authority;
    private readonly NativeCraftingRequest _request;

    public NativeCraftingQuirkTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "class.json"),
            """{"id":"class.demo","name":"Demo","kind":"class"}""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(), new("manufacturing"));
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "verified-context",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4, new(_request.RulesetId, _request.Fingerprint,
                    new Dictionary<string,int>(), []), new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence")
            }, new Dictionary<string, NativeCraftingHolding> {
                ["ore"] = new("ore", Ref("material"), 2),
                ["item"] = new("item", Ref("item-definition"), 1)
            }, new HashSet<Guid>(), [new("crafter", "character")]));
    }

    [Theory]
    [InlineData(-14, 0, 0, true)]
    [InlineData(-13, 0, 0, true)]
    [InlineData(-12, 0, 3, false)]
    [InlineData(-9, 0, 3, false)]
    [InlineData(-8, 0, 2, false)]
    [InlineData(-5, 0, 2, false)]
    [InlineData(-4, 0, 1, false)]
    [InlineData(-1, 0, 1, false)]
    [InlineData(0, 0, 0, false)]
    [InlineData(4, 0, 0, false)]
    [InlineData(5, 1, 0, false)]
    [InlineData(8, 1, 0, false)]
    [InlineData(9, 2, 0, false)]
    [InlineData(12, 2, 0, false)]
    [InlineData(13, 3, 0, false)]
    [InlineData(14, 3, 0, false)]
    public void ManufacturingBoundaries(int margin, int boons, int flaws, bool catastrophic)
    {
        var result = NativeCraftingOutcomes.Resolve(20 + margin, 20, NativeCraftingOutcomes.ProvisionalManufacturing);
        Assert.NotNull(result);
        Assert.Equal((long?)margin, result.Margin);
        Assert.Equal(boons, result.Boons);
        Assert.Equal(flaws, result.Flaws);
        Assert.Equal(catastrophic, result.Catastrophic);
    }

    [Fact]
    public void AlternateCookingPolicyAndChecklessProduction()
    {
        var alternate = NativeCraftingOutcomes.ProvisionalManufacturing
            .Select((b, i) => i == 0 ? b with { Catastrophic = false, Flaws = 4 } : b).ToArray();
        Assert.Equal(new NativeCraftingOutcome(-13, 0, 4, false),
            NativeCraftingOutcomes.Resolve(7, 20, alternate));
        Assert.Null(NativeCraftingOutcomes.Resolve(20, 20, [new(0, 0, 0)]));
        var plan = Run(ResolveProduct(Product(), NativeCraftingOutcomes.Checkless(), Policy(), []));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Empty(Assert.Single(plan.Products).Quirks);
        Assert.Empty(plan.RequiredInputs);
    }

    [Fact]
    public void PotencyIsExplicitPolicyNotRarity()
    {
        NativeCraftingPotencyBand[] policy = [new(0, 0), new(1, 1), new(2, 2)];
        var essence = new NativeCraftingEssence(Ref("essence"), "essence-holding", 2);
        var result = NativeCraftingPotency.Evaluate(essence, 2, policy);
        Assert.NotNull(result);
        Assert.True(result.Eligible);
        Assert.Equal(2, result.TotalBoonAllowance);
        Assert.Equal(essence, result.Essence);
        Assert.False(NativeCraftingPotency.Evaluate(essence, 3, policy)!.Eligible);
        Assert.Equal(0, NativeCraftingPotency.Evaluate(null, 0, policy)!.TotalBoonAllowance);
    }

    [Fact]
    public void VerifiedHoldingPotencyCapsRecipeCookingWithoutEnchanting()
    {
        var rules = new[] { Rule("a") with { AdditionalBoons = 8 }, Rule("b"), Rule("c") };
        var cooking = Procedure("recipe-cooking", scope =>
        {
            var potency = NativeCraftingPotency.EvaluateHolding(scope, "ore",
                new Dictionary<NativeCraftingReference, int> { [Ref("material")] = 2 }, 1,
                [new(0, 0), new(1, 1), new(2, 2)]);
            Assert.NotNull(potency);
            var result = NativeCraftingQuirks.Resolve(scope, Product(), new(13, 3, 0, false),
                Policy("recipe-cooking") with { RequiresPotencyEvidence = true }, rules,
                "attempt", "quirk-roll", "secondary", potency: potency);
            return new(result.Status, result.Reason, [], result.Product is null ? [] : [result.Product],
                result.RequiredInputs, Completion: result.Status == NativeCraftingPlanStatus.Resolved
                    ? NativeCraftingCompletionKind.Invocation : null);
        });
        var plan = Supply(cooking, (NativeCraftingInputOrigin.VerifiedEvent, 1), (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal("recipe-cooking", Assert.Single(plan.Invocations).ProcedureId);
        Assert.Equal(2, Assert.Single(plan.Products).Quirks.Count);
        Assert.All(Assert.Single(plan.Products).Quirks, q => Assert.Equal("recipe-cooking", q.OriginKind));
    }

    [Fact]
    public void CookingWorstOutcomeProducesFourFlawsWithoutDestruction()
    {
        var rules = Enumerable.Range(0, 4).Select(i => Rule("flaw-" + i, NativeCraftingQuirkKind.Flaw)).ToArray();
        var cooking = ResolveProduct(Product(), new(-13, 0, 4, false), Policy("recipe-cooking"), rules);
        var plan = Supply(cooking, (NativeCraftingInputOrigin.VerifiedEvent, 1),
            (NativeCraftingInputOrigin.VerifiedEvent, 1), (NativeCraftingInputOrigin.VerifiedEvent, 1),
            (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal(4, Assert.Single(plan.Products).Quirks.Count);
        Assert.Equal("recipe-cooking", Assert.Single(plan.Invocations).ProcedureId);
    }

    [Theory]
    [InlineData(1, "a")]
    [InlineData(2, "a")]
    [InlineData(3, "b")]
    [InlineData(5, "b")]
    [InlineData(6, null)]
    public void WeightedSelectionUsesCanonicalEligibleOrder(int ticket, string? expected)
    {
        Assert.Equal(expected, NativeCraftingQuirks.WeightedAt([Rule("b", weight: 3), Rule("a", weight: 2)],
            ticket)?.Definition.Reference.DefinitionId);
    }

    [Fact]
    public void FlawedProductIsFunctionalUnlessProcedureDeterminesOtherwise()
    {
        var rule = Rule("rough", NativeCraftingQuirkKind.Flaw);
        var proc = ResolveProduct(Product(), new(-1, 0, 1, false), Policy(), [rule]);
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var occurrence = Assert.Single(Assert.Single(plan.Products).Quirks);
        Assert.Equal(rule.Definition.Reference, occurrence.Definition);
        Assert.Equal("manufacturing", occurrence.OriginKind);
        Assert.Equal("root", occurrence.OriginId);
        Assert.Equal(occurrence.OccurrenceId, Assert.Single(occurrence.Properties).SourceOccurrenceId);
    }

    [Fact]
    public void CatastropheHasNoAutomaticProductOrExpenditure()
    {
        var plan = Run(ResolveProduct(Product(), new(-13, 0, 0, true), Policy(), []));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal("catastrophic", plan.Outcome);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.Resources);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EligibilityAndExplicitExhaustion(bool skip)
    {
        var allowed = Rule("allowed");
        var blocked = Rule("blocked") with { RequiredProperties = new HashSet<NativeCraftingReference> { Ref("missing") } };
        var excluded = Rule("excluded");
        var policy = Policy() with { Exhaustion = skip ? NativeCraftingQuirkExhaustion.Skip : NativeCraftingQuirkExhaustion.Unresolved };
        var proc = ResolveProduct(Product(), new(9, 2, 0, false), policy, [allowed, blocked, excluded],
            excluded: new HashSet<NativeCraftingReference> { excluded.Definition.Reference });
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.Equal(skip ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, plan.Status);
        if (skip) Assert.Equal(allowed.Definition.Reference, Assert.Single(Assert.Single(plan.Products).Quirks).Definition);
        else Assert.Empty(plan.Products);
    }

    [Theory]
    [InlineData(false, NativeCraftingPlanStatus.Unresolved)]
    [InlineData(true, NativeCraftingPlanStatus.Resolved)]
    public void RepeatabilityIsExplicit(bool repeatable, NativeCraftingPlanStatus expected)
    {
        var proc = ResolveProduct(Product(), new(9, 2, 0, false), Policy(), [Rule("repeat") with { Repeatable = repeatable }]);
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1), (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.Equal(expected, plan.Status);
        if (repeatable)
        {
            var occurrences = Assert.Single(plan.Products).Quirks;
            Assert.Equal(2, occurrences.Count);
            Assert.NotEqual(occurrences[0].OccurrenceId, occurrences[1].OccurrenceId);
        }
        else Assert.Empty(plan.Products);
    }

    [Fact]
    public void EssenceCapIncludesNestedBoonsAndExcludesManufacturing()
    {
        var manufacturing = Rule("manufacturing-only");
        var first = Rule("a") with { AdditionalBoons = 8 };
        var second = Rule("b");
        var old = Occurrence(manufacturing, "manufacturing", "m");
        var product = Product() with { Quirks = [old], Properties = [Material()] };
        var proc = ResolveProduct(product, new(5, 1, 0, false),
            Policy("enchanting") with { TotalBoonAllowance = 2 }, [manufacturing, first, second],
            eligible: new HashSet<NativeCraftingReference> { first.Definition.Reference, second.Definition.Reference });
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1), (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var output = Assert.Single(plan.Products);
        Assert.Equal(3, output.Quirks.Count);
        Assert.Equal(old, output.Quirks[0]);
        Assert.Equal(2, output.Quirks.Count(q => q.OriginKind == "enchanting"));
        Assert.Equal(Material(), Assert.Single(output.Properties));
    }

    [Fact]
    public void AdditionalQuirkCyclesFailClosed()
    {
        var recursive = Rule("recursive") with { Repeatable = true, AdditionalBoons = 1 };
        var plan = Supply(ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [recursive]),
            (NativeCraftingInputOrigin.VerifiedEvent, 1), (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Unresolved, plan.Outcome);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.Resources);
    }

    [Fact]
    public void VerifiedChoiceDoesNotSubstituteForRandomEvent()
    {
        var rule = Rule("a");
        var proc = ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [rule]);
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedChoice, NativeCraftingQuirks.ChoiceId(rule.Definition.Reference)));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Unresolved, plan.Outcome);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void ExplicitChoiceAndSecondaryChoiceRequireSeparateEvidence()
    {
        var rule = Rule("choice") with {
            SecondaryOptions = ["red", "blue"], SecondaryEffect = Ref("effect-choice"),
            SecondaryMode = NativeCraftingQuirkSelectionMode.AuthorizedChoice
        };
        var proc = ResolveProduct(Product(), new(5, 1, 0, false),
            Policy() with { SelectionMode = NativeCraftingQuirkSelectionMode.AuthorizedChoice }, [rule]);
        var pending = Supply(proc, (NativeCraftingInputOrigin.VerifiedChoice, NativeCraftingQuirks.ChoiceId(rule.Definition.Reference)));
        Assert.True(pending.Status == NativeCraftingPlanStatus.NeedsInput, pending.Outcome);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        Assert.Empty(pending.ConsumedInputs ?? []);
        var next = Assert.Single(pending.RequiredInputs);
        Assert.Equal(new[] { "red", "blue" }, next.Options);
        Add(next, NativeCraftingInputOrigin.VerifiedChoice, "blue");
        var resolved = Run(proc);
        Assert.True(resolved.Status == NativeCraftingPlanStatus.Resolved, resolved.Outcome);
        Assert.Equal("blue", Assert.Single(Assert.Single(Assert.Single(resolved.Products).Quirks).Properties).Value!.Value.GetString());
    }

    [Fact]
    public void MissingConditionalFactsAreUnresolved()
    {
        var rule = Rule("conditional") with { RequiredConditions = new HashSet<string> { "known" } };
        var plan = Run(ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [rule]));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Unresolved, plan.Outcome);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void CharacterWideAdditionalAttunementEffectSelectionDoesNotStack()
    {
        var rule = new NativeCraftingQuirkRule(new(Ref("attunement-quirk"), [Ref("additional-attunement")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "pool" });
        var one = Occurrence(rule, "enchanting", "one");
        var two = Occurrence(rule, "enchanting", "two");
        var other = Occurrence(Rule("independent-effect"), "enchanting", "three");
        var selection = NativeCraftingQuirkStacking.Select([new("ring", one), new("amulet", two), new("cloak", other)]);
        Assert.True(selection.Resolved);
        Assert.Single(selection.Selected, e => e.Property.Definition == Ref("additional-attunement"));
        Assert.Single(selection.Suppressed);
        Assert.Contains(selection.Selected, e => e.Property.Definition == Ref("effect-independent-effect"));
        // The general attunement owner is still required; these are references,
        // not an assertion that the character's capacity has been modified.
        Assert.Equal("effect-references-selected-general-application-required", selection.Reason);
        var stackable = Rule("authorized-stackable");
        var authorized = NativeCraftingQuirkStacking.Select([
            new("ring", Occurrence(stackable, "enchanting", "four")),
            new("amulet", Occurrence(stackable, "enchanting", "five"))],
            [new(Ref("effect-authorized-stackable"), Stackable: true)]);
        Assert.Equal(2, authorized.Selected.Count);
    }

    [Theory]
    [InlineData("manufacturing")]
    [InlineData("enchanting")]
    public void ReworkingReplacesOnlyAuthorizedOriginAndRetainsMaterial(string procedure)
    {
        var m = Rule("manufactured");
        var e = Rule("enchanted");
        var flaw = Rule("new-flaw", NativeCraftingQuirkKind.Flaw);
        var mOccurrence = Occurrence(m, "manufacturing", "m");
        var eOccurrence = Occurrence(e, "enchanting", "e");
        var original = Product() with {
            Properties = [Material(), mOccurrence.Properties[0], eOccurrence.Properties[0]],
            Quirks = [mOccurrence, eOccurrence] };
        SaveItem(original);
        var removed = procedure == "manufacturing" ? mOccurrence : eOccurrence;
        var retained = procedure == "manufacturing" ? eOccurrence : mOccurrence;
        var proc = Rework(procedure, [m, e, flaw], new HashSet<string> { removed.OccurrenceId }, new(-1, 0, 1, false));
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var change = Assert.Single(plan.ItemChanges!);
        Assert.Equal(7L, change.ExpectedRevision);
        Assert.Equal(original.ProductId, change.Result.ProductId);
        Assert.Contains(retained, change.Result.Quirks);
        Assert.DoesNotContain(change.Result.Quirks, q => q.OccurrenceId == removed.OccurrenceId);
        Assert.Contains(Material(), change.Result.Properties);
        Assert.Contains(retained.Properties[0], change.Result.Properties);
        Assert.DoesNotContain(change.Result.Properties, p => p.SourceOccurrenceId == removed.OccurrenceId);
        Assert.Empty(plan.Products);
        Assert.Equal(original, Assert.Single(_authority.Context.ExistingItems!).Product);
    }

    [Fact]
    public void ReworkingCountsRetainedBoonsAgainstSameAllowance()
    {
        var retained = Rule("retained");
        var removed = Rule("removed");
        var newRule = Rule("a") with { AdditionalBoons = 3 };
        SaveItem(Product() with { Quirks = [
            Occurrence(retained, "enchanting", "retained"), Occurrence(removed, "enchanting", "removed")] });
        var proc = Rework("enchanting", [retained, removed, newRule], new HashSet<string> { "removed" },
            new(13, 3, 0, false), cap: 2);
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var quirks = Assert.Single(plan.ItemChanges!).Result.Quirks;
        Assert.Equal(2, quirks.Count);
        Assert.Contains(quirks, q => q.OccurrenceId == "retained");
        Assert.Contains(quirks, q => q.Definition == newRule.Definition.Reference);
        Assert.DoesNotContain(quirks, q => q.OccurrenceId == "removed");
    }

    [Fact]
    public void ForgingComposesIndependentQuirkOriginsThroughIntermediateTransfer()
    {
        var m = Rule("mundane") with { Pools = new HashSet<string> { "manufactured" } };
        var e = Rule("magical") with { Pools = new HashSet<string> { "enchanted" } };
        var manufacturing = ResolveProduct(Product() with { ProductId = "blank",
            Kind = NativeCraftingProductKind.Intermediate, Properties = [Material()] },
            new(5, 1, 0, false), Policy() with { Pool = "manufactured" }, [m, e]);
        var enchanting = Procedure("enchanting", scope =>
        {
            var blank = Assert.Single(scope.Intermediates);
            var result = NativeCraftingQuirks.Resolve(scope, blank.Product with { ProductId = "enchanted" },
                new(5, 1, 0, false), Policy("enchanting") with { Pool = "enchanted" }, [m, e],
                "attempt", "quirk-roll", "secondary");
            if (result.Status != NativeCraftingPlanStatus.Resolved)
                return new(result.Status, result.Reason, [], [], result.RequiredInputs);
            return new(result.Status, result.Reason, [], [result.Product!], [],
                IntermediateUses: [new("consume-blank", blank.InvocationId, blank.Product.ProductId, 1)],
                Completion: NativeCraftingCompletionKind.Invocation);
        });
        var forging = Procedure("forging", scope =>
        {
            var first = scope.Invoke(new("m", new("manufacturing")));
            if (first.Status != NativeCraftingPlanStatus.Resolved) return first;
            var second = scope.Invoke(new("e", new("enchanting")));
            if (second.Status != NativeCraftingPlanStatus.Resolved) return second;
            return new(NativeCraftingPlanStatus.Resolved, "finished", [], [], [],
                Completion: NativeCraftingCompletionKind.Invocation,
                IntermediateTransfers: [new("transfer", "e", "enchanted", 1, "finished-item")]);
        }, ["manufacturing", "enchanting"]);
        var plan = Run(forging, manufacturing, enchanting);
        for (var i = 0; i < 2 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Add(Assert.Single(plan.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
            plan = Run(forging, manufacturing, enchanting);
        }
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var product = Assert.Single(plan.Products);
        Assert.Equal("finished-item", product.ProductId);
        Assert.Equal(Material(), Assert.Single(product.Properties));
        Assert.Equal(new[] { "manufacturing", "enchanting" }, product.Quirks.Select(q => q.OriginKind));
        Assert.Equal(new[] { "m", "e" }, product.Quirks.Select(q => q.OriginId));
        Assert.Equal(2, plan.IntermediateUses!.Count);
        Assert.Single(plan.PublishedIntermediates!);
    }

    [Fact]
    public void ChildReworkUsesRootPublication()
    {
        var existing = Rule("old");
        SaveItem(Product() with { Quirks = [Occurrence(existing, "enchanting", "old")] });
        var child = Rework("enchanting", [existing], new HashSet<string> { "old" }, new(0, 0, 0, false));
        var root = Procedure("forging", scope =>
        {
            var childResult = scope.Invoke(new("enchant-child", new("enchanting")));
            Assert.True(childResult.Status == NativeCraftingPlanStatus.Resolved, childResult.Outcome);
            Assert.Single(scope.StagedItemChanges);
            return new(NativeCraftingPlanStatus.Resolved, "completed", [], [], [],
                Completion: NativeCraftingCompletionKind.Invocation, ReleaseItemChangeIds: ["rework"]);
        }, ["enchanting"]);
        var plan = Run(root, child);
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Single(plan.ItemChanges!);
        var published = Assert.Single(plan.PublishedComposedItemChanges!);
        Assert.Equal("enchant-child", published.InvocationId);
        Assert.Equal("enchanting", published.ProcedureId);
        Assert.Equal("root", published.ParentInvocationId);
        Assert.Empty(plan.Products);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplayedEvidenceAndPendingDoNotAuthorizeConsequences(bool replay)
    {
        var proc = ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [Rule("a")]);
        var pending = Run(proc);
        Assert.True(pending.Status == NativeCraftingPlanStatus.NeedsInput, pending.Outcome);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        if (replay)
        {
            Add(Assert.Single(pending.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
            _authority.Context = _authority.Context with { PriorInputEventUses = [new("event-0", true)] };
            var rejected = Run(proc);
            Assert.True(rejected.Status == NativeCraftingPlanStatus.Unresolved, rejected.Outcome);
            Assert.Empty(rejected.Products);
            Assert.Empty(rejected.Resources);
            Assert.Empty(rejected.ConsumedInputs ?? []);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LaterGeneratedQuirkMustNotInvalidateEarlierPropertyEligibility(bool conflicts)
    {
        var first = Rule("a") with {
            ForbiddenProperties = new HashSet<NativeCraftingReference> {
                Ref(conflicts ? "effect-b" : "unrelated-effect")
            }
        };
        var second = Rule("b");
        var plan = Supply(ResolveProduct(Product(), new(9, 2, 0, false), Policy(), [first, second]),
            (NativeCraftingInputOrigin.VerifiedEvent, 1), (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.Equal(conflicts ? NativeCraftingPlanStatus.Unresolved : NativeCraftingPlanStatus.Resolved, plan.Status);
        if (conflicts)
        {
            Assert.Equal("generated-quirk-final-property-ineligible", plan.Outcome);
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
        }
        else Assert.Equal(2, Assert.Single(plan.Products).Quirks.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QuirkOnlyReplacementCannotInvalidatePreviouslyEligibleRetainedOccurrence(bool dependsOnRemoved)
    {
        var removed = Rule("physical");
        var retained = Rule("magic") with {
            RequiredProperties = new HashSet<NativeCraftingReference> {
                Ref(dependsOnRemoved ? "effect-physical" : "inherent-property")
            }
        };
        SaveItem(Product() with { Properties = [Material()],
            Quirks = [Occurrence(removed, "manufacturing", "removed"), Occurrence(retained, "enchanting", "retained")] });
        var plan = Run(Rework("manufacturing", [removed, retained], new HashSet<string> { "removed" },
            new(0, 0, 0, false)));
        Assert.Equal(dependsOnRemoved ? NativeCraftingPlanStatus.Unresolved : NativeCraftingPlanStatus.Resolved, plan.Status);
        if (dependsOnRemoved)
        {
            Assert.Equal("transformation-destination-quirk-ineligible", plan.Outcome);
            Assert.Empty(plan.ItemChanges ?? []);
            Assert.Empty(plan.Resources);
        }
        else Assert.Equal("retained", Assert.Single(Assert.Single(plan.ItemChanges!).Result.Quirks).OccurrenceId);
    }

    [Fact]
    public void DuplicateEventInOneResolutionIsRejected()
    {
        var proc = ResolveProduct(Product(), new(9, 2, 0, false), Policy(),
            [Rule("repeat") with { Repeatable = true }]);
        var pending = Run(proc);
        Add(Assert.Single(pending.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
        pending = Run(proc);
        Assert.True(pending.Status == NativeCraftingPlanStatus.NeedsInput, pending.Outcome);
        Add(Assert.Single(pending.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
        _authority.Context = _authority.Context with { Inputs = _authority.Context.Inputs!
            .Select(i => i with { EventId = "same-event" }).ToArray() };
        var result = Run(proc);
        Assert.True(result.Status == NativeCraftingPlanStatus.Unresolved, result.Outcome);
        Assert.Empty(result.Products);
        Assert.Empty(result.ConsumedInputs ?? []);
    }

    [Fact]
    public void DistinctParameterizedEffectsNeedGeneralStackingSemantics()
    {
        var rule = Rule("parameterized");
        var one = Occurrence(rule, "enchanting", "one");
        var two = Occurrence(rule, "enchanting", "two");
        one = one with { Properties = [one.Properties[0] with { Value = JsonSerializer.SerializeToElement(1) }] };
        two = two with { Properties = [two.Properties[0] with { Value = JsonSerializer.SerializeToElement(2) }] };
        var result = NativeCraftingQuirkStacking.Select([new("ring", one), new("amulet", two)]);
        Assert.False(result.Resolved);
        Assert.Equal("general-effect-stacking-semantics-unresolved", result.Reason);
        Assert.Empty(result.Selected);
    }

    [Theory]
    [InlineData(0, "low")]
    [InlineData(1, "low")]
    [InlineData(2, "high")]
    [InlineData(3, "high")]
    public void PotencyEligibilityFiltersBeforeWeighting(int potency, string expected)
    {
        var low = Rule("low") with { MaximumPotency = 1 };
        var high = Rule("high") with { MinimumPotency = 2 };
        var proof = NativeCraftingPotency.Evaluate(potency == 0 ? null :
            new NativeCraftingEssence(Ref("essence"), "ore", potency), 0, [new(0, 1)]);
        var proc = ResolveProduct(Product(), new(5, 1, 0, false),
            Policy() with { RequiresPotencyEvidence = true }, [high, low], potency: proof);
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal(expected, Assert.Single(Assert.Single(plan.Products).Quirks).Definition.DefinitionId);
    }

    [Theory]
    [InlineData(1, "b")]
    [InlineData(3, "b")]
    [InlineData(4, "b")]
    [InlineData(5, "c")]
    public void ExplicitSubstitutionPreservesTheOriginalWeightedRow(int ticket, string expected)
    {
        var a = Rule("a", weight: 3) with {
            RequiredProperties = new HashSet<NativeCraftingReference> { Ref("absent") },
            InapplicableFallback = Ref("b") };
        var b = Rule("b");
        var c = Rule("c");
        var plan = Supply(ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [a, b, c]),
            (NativeCraftingInputOrigin.VerifiedEvent, ticket));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal(expected, Assert.Single(Assert.Single(plan.Products).Quirks).Definition.DefinitionId);
    }

    [Theory]
    [InlineData("excluded-target")]
    [InlineData("cycle")]
    [InlineData("wrong-classification")]
    public void FallbackCannotBypassRestrictionsOrCreateCycles(string scenario)
    {
        var a = Rule("a", weight: 3) with {
            RequiredProperties = new HashSet<NativeCraftingReference> { Ref("absent") },
            InapplicableFallback = Ref("b") };
        var b = Rule("b");
        if (scenario == "cycle") b = b with { InapplicableFallback = Ref("a") };
        if (scenario == "wrong-classification") b = b with { Kind = NativeCraftingQuirkKind.Flaw };
        var plan = Run(ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [a, b],
            excluded: scenario == "excluded-target" ? new HashSet<NativeCraftingReference> { Ref("b") } : null));
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Equal(scenario == "excluded-target" ? "quirk-pool-exhausted" : "invalid-quirk-fallback", plan.Outcome);
        Assert.Empty(plan.RequiredInputs);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void MissingPotencyIsNotAnEligibleDefault()
    {
        var plan = Run(ResolveProduct(Product(), new(5, 1, 0, false), Policy(),
            [Rule("restricted") with { MinimumPotency = 1 }]));
        Assert.Equal("quirk-potency-unresolved", plan.Outcome);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.RequiredInputs);
    }

    [Theory]
    [InlineData("outcome")]
    [InlineData("rule")]
    [InlineData("prior-selection")]
    public void StaleSelectionEvidenceIsRejectedEvenIfTicketRangeIsUnchanged(string scenario)
    {
        var a = Rule("a") with { Repeatable = true };
        var b = Rule("b") with { Repeatable = true };
        var outcome = new NativeCraftingOutcome(9, 2, 0, false);
        var proc = ResolveProduct(Product(), outcome, Policy(), [a, b]);
        var first = Run(proc);
        Add(Assert.Single(first.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
        var second = Run(proc);
        Assert.True(second.Status == NativeCraftingPlanStatus.NeedsInput, second.Outcome);
        Add(Assert.Single(second.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 2);
        var unchanged = Run(proc);
        Assert.True(unchanged.Status == NativeCraftingPlanStatus.Resolved, unchanged.Outcome);

        if (scenario == "outcome")
            proc = ResolveProduct(Product(), outcome with { Margin = 10 }, Policy(), [a, b]);
        else if (scenario == "rule")
            proc = ResolveProduct(Product(), outcome, Policy(), [a with { AdditionalFlaws = 1 }, b]);
        else
            _authority.Context = _authority.Context with { Inputs = _authority.Context.Inputs!
                .Select((input, index) => index == 0
                    ? input with { Value = JsonSerializer.SerializeToElement(2), EventId = "replacement-event" }
                    : input).ToArray() };
        var result = Run(proc);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.ConsumedInputs ?? []);
    }

    [Fact]
    public void ReorderedRulesDoNotInvalidateEvidence()
    {
        var a = Rule("a") with { Pools = new HashSet<string> { "pool", "other" } };
        var b = Rule("b");
        var first = Run(ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [a, b]));
        Add(Assert.Single(first.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
        var reordered = a with { Pools = new HashSet<string> { "other", "pool" } };
        var plan = Run(ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [b, reordered]));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidPersistedQuirkPropertyCannotBeRetainedOrReworked(bool rework)
    {
        var rule = Rule("old");
        var old = Occurrence(rule, "manufacturing", "old");
        var bad = old with { Properties = [old.Properties[0] with { Definition = Ref("unrelated-effect") }] };
        var product = Product() with { Quirks = [bad] };
        SaveItem(product);
        var plan = rework
            ? Run(Rework("manufacturing", [rule], new HashSet<string> { "old" }, new(0, 0, 0, false)))
            : Run(ResolveProduct(product, NativeCraftingOutcomes.Checkless(), Policy(), [rule]));
        Assert.Equal("existing-quirk-effect-projection-mismatch", plan.Outcome);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.ItemChanges ?? []);
    }

    [Fact]
    public void MixedEffectRevisionsCannotBypassNonstackingByException()
    {
        var rule = Rule("nonstacking");
        var a = Occurrence(rule, "enchanting", "a");
        var b = Occurrence(rule, "enchanting", "b");
        var revised = b.Properties[0].Definition with { Revision = "v2" };
        b = b with { Properties = [b.Properties[0] with { Definition = revised }] };
        var result = NativeCraftingQuirkStacking.Select([new("one", a), new("two", b)],
            [new(revised, Stackable: true)]);
        Assert.False(result.Resolved);
        Assert.Equal("general-effect-revision-semantics-unresolved", result.Reason);
        Assert.Empty(result.Selected);
    }

    [Theory]
    [InlineData("missing-key")]
    [InlineData("pending")]
    [InlineData("unverified")]
    [InlineData("no-history")]
    [InlineData("higher-potency")]
    [InlineData("stale-revision")]
    [InlineData("valid")]
    public void EssenceReworkingRequiresExactHistoricalAllowance(string scenario)
    {
        var retained = Rule("retained");
        var removed = Rule("removed");
        var extra = Rule("a") with { AdditionalBoons = 3 };
        var product = Product() with { Quirks = [
            Occurrence(retained, "enchanting", "retained"), Occurrence(removed, "enchanting", "removed")] };
        SaveItem(product);
        var priorPotency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "consumed-essence", 2),
            1, [new(0, 0), new(2, 2)])!;
        var currentPotency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "new-essence",
            scenario == "higher-potency" ? 3 : 2), 1, [new(0, 0), new(2, 8)])!;
        var prior = new NativeCraftingPriorQuirkAllowance(Ref("historic-recipe"), "original-invocation",
            "historical-policy", priorPotency, 2);
        var proc = Rework("enchanting", [retained, removed, extra], new HashSet<string> { "removed" },
            new(13, 3, 0, false), cap: 8, potency: currentPotency,
            priorAllowanceInputKey: scenario == "missing-key" ? null : "prior-allowance");
        var plan = Run(proc);
        if (scenario == "missing-key")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
            Assert.Empty(plan.ItemChanges ?? []);
            return;
        }
        Assert.True(plan.Status == NativeCraftingPlanStatus.NeedsInput, plan.Outcome);
        var input = Assert.Single(plan.RequiredInputs);
        Assert.Equal("verified-item-quirk-allowance", input.Kind);
        Assert.Empty(plan.ItemChanges ?? []);
        Assert.Empty(plan.ConsumedInputs ?? []);
        if (scenario == "pending") return;

        Add(input, scenario == "unverified" ? NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent,
            scenario == "no-history" ? null! : prior);
        if (scenario == "stale-revision")
            _authority.Context = _authority.Context with { ExistingItems = [new("item", 8, product)] };
        plan = Run(proc);
        if (scenario != "valid")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
            Assert.Empty(plan.ItemChanges ?? []);
            Assert.Empty(plan.ConsumedInputs ?? []);
            return;
        }
        Assert.True(plan.Status == NativeCraftingPlanStatus.NeedsInput, plan.Outcome);
        Add(Assert.Single(plan.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
        plan = Run(proc);
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var quirks = Assert.Single(plan.ItemChanges!).Result.Quirks;
        Assert.Equal(2, quirks.Count);
        Assert.Contains(quirks, q => q.OccurrenceId == "retained");
        Assert.Contains(quirks, q => q.Definition == extra.Definition.Reference);
        Assert.Equal(2, plan.ConsumedInputs!.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FirstAuthorizedAdditionRequiresVerifiedAbsenceOfPriorAllowance(bool priorQuirks)
    {
        var rule = Rule("old");
        SaveItem(Product() with { Quirks = priorQuirks ? [Occurrence(rule, "enchanting", "old")] : [] });
        var potency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "new-essence", 1), 1, [new(0, 0), new(1, 1)])!;
        var proc = Rework("enchanting", [rule], new HashSet<string>(), new(5, 1, 0, false),
            potency: potency, priorAllowanceInputKey: "prior-allowance",
            transformation: NativeCraftingQuirkTransformation.AuthorizedAddition);
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, null!), (NativeCraftingInputOrigin.VerifiedEvent, 1));
        if (priorQuirks)
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
            Assert.Empty(plan.ItemChanges ?? []);
        }
        else
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Single(Assert.Single(plan.ItemChanges!).Result.Quirks);
        }
    }

    [Fact]
    public void ZeroQuirkAllowanceSurvivesSerializationAndReworking()
    {
        var potency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "original", 1),
            1, [new(0, 0), new(1, 1)])!;
        var policy = Policy("enchanting") with { RequiresPotencyEvidence = true };
        var production = Run(ResolveProduct(Product(), NativeCraftingOutcomes.Checkless(), policy, [], potency: potency));
        Assert.Equal(NativeCraftingPlanStatus.Resolved, production.Status);
        var product = Assert.Single(production.Products);
        Assert.Empty(product.Quirks);
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(_request.OperationId, receipt.OperationId);
        Assert.Equal("root", receipt.InvocationId);
        Assert.Null(receipt.Recipe);
        Assert.Equal(1, receipt.EffectiveBoonAllowance);
        Assert.Empty(receipt.GeneratedOccurrenceIds);
        var restored = JsonSerializer.Deserialize<NativeCraftingProduct>(JsonSerializer.Serialize(product))!;
        Assert.True(NativeCraftingProvenance.Valid(restored));
        Assert.NotNull(NativeCraftingProvenance.ApplicableAllowance(restored, receipt.ReceiptId, "enchanting"));
        SaveItem(restored);
        var rule = Rule("new");
        var fresh = NativeCraftingPotency.Evaluate(new(Ref("essence"), "fresh", 1),
            1, [new(0, 0), new(1, 8)])!;
        var proc = Procedure("enchanting", scope =>
        {
            var result = NativeCraftingQuirkReworking.Resolve(scope, "item", 7, "rework",
                NativeCraftingQuirkTransformation.Replace, new HashSet<string>(), new(13, 3, 0, false),
                policy, [rule], "rework-attempt", "quirk-roll", "secondary",
                potency: fresh, priorAllowanceReceiptId: receipt.ReceiptId);
            return new(result.Status, result.Reason, [], [], result.RequiredInputs,
                ItemChanges: result.ItemChange is null ? [] : [result.ItemChange],
                Completion: result.Status == NativeCraftingPlanStatus.Resolved ? NativeCraftingCompletionKind.Invocation : null);
        });
        var plan = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        var result = Assert.Single(plan.ItemChanges!).Result;
        var quirk = Assert.Single(result.Quirks);
        Assert.Equal(receipt.ReceiptId, NativeCraftingProvenance.OriginalAllowanceFor(result, quirk));
        Assert.Equal(receipt.ReceiptId, Assert.Single(result.ApplicableAllowanceReceiptIds!));
        Assert.Equal(2, result.ProductionReceipts!.Count);
        Assert.True(NativeCraftingProvenance.Valid(result));
    }

    [Fact]
    public void HistoricalReceiptsCannotEstablishTwoApplicableAllowancesForOneProcedure()
    {
        var potency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "original", 1),
            1, [new(0, 0), new(1, 1)])!;
        var proc = ResolveProduct(Product(), NativeCraftingOutcomes.Checkless(),
            Policy("enchanting") with { RequiresPotencyEvidence = true }, [], potency: potency);
        var first = Run(proc);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        var original = Assert.Single(first.Products);
        var a = Assert.Single(original.ProductionReceipts!);
        var second = new NativeCraftingFramework(_catalog, _authority, [proc]).Resolve(_request with {
            OperationId = Guid.NewGuid(), Selection = new("enchanting") });
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        var b = Assert.Single(Assert.Single(second.Products).ProductionReceipts!);
        Assert.NotEqual(a.ReceiptId, b.ReceiptId);
        var history = original with { ProductionReceipts = [a, b] };
        Assert.True(NativeCraftingProvenance.Valid(history));
        Assert.NotNull(NativeCraftingProvenance.ApplicableAllowance(history, a.ReceiptId, "enchanting"));
        Assert.Null(NativeCraftingProvenance.ApplicableAllowance(history, b.ReceiptId, "enchanting"));
        var invalid = history with { ApplicableAllowanceReceiptIds = [a.ReceiptId, b.ReceiptId] };
        Assert.False(NativeCraftingProvenance.Valid(invalid));
        Assert.Null(NativeCraftingProvenance.ApplicableAllowance(invalid, a.ReceiptId, "enchanting"));
    }

    [Fact]
    public void RootInvocationsFromDifferentOperationsRemainDistinctAfterTransfer()
    {
        var rule = Rule("boon");
        var proc = ResolveProduct(Product(), new(5, 1, 0, false), Policy(), [rule]);
        var first = Supply(proc, (NativeCraftingInputOrigin.VerifiedEvent, 1));
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        var p1 = Assert.Single(first.Products);
        var request2 = _request with { OperationId = Guid.NewGuid() };
        _authority.Context = _authority.Context with { Inputs = [] };
        var framework = new NativeCraftingFramework(_catalog, _authority, [proc]);
        var pending = framework.Resolve(request2);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Add(Assert.Single(pending.RequiredInputs), NativeCraftingInputOrigin.VerifiedEvent, 1);
        var second = framework.Resolve(request2);
        Assert.True(second.Status == NativeCraftingPlanStatus.Resolved, second.Outcome);
        var p2 = Assert.Single(second.Products);
        var q1 = Assert.Single(p1.Quirks);
        var q2 = Assert.Single(p2.Quirks);
        Assert.NotEqual(q1.OccurrenceId, q2.OccurrenceId);
        Assert.NotEqual(q1.ProducerReceiptId, q2.ProducerReceiptId);
        var destination = NativeCraftingProvenance.TransferOccurrence(p2, q2,
            p1 with { Quirks = [q1, q2] });
        Assert.NotNull(destination);
        Assert.True(NativeCraftingProvenance.Valid(destination));
        Assert.Equal(2, destination.ProductionReceipts!.Count);
        Assert.Contains(destination.ProductionReceipts, r => r.OperationId == request2.OperationId);
        Assert.Contains(destination.ProductionReceipts, r => r.OperationId == _request.OperationId);
    }

    private void SaveItem(NativeCraftingProduct product) =>
        _authority.Context = _authority.Context with { ExistingItems = [new("item", 7, product)] };

    private FixtureProcedure ResolveProduct(NativeCraftingProduct product, NativeCraftingOutcome outcome,
        NativeCraftingQuirkPolicy policy, IReadOnlyList<NativeCraftingQuirkRule> rules,
        IReadOnlySet<NativeCraftingReference>? eligible = null, IReadOnlySet<NativeCraftingReference>? excluded = null,
        NativeCraftingPotencyResult? potency = null) =>
        Procedure(policy.ProcedureId, scope =>
        {
            var result = NativeCraftingQuirks.Resolve(scope, product, outcome, policy, rules,
                "attempt", "quirk-roll", "secondary", eligible, excluded, potency: potency);
            return new(result.Status, result.Reason, [],
                result.Product is null ? [] : [result.Product], result.RequiredInputs,
                Completion: result.Status != NativeCraftingPlanStatus.Resolved ? null :
                    result.Product is null ? NativeCraftingCompletionKind.Operation : NativeCraftingCompletionKind.Invocation);
        });

    private FixtureProcedure Rework(string procedure, IReadOnlyList<NativeCraftingQuirkRule> rules,
        IReadOnlySet<string> replace, NativeCraftingOutcome outcome, int cap = 8,
        NativeCraftingPotencyResult? potency = null, string? priorAllowanceInputKey = null,
        NativeCraftingQuirkTransformation transformation = NativeCraftingQuirkTransformation.Replace) =>
        Procedure(procedure, scope =>
        {
            var result = NativeCraftingQuirkReworking.Resolve(scope, "item", 7, "rework",
                transformation, replace, outcome,
                Policy(procedure) with { TotalBoonAllowance = cap, RequiresPotencyEvidence = potency is not null },
                rules, "attempt", "quirk-roll", "secondary", potency: potency, priorAllowanceInputKey: priorAllowanceInputKey);
            return new(result.Status, result.Reason, [], [], result.RequiredInputs,
                ItemChanges: result.ItemChange is null ? [] : [result.ItemChange],
                Completion: result.Status != NativeCraftingPlanStatus.Resolved ? null :
                    result.ItemChange is null ? NativeCraftingCompletionKind.Operation : NativeCraftingCompletionKind.Invocation);
        });

    private NativeCraftingPlan Supply(FixtureProcedure procedure, params (NativeCraftingInputOrigin Origin, object Value)[] values)
    {
        var plan = Run(procedure);
        foreach (var value in values)
        {
            if (plan.Status != NativeCraftingPlanStatus.NeedsInput) break;
            Add(Assert.Single(plan.RequiredInputs), value.Origin, value.Value);
            plan = Run(procedure);
        }
        return plan;
    }

    private void Add(NativeCraftingInput request, NativeCraftingInputOrigin origin, object value)
    {
        var number = _authority.Context.Inputs?.Count ?? 0;
        var binding = request.Binding;
        var input = new NativeCraftingVerifiedInput(request.InvocationId ?? "root", request.Key.Split('/').Last(),
            "proof-" + number, origin, JsonSerializer.SerializeToElement(value),
            binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey, request.OccurrenceId,
            "event-" + number, binding?.Context);
        _authority.Context = _authority.Context with { Inputs = (_authority.Context.Inputs ?? []).Append(input).ToArray() };
    }

    private NativeCraftingPlan Run(params FixtureProcedure[] procedures) =>
        new NativeCraftingFramework(_catalog, _authority, procedures)
            .Resolve(_request with { Selection = new(procedures[0].Descriptor.Id) });

    private static NativeCraftingReference Ref(string id) => new(id, "synthetic", "v1");
    private static NativeCraftingProduct Product() => new("product", Ref("item-definition"), 1, NativeCraftingProductKind.Final, [], []);
    private static NativeCraftingProperty Material() => new("material-property", Ref("inherent-property"), "material-source");
    private static NativeCraftingQuirkPolicy Policy(string procedure = "manufacturing") => new("test-policy", procedure, "pool", 8, 8);
    private static NativeCraftingQuirkRule Rule(string id, NativeCraftingQuirkKind kind = NativeCraftingQuirkKind.Boon, int weight = 1) =>
        new(new(Ref(id), [Ref("effect-" + id)]), kind, weight, new HashSet<string> { "pool" });
    private static NativeCraftingQuirkOccurrence Occurrence(NativeCraftingQuirkRule rule, string procedure, string id) =>
        new(id, rule.Definition.Reference, procedure, "source-invocation",
            rule.Definition.EffectDefinitions.Select((e, i) => new NativeCraftingProperty(id + "-" + i, e, id)).ToArray());

    private static FixtureProcedure Procedure(string id, Func<NativeCraftingScope, NativeCraftingStep> resolve, string[]? children = null) =>
        new(new(id, id == "enchanting" ? NativeCraftingSubsystem.Enchanting :
                id == "recipe-cooking" ? NativeCraftingSubsystem.Cooking : NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" },
            new HashSet<string> { "quirk-roll", "secondary", "prior-allowance" }, new HashSet<string>(),
            new HashSet<string>(children ?? []), []), resolve);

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
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) => null;
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
