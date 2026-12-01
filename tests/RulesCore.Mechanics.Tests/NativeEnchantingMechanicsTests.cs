using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEnchantingMechanicsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "enchanting-fixture-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;

    public NativeEnchantingMechanicsTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "items.json"),
            """
            [
            {"id":"item.crafting-essence.frail","name":"Frail","kind":"item","inventoryCategory":"essence","essenceGrade":"frail"},
            {"id":"item.crafting-essence.robust","name":"Robust","kind":"item","inventoryCategory":"essence","essenceGrade":"robust"},
            {"id":"item.crafting-essence.potent","name":"Potent","kind":"item","inventoryCategory":"essence","essenceGrade":"potent"},
            {"id":"item.crafting-essence.mythic","name":"Mythic","kind":"item","inventoryCategory":"essence","essenceGrade":"mythic"},
            {"id":"item.crafting-essence.deific","name":"Deific","kind":"item","inventoryCategory":"essence","essenceGrade":"deific"},
            {"id":"item.fake","name":"Frail","kind":"item","inventoryCategory":"essence","essenceGrade":"frail"}
            ]
            """);
        File.WriteAllText(Path.Combine(folder, "native", "skills.json"),
            """{"id":"skill.demo","name":"Demo","kind":"skill","defaultAbility":"wisdom"}""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
    }

    [Theory]
    [InlineData("frail", 1, 1)]
    [InlineData("robust", 2, 2)]
    [InlineData("potent", 3, 3)]
    [InlineData("mythic", 4, 3)]
    [InlineData("deific", 5, 3)]
    public void ProvisionalAllowanceIsIndependentOfItemRarity(string grade, int rank, int allowance)
    {
        var reference = Ref("item.crafting-essence." + grade);
        Assert.Equal((int?)rank, NativeEnchantingEssence.NativePotency(_catalog, reference));
        var result = NativeCraftingPotency.Evaluate(new(reference, "holding", rank), rank,
            NativeEnchantingEssence.ProvisionalAllowance);
        Assert.NotNull(result);
        Assert.True(result.Eligible);
        Assert.Equal(allowance, result.TotalBoonAllowance);
        Assert.False(NativeCraftingPotency.Evaluate(new(reference, "holding", rank), rank + 1,
            NativeEnchantingEssence.ProvisionalAllowance)!.Eligible);
    }

    [Fact]
    public void EssenceIdentityDoesNotMatchByNameAndNoneAllowsNoBoons()
    {
        Assert.Null(NativeEnchantingEssence.NativePotency(_catalog, Ref("item.fake")));
        Assert.Null(NativeEnchantingEssence.NativePotency(_catalog, Ref("item.crafting-essence.missing")));
        Assert.Equal(0, NativeCraftingPotency.Evaluate(null, 0,
            NativeEnchantingEssence.ProvisionalAllowance)!.TotalBoonAllowance);
    }

    [Theory]
    [InlineData("intelligence", NativeRollMode.Normal, 10, null, 15)]
    [InlineData("strength", NativeRollMode.Advantage, 10, 15, 19)]
    [InlineData("intelligence", NativeRollMode.Disadvantage, 10, 15, 15)]
    [InlineData("intelligence", NativeRollMode.Normal, 0, null, null)]
    [InlineData("invalid", NativeRollMode.Normal, 10, null, null)]
    public void CheckSubstitutesAbilityAndRetainsSkillModifiers(string ability, NativeRollMode mode,
        int first, int? second, int? expected)
    {
        var skills = new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) };
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 12, ["dexterity"] = 10,
                ["constitution"] = 10, ["intelligence"] = 14, ["wisdom"] = 8, ["charisma"] = 10 },
            [], Skills: skills);
        var participant = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "verified-actor");
        Assert.Equal(expected, NativeEnchantingChecks.Total(_catalog, participant, "skill.demo",
            ability, mode, first, second, authorizedAdditionalModifier: 1));
        Assert.Null(skills["skill.demo"].Ability);
    }

    [Theory]
    [InlineData(false, false, NativeCraftingPlanStatus.Ineligible, null)]
    [InlineData(true, false, NativeCraftingPlanStatus.Resolved, null)]
    [InlineData(true, true, NativeCraftingPlanStatus.Resolved, null)]
    [InlineData(true, false, NativeCraftingPlanStatus.Resolved, "pass")]
    [InlineData(true, true, NativeCraftingPlanStatus.Resolved, "pass")]
    [InlineData(true, false, NativeCraftingPlanStatus.Ineligible, "fail")]
    [InlineData(true, true, NativeCraftingPlanStatus.Unresolved, "replay")]
    public void NativeHandlerRequiresVerifiedCapabilityAndExecutesThroughFoundation(bool qualified, bool checkless,
        NativeCraftingPlanStatus expected, string? extraChecks)
    {
        var reference = Ref("enchanting-recipe");
        var profile = new NativeEnchantingRecipeProfile(
            new("product", Ref("magic-product"), 1, NativeCraftingProductKind.Final),
            [], [], null, 0, 5, [], checkless ? null : new("skill.demo", 15, ["intelligence"]),
            checkless, "pool", [], FinalPassChecks: extraChecks is null ? null : [
                new("prepare", new("skill.demo", 10, ["intelligence"])),
                new("stabilize", new("skill.demo", 10, ["intelligence"]))
            ]);
        var selection = new NativeEnchantingSelection([], [], "intelligence", "verified-casting-context");
        var recipe = new NativeCraftingRecipe(reference, "enchanting", [],
            new Dictionary<string, System.Text.Json.JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
            });
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["intelligence"] = 14 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) });
        var participant = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", reference));
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = participant },
            new Dictionary<string, NativeCraftingHolding>(), new HashSet<Guid>(), [new("crafter", "actor")]), recipe);
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([])]);
        var plan = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
        for (var i = 0; i < 8 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var value = input.Kind == "check"
                    ? NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal,
                        extraChecks == "fail" && input.OccurrenceId == "final-pass-stabilize" ? 1 : 11))
                    : System.Text.Json.JsonSerializer.SerializeToElement(
                        binding?.Context?.RequirementId != "spellcasting-capability" || qualified);
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", input.Key.Split('/').Last(),
                        "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                        binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, extraChecks == "replay" && input.Kind == "check" ? "replayed-check" : "event-" + n,
                        binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == expected, plan.Outcome);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            var receipt = Assert.Single(Assert.Single(plan.Products).ProductionReceipts!);
            Assert.Equal(reference, receipt.Recipe);
            Assert.Equal(request.OperationId, receipt.OperationId);
            Assert.Equal(0, receipt.EffectiveBoonAllowance);
        }
        else
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
        }
    }

    [Theory]
    [InlineData("scroll", NativeCraftingPlanStatus.Resolved)]
    [InlineData("add", NativeCraftingPlanStatus.Resolved)]
    [InlineData("add-invalidates-quirk", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("deny", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("stale", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("rework-no-history", NativeCraftingPlanStatus.Unresolved)]
    public void CreatorPropertiesAndTargetAuthorization(string scenario, NativeCraftingPlanStatus expected)
    {
        var reference = Ref("scroll-recipe");
        var item = Ref("spell-scroll");
        var spell = Ref("spell-example");
        var dc = Ref("spell-save-dc");
        var attack = Ref("spell-attack-modifier");
        var isTarget = scenario != "scroll";
        var profile = new NativeEnchantingRecipeProfile(
            new("scroll", item, 1, NativeCraftingProductKind.Final, [
                new("dc", dc, new("creator-spell-save-dc")),
                new("attack", attack, new("creator-spell-attack-modifier"))
            ]), [], [], null, 0, 5, [], null, true, "pool", [],
            Transformation: isTarget ? new(scenario == "rework-no-history" ?
                NativeCraftingQuirkTransformation.Replace : NativeCraftingQuirkTransformation.AuthorizedAddition, item) : null,
            CreatorSpell: spell);
        var selection = new NativeEnchantingSelection([], [], "intelligence", "verified-casting-context",
            isTarget ? new("target", scenario == "stale" ? 2 : 3, []) : null);
        var recipe = new NativeCraftingRecipe(reference, "enchanting", [],
            new Dictionary<string, System.Text.Json.JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
            });
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint, new Dictionary<string, int>(), []);
        var actor = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", reference));
        var inherent = new NativeCraftingProperty("inherent", Ref("paper"), "material-source");
        var manufactured = new NativeCraftingQuirkRule(new(Ref("manufactured"), [Ref("manufactured-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "manufacturing" },
            ForbiddenProperties: scenario == "add-invalidates-quirk" ? new HashSet<NativeCraftingReference> { dc } : null);
        var inheritedQuirk = new NativeCraftingQuirkOccurrence("m", manufactured.Definition.Reference,
            "manufacturing", "original", [new("m-effect", Ref("manufactured-effect"), "m")]);
        var existing = new NativeCraftingProduct("existing-scroll", item, 1, NativeCraftingProductKind.Final,
            scenario == "duplicate" ? [inherent, new("old-dc", dc, "old-creator")] : [inherent], [inheritedQuirk]);
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["target"] = new("target", item, 1) },
            new HashSet<Guid>(), [new("crafter", "actor")],
            ExistingItems: isTarget ? [new("target", 3, existing)] : []), recipe);
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([manufactured])]);
        var plan = framework.Resolve(request);
        for (var i = 0; i < 8 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.ItemChanges ?? []);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var value = input.Kind switch {
                    "creator-spell-values" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingCreatorSpellValues(16, 7)),
                    "verified-item-quirk-allowance" => System.Text.Json.JsonSerializer.SerializeToElement<object?>(null),
                    _ => System.Text.Json.JsonSerializer.SerializeToElement(input.Key.Split('/').Last() != "enchanting-target" || scenario != "deny")
                };
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", input.Key.Split('/').Last(),
                        "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                        binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, "event-" + n, binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == expected, plan.Outcome);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.ItemChanges ?? []);
            return;
        }
        var result = isTarget ? Assert.Single(plan.ItemChanges!).Result : Assert.Single(plan.Products);
        Assert.Equal(16, result.Properties.Single(p => p.Definition == dc).Value!.Value.GetInt32());
        Assert.Equal(7, result.Properties.Single(p => p.Definition == attack).Value!.Value.GetInt32());
        Assert.Equal(reference, Assert.Single(result.ProductionReceipts!).Recipe);
        if (isTarget)
        {
            Assert.Empty(plan.Products);
            Assert.Equal(existing.ProductId, result.ProductId);
            Assert.Contains(inherent, result.Properties);
            Assert.Contains(inheritedQuirk, result.Quirks);
            Assert.Equal(3L, Assert.Single(plan.ItemChanges!).ExpectedRevision);
            Assert.Equal(existing, Assert.Single(authority.Context.ExistingItems!).Product);
        }
    }

    [Theory]
    [InlineData("quirks")]
    [InlineData("fresh-same-potency")]
    [InlineData("fresh-different-potency")]
    [InlineData("replace-property")]
    [InlineData("replace-checked")]
    [InlineData("replace-wrong-id")]
    [InlineData("replace-denied")]
    [InlineData("catastrophe")]
    [InlineData("catastrophe-denied")]
    public void ActualHandlerReworksZeroQuirkProductUsingOriginalAllowanceWithoutFreshEssence(string scenario)
    {
        bool replaceProperty = scenario.StartsWith("replace-", StringComparison.Ordinal);
        bool catastrophic = scenario.StartsWith("catastrophe", StringComparison.Ordinal);
        bool freshEssence = scenario.StartsWith("fresh-", StringComparison.Ordinal);
        var freshDefinition = Ref(scenario == "fresh-different-potency" ?
            "item.crafting-essence.potent" : "item.crafting-essence.robust");
        var dc = Ref("captured-dc");
        var newDc = scenario == "replace-checked" ? Ref("new-captured-dc") : dc;
        var item = Ref("enchanted-product");
        var essence = Ref("item.crafting-essence.robust");
        var rule = new NativeCraftingQuirkRule(new(Ref("boon"), [Ref("boon-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "pool" }, Repeatable: true,
            RequiredProperties: scenario == "replace-checked" ? new HashSet<NativeCraftingReference> { newDc } : null);
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint, new Dictionary<string, int> { ["intelligence"] = 14 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) });
        var participant = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var context = new NativeCraftingVerifiedContext(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = participant },
            new Dictionary<string, NativeCraftingHolding> { ["essence"] = new("essence", essence, 1) },
            new HashSet<Guid>(), [new("crafter", "actor")]);
        var product = new NativeCraftingRecipeProductDefinition("product", item, 1, NativeCraftingProductKind.Final,
            replaceProperty ? [new("old-dc", dc, new("creator-spell-save-dc"))] : null);
        var profile = new NativeEnchantingRecipeProfile(product,
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 2, 5, [essence],
            null, true, "pool", [rule.Definition.Reference], CreatorSpell: replaceProperty ? Ref("spell") : null);
        var selection = new NativeEnchantingSelection([new("essence", "consume", "essence", 1)], [],
            "intelligence", "verified-context");
        NativeCraftingRecipe Recipe(string id, NativeEnchantingRecipeProfile p, NativeEnchantingSelection selected) =>
            new(Ref(id), "enchanting", [], new Dictionary<string, System.Text.Json.JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(p),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selected)
            });
        NativeCraftingPlan Run(HandlerAuthority authority, NativeCraftingRequest request)
        {
            var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([rule])]);
            var plan = framework.Resolve(request);
            for (var i = 0; i < 10 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
            {
                Assert.Empty(plan.Products);
                Assert.Empty(plan.ItemChanges ?? []);
                Assert.Empty(plan.Resources);
                foreach (var input in plan.RequiredInputs)
                {
                    var binding = input.Binding;
                    Assert.NotEqual("verified-item-quirk-allowance", input.Kind);
                    var key = input.Key.Split('/').Last();
                    var value = input.Kind switch {
                        "check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal, 20)),
                        "creator-spell-values" => NativeCraftingRecipeDefinitionCodec.Encode(
                            new NativeEnchantingCreatorSpellValues(request.Selection.Definition!.DefinitionId == "create" ? 12 : 16, 7)),
                        _ => key == "quirk-roll" ? System.Text.Json.JsonSerializer.SerializeToElement(1) :
                            System.Text.Json.JsonSerializer.SerializeToElement(key != "enchanting-target" || scenario != "replace-denied")
                    };
                    var n = authority.Context.Inputs?.Count ?? 0;
                    authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                        .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", input.Key.Split('/').Last(),
                            "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                            binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                            input.OccurrenceId, request.OperationId.ToString("N") + "-event-" + n, binding?.Context)).ToArray() };
                }
                plan = framework.Resolve(request);
            }
            return plan;
        }
        var creationRecipe = Recipe("create", profile, selection);
        var createRequest = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", creationRecipe.Reference));
        var creation = Run(new(context, creationRecipe), createRequest);
        Assert.True(creation.Status == NativeCraftingPlanStatus.Resolved, creation.Outcome);
        var created = Assert.Single(creation.Products);
        Assert.Empty(created.Quirks);
        Assert.Single(creation.Resources);
        var original = Assert.Single(created.ProductionReceipts!);
        Assert.Equal(2, original.EffectiveBoonAllowance);
        var restored = System.Text.Json.JsonSerializer.Deserialize<NativeCraftingProduct>(
            System.Text.Json.JsonSerializer.Serialize(created))!;
        var material = new NativeCraftingProperty("inherent", Ref("inherent"), "material-origin");
        restored = restored with { Properties = [.. restored.Properties, material] };
        var reworkRecipe = Recipe("rework", profile with {
            Product = replaceProperty ? product with {
                Properties = [new("new-dc", newDc, new("creator-spell-save-dc"))]
            } : product,
            Materials = freshEssence ? [new("essence", 1, new(Definitions: [freshDefinition]))] : [],
            EssenceRequirementId = freshEssence ? "essence" : null, MinimumPotency = 0,
            Essences = freshEssence ? [freshDefinition] : [],
            Check = replaceProperty && scenario != "replace-checked" ? null : new("skill.demo", catastrophic ? 40 : 11, ["intelligence"]),
            Checkless = replaceProperty && scenario != "replace-checked",
            CatastrophicConsumesInputs = catastrophic,
            Transformation = new(NativeCraftingQuirkTransformation.Replace, item,
                replaceProperty ? [dc] : null, CatastrophicDestroysTarget: scenario == "catastrophe")
        }, selection with { Materials = freshEssence ? [new("essence", "fresh-use", "fresh", 1)] : [],
            Target = new("target", 3, [], original.ReceiptId,
            replaceProperty ? [scenario == "replace-wrong-id" ? "inherent" : "old-dc"] : null) });
        var reworkAuthority = new HandlerAuthority(context with {
            Holdings = freshEssence ?
                new Dictionary<string, NativeCraftingHolding> {
                    ["target"] = new("target", item, 1), ["fresh"] = new("fresh", freshDefinition, 1)
                } : new Dictionary<string, NativeCraftingHolding> { ["target"] = new("target", item, 1) },
            ExistingItems = [new("target", 3, restored)],
            CommittedOperations = new HashSet<Guid> { createRequest.OperationId }
        }, reworkRecipe);
        var request = createRequest with { OperationId = Guid.NewGuid(), Selection = new("enchanting", reworkRecipe.Reference) };
        var reworked = Run(reworkAuthority, request);
        var expected = scenario switch {
            "replace-denied" => NativeCraftingPlanStatus.Ineligible,
            "replace-wrong-id" or "catastrophe-denied" or "fresh-different-potency" => NativeCraftingPlanStatus.Unresolved,
            _ => NativeCraftingPlanStatus.Resolved
        };
        Assert.True(reworked.Status == expected, reworked.Outcome);
        Assert.Empty(reworked.Products);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(reworked.Resources);
            Assert.Empty(reworked.ItemChanges ?? []);
            Assert.Empty(reworked.ConsumedInputs ?? []);
            return;
        }
        if (catastrophic)
        {
            Assert.Equal("catastrophic", reworked.Outcome);
            Assert.Empty(reworked.ItemChanges ?? []);
            var use = Assert.Single(reworked.Resources);
            Assert.Equal("target", use.HoldingId);
            Assert.Equal(1L, use.ConsumedQuantity);
            return;
        }
        if (freshEssence)
        {
            var freshUse = Assert.Single(reworked.Resources);
            Assert.Equal("fresh", freshUse.HoldingId);
            Assert.Equal(1L, freshUse.ConsumedQuantity);
        }
        else Assert.Empty(reworked.Resources);
        var result = Assert.Single(reworked.ItemChanges!).Result;
        Assert.Contains(material, result.Properties);
        if (replaceProperty)
        {
            Assert.Equal(scenario == "replace-checked" ? 2 : 0, result.Quirks.Count);
            Assert.DoesNotContain(result.Properties, p => p.PropertyId == "old-dc");
            Assert.Equal(16, result.Properties.Single(p => p.PropertyId == "new-dc").Value!.Value.GetInt32());
        }
        else Assert.Equal(2, result.Quirks.Count);
        Assert.All(result.Quirks, q => Assert.Equal(original.ReceiptId, NativeCraftingProvenance.OriginalAllowanceFor(result, q)));
        Assert.Equal(original.ReceiptId, Assert.Single(result.ApplicableAllowanceReceiptIds!));
        Assert.Equal(2, result.ProductionReceipts!.Count);
        var reworkReceipt = Assert.Single(result.ProductionReceipts.Where(r => r.OperationId == request.OperationId));
        Assert.Equal(original.ReceiptId, reworkReceipt.OriginalAllowanceReceiptId);
        Assert.Equal(original.Potency, reworkReceipt.Potency);
        Assert.Equal(original.EffectiveBoonAllowance, reworkReceipt.EffectiveBoonAllowance);
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("restart")]
    [InlineData("abandon")]
    public void PersistentEnchantingCreditsVerifiedIntervalsAndRecurringSpellsExactlyOnce(string scenario)
    {
        var restarting = scenario == "restart";
        var abandoning = scenario == "abandon";
        var recipeRef = Ref("persistent-enchanting");
        var spell = Ref("spell.ritual");
        var stage = new NativeEnchantingStage("ritual", [], new(4, 4),
            [new("ritual-slot", "crafter", "spell-slot.1", 1, Spell: spell)],
            new("skill.demo", 10, ["intelligence"]), RequireContinuousAttendance: true,
            PeriodMaterials: [new("fuel", 1, new(Definitions: [Ref("fuel")]))],
            CompletionMaterials: [new("seal", 1, new(Definitions: [Ref("seal")]))],
            FailedCheckDisposition: restarting ? NativeEnchantingFailedCheckDisposition.ConsumePeriodCostsAndRestartStage :
                NativeEnchantingFailedCheckDisposition.RejectWithoutConsequences);
        var profile = new NativeEnchantingRecipeProfile(
            new("product", Ref("enchanted-item"), 1, NativeCraftingProductKind.Final),
            [], [], null, 0, 5, [], null, true, "pool", [], Stages: [stage], AllowAbandonment: abandoning);
        var selection = new NativeEnchantingSelection([], [], "intelligence", "casting-context");
        var recipe = new NativeCraftingRecipe(recipeRef, "enchanting", [
            new("prepared", new("verified-capability", "spell-prepared", "crafter"),
                Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: "ritual"),
            new("ritual-complete", new("verified-capability", "ritual-complete", "crafter"),
                Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "ritual"),
            new("release", new("verified-capability", "release", "crafter"),
                Phase: NativeCraftingRequirementPhase.Completion)
        ], new Dictionary<string, System.Text.Json.JsonElement> {
            ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
        });
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["intelligence"] = 14 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) });
        var participant = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = participant },
            new Dictionary<string, NativeCraftingHolding> {
                ["fuel"] = new("fuel", Ref("fuel"), restarting ? 4 : 2), ["seal"] = new("seal", Ref("seal"), 1)
            }, new HashSet<Guid>(), [new("crafter", "actor")],
            ActivityId: "enchanting-activity",
            ResourcePools: [new("actor", new("spell-slot.1", restarting ? 5 : 3, restarting ? 5 : 3, "long-rest", 1), "slots")]), recipe);
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([])]);
        NativeCraftingPlan Run(string period, long start, long end, string spellEvent, bool finish = false,
            bool deny = false, bool failCheck = false, bool omitSeal = false, bool earlySeal = false,
            bool abandon = false, bool confirm = true)
        {
            var materials = new List<NativeCraftingMaterialAllocation>();
            if (!finish)
            {
                materials.Add(new("fuel", "fuel-" + period, "fuel", 1));
                if (((start == 2 && end == 4 || restarting && start == 6 && end == 8) && !omitSeal) || earlySeal)
                    materials.Add(new("seal", "seal-" + period, "seal", 1));
            }
            var op = new NativeEnchantingWorkOperation(period, finish ? null : "ritual", start, end,
                finish ? [] : [new("ritual-slot", "slot-" + period, "actor", 1, spellEvent)], materials, Abandon: abandon);
            var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
                Guid.NewGuid(), new("enchanting", recipeRef), "enchanting-activity", authority.Context.Activity?.Revision);
            authority.Context = authority.Context with {
                Inputs = [], Configuration = new Dictionary<string, System.Text.Json.JsonElement> {
                    ["work"] = NativeCraftingRecipeDefinitionCodec.Encode(op)
                },
                SpellExpenditures = finish ? [] :
                    [new(spellEvent, "actor", "spell-slot.1", 1, spell, "proof-" + spellEvent)]
            };
            var plan = framework.Resolve(request);
            for (var i = 0; i < 12 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
            {
                Assert.Empty(plan.Products);
                Assert.Empty(plan.PoolChanges ?? []);
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.ConsumedInputs ?? []);
                Assert.Null(plan.NextActivity);
                foreach (var input in plan.RequiredInputs)
                {
                    var binding = input.Binding;
                    var key = input.Key.Split('/').Last();
                    var value = key switch {
                        "enchanting-attendance" => NativeCraftingRecipeDefinitionCodec.Encode(
                            new NativeCraftingRecipeAttendanceEvidence([new(start, end, true)])),
                        "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(
                            new NativeEnchantingRoll(NativeRollMode.Normal, failCheck ? 1 : 12)),
                        "enchanting-abandonment" => System.Text.Json.JsonSerializer.SerializeToElement(confirm),
                        _ => System.Text.Json.JsonSerializer.SerializeToElement(
                            !deny || binding?.Context?.RequirementId != "prepared")
                    };
                    var n = authority.Context.Inputs?.Count ?? 0;
                    authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                        .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", key,
                            "proof-" + n, key == "enchanting-abandonment" ? NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent, value,
                            binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                            input.OccurrenceId, request.OperationId.ToString("N") + "-event-" + n,
                            binding?.Context)).ToArray() };
                }
                plan = framework.Resolve(request);
            }
            return plan;
        }
        void Commit(NativeCraftingPlan plan)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            var pools = authority.Context.ResourcePools!.Select(pool => {
                var change = (plan.PoolChanges ?? []).SingleOrDefault(p => p.Spend.ResourceId == pool.Resource.Id);
                return change is null ? pool : pool with { Resource = pool.Resource with { Current = change.Change.Current } };
            }).ToArray();
            var holdings = authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
            foreach (var use in plan.Resources)
                holdings[use.HoldingId] = holdings[use.HoldingId] with {
                    AvailableQuantity = holdings[use.HoldingId].AvailableQuantity - use.ConsumedQuantity
                };
            authority.Context = authority.Context with {
                Activity = plan.NextActivity, ResourcePools = pools, Holdings = holdings,
                CommittedOperations = authority.Context.CommittedOperations.Append(plan.Request.OperationId).ToHashSet(),
                PriorInputEventUses = (authority.Context.PriorInputEventUses ?? []).Concat(plan.InputEventUses ?? []).ToArray()
            };
        }

        var earlySeal = Run("early-seal", 0, 2, "cast-early-seal", earlySeal: true);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, earlySeal.Status);
        Assert.Empty(earlySeal.Resources);
        Assert.Empty(earlySeal.PoolChanges ?? []);
        var first = Run("one", 0, 2, "cast-one");
        Assert.True(first.Status == NativeCraftingPlanStatus.Resolved, first.Outcome);
        Assert.Empty(first.Products);
        Assert.Equal(restarting ? 4 : 2, Assert.Single(first.PoolChanges!).Change.Current);
        Assert.Equal("fuel", Assert.Single(first.Resources).HoldingId);
        Assert.Equal(NativeCraftingCompletionKind.Operation, Assert.Single(first.Invocations).Completion);
        Commit(first);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(first.Request).Status);

        if (abandoning)
        {
            var unconfirmed = Run("unconfirmed", 0, 0, "", finish: true, abandon: true, confirm: false);
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, unconfirmed.Status);
            Assert.Null(unconfirmed.NextActivity);
            var abandoned = Run("abandon", 0, 0, "", finish: true, abandon: true);
            Assert.True(abandoned.Status == NativeCraftingPlanStatus.Resolved, abandoned.Outcome);
            Assert.Equal("abandoned", abandoned.NextActivity!.Lifecycle);
            Assert.Empty(abandoned.Products);
            Assert.Empty(abandoned.Resources);
            Assert.Empty(abandoned.PoolChanges ?? []);
            Commit(abandoned);
            Assert.Equal(1L, authority.Context.Holdings["fuel"].AvailableQuantity);
            Assert.Equal(1L, authority.Context.Holdings["seal"].AvailableQuantity);
            var later = Run("later", 2, 4, "cast-later");
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, later.Status);
            return;
        }
        if (restarting)
        {
            var failedCompletion = Run("failed-completion", 2, 4, "cast-failed-completion", failCheck: true);
            Assert.True(failedCompletion.Status == NativeCraftingPlanStatus.Resolved, failedCompletion.Outcome);
            Assert.Equal("enchanting-stage-restarted", failedCompletion.Outcome);
            Assert.Equal(NativeCraftingCompletionKind.Operation, Assert.Single(failedCompletion.Invocations).Completion);
            Assert.Equal("fuel", Assert.Single(failedCompletion.Resources).HoldingId);
            Assert.Equal(3, Assert.Single(failedCompletion.PoolChanges!).Change.Current);
            Assert.DoesNotContain(failedCompletion.RequirementOutcomes!, r => r.RequirementId == "ritual-complete");
            Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingProgress>(
                failedCompletion.NextActivity!.Progress, out var reset));
            Assert.Empty(reset!.Work);
            Assert.Empty(reset.Completed);
            Assert.Equal(4L, reset.Cursor);
            Commit(failedCompletion);
            Assert.Equal(1L, authority.Context.Holdings["seal"].AvailableQuantity);
            var premature = Run("premature", 0, 0, "", finish: true);
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, premature.Status);
            var retry1 = Run("retry1", 4, 6, "cast-retry1");
            Commit(retry1);
            Assert.Equal(NativeCraftingCompletionKind.Operation, Assert.Single(retry1.Invocations).Completion);
            var retry2 = Run("retry2", 6, 8, "cast-retry2");
            Commit(retry2);
            Assert.Equal(NativeCraftingCompletionKind.Stage, Assert.Single(retry2.Invocations).Completion);
            Assert.Equal(new[] { "fuel", "seal" }, retry2.Resources.Select(r => r.HoldingId).Order().ToArray());
            var recovered = Run("recovered", 0, 0, "", finish: true);
            Assert.True(recovered.Status == NativeCraftingPlanStatus.Resolved, recovered.Outcome);
            Assert.Single(recovered.Products);
            return;
        }

        var early = Run("early", 0, 0, "", finish: true);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, early.Status);
        var overlap = Run("overlap", 1, 3, "cast-overlap");
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, overlap.Status);
        var gap = Run("gap", 3, 5, "cast-gap");
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, gap.Status);
        var denied = Run("denied", 2, 4, "cast-denied", deny: true);
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, denied.Status);
        var failed = Run("failed", 2, 4, "cast-failed", failCheck: true);
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, failed.Status);
        var replay = Run("replay", 2, 4, "cast-one");
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, replay.Status);
        var missingSeal = Run("missing-seal", 2, 4, "cast-missing-seal", omitSeal: true);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, missingSeal.Status);
        foreach (var rejected in new[] { early, overlap, gap, denied, failed, replay, missingSeal })
        {
            Assert.Empty(rejected.Products);
            Assert.Empty(rejected.Resources);
            Assert.Empty(rejected.PoolChanges ?? []);
            Assert.Empty(rejected.ConsumedInputs ?? []);
            Assert.Null(rejected.NextActivity);
        }
        var second = Run("two", 2, 4, "cast-two");
        Assert.True(second.Status == NativeCraftingPlanStatus.Resolved, second.Outcome);
        Assert.Equal(1, Assert.Single(second.PoolChanges!).Change.Current);
        Assert.Equal(new[] { "fuel", "seal" }, second.Resources.Select(r => r.HoldingId).Order().ToArray());
        Assert.Equal(NativeCraftingCompletionKind.Stage, Assert.Single(second.Invocations).Completion);
        Assert.Contains(second.RequirementOutcomes!, r => r.RequirementId == "ritual-complete" && r.Satisfied == true);
        Assert.Empty(second.Products);
        Commit(second);
        Assert.All(authority.Context.Holdings.Values, h => Assert.Equal(0L, h.AvailableQuantity));
        var finish = Run("finish", 0, 0, "", finish: true);
        Assert.True(finish.Status == NativeCraftingPlanStatus.Resolved, finish.Outcome);
        Assert.Equal("closed", finish.NextActivity!.Lifecycle);
        Assert.Single(finish.Products);
        Assert.Empty(finish.PoolChanges ?? []);
        Assert.Contains(finish.RequirementOutcomes!, r => r.RequirementId == "release" && r.Satisfied == true);
        Assert.Equal(NativeCraftingCompletionKind.Activity, Assert.Single(finish.Invocations).Completion);
        Commit(finish);
        var repeated = Run("finish-again", 0, 0, "", finish: true);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, repeated.Status);
        Assert.Empty(repeated.Products);
    }

    [Theory]
    [InlineData("forging", true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("forging", false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData("manufacturing", true, NativeCraftingPlanStatus.Unresolved)]
    public void ActualEnchantingChildUsesOnlyAuthorizedForgingSubstitutionAndStagesChange(
        string parentId, bool substitute, NativeCraftingPlanStatus expected)
    {
        var recipeRef = Ref("enchantment");
        var parentRef = Ref("parent");
        var item = Ref("item");
        var profile = new NativeEnchantingRecipeProfile(
            new("product", item, 1, NativeCraftingProductKind.Final),
            [], [], null, 0, 5, [], new("skill.demo", 12, ["strength"]), false, "pool", [],
            Transformation: new(NativeCraftingQuirkTransformation.AuthorizedAddition, item));
        var selection = new NativeEnchantingSelection([], [], "strength", "forge-tool-context", new("target", 3, []));
        var recipe = new NativeCraftingRecipe(recipeRef, "enchanting", [],
            new Dictionary<string, System.Text.Json.JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
            });
        var parentRecipe = new NativeCraftingRecipe(parentRef, parentId, [], new Dictionary<string, System.Text.Json.JsonElement>());
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 14, ["wisdom"] = 6 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) });
        var actor = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var target = new NativeCraftingProduct("target-item", item, 1, NativeCraftingProductKind.Final,
            [new("material", Ref("material"), "manufacturing")], []);
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["target"] = new("target", item, 1) },
            new HashSet<Guid>(), [new("crafter", "actor")],
            ActivityId: "parent-activity", ExistingItems: [new("target", 3, target)]), recipe) { Parent = parentRecipe };
        var parent = new ParentFixture(parentId, recipeRef, substitute);
        var framework = new NativeCraftingFramework(_catalog, authority, [parent, new NativeEnchantingProcedure([])]);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new(parentId, parentRef), "parent-activity");
        var plan = framework.Resolve(request);
        for (var i = 0; i < 10 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.ItemChanges ?? []);
            Assert.Empty(plan.Products);
            Assert.Null(plan.NextActivity);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var key = input.Key.Split('/').Last();
                var value = input.Kind switch {
                    "check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal, 8)),
                    "verified-item-quirk-allowance" => System.Text.Json.JsonSerializer.SerializeToElement<object?>(null),
                    _ => System.Text.Json.JsonSerializer.SerializeToElement(
                        binding?.Context?.RequirementId != "spellcasting-capability" ||
                        binding?.Context?.MechanicalContext?.GetProperty("MechanicKey").GetString() == "forging-capability")
                };
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "child", key,
                        "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                        binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, "event-" + n, binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == expected, plan.Outcome);
        Assert.Empty(plan.ItemChanges ?? []);
        Assert.Empty(plan.Products);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Null(plan.NextActivity);
            Assert.Empty(plan.ConsumedInputs ?? []);
            return;
        }
        var staged = Assert.Single(plan.NextActivity!.StagedItemChanges!);
        Assert.Equal("child", staged.InvocationId);
        Assert.Equal(target.ProductId, staged.Change.Result.ProductId);
        Assert.Equal(target.Properties, staged.Change.Result.Properties);
        Assert.Empty(staged.Change.Result.Quirks);
        Assert.Equal(request.OperationId, Assert.Single(staged.Change.Result.ProductionReceipts!).OperationId);
        Assert.Equal("forging", plan.Invocations.Single(i => i.InvocationId == "child").Substitutions["spellcasting-capability"]);
        authority.Context = authority.Context with {
            Activity = plan.NextActivity, Inputs = [],
            CommittedOperations = new HashSet<Guid> { request.OperationId },
            PriorInputEventUses = plan.InputEventUses
        };
        var release = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        Assert.True(release.Status == NativeCraftingPlanStatus.Resolved, release.Outcome);
        Assert.Equal(staged.Change, Assert.Single(release.ItemChanges!));
        Assert.Equal("closed", release.NextActivity!.Lifecycle);
        Assert.Empty(release.NextActivity.StagedItemChanges!);
    }

    // This is a synthetic composing parent, not an implementation of Forging.
    private sealed class ParentFixture(string id, NativeCraftingReference recipe, bool substitute) : INativeCraftingProcedure
    {
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new(id, NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "enchanting" },
            [new(null, "working"), new("working", "closed")],
            CompletionLifecycleStates: new HashSet<string> { "closed" });
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Persistent;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            if (scope.Context.Activity is null)
            {
                var result = scope.Invoke(new("child", new("enchanting", recipe),
                    substitute ? new Dictionary<string, string> { ["spellcasting-capability"] = "forging" } : null));
                if (result.Status != NativeCraftingPlanStatus.Resolved) return result;
                return new(NativeCraftingPlanStatus.Resolved, "working", [], [], [],
                    ActivityUpdate: new("working", 1, System.Text.Json.JsonSerializer.SerializeToElement(new { })),
                    Completion: NativeCraftingCompletionKind.Operation);
            }
            return new(NativeCraftingPlanStatus.Resolved, "closed", [], [], [],
                ActivityUpdate: new("closed", 1, System.Text.Json.JsonSerializer.SerializeToElement(new { })),
                ReleaseItemChangeIds: scope.StagedItemChanges.Select(s => s.Change.ChangeId).ToArray(),
                Completion: NativeCraftingCompletionKind.Activity);
        }
    }

    [Fact]
    public void PersistentEnchantingChildResumesFromVerifiedParentProgressAndPublishesOnlyAtRoot()
    {
        var childRef = Ref("child-recipe");
        var parentRef = Ref("parent-recipe");
        var profile = new NativeEnchantingRecipeProfile(
            new("product", Ref("enchanted-product"), 1, NativeCraftingProductKind.Intermediate),
            [], [], null, 0, 5, [], null, true, "pool", [],
            Stages: [new("ritual", [], new(4, 4), [])]);
        var selection = new NativeEnchantingSelection([], [], "strength", "tool-context");
        var recipe = new NativeCraftingRecipe(childRef, "enchanting", [
            new("finish", new("verified-capability", "ritual-complete", "crafter"),
                Phase: NativeCraftingRequirementPhase.Completion)
        ], new Dictionary<string, System.Text.Json.JsonElement> {
            ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
        });
        var parentRecipe = new NativeCraftingRecipe(parentRef, "forging", [], new Dictionary<string, System.Text.Json.JsonElement>());
        var actor = new NativeCraftingParticipant("actor", 1,
            new(_catalog.RulesetId, _catalog.Fingerprint, new Dictionary<string, int>(), []),
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding>(), new HashSet<Guid>(), [new("crafter", "actor")],
            ActivityId: "forge-activity"), recipe) { Parent = parentRecipe };
        var framework = new NativeCraftingFramework(_catalog, authority, [new PersistentParentFixture(childRef), new NativeEnchantingProcedure([])]);
        NativeCraftingPlan Run(string period, long start, long end, bool finish = false, bool publish = false)
        {
            var op = new NativeEnchantingWorkOperation(period, finish ? null : "ritual", start, end, []);
            var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
                Guid.NewGuid(), new("forging", parentRef), "forge-activity", authority.Context.Activity?.Revision);
            authority.Context = authority.Context with {
                Inputs = [], Configuration = new Dictionary<string, System.Text.Json.JsonElement> {
                    ["work"] = NativeCraftingRecipeDefinitionCodec.Encode(op),
                    ["publish"] = System.Text.Json.JsonSerializer.SerializeToElement(publish)
                }
            };
            var plan = framework.Resolve(request);
            for (var i = 0; i < 10 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
            {
                Assert.Empty(plan.Products);
                Assert.Empty(plan.Resources);
                Assert.Empty(plan.ItemChanges ?? []);
                Assert.Null(plan.NextActivity);
                foreach (var input in plan.RequiredInputs)
                {
                    var binding = input.Binding;
                    var key = input.Key.Split('/').Last();
                    var value = key == "enchanting-attendance"
                        ? NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeAttendanceEvidence([new(start, end, true)]))
                        : System.Text.Json.JsonSerializer.SerializeToElement(true);
                    var n = authority.Context.Inputs?.Count ?? 0;
                    authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                        .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "child", key,
                            "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                            binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                            input.OccurrenceId, request.OperationId.ToString("N") + "-event-" + n, binding?.Context)).ToArray() };
                }
                plan = framework.Resolve(request);
            }
            return plan;
        }
        void Commit(NativeCraftingPlan plan)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            authority.Context = authority.Context with {
                Activity = plan.NextActivity,
                CommittedOperations = authority.Context.CommittedOperations.Append(plan.Request.OperationId).ToHashSet(),
                PriorInputEventUses = (authority.Context.PriorInputEventUses ?? []).Concat(plan.InputEventUses ?? []).ToArray()
            };
        }
        var first = Run("one", 0, 2);
        Assert.True(first.Status == NativeCraftingPlanStatus.Resolved, first.Outcome);
        Assert.Empty(first.Products);
        Assert.Empty(first.NextActivity!.Intermediates);
        Assert.Equal(2, first.NextActivity.Progress.GetProperty("parentLabor").GetInt64());
        Commit(first);
        var saved = authority.Context.Activity!;
        // Missing child state cannot be treated as a fresh child when
        // the Foundation initiation receipt already proves it started.
        authority.Context = authority.Context with { Activity = saved with {
            Progress = System.Text.Json.JsonSerializer.SerializeToElement(new { parentLabor = 2 })
        }};
        var reset = Run("reset", 2, 4);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, reset.Status);
        Assert.Null(reset.NextActivity);
        authority.Context = authority.Context with { Activity = saved };
        var premature = Run("early", 0, 0, finish: true, publish: true);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, premature.Status);
        var second = Run("two", 2, 4);
        Assert.True(second.Status == NativeCraftingPlanStatus.Resolved, second.Outcome);
        Assert.Empty(second.Products);
        Assert.Equal(4, second.NextActivity!.Progress.GetProperty("parentLabor").GetInt64());
        Assert.Equal(NativeCraftingCompletionKind.Stage, second.Invocations.Single(i => i.InvocationId == "child").Completion);
        Commit(second);
        var complete = Run("complete", 0, 0, finish: true);
        Assert.True(complete.Status == NativeCraftingPlanStatus.Resolved, complete.Outcome);
        Assert.Empty(complete.Products);
        var stock = Assert.Single(complete.NextActivity!.Intermediates);
        Assert.Equal("child", stock.InvocationId);
        Assert.Equal(complete.Request.OperationId, Assert.Single(stock.Product.ProductionReceipts!).OperationId);
        Assert.Equal(NativeCraftingCompletionKind.Invocation, complete.Invocations.Single(i => i.InvocationId == "child").Completion);
        Commit(complete);
        var again = Run("again", 0, 0, finish: true);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, again.Status);
        Assert.Empty(again.Products);
        Assert.Null(again.NextActivity);
        var release = Run("release", 0, 0, finish: true, publish: true);
        Assert.True(release.Status == NativeCraftingPlanStatus.Resolved, release.Outcome);
        var award = Assert.Single(release.Products);
        Assert.Equal(stock.Product.ProductionReceipts, award.ProductionReceipts);
        Assert.Equal(NativeCraftingProductKind.Final, award.Kind);
        Assert.Empty(release.NextActivity!.Intermediates);
        Assert.Equal("closed", release.NextActivity.Lifecycle);
    }

    // Synthetic root records its own concurrent work, exact returned child
    // progress and explicit publication. No Forging gameplay is implemented.
    private sealed class PersistentParentFixture(NativeCraftingReference recipe) : INativeCraftingProcedure
    {
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            new HashSet<string>(), new HashSet<string> { "work", "publish" }, new HashSet<string> { "crafter" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "enchanting" },
            [new(null, "working"), new("working", "working"), new("working", "closed")],
            CompletionLifecycleStates: new HashSet<string> { "closed" });
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Persistent;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            NativeCraftingStep Stop() => new(NativeCraftingPlanStatus.Unresolved, "fixture-child-not-complete", [], [], []);
            var parent = scope.Context.Activity?.Progress;
            var labor = parent?.GetProperty("parentLabor").GetInt64() ?? 0L;
            if (scope.Configuration is null || !scope.Configuration.TryGetValue("work", out var work) ||
                !NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingWorkOperation>(work, out var op)) return Stop();
            if (scope.Configuration["publish"].GetBoolean())
            {
                if (scope.Intermediates.Count != 1) return Stop();
                var stock = scope.Intermediates.Single();
                return new(NativeCraftingPlanStatus.Resolved, "closed", [], [], [],
                    ActivityUpdate: new("closed", 1, parent!.Value),
                    IntermediateTransfers: [new("publish-child", stock.InvocationId, stock.Product.ProductId, 1, "finished")],
                    Completion: NativeCraftingCompletionKind.Activity);
            }
            var result = scope.Invoke(new("child", new("enchanting", recipe),
                new Dictionary<string, string> { ["spellcasting-capability"] = "forging" },
                new Dictionary<string, System.Text.Json.JsonElement> { ["work"] = work }));
            if (result.Status != NativeCraftingPlanStatus.Resolved) return result;
            if (result.ComposedProgress is not { } progress) return Stop();
            var next = System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<string, object> {
                ["parentLabor"] = labor + op!.End - op.Start,
                [NativeEnchantingProcedure.EnchantingChildrenKey] = new Dictionary<string, System.Text.Json.JsonElement> {
                    ["child"] = progress
                }
            });
            return new(NativeCraftingPlanStatus.Resolved, "working", [], [], [],
                ActivityUpdate: new("working", 1, next), Completion: NativeCraftingCompletionKind.Operation);
        }
    }

    [Theory]
    [InlineData("combined", NativeCraftingPlanStatus.Resolved, 4, 2)]
    [InlineData("presence-only", NativeCraftingPlanStatus.Resolved, 2, 2)]
    [InlineData("unqualified", NativeCraftingPlanStatus.Ineligible, 0, 0)]
    [InlineData("absent", NativeCraftingPlanStatus.Unresolved, 0, 0)]
    [InlineData("missing-cohort", NativeCraftingPlanStatus.Unresolved, 0, 0)]
    public void QualifiedWorkerCohortCreditsCombinedLaborButNotCombinedElapsed(
        string scenario, NativeCraftingPlanStatus expected, long labor, long elapsed)
    {
        var reference = Ref("cooperative-enchanting");
        var profile = new NativeEnchantingRecipeProfile(
            new("product", Ref("item"), 1, NativeCraftingProductKind.Final), [], [], null, 0, 5, [],
            null, true, "pool", [], Stages: [
                new("ritual", [], new(4, 2, AllowsCombinedLabor: true), [],
                    RequireContinuousAttendance: true, Workers: new(2))
            ]);
        var recipe = new NativeCraftingRecipe(reference, "enchanting", [], new Dictionary<string, System.Text.Json.JsonElement> {
            ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingSelection([], [], "intelligence", "context"))
        });
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int>(), []);
        var actor = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var assistant = actor with { CharacterId = "assistant", EvidenceId = "assistant-evidence" };
        var op = new NativeEnchantingWorkOperation("one", "ritual", 0, 2, []);
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor, ["assistant"] = assistant },
            new Dictionary<string, NativeCraftingHolding>(), new HashSet<Guid>(),
            scenario == "missing-cohort" ? [new("crafter", "actor"), new("worker", "actor")] :
                [new("crafter", "actor"), new("worker", "actor"), new("worker", "assistant")],
            ActivityId: "cooperative-activity", Configuration: new Dictionary<string, System.Text.Json.JsonElement> {
                ["work"] = NativeCraftingRecipeDefinitionCodec.Encode(op)
            }), recipe);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", reference), "cooperative-activity",
            ParticipantRevisions: [new("assistant", 1)]);
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([])]);
        var plan = framework.Resolve(request);
        for (var i = 0; i < 8 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Null(plan.NextActivity);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var helper = binding?.CharacterId == "assistant";
                var key = input.Key.Split('/').Last();
                var value = key == "enchanting-attendance"
                    ? NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeAttendanceEvidence(
                        helper && scenario == "absent" ? [] : [new(0, 2, !helper || scenario != "presence-only")]))
                    : System.Text.Json.JsonSerializer.SerializeToElement(
                        key != "enchanting-worker-qualification" || !helper || scenario != "unqualified");
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", key,
                        "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                        binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, "event-" + n, binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == expected, plan.Outcome);
        Assert.Empty(plan.Products);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(plan.ConsumedInputs ?? []);
            Assert.Null(plan.NextActivity);
            return;
        }
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeEnchantingProgress>(
            plan.NextActivity!.Progress, out var progress));
        Assert.Equal(new NativeCraftingWorkAmount(labor, elapsed), progress!.Work["ritual"]);
        Assert.Equal(labor == 4, progress.Completed.Contains("ritual"));
    }

    [Theory]
    [InlineData(-13, "potent", "intelligence", 0, 0, true)]
    [InlineData(-12, "potent", "intelligence", 0, 3, false)]
    [InlineData(-9, "potent", "charisma", 0, 3, false)]
    [InlineData(-8, "potent", "intelligence", 0, 2, false)]
    [InlineData(-5, "potent", "charisma", 0, 2, false)]
    [InlineData(-4, "potent", "intelligence", 0, 1, false)]
    [InlineData(-1, "potent", "charisma", 0, 1, false)]
    [InlineData(0, "potent", "intelligence", 0, 0, false)]
    [InlineData(4, "potent", "charisma", 0, 0, false)]
    [InlineData(5, "potent", "intelligence", 1, 0, false)]
    [InlineData(8, "potent", "charisma", 1, 0, false)]
    [InlineData(9, "potent", "intelligence", 2, 0, false)]
    [InlineData(12, "potent", "charisma", 2, 0, false)]
    [InlineData(13, "potent", "intelligence", 3, 0, false)]
    [InlineData(13, "frail", "charisma", 1, 0, false)]
    [InlineData(13, "robust", "intelligence", 2, 0, false)]
    [InlineData(13, "mythic", "intelligence", 3, 0, false)]
    [InlineData(13, "deific", "charisma", 3, 0, false)]
    public void ActualHandlerGraduatedBoundariesAndIndependentCastingContexts(int margin, string grade,
        string ability, int boons, int flaws, bool catastrophic)
    {
        var recipeRef = Ref("graduated-recipe");
        var item = Ref("same-authored-magical-item");
        var essence = Ref("item.crafting-essence." + grade);
        var boon = new NativeCraftingQuirkRule(new(Ref("boon"), [Ref("boon-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "pool" }, Repeatable: true);
        var flaw = new NativeCraftingQuirkRule(new(Ref("flaw"), [Ref("flaw-effect")]),
            NativeCraftingQuirkKind.Flaw, 1, new HashSet<string> { "pool" }, Repeatable: true);
        var profile = new NativeEnchantingRecipeProfile(new("result", item, 1, NativeCraftingProductKind.Final),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 5, [essence],
            new("skill.demo", 20, ["intelligence", "charisma"]), false, "pool",
            [boon.Definition.Reference, flaw.Definition.Reference], CatastrophicConsumesInputs: true);
        var selection = new NativeEnchantingSelection([new("essence", "use", "essence", 1)], [], ability,
            ability == "intelligence" ? "wizard-context" : "charisma-context");
        var recipe = new NativeCraftingRecipe(recipeRef, "enchanting", [], new Dictionary<string, System.Text.Json.JsonElement> {
            ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection)
        });
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["intelligence"] = 14, ["charisma"] = 18, ["wisdom"] = 6 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) }),
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["essence"] = new("essence", essence, 1) },
            new HashSet<Guid>(), [new("crafter", "actor")]), recipe);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", recipeRef));
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([boon, flaw])]);
        var plan = framework.Resolve(request);
        for (var i = 0; i < 12 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var key = input.Key.Split('/').Last();
                if (binding?.Context?.RequirementId == "spellcasting-capability")
                {
                    var mechanical = binding.Context.MechanicalContext!.Value;
                    Assert.Equal(ability, mechanical.GetProperty("Ability").GetString());
                    Assert.Equal(selection.CastingContextId, mechanical.GetProperty("CastingContextId").GetString());
                }
                var modifier = ability == "intelligence" ? 4 : 6;
                var value = key switch {
                    "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(
                        new NativeEnchantingRoll(NativeRollMode.Normal, 10, AdditionalModifier: 20 + margin - 10 - modifier)),
                    "quirk-roll" => System.Text.Json.JsonSerializer.SerializeToElement(1),
                    _ => System.Text.Json.JsonSerializer.SerializeToElement(true)
                };
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", key,
                        "proof-" + n, NativeCraftingInputOrigin.VerifiedEvent, value,
                        binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, "event-" + n, binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
        Assert.Equal("essence", Assert.Single(plan.Resources).HoldingId);
        if (catastrophic)
        {
            Assert.Empty(plan.Products);
            Assert.Equal("catastrophic", plan.Outcome);
            return;
        }
        var result = Assert.Single(plan.Products);
        Assert.Equal(item, result.Definition);
        Assert.Equal(boons, result.Quirks.Count(q => q.Definition == boon.Definition.Reference));
        Assert.Equal(flaws, result.Quirks.Count(q => q.Definition == flaw.Definition.Reference));
        var receipt = Assert.Single(result.ProductionReceipts!);
        Assert.Equal(essence, receipt.Potency!.Essence!.Definition);
        Assert.Equal(recipeRef, receipt.Recipe);
    }

    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("wrong-category", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("inapplicable-tool", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("wrong-fact-identity", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unknown-applicability", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("too-little-essence", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("low-potency", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("high-potency", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("fake-essence", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("derive", NativeCraftingPlanStatus.Resolved)]
    [InlineData("derive-denied", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("derive-source-denied", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("derive-destination-denied", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("derive-final-denied", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("derive-reusable", NativeCraftingPlanStatus.Unresolved)]
    public void ExactMaterialQualificationAndEssenceRestrictions(string scenario, NativeCraftingPlanStatus expected)
    {
        var reference = Ref("material-qualification");
        var essence = Ref(scenario == "fake-essence" ? "item.fake" :
            scenario == "high-potency" ? "item.crafting-essence.deific" :
            scenario == "low-potency" ? "item.crafting-essence.frail" : "item.crafting-essence.robust");
        var tool = Ref("tool");
        var property = Ref("tool-capability");
        var derive = scenario.StartsWith("derive", StringComparison.Ordinal);
        var profile = new NativeEnchantingRecipeProfile(
            new("product", Ref("item"), 1, NativeCraftingProductKind.Final,
                derive ? [new("derived", property, new("material-property", new Dictionary<string, System.Text.Json.JsonElement> {
                    ["useId"] = System.Text.Json.JsonSerializer.SerializeToElement("use-tool"),
                    ["propertyId"] = System.Text.Json.JsonSerializer.SerializeToElement("capability")
                }))] : null),
            [new("essence", 2, new(Definitions: [essence])),
             new("tool", 1, new(Definitions: [tool], Categories: ["laboratory"],
                PropertyRequirements: [new(property, NativeCraftingMaterialPropertyOrigin.Ordinary,
                    NativeCraftingMaterialPropertyQualification.Applicable)]), Reusable: !derive || scenario == "derive-reusable")],
            [], "essence", 2, 3, [essence], null, true, "pool", []);
        var recipe = new NativeCraftingRecipe(reference, "enchanting", [], new Dictionary<string, System.Text.Json.JsonElement> {
            ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingSelection(
                [new("essence", "consume-essence", "essence", 2), new("tool", "use-tool", "tool", 1)], [],
                "intelligence", "casting-context"))
        });
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int>(), []), new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var toolProduct = new NativeCraftingProduct("tool-product", tool, 1, NativeCraftingProductKind.Final,
            [new("capability", property, "original")], []);
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> {
                ["essence"] = new("essence", essence, scenario == "too-little-essence" ? 1 : 2),
                ["tool"] = new("tool", tool, 1)
            }, new HashSet<Guid>(), [new("crafter", "actor")], ExistingItems: [new("tool", 3, toolProduct)]), recipe);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", reference));
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([])]);
        var plan = framework.Resolve(request);
        for (var i = 0; i < 16 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var n = authority.Context.Inputs?.Count ?? 0;
                var proof = "proof-" + n;
                var value = input.Kind switch {
                    "verified-material-facts" => NativeCraftingRecipeDefinitionCodec.Encode(
                        new NativeCraftingMaterialFacts(scenario == "wrong-fact-identity" ? "other" : "tool",
                            null, tool, proof, [scenario == "wrong-category" ? "other" : "laboratory"])),
                    "verified-material-property-applicability" when scenario == "unknown-applicability" =>
                        System.Text.Json.JsonSerializer.SerializeToElement<object?>(null),
                    "verified-material-property-applicability" => System.Text.Json.JsonSerializer.SerializeToElement(scenario != "inapplicable-tool"),
                    "verified-material-derivation" => System.Text.Json.JsonSerializer.SerializeToElement(
                        (scenario, binding!.Context!.MechanicalContext!.Value.GetProperty("phase").GetString()) is not
                            ("derive-denied", "derivation-authorized") and not
                            ("derive-source-denied", "source-applicable") and not
                            ("derive-destination-denied", "destination-eligible") and not
                            ("derive-final-denied", "final-destination-eligible")),
                    _ => System.Text.Json.JsonSerializer.SerializeToElement(true)
                };
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", input.Key.Split('/').Last(),
                        proof, NativeCraftingInputOrigin.VerifiedEvent, value,
                        binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                        input.OccurrenceId, "event-" + n, binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == expected, plan.Outcome);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            var consumed = Assert.Single(plan.Resources.Where(r => r.HoldingId == "essence"));
            Assert.Equal(2L, consumed.ConsumedQuantity);
            var result = Assert.Single(plan.Products);
            if (derive)
            {
                Assert.Equal(2, plan.Resources.Count);
                Assert.Equal("original", Assert.Single(result.Properties).SourceOccurrenceId);
                Assert.Equal(property, Assert.Single(result.Properties).Definition);
            }
            else
            {
                Assert.Single(plan.Resources);
                Assert.Empty(result.Properties);
            }
        }
        else
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
        }
    }

    [Theory]
    [InlineData("choice", NativeCraftingPlanStatus.Resolved, 2)]
    [InlineData("weighted", NativeCraftingPlanStatus.Resolved, 2)]
    [InlineData("condition-false", NativeCraftingPlanStatus.Resolved, 1)]
    [InlineData("low-potency", NativeCraftingPlanStatus.Resolved, 1)]
    [InlineData("low-potency-no-eligible", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("missing-condition", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("wrong-origin", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("cycle", NativeCraftingPlanStatus.Unresolved, 0)]
    public void ActualHandlerResolvesContextualNestedAndSecondaryQuirks(string scenario,
        NativeCraftingPlanStatus expected, int count)
    {
        var reference = Ref("conditional-quirks");
        var lowPotency = scenario.StartsWith("low-potency", StringComparison.Ordinal);
        var essence = Ref(lowPotency ? "item.crafting-essence.frail" : "item.crafting-essence.robust");
        var effect = Ref("secondary-effect");
        var first = new NativeCraftingQuirkRule(new(Ref("a"), [effect]), NativeCraftingQuirkKind.Boon,
            1, new HashSet<string> { "pool" }, Repeatable: scenario == "cycle",
            RequiredConditions: new HashSet<string> { "laboratory" }, SecondaryOptions: ["fire", "cold"],
            SecondaryEffect: effect, SecondaryMode: NativeCraftingQuirkSelectionMode.AuthorizedChoice,
            AdditionalBoons: 3);
        var second = new NativeCraftingQuirkRule(new(Ref("b"), [Ref("b-effect")]), NativeCraftingQuirkKind.Boon,
            1, new HashSet<string> { "pool" }, MinimumPotency: 2);
        var mode = scenario == "weighted" ? NativeCraftingQuirkSelectionMode.WeightedEvent : NativeCraftingQuirkSelectionMode.AuthorizedChoice;
        var profile = new NativeEnchantingRecipeProfile(new("result", Ref("item"), 1, NativeCraftingProductKind.Final),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 5, [essence],
            new("skill.demo", 10, ["intelligence"]), false, "pool",
            [first.Definition.Reference, second.Definition.Reference], QuirkSelectionMode: mode);
        var recipe = new NativeCraftingRecipe(reference, "enchanting", [], new Dictionary<string, System.Text.Json.JsonElement> {
            ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(profile),
            ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingSelection(
                [new("essence", "consume", "essence", 1)], [], "intelligence", "context"))
        });
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["intelligence"] = 14 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) }),
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence");
        var authority = new HandlerAuthority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["essence"] = new("essence", essence, 1) },
            new HashSet<Guid>(), [new("crafter", "actor")]), recipe);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1,
            Guid.NewGuid(), new("enchanting", reference));
        var framework = new NativeCraftingFramework(_catalog, authority, [new NativeEnchantingProcedure([first, second])]);
        var plan = framework.Resolve(request);
        for (var i = 0; i < 12 && plan.Status == NativeCraftingPlanStatus.NeedsInput; i++)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
            foreach (var input in plan.RequiredInputs)
            {
                var binding = input.Binding;
                var key = input.Key.Split('/').Last();
                var choice = input.Kind == "choice";
                var origin = choice && scenario != "wrong-origin" ? NativeCraftingInputOrigin.VerifiedChoice :
                    NativeCraftingInputOrigin.VerifiedEvent;
                var value = key switch {
                    "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal, 11)),
                    "enchanting-quirk-conditions" => NativeCraftingRecipeDefinitionCodec.Encode(
                        scenario == "missing-condition" ? new Dictionary<string, bool>() :
                        new Dictionary<string, bool> { ["laboratory"] = scenario is not ("condition-false" or "low-potency-no-eligible") }),
                    "secondary" => System.Text.Json.JsonSerializer.SerializeToElement("cold"),
                    "quirk-roll" when choice => System.Text.Json.JsonSerializer.SerializeToElement(
                        input.Options!.Contains(NativeCraftingQuirks.ChoiceId(first.Definition.Reference)) ?
                            NativeCraftingQuirks.ChoiceId(first.Definition.Reference) : NativeCraftingQuirks.ChoiceId(second.Definition.Reference)),
                    "quirk-roll" => System.Text.Json.JsonSerializer.SerializeToElement(1),
                    _ => System.Text.Json.JsonSerializer.SerializeToElement(true)
                };
                var n = authority.Context.Inputs?.Count ?? 0;
                authority.Context = authority.Context with { Inputs = (authority.Context.Inputs ?? [])
                    .Append(new NativeCraftingVerifiedInput(input.InvocationId ?? "root", key,
                        "proof-" + n, origin, value, binding?.ParticipantRole, binding?.CharacterId,
                        binding?.ContributionKey, input.OccurrenceId, "event-" + n, binding?.Context)).ToArray() };
            }
            plan = framework.Resolve(request);
        }
        Assert.True(plan.Status == expected, plan.Outcome);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            var product = Assert.Single(plan.Products);
            Assert.Equal(count, product.Quirks.Count);
            if (count == 2 || lowPotency)
                Assert.Equal("cold", Assert.Single(product.Quirks.Single(q => q.Definition == first.Definition.Reference).Properties).Value!.Value.GetString());
            if (lowPotency) Assert.DoesNotContain(product.Quirks, q => q.Definition == second.Definition.Reference);
            Assert.Equal(lowPotency ? 1 : 2, Assert.Single(product.ProductionReceipts!).EffectiveBoonAllowance);
        }
        else
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs ?? []);
        }
    }

    private sealed class HandlerAuthority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe)
        : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingRecipe? Parent { get; init; }
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            reference == recipe.Reference ? recipe : Parent?.Reference == reference ? Parent : null;
    }

    private static NativeCraftingReference Ref(string id) => new(id, "synthetic", "v1");
    public void Dispose() => Directory.Delete(_directory, true);
}
