using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

// Integration fixture only: the synthetic parent is not the Forging handler.
public sealed class NativeCraftingCrossWorkstreamTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "crafting-deg-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    public NativeCraftingCrossWorkstreamTests()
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
    [InlineData(true)]
    [InlineData(false)]
    public void ActualEnchantingIntermediateTransfersReceiptWithoutTransferringAllowanceIntoManufacturing(bool historyAuthorized)
    {
        var essence = Ref("item.crafting-essence.frail");
        var medium = Ref("enchanted-medium");
        var final = Ref("finished");
        var boon = new NativeCraftingQuirkRule(new(Ref("magic-boon"), [Ref("magic-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "magical", "physical" });
        var flaw = new NativeCraftingQuirkRule(new(Ref("physical-flaw"), [Ref("physical-effect")]),
            NativeCraftingQuirkKind.Flaw, 1, new HashSet<string> { "physical" });
        var physicalCheck = new NativeCraftingRecipeCheckDefinition("physical", "manufacturing-check", "crafter",
            new("competency-check", new Dictionary<string, JsonElement> {
                ["competency"] = JsonSerializer.SerializeToElement("competency.smithing"),
                ["dc"] = JsonSerializer.SerializeToElement(20)
            }));
        var ability = NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, physicalCheck);
        Assert.Equal("strength", ability);
        var enchantProfile = new NativeEnchantingRecipeProfile(
            new("medium", medium, 1, NativeCraftingProductKind.Intermediate),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 1, [essence],
            new("skill.demo", 19, [ability!]), false, "magical", [boon.Definition.Reference]);
        var enchantSelection = new NativeEnchantingSelection([new("essence", "essence-use", "essence", 1)], [],
            ability!, "forge-context");
        var enchanted = new NativeCraftingRecipe(Ref("enchanted"), "enchanting", [],
            new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(enchantProfile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(enchantSelection)
            });
        var manufacturing = new NativeCraftingRecipe(Ref("manufactured"), "manufacturing", [],
            new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("medium", 1, new(Definitions: [medium]))
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("finished", final, 1, NativeCraftingProductKind.Intermediate)
                }),
                ["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new[] { physicalCheck }),
                ["quirk-propagation"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeQuirkPropagationRule[] {
                    new("inherit", "medium", boon.Definition.Reference, "finished")
                })
            });
        var parentRecipe = new NativeCraftingRecipe(Ref("parent"), "forging", [], new Dictionary<string, JsonElement>());
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string,int> { ["strength"] = 14, ["dexterity"] = 10, ["constitution"] = 10,
                ["intelligence"] = 10, ["wisdom"] = 6, ["charisma"] = 10 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) }),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(2, false) }, "actor-proof");
        var authority = new Authority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["essence"] = new("essence", essence, 1) },
            new HashSet<Guid>(), [new("crafter", "actor")]), [parentRecipe, enchanted, manufacturing]);
        var parent = new CompositionFixture();
        var configuration = new NativeManufacturingQuirkConfiguration(new("manufacturing-quality", "manufacturing", "physical", 3, 3),
            [boon, flaw]);
        var adapter = new NativeManufacturingMaterialAuthority(ValidateQuirkProjection: m =>
                m.Product is not null && NativeCraftingProvenance.Valid(m.Product),
            QuirkApplicable: (_, _) => true, AuthorizeQuirkTransfer: (_, _, _) => true,
            HistoricalAllowancesValid: product => historyAuthorized && NativeCraftingProvenance.Valid(product) &&
                (product.ApplicableAllowanceReceiptIds ?? []).Count == 0 &&
                product.Quirks.Where(q => q.OriginKind == "enchanting").All(q =>
                    q.ProducerReceiptId is not null && NativeCraftingProvenance.OriginalAllowanceFor(product, q) is not null));
        var framework = new NativeCraftingFramework(_catalog, authority,
            [parent, new NativeEnchantingProcedure([boon, flaw]),
                new NativeManufacturingProcedure(_ => configuration, verifiedMaterialAuthority: _ => adapter)]);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, Guid.NewGuid(),
            new("forging", parentRecipe.Reference));
        var plan = framework.Resolve(request);
        for (int attempt = 0; attempt < 20 && plan.Status == NativeCraftingPlanStatus.NeedsInput; attempt++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.InputEventUses!);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var key = input.Key.Split('/').Last();
                var value = key switch {
                    "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal, 20)),
                    "manufacturing-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)),
                    "manufacturing-materials" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                        new("medium", "medium-use", parent.Source!.ProductId, 1, ProducerInvocationId: "magic")
                    }),
                    "quirk-roll" or "manufacturing-quirk" => JsonSerializer.SerializeToElement(1),
                    _ => JsonSerializer.SerializeToElement(true)
                };
                var count = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = [
                    .. authority.Context.Inputs ?? [],
                    new(input.InvocationId ?? input.Key.Split('/')[0], key, "proof-" + count,
                        key == "manufacturing-materials" ? NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent,
                        value, binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, "event-" + count, binding?.Context)
                ] };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == (historyAuthorized ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved), plan.Outcome);
        if (!historyAuthorized)
        {
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.Products);
            Assert.Empty(plan.InputEventUses!);
            return;
        }
        Assert.Equal("essence", Assert.Single(plan.Resources).HoldingId);
        var source = Assert.IsType<NativeCraftingProduct>(parent.Source);
        var original = Assert.Single(source.ProductionReceipts!);
        Assert.Equal("enchanting", original.ProcedureId);
        Assert.Equal(original.ReceiptId, Assert.Single(source.ApplicableAllowanceReceiptIds!));
        var output = Assert.Single(plan.Products);
        Assert.Equal(final, output.Definition);
        Assert.True(NativeCraftingProvenance.Valid(output));
        Assert.Empty(output.ApplicableAllowanceReceiptIds!);
        var transferred = output.Quirks.Single(q => q.OriginKind == "enchanting");
        Assert.Equal(Assert.Single(source.Quirks), transferred);
        Assert.Equal(original.ReceiptId, transferred.ProducerReceiptId);
        Assert.Equal(original, output.ProductionReceipts!.Single(r => r.ReceiptId == original.ReceiptId));
        Assert.Null(NativeCraftingProvenance.ApplicableAllowance(output, original.ReceiptId, "enchanting"));
        var physical = output.Quirks.Single(q => q.OriginKind == "manufacturing");
        Assert.Equal(flaw.Definition.Reference, physical.Definition);
        var physicalReceipt = output.ProductionReceipts!.Single(r => r.ReceiptId == physical.ProducerReceiptId);
        Assert.Equal(request.OperationId, physicalReceipt.OperationId);
        Assert.Equal("physical", physicalReceipt.InvocationId);
        Assert.Null(physicalReceipt.Potency);
        Assert.Contains(plan.IntermediateUses!, u => u.InvocationId == "magic" && u.ProductId == source.ProductId);
        Assert.Single(plan.PublishedIntermediates!);
    }

    [Fact]
    public void ActualManufacturedItemCanReceiveEnchantingQualityWithoutReplacingPhysicalReceipt()
    {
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
        var physicalRecipe = new NativeCraftingRecipe(Ref("physical-recipe"), "manufacturing", [],
            new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("material", 1, new(Definitions: [material]))
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("item", item, 1, NativeCraftingProductKind.Final, [
                        new("inherent", Ref("inherent"), new("authored-number", new Dictionary<string, JsonElement> {
                            ["value"] = JsonSerializer.SerializeToElement(7)
                        }))
                    ])
                }),
                ["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new[] { check })
            });
        var magicalProfile = new NativeEnchantingRecipeProfile(new("item", item, 1, NativeCraftingProductKind.Final),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 1, [essence],
            new("skill.demo", 19, ["intelligence"]), false, "magical", [magicalRule.Definition.Reference],
            Transformation: new(NativeCraftingQuirkTransformation.AuthorizedAddition, item));
        var magicalSelection = new NativeEnchantingSelection([new("essence", "essence-use", "essence", 1)], [],
            "intelligence", "casting-context", new("target", 3, []));
        var magicalRecipe = new NativeCraftingRecipe(Ref("magical-recipe"), "enchanting", [],
            new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(magicalProfile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(magicalSelection)
            });
        var reworkParameters = physicalRecipe.Parameters.Where(p => p.Key != "products")
            .ToDictionary(p => p.Key, p => p.Value);
        reworkParameters["rework"] = NativeCraftingRecipeDefinitionCodec.Encode(
            new NativeManufacturingReworkDefinition(item, [physicalRule.Definition.Reference]));
        var reworkRecipe = new NativeCraftingRecipe(Ref("physical-rework"), "manufacturing", [], reworkParameters);
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string,int> { ["strength"] = 14, ["dexterity"] = 10, ["constitution"] = 10,
                ["intelligence"] = 14, ["wisdom"] = 6, ["charisma"] = 10 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) }),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(2, false) }, "actor-proof");
        var authority = new Authority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> {
                ["material"] = new("material", material, 1), ["essence"] = new("essence", essence, 1)
            }, new HashSet<Guid>(), [new("crafter", "actor")]), [physicalRecipe, magicalRecipe, reworkRecipe]);
        var quality = new NativeManufacturingQuirkConfiguration(new("manufacturing-quality", "manufacturing", "physical", 3, 3),
            [physicalRule, magicalRule]);
        var framework = new NativeCraftingFramework(_catalog, authority, [
            new NativeManufacturingProcedure(_ => quality), new NativeEnchantingProcedure([physicalRule, magicalRule])
        ]);
        NativeCraftingPlan Run(NativeCraftingRequest request)
        {
            var plan = framework.Resolve(request);
            for (int attempt = 0; attempt < 20 && plan.Status == NativeCraftingPlanStatus.NeedsInput; attempt++)
            {
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.Products);
                Assert.Empty(plan.ItemChanges!);
                foreach (var input in plan.RequiredInputs)
                {
                    var binding = input.Binding;
                    var key = input.Key.Split('/').Last();
                    var value = key switch {
                        "manufacturing-materials" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                            new("material", "material-use", "material", 1)
                        }),
                        "manufacturing-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(
                            request.Selection.Definition == reworkRecipe.Reference ? 20 : 15)),
                        "manufacturing-rework-target" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingReworkSelection("target", 4)),
                        "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal, 20)),
                        "prior-allowance" => JsonSerializer.SerializeToElement<object?>(null),
                        "manufacturing-quirk" or "quirk-roll" => JsonSerializer.SerializeToElement(1),
                        _ => JsonSerializer.SerializeToElement(true)
                    };
                    var n = authority.Context.Inputs?.Count ?? 0;
                    authority.Context = authority.Context with { Inputs = [
                        .. authority.Context.Inputs ?? [],
                        new(input.InvocationId ?? "root", key, "proof-" + n,
                            key is "manufacturing-materials" or "manufacturing-rework-target" ? NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent,
                            value, binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                            input.OccurrenceId, request.OperationId.ToString("N") + "-event-" + n, binding?.Context)
                    ] };
                }
                plan = framework.Resolve(request);
            }
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            return plan;
        }
        var physicalRequest = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("manufacturing", physicalRecipe.Reference));
        var physicalPlan = Run(physicalRequest);
        var original = Assert.Single(physicalPlan.Products);
        var physicalReceipt = Assert.Single(original.ProductionReceipts!);
        var physical = Assert.Single(original.Quirks);
        Assert.Equal("manufacturing", physical.OriginKind);
        Assert.Equal(physicalReceipt.ReceiptId, physical.ProducerReceiptId);
        // Simulated atomic commit and JSON round-trip of exact item projection.
        var saved = JsonSerializer.Deserialize<NativeCraftingProduct>(JsonSerializer.Serialize(original))!;
        authority.Context = authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> {
                ["target"] = new("target", item, 1), ["essence"] = new("essence", essence, 1)
            },
            ExistingItems = [new("target", 3, saved)], Inputs = [],
            CommittedOperations = new HashSet<Guid> { physicalRequest.OperationId },
            PriorInputEventUses = physicalPlan.InputEventUses
        };
        var magicalRequest = physicalRequest with { OperationId = Guid.NewGuid(),
            Selection = new("enchanting", magicalRecipe.Reference) };
        var magicalPlan = Run(magicalRequest);
        Assert.Empty(magicalPlan.Products);
        Assert.Equal("essence", Assert.Single(magicalPlan.Resources).HoldingId);
        var change = Assert.Single(magicalPlan.ItemChanges!);
        Assert.Equal(3L, change.ExpectedRevision);
        Assert.Equal(original.ProductId, change.Result.ProductId);
        Assert.True(NativeCraftingProvenance.Valid(change.Result));
        var preserved = change.Result.Quirks.Single(q => q.OriginKind == "manufacturing");
        Assert.Equal(physical.OccurrenceId, preserved.OccurrenceId);
        Assert.Equal(physicalReceipt.ReceiptId, preserved.ProducerReceiptId);
        Assert.Equal(physicalReceipt.OperationId, change.Result.ProductionReceipts!.Single(r => r.ReceiptId == physicalReceipt.ReceiptId).OperationId);
        var magic = change.Result.Quirks.Single(q => q.OriginKind == "enchanting");
        var applicable = Assert.Single(change.Result.ApplicableAllowanceReceiptIds!);
        Assert.Equal(magic.ProducerReceiptId, applicable);
        Assert.Equal(magicalRequest.OperationId, NativeCraftingProvenance.ApplicableAllowance(change.Result, applicable, "enchanting")!.OperationId);
        Assert.Equal(7, change.Result.Properties.Single(p => p.PropertyId == "inherent").Value!.Value.GetInt32());

        authority.Context = authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> {
                ["target"] = new("target", item, 1), ["material"] = new("material", material, 1)
            },
            ExistingItems = [new("target", 4, JsonSerializer.Deserialize<NativeCraftingProduct>(
                JsonSerializer.Serialize(change.Result))!)], Inputs = [],
            CommittedOperations = new HashSet<Guid> { physicalRequest.OperationId, magicalRequest.OperationId },
            PriorInputEventUses = [.. physicalPlan.InputEventUses!, .. magicalPlan.InputEventUses!]
        };
        var reworkRequest = physicalRequest with { OperationId = Guid.NewGuid(),
            Selection = new("manufacturing", reworkRecipe.Reference) };
        var reworked = Run(reworkRequest);
        Assert.Empty(reworked.Products);
        Assert.Equal("material", Assert.Single(reworked.Resources).HoldingId);
        var final = Assert.Single(reworked.ItemChanges!).Result;
        Assert.True(NativeCraftingProvenance.Valid(final));
        Assert.Equal(original.ProductId, final.ProductId);
        Assert.Equal(magic.OccurrenceId, Assert.Single(final.Quirks).OccurrenceId);
        Assert.Equal(magic.ProducerReceiptId, Assert.Single(final.Quirks).ProducerReceiptId);
        Assert.Equal(applicable, Assert.Single(final.ApplicableAllowanceReceiptIds!));
        Assert.Equal(3, final.ProductionReceipts!.Count);
        Assert.Contains(final.ProductionReceipts!, r => r.ReceiptId == physicalReceipt.ReceiptId);
        var newReceipt = final.ProductionReceipts!.Single(r => r.OperationId == reworkRequest.OperationId);
        Assert.Equal("manufacturing", newReceipt.ProcedureId);
        Assert.Empty(newReceipt.GeneratedOccurrenceIds);
        Assert.Null(newReceipt.Potency);
        Assert.Equal(7, final.Properties.Single(p => p.PropertyId == "inherent").Value!.Value.GetInt32());
    }

    [Theory]
    [InlineData("ordinary", true, true)]
    [InlineData("ordinary", false, true)]
    [InlineData("physical", true, true)]
    [InlineData("physical", false, true)]
    [InlineData("physical", true, false)]
    [InlineData("magical", true, true)]
    [InlineData("magical", false, true)]
    [InlineData("magical", true, false)]
    public void ActualManufacturedOrEnchantedComponentRequiresVerifiedConsumptionDisposition(
        string sourceKind, bool authorized, bool authored)
    {
        var component = Ref("component");
        var product = Ref("magic-product");
        var material = Ref("material");
        var essence = Ref("item.crafting-essence.frail");
        var flaw = new NativeCraftingQuirkRule(new(Ref("component-flaw"), [Ref("flaw-effect")]),
            NativeCraftingQuirkKind.Flaw, 1, new HashSet<string> { "physical" });
        var physical = new NativeCraftingRecipe(Ref("component-recipe"), "manufacturing", [],
            new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("material", 1, new(Definitions: [material]))
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("component", component, 1, NativeCraftingProductKind.Final)
                })
            });
        if (sourceKind == "physical")
        {
            var parameters = physical.Parameters.ToDictionary(p => p.Key, p => p.Value);
            parameters["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeCheckDefinition[] {
                new("quality", "manufacturing-check", "crafter", new("competency-check",
                    new Dictionary<string, JsonElement> {
                        ["competency"] = JsonSerializer.SerializeToElement("competency.smithing"),
                        ["dc"] = JsonSerializer.SerializeToElement(20)
                    }))
            });
            physical = physical with { Parameters = parameters };
        }
        var sourceProfile = new NativeEnchantingRecipeProfile(new("component", component, 1, NativeCraftingProductKind.Final),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 1, [essence], null, true, "magical", []);
        var sourceSelection = new NativeEnchantingSelection([new("essence", "source-essence", "essence", 1)], [],
            "intelligence", "casting-context");
        var magicalSource = new NativeCraftingRecipe(Ref("magical-component"), "enchanting", [],
            new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(sourceProfile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(sourceSelection)
            });
        var profile = new NativeEnchantingRecipeProfile(new("product", product, 1, NativeCraftingProductKind.Final),
            [new("component", 1, new(Definitions: [component]))], [], null, 0, 5, [], null, true, "magical", [],
            ConsumeQualityMaterials: authored && sourceKind != "ordinary" ? ["component"] : null);
        var selection = new NativeEnchantingSelection([new("component", "component-use", "component", 1)], [],
            "intelligence", "casting-context");
        var magical = new NativeCraftingRecipe(Ref("component-enchanting"), "enchanting", [],
            new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
            });
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 14, ["intelligence"] = 14 }, []),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(2, false) }, "actor-proof");
        var authority = new Authority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> {
                ["material"] = new("material", material, 1), ["essence"] = new("essence", essence, 1)
            },
            new HashSet<Guid>(), [new("crafter", "actor")]), [physical, magicalSource, magical]);
        var quality = new NativeManufacturingQuirkConfiguration(new("manufacturing-quality", "manufacturing", "physical", 3, 3), [flaw]);
        var framework = new NativeCraftingFramework(_catalog, authority,
            [new NativeManufacturingProcedure(_ => quality), new NativeEnchantingProcedure([flaw])]);
        bool dispositionRequested = false;
        NativeCraftingPlan Run(NativeCraftingRequest request)
        {
            var plan = framework.Resolve(request);
            for (int attempt = 0; attempt < 10 && plan.Status == NativeCraftingPlanStatus.NeedsInput; attempt++)
            {
                Assert.Empty(plan.Products);
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.InputEventUses!);
                foreach (var input in plan.RequiredInputs)
                {
                    var key = input.Key.Split('/').Last();
                    if (key == "enchanting-material-disposition") dispositionRequested = true;
                    var value = key == "manufacturing-materials" ?
                        NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                            new("material", "use", "material", 1) }) :
                        key == "manufacturing-check" ? NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)) :
                        key == "manufacturing-quirk" ? JsonSerializer.SerializeToElement(1) :
                        JsonSerializer.SerializeToElement(key != "enchanting-material-disposition" || authorized);
                    var binding = input.Binding;
                    var n = authority.Context.Inputs?.Count ?? 0;
                    authority.Context = authority.Context with { Inputs = [
                        .. authority.Context.Inputs ?? [],
                        new(input.InvocationId ?? "root", key, "proof-" + n,
                            key == "manufacturing-materials" ? NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent,
                            value, binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                            input.OccurrenceId, request.OperationId.ToString("N") + "-event-" + n, binding?.Context)
                    ] };
                }
                plan = framework.Resolve(request);
            }
            return plan;
        }
        var physicalRequest = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), sourceKind == "magical" ? new("enchanting", magicalSource.Reference) :
                new("manufacturing", physical.Reference));
        var created = Run(physicalRequest);
        Assert.True(created.Status == NativeCraftingPlanStatus.Resolved, created.Outcome);
        var source = Assert.Single(created.Products);
        var receipt = Assert.Single(source.ProductionReceipts!);
        Assert.Equal(physicalRequest.OperationId, receipt.OperationId);
        Assert.Equal(sourceKind == "physical" ? 1 : 0, source.Quirks.Count);
        Assert.Equal(sourceKind == "magical" ? 1 : 0, source.ApplicableAllowanceReceiptIds!.Count);
        authority.Context = authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["component"] = new("component", component, 1) },
            ExistingItems = [new("component", 2, JsonSerializer.Deserialize<NativeCraftingProduct>(
                JsonSerializer.Serialize(source))!)], Inputs = [],
            CommittedOperations = new HashSet<Guid> { physicalRequest.OperationId },
            PriorInputEventUses = created.InputEventUses
        };
        var magicRequest = physicalRequest with { OperationId = Guid.NewGuid(), Selection = new("enchanting", magical.Reference) };
        var result = Run(magicRequest);
        Assert.Equal(authored || sourceKind == "ordinary", dispositionRequested);
        var allowed = authorized && (authored || sourceKind == "ordinary");
        Assert.True(result.Status == (allowed ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved),
            result.Outcome);
        if (!allowed)
        {
            Assert.Empty(result.Products);
            Assert.Empty(result.Resources);
            Assert.Empty(result.InputEventUses!);
            return;
        }
        Assert.Equal("component", Assert.Single(result.Resources).HoldingId);
        var output = Assert.Single(result.Products);
        Assert.Equal(product, output.Definition);
        Assert.Equal(magicRequest.OperationId, Assert.Single(output.ProductionReceipts!).OperationId);
        Assert.DoesNotContain(output.ProductionReceipts!, r => r.ReceiptId == receipt.ReceiptId);
        Assert.DoesNotContain(output.ApplicableAllowanceReceiptIds!, id => id == receipt.ReceiptId);
        Assert.Empty(output.Quirks);
    }

    private sealed class CompositionFixture : INativeCraftingProcedure
    {
        internal NativeCraftingProduct? Source { get; private set; }
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "enchanting", "manufacturing" }, []);
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Immediate;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            var magic = scope.Invoke(new("magic", new("enchanting", Ref("enchanted")),
                new Dictionary<string,string> { ["spellcasting-capability"] = "forging" }));
            if (magic.Status != NativeCraftingPlanStatus.Resolved) return magic;
            Source = Assert.Single(magic.Products);
            var physical = scope.Invoke(new("physical", new("manufacturing", Ref("manufactured"))));
            if (physical.Status != NativeCraftingPlanStatus.Resolved) return physical;
            var product = Assert.Single(physical.Products);
            return new(NativeCraftingPlanStatus.Resolved, "composed-fixture-completed", [], [], [],
                Completion: NativeCraftingCompletionKind.Invocation,
                IntermediateTransfers: [new("publish", "physical", product.ProductId, 1, "award")]);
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
