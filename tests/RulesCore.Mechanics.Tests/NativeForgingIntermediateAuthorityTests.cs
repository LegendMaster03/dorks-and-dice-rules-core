using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

// Integration authority fixture, not a production Forging handler.
public sealed class NativeForgingIntermediateAuthorityTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "crafting-forging-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    public NativeForgingIntermediateAuthorityTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "rules.json"),
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency","associatedAbilities":["strength"]},{"id":"skill.demo","name":"Demo","kind":"skill","defaultAbility":"wisdom"},{"id":"item.crafting-essence.frail","name":"Frail","kind":"item","inventoryCategory":"essence","essenceGrade":"frail"}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
    }


    [Theory]
    [InlineData("legacy-target")]
    [InlineData("success")]
    [InlineData("wrong-ability")]
    [InlineData("deny-target")]
    [InlineData("deny-knowledge")]
    [InlineData("magic-catastrophe-unresolved")]
    [InlineData("magic-catastrophe-preserve")]
    [InlineData("magic-catastrophe-destroy")]
    [InlineData("persistent-physical")]
    [InlineData("persistent-magic")]
    [InlineData("abandon-preserve")]
    [InlineData("abandon-destroy")]
    [InlineData("both-timed-unresolved")]
    [InlineData("magic-checkless")]
    public void NativeForgingAddsMagicWithoutInventingHolding(string scenario)
    {
        var useNativeForging = scenario != "legacy-target";
        var catastrophe = scenario.StartsWith("magic-catastrophe-", StringComparison.Ordinal);
        var physicalTimed = scenario is "persistent-physical" or "both-timed-unresolved";
        var magicTimed = scenario is "persistent-magic" or "abandon-preserve" or "abandon-destroy" or "both-timed-unresolved";
        var persistent = physicalTimed || magicTimed;
        var checkless = scenario == "magic-checkless";
        var item = Ref("item");
        var material = Ref("material");
        var essence = Ref("item.crafting-essence.frail");
        var physicalRule = new NativeCraftingQuirkRule(new(Ref("physical-flaw"), [Ref("physical-effect")]),
            NativeCraftingQuirkKind.Flaw, 1, new HashSet<string> { "physical" });
        var magicalRule = new NativeCraftingQuirkRule(new(Ref("magic-boon"), [Ref("magic-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "magical" });
        var check = new NativeCraftingRecipeCheckDefinition("quality", "manufacturing-check", "crafter",
            new("competency-check", new Dictionary<string, JsonElement> {
                ["competency"] = JsonSerializer.SerializeToElement("competency.smithing"),
                ["dc"] = JsonSerializer.SerializeToElement(20)
            }));
        var ability = NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, check);
        Assert.Equal("strength", ability);
        var physicalRecipe = new NativeCraftingRecipe(Ref("physical-recipe"), "manufacturing", [],
            new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("material", 1, new(Definitions: [material]))
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("item", item, 1, NativeCraftingProductKind.Intermediate, [
                        new("inherent", Ref("inherent"), new("authored-number", new Dictionary<string, JsonElement> {
                            ["value"] = JsonSerializer.SerializeToElement(7)
                        }))
                    ])
                }),
                ["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new[] { check })
            });
        if (physicalTimed)
        {
            Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingMaterialRequirement[]>(
                physicalRecipe.Parameters["materials"], out var physicalMaterials));
            Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeProductDefinition[]>(
                physicalRecipe.Parameters["products"], out var physicalProducts));
            physicalRecipe = physicalRecipe with { Parameters = new Dictionary<string, JsonElement> {
                ["stages"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeStageDefinition[] {
                    new("forge", [], Work: new(4, 4), Materials: physicalMaterials!,
                        Products: physicalProducts!, Checks: [check], Attendance: new("crafter", 1))
                })
            }};
        }
        var magicalProfile = new NativeEnchantingRecipeProfile(new("item", item, 1, NativeCraftingProductKind.Final),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 1, [essence],
            checkless ? null : new("skill.demo", 19, [ability!]), checkless, "magical", [magicalRule.Definition.Reference],
            CatastrophicConsumesInputs: catastrophe,
            Transformation: new(NativeCraftingQuirkTransformation.AuthorizedAddition, item),
            Stages: magicTimed ? [new("ritual", [], new(4, 4), [])] : null);
        var selection = new NativeEnchantingSelection([new("essence", "essence-use", "essence", 1)], [],
            scenario == "wrong-ability" ? "wisdom" : ability!, "forge-context");
        var magicalRecipe = new NativeCraftingRecipe(Ref("magical-recipe"), "enchanting", [],
            new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(magicalProfile)
            });
        var rootRecipe = new NativeCraftingRecipe(Ref("root-recipe"), "forging", [],
            useNativeForging ? new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeForgingProfile(
                    physicalRecipe.Reference, magicalRecipe.Reference, scenario switch {
                        "magic-catastrophe-preserve" => NativeForgingFailedMagicDisposition.PreservePhysical,
                        "magic-catastrophe-destroy" => NativeForgingFailedMagicDisposition.DestroyPhysical,
                        _ => null
                    }, Abandonment: scenario switch {
                        "abandon-preserve" => NativeForgingFailedMagicDisposition.PreservePhysical,
                        "abandon-destroy" => NativeForgingFailedMagicDisposition.DestroyPhysical,
                        _ => null
                    })),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
            } : new Dictionary<string, JsonElement>());
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 14, ["dexterity"] = 10, ["constitution"] = 10,
                ["intelligence"] = 10, ["wisdom"] = 6, ["charisma"] = 10 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) }),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(2, false) }, "actor-proof");
        var authority = new Authority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> {
                ["material"] = new("material", material, 1), ["essence"] = new("essence", essence, 1)
            }, new HashSet<Guid>(), [new("crafter", "actor")],
            ActivityId: persistent ? "forging-activity" : null), [rootRecipe, physicalRecipe, magicalRecipe]);
        var root = new ExistingHoldingTargetFixture(physicalRecipe.Reference, magicalRecipe.Reference, selection);
        var quality = new NativeManufacturingQuirkConfiguration(new("manufacturing-quality", "manufacturing", "physical", 3, 3),
            [physicalRule, magicalRule]);
        var framework = new NativeCraftingFramework(_catalog, authority, [
            useNativeForging ? (INativeCraftingProcedure)new NativeForgingProcedure() : root,
            new NativeManufacturingProcedure(_ => quality), new NativeEnchantingProcedure([physicalRule, magicalRule])
        ]);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, Guid.NewGuid(),
            new("forging", rootRecipe.Reference), ActivityId: persistent ? "forging-activity" : null);
        NativeCraftingPlan Run(NativeCraftingRequest operation, long start = 0, long end = 0,
            NativeForgingOperation? work = null)
        {
            authority.Context = authority.Context with {
                Inputs = [],
                Configuration = work is null ? null : new Dictionary<string, JsonElement> {
                    ["work"] = NativeCraftingRecipeDefinitionCodec.Encode(work)
                }
            };
            var result = framework.Resolve(operation);
            for (int attempt = 0; attempt < 20 && result.Status == NativeCraftingPlanStatus.NeedsInput; attempt++)
            {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Empty(result.ItemChanges!);
            Assert.Empty(result.IntermediateUses!);
            Assert.Empty(result.InputEventUses!);
            Assert.Empty(result.IntermediateTransformations ?? []);
            Assert.Null(result.NextActivity);
            foreach (var input in result.RequiredInputs)
            {
                var binding = input.Binding;
                var key = input.Key.Split('/').Last();
                var value = key switch {
                    "manufacturing-materials" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                        new("material", "material-use", "material", 1)
                    }),
                    "manufacturing-work-window" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingWorkWindow("forge", start, end)),
                    "manufacturing-attendance" or "enchanting-attendance" => NativeCraftingRecipeDefinitionCodec.Encode(
                        new NativeCraftingRecipeAttendanceEvidence([new(start, end, true)])),
                    "manufacturing-stage-allocations" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingStageAllocations(
                        [new("material", "material-use", "material", 1)], [])),
                    "enchanting-window" or "forging-abandonment" => JsonSerializer.SerializeToElement(true),
                    "manufacturing-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)),
                    "manufacturing-quirk" => JsonSerializer.SerializeToElement(1),
                    "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal, catastrophe ? 1 : 20)),
                    "quirk-roll" => JsonSerializer.SerializeToElement(1),
                    "qualification-fact" => JsonSerializer.SerializeToElement(!(scenario == "deny-knowledge" &&
                        input.InvocationId == "magic" && binding?.Context?.RequirementId == "recipe-knowledge")),
                    "enchanting-target" => JsonSerializer.SerializeToElement(scenario != "deny-target"),
                    _ => throw new InvalidOperationException("Unexpected fixture input: " + key)
                };
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = [
                    .. authority.Context.Inputs ?? [],
                    new(input.InvocationId ?? input.Key.Split('/')[0], key, "proof-" + n,
                        key is "manufacturing-materials" or "manufacturing-stage-allocations" or "forging-abandonment" ?
                            NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent,
                        value, binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, operation.OperationId.ToString("N") + "-event-" + n, binding?.Context)
                ] };
            }
            result = framework.Resolve(operation);
        }
            return result;
        }
        var committedResources = new List<NativeCraftingResourceUse>();
        void Commit(NativeCraftingPlan completed)
        {
            Assert.True(completed.Status == NativeCraftingPlanStatus.Resolved, completed.Outcome);
            var next = Assert.IsType<NativeCraftingActivityState>(completed.NextActivity);
            var holdings = authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
            foreach (var use in completed.Resources)
                holdings[use.HoldingId] = holdings[use.HoldingId] with {
                    AvailableQuantity = holdings[use.HoldingId].AvailableQuantity - use.ConsumedQuantity
                };
            committedResources.AddRange(completed.Resources);
            authority.Context = authority.Context with {
                Activity = JsonSerializer.Deserialize<NativeCraftingActivityState>(JsonSerializer.Serialize(next)),
                Holdings = holdings, Inputs = [],
                CommittedOperations = authority.Context.CommittedOperations.Append(completed.Request.OperationId).ToHashSet(),
                PriorInputEventUses = (authority.Context.PriorInputEventUses ?? []).Concat(completed.InputEventUses ?? []).ToArray()
            };
            Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(completed.Request).Status);
            request = request with { ActivityRevision = next.Revision, OperationId = Guid.NewGuid() };
        }
        var plan = Run(request, 0, 2);
        if (scenario == "both-timed-unresolved")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.Products);
            Assert.Null(plan.NextActivity);
            return;
        }
        if (persistent)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Empty(plan.Products);
            Assert.Equal("working", plan.NextActivity!.Lifecycle);
            Assert.Empty(plan.IntermediateTransformations ?? []);
            if (physicalTimed)
            {
                Assert.Empty(plan.NextActivity.Intermediates);
                Assert.Empty(plan.Resources);
                Commit(plan);
                plan = Run(request, 4, 6);
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Single(plan.Resources);
            }
            var stock = Assert.Single(plan.NextActivity!.Intermediates);
            Assert.Equal("manufacturing", Assert.Single(stock.Product.ProductionReceipts!).ProcedureId);
            Assert.Empty(plan.Products);
            Commit(plan);
            if (scenario is "abandon-preserve" or "abandon-destroy")
            {
                plan = Run(request, work: new("abandon"));
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Equal("abandoned", plan.NextActivity!.Lifecycle);
                Assert.Empty(plan.NextActivity.Intermediates);
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.IntermediateTransformations ?? []);
                Assert.Equal(1L, Assert.Single(plan.IntermediateUses!).Quantity);
                if (scenario == "abandon-preserve")
                    Assert.Equal("manufacturing", Assert.Single(Assert.Single(plan.Products).ProductionReceipts!).ProcedureId);
                else Assert.Empty(plan.Products);
                Commit(plan);
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, Run(request).Status);
                return;
            }
            if (magicTimed)
            {
                plan = Run(request, 0, 2, new("advance", new("first", "ritual", 0, 2, [])));
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Equal(stock.Product.ProductId, Assert.Single(plan.NextActivity!.Intermediates).Product.ProductId);
                Assert.Empty(plan.IntermediateTransformations ?? []);
                Commit(plan);
                var early = Run(request, work: new("advance", new("early", null, 0, 0, [])));
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, early.Status);
                Assert.Null(early.NextActivity);
                plan = Run(request, 4, 6, new("advance", new("second", "ritual", 4, 6, [])));
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Equal(stock.Product.ProductId, Assert.Single(plan.NextActivity!.Intermediates).Product.ProductId);
                Commit(plan);
                plan = Run(request, work: new("advance", new("finish", null, 0, 0, [])));
            }
            else plan = Run(request);
        }
        if (scenario is "wrong-ability" or "deny-target" or "deny-knowledge" or "magic-catastrophe-unresolved")
        {
            Assert.True(plan.Status == (scenario is "deny-target" or "deny-knowledge"
                ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved), plan.Outcome);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.Products);
            Assert.Empty(plan.ItemChanges ?? []);
            Assert.Empty(plan.IntermediateUses ?? []);
            Assert.Empty(plan.InputEventUses ?? []);
            Assert.Empty(plan.IntermediateTransformations ?? []);
            Assert.Null(plan.NextActivity);
            return;
        }
        if (scenario is "magic-catastrophe-preserve" or "magic-catastrophe-destroy")
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Equal(2, plan.Resources.Count);
            Assert.Empty(plan.IntermediateTransformations ?? []);
            Assert.Equal(1L, Assert.Single(plan.IntermediateUses!).Quantity);
            Assert.Empty(plan.ItemChanges ?? []);
            if (scenario == "magic-catastrophe-preserve")
            {
                Assert.Equal("catastrophic-magic-physical-preserved", plan.Outcome);
                var physicalAward = Assert.Single(plan.Products);
                Assert.Equal("manufacturing", Assert.Single(physicalAward.Quirks).OriginKind);
                Assert.Equal("manufacturing", Assert.Single(physicalAward.ProductionReceipts!).ProcedureId);
                Assert.Single(plan.PublishedIntermediates!);
            }
            else
            {
                Assert.Equal("catastrophic-magic-physical-destroyed", plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Empty(plan.PublishedIntermediates ?? []);
            }
            return;
        }
        if (useNativeForging)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Equal("forged", plan.Outcome);
            var transformation = Assert.Single(plan.IntermediateTransformations!);
            var before = transformation.Change.Expected.Product;
            var after = transformation.Change.Result;
            Assert.Equal(before.ProductId, after.ProductId);
            Assert.Equal("physical", transformation.Change.Expected.InvocationId);
            Assert.Equal("magic", transformation.InvocationId);
            Assert.Equal(before.Properties, after.Properties);
            Assert.Equal(Assert.Single(before.Quirks), after.Quirks.Single(q => q.OriginKind == "manufacturing"));
            if (checkless) Assert.DoesNotContain(after.Quirks, q => q.OriginKind == "enchanting");
            else Assert.Single(after.Quirks, q => q.OriginKind == "enchanting");
            Assert.Equal(2, after.ProductionReceipts!.Count);
            Assert.Equal(Assert.Single(before.ProductionReceipts!), after.ProductionReceipts!.Single(x => x.ProcedureId == "manufacturing"));
            var magical = after.ProductionReceipts!.Single(x => x.ProcedureId == "enchanting");
            Assert.Equal(1, magical.Potency!.Potency);
            Assert.Equal(magical.ReceiptId, Assert.Single(after.ApplicableAllowanceReceiptIds!));
            Assert.True(NativeCraftingProvenance.Valid(after));
            var publication = Assert.Single(plan.PublishedIntermediates!);
            var award = Assert.Single(plan.Products);
            Assert.Equal(before.ProductId, publication.Source.Product.ProductId);
            Assert.Equal(after, publication.Source.Product);
            Assert.Equal(award, publication.Product);
            Assert.NotEqual(before.ProductId, award.ProductId);
            Assert.Equal(after.Quirks, award.Quirks);
            Assert.Equal(after.ProductionReceipts, award.ProductionReceipts);
            Assert.Equal(NativeCraftingProductKind.Final, award.Kind);
            Assert.Equal(2, committedResources.Count + plan.Resources.Count);
            Assert.Equal(1L, Assert.Single(plan.IntermediateUses!).Quantity);
            Assert.Empty(plan.ItemChanges!);
            Assert.Empty(authority.Context.ExistingItems ?? []);
            if (persistent)
            {
                Assert.Equal("completed", plan.NextActivity!.Lifecycle);
                Assert.Empty(plan.NextActivity.Intermediates);
                Assert.Equal(NativeCraftingCompletionKind.Activity, plan.Invocations.Single(i => i.InvocationId == "root").Completion);
                Commit(plan);
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, Run(request).Status);
            }
            else Assert.Null(plan.NextActivity);
            return;
        }
        Assert.True(plan.Status == NativeCraftingPlanStatus.Unresolved, plan.Outcome);
        Assert.Equal("enchanting-target-unresolved", plan.Outcome);
        var source = Assert.IsType<NativeCraftingIntermediate>(root.ObservedIntermediate);
        Assert.Equal("physical", source.InvocationId);
        Assert.Equal("manufacturing", source.ProcedureId);
        Assert.Equal(physicalRecipe.Reference, source.Definition);
        Assert.Equal(item, source.Product.Definition);
        Assert.Equal(1L, source.Product.Quantity);
        Assert.Equal(NativeCraftingProductKind.Intermediate, source.Product.Kind);
        Assert.Contains(source.Product.Properties, p => p.Definition == Ref("inherent"));
        Assert.Equal("manufacturing", Assert.Single(source.Product.Quirks).OriginKind);
        Assert.Equal("manufacturing", Assert.Single(source.Product.ProductionReceipts!).ProcedureId);
        Assert.True(NativeCraftingProvenance.Valid(source.Product));
        Assert.Empty(authority.Context.ExistingItems ?? []);
        Assert.False(authority.Context.Holdings.ContainsKey(source.Product.ProductId));
        Assert.Empty(plan.Resources);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.ItemChanges!);
        Assert.Empty(plan.PoolChanges!);
        Assert.Empty(plan.IntermediateUses!);
        Assert.Empty(plan.InputEventUses!);
        Assert.Empty(plan.ConsumedInputs!);
        Assert.Empty(plan.PublishedIntermediates!);
        Assert.Empty(plan.IntermediateTransformations ?? []);
        Assert.Null(plan.NextActivity);
    }

    // Deliberately exercise only the old existing-holding target variant.
    // A future explicit provisional target must not make this variant valid.
    private sealed class ExistingHoldingTargetFixture(NativeCraftingReference physicalRecipe,
        NativeCraftingReference magicalRecipe, NativeEnchantingSelection selection) : INativeCraftingProcedure
    {
        internal NativeCraftingIntermediate? ObservedIntermediate { get; private set; }
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new(
            Id: "forging", Subsystem: NativeCraftingSubsystem.Manufacturing,
            SupportedExecutions: new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            RequirementKeys: new HashSet<string>(), ParameterKeys: new HashSet<string>(),
            ParticipantRoles: new HashSet<string> { "crafter" }, InputKeys: new HashSet<string>(),
            SubstitutableRequirementKeys: new HashSet<string>(),
            ChildProcedures: new HashSet<string> { "enchanting", "manufacturing" }, Transitions: []);
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Immediate;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            var physical = scope.Invoke(new("physical", new("manufacturing", physicalRecipe)));
            if (physical.Status != NativeCraftingPlanStatus.Resolved) return physical;
            var product = Assert.Single(physical.Products);
            ObservedIntermediate = Assert.Single(scope.Intermediates);
            Assert.Equal(product.ProductId, ObservedIntermediate.Product.ProductId);
            Assert.Empty(scope.Context.ExistingItems);
            var attemptedSelection = selection with { Target = new(product.ProductId, 0, []) };
            return scope.Invoke(new("magic", new("enchanting", magicalRecipe),
                new Dictionary<string, string> { ["spellcasting-capability"] = "forging" },
                new Dictionary<string, JsonElement> {
                    ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(attemptedSelection)
                }));
        }
    }

    private sealed class Authority(NativeCraftingVerifiedContext context, IReadOnlyList<NativeCraftingRecipe> recipes) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            recipes.SingleOrDefault(r => r.Reference == reference);
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
