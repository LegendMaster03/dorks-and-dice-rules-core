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
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency","associatedAbilities":["strength"]},{"id":"skill.demo","name":"Demo","kind":"skill","defaultAbility":"wisdom"},{"id":"item.crafting-essence.frail","name":"Frail","kind":"item","inventoryCategory":"essence","essenceGrade":"frail"},{"id":"item.crafting-essence.robust","name":"Robust","kind":"item","inventoryCategory":"essence","essenceGrade":"robust"}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
    }


    [Theory]
    [InlineData("legacy-target")]
    [InlineData("success")]
    [InlineData("wrong-ability")]
    [InlineData("deny-target")]
    [InlineData("deny-knowledge")]
    [InlineData("magic-catastrophe-default")]
    [InlineData("magic-catastrophe-after-physical")]
    [InlineData("ordinary-catastrophe-unresolved")]
    [InlineData("ordinary-catastrophe-authorized")]
    [InlineData("magic-catastrophe-preserve")]
    [InlineData("magic-catastrophe-destroy")]
    [InlineData("persistent-physical")]
    [InlineData("persistent-magic")]
    [InlineData("abandon-preserve")]
    [InlineData("abandon-destroy")]
    [InlineData("concurrent-physical-longer")]
    [InlineData("concurrent-magic-longer")]
    [InlineData("concurrent-interrupted")]
    [InlineData("magic-checkless")]
    [InlineData("separate-participants")]
    [InlineData("reused-event")]
    [InlineData("deny-capability")]
    [InlineData("physical-catastrophe-default")]
    [InlineData("physical-catastrophe-before-magic")]
    [InlineData("concurrent-physical-catastrophe")]
    [InlineData("rarity-missing")]
    [InlineData("rarity-unsupported")]
    [InlineData("rarity-omitted-gate")]
    [InlineData("rarity-wrong-competency")]
    [InlineData("rarity-additional-requirement")]
    [InlineData("rarity-magic-first-ineligible")]
    [InlineData("rarity-physical-role-ineligible")]
    [InlineData("physical-catastrophe-commit")]
    [InlineData("physical-rework")]
    [InlineData("magic-rework")]
    [InlineData("magic-rework-wrong-essence")]
    [InlineData("magic-rework-physical-occurrence")]
    [InlineData("destination-conflict")]
    [InlineData("destination-required-physical")]
    [InlineData("duplicate-ordinary-property")]
    [InlineData("duplicate-transformation")]
    [InlineData("stale-transformation")]
    [InlineData("lost-physical-quirk")]
    [InlineData("direct-provisional-target")]
    [InlineData("root-injected-provisional-target")]
    [InlineData("concurrent-magic-retry")]
    [InlineData("concurrent-physical-retry")]
    public void NativeForgingAddsMagicWithoutInventingHolding(string scenario) =>
        Exercise(scenario, "Uncommon", scenario == "rarity-magic-first-ineligible" ? 1 : 2);

    [Theory]
    [InlineData("Common", 0, false)]
    [InlineData("Common", 1, true)]
    [InlineData("Uncommon", 1, false)]
    [InlineData("Uncommon", 2, true)]
    [InlineData("Rare", 2, false)]
    [InlineData("Rare", 3, true)]
    [InlineData("Very Rare", 3, false)]
    [InlineData("Very Rare", 4, true)]
    [InlineData("Legendary", 4, false)]
    [InlineData("Legendary", 5, true)]
    [InlineData("Artifact", 5, false)]
    [InlineData("Artifact", 6, true)]
    [InlineData("Common", null, false)]
    public void NativeForgingRarityBoundary(string rarity, int? level, bool eligible) =>
        Exercise("rarity-boundary", rarity, level, !eligible);

    private void Exercise(string scenario, string rarity, int? competencyLevel, bool expectRarityIneligible = false)
    {
        var useNativeForging = scenario != "legacy-target";
        var ordinary = scenario.StartsWith("ordinary-catastrophe-", StringComparison.Ordinal);
        var catastrophe = scenario.StartsWith("magic-catastrophe-", StringComparison.Ordinal) || ordinary;
        var concurrent = scenario.StartsWith("concurrent-", StringComparison.Ordinal) || scenario == "rarity-magic-first-ineligible";
        var retryMagic = scenario == "concurrent-magic-retry";
        var retryPhysical = scenario == "concurrent-physical-retry";
        var physicalTimed = scenario is "persistent-physical" or "physical-catastrophe-before-magic" || concurrent;
        var magicTimed = scenario is "persistent-magic" or "abandon-preserve" or "abandon-destroy" or "magic-catastrophe-after-physical" || concurrent;
        var physicalDuration = scenario == "concurrent-physical-longer" ? 6 : 4;
        var magicalDuration = scenario == "concurrent-magic-longer" ? 6 : 4;
        var persistent = physicalTimed || magicTimed;
        var checkless = scenario == "magic-checkless";
        var separate = scenario is "separate-participants" or "rarity-physical-role-ineligible";
        var physicalCatastrophe = scenario.StartsWith("physical-catastrophe-", StringComparison.Ordinal) ||
            scenario == "concurrent-physical-catastrophe";
        var item = Ref("item");
        var material = Ref("material");
        var essence = Ref("item.crafting-essence.frail");
        var physicalRule = new NativeCraftingQuirkRule(new(Ref("physical-flaw"), [Ref("physical-effect")]),
            NativeCraftingQuirkKind.Flaw, 1, new HashSet<string> { "physical" },
            ForbiddenProperties: scenario == "destination-conflict" ? new HashSet<NativeCraftingReference> { Ref("magic-effect") } : null);
        var magicalRule = new NativeCraftingQuirkRule(new(Ref("magic-boon"), [Ref("magic-effect")]),
            NativeCraftingQuirkKind.Boon, 1, new HashSet<string> { "magical" },
            RequiredProperties: scenario == "destination-required-physical" ?
                new HashSet<NativeCraftingReference> { Ref("inherent"), Ref("physical-effect") } : null);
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
                    new("forge", [], Work: new(physicalDuration, physicalDuration), Materials: physicalMaterials!,
                        Products: physicalProducts!, Checks: [check], Attendance: new("crafter", 1),
                        Failure: retryPhysical ? new("restart-stage") : null,
                        Retry: retryPhysical ? new("fresh-attempt") : null)
                })
            }};
        }
        if (scenario != "rarity-missing")
        {
            var parameters = physicalRecipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
            parameters["rarity"] = JsonSerializer.SerializeToElement(scenario == "rarity-unsupported" ? "unknown" : rarity);
            IReadOnlyList<NativeCraftingRequirement> requirements = scenario == "rarity-omitted-gate" ? [] :
                [new("forging-rarity", new("magical-rarity",
                    scenario == "rarity-wrong-competency" ? "skill.demo" : "competency.smithing", "crafter"))];
            if (scenario == "rarity-additional-requirement")
                requirements = [.. requirements, new("additional-level", new("competency", "competency.smithing", "crafter", 3))];
            physicalRecipe = physicalRecipe with { Parameters = parameters, Requirements = requirements };
        }
        var duplicateProperty = scenario == "duplicate-ordinary-property";
        var magicalProfile = new NativeEnchantingRecipeProfile(new("item", item, 1, NativeCraftingProductKind.Final,
            duplicateProperty ? [new("duplicate", Ref("inherent"), new("creator-spell-save-dc"))] : null),
            [new("essence", 1, new(Definitions: [essence]))], [], "essence", 1, 1, [essence],
            checkless ? null : new("skill.demo", 19, [ability!]), checkless, "magical", [magicalRule.Definition.Reference],
            CatastrophicConsumesInputs: scenario is "magic-catastrophe-preserve" or "magic-catastrophe-destroy" or "ordinary-catastrophe-authorized",
            CreatorSpell: duplicateProperty ? Ref("spell") : null,
            Transformation: new(NativeCraftingQuirkTransformation.AuthorizedAddition, item),
            Stages: magicTimed ? [new("ritual", [], new(magicalDuration, magicalDuration),
                [new("period-fuel", "crafter", "fuel", 1)],
                Check: retryMagic ? new("skill.demo", 19, [ability!]) : null,
                FailedCheckDisposition: retryMagic ? NativeEnchantingFailedCheckDisposition.ConsumePeriodCostsAndRestartStage :
                    NativeEnchantingFailedCheckDisposition.RejectWithoutConsequences)] : null);
        var selection = new NativeEnchantingSelection([new("essence", "essence-use", "essence", 1)], [],
            scenario == "wrong-ability" ? "wisdom" : ability!, "forge-context");
        var magicalRecipe = new NativeCraftingRecipe(Ref("magical-recipe"), "enchanting", [],
            new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(magicalProfile)
            });
        if (ordinary)
            magicalRecipe = magicalRecipe with { Parameters = new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(magicalProfile with {
                    Transformation = null, Check = new("skill.demo", 19, ["intelligence"])
                }),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection with { Ability = "intelligence" })
            }};
        if (scenario == "direct-provisional-target")
            magicalRecipe = magicalRecipe with { Parameters = new Dictionary<string, JsonElement> {
                ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(magicalProfile),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(selection with {
                    ProvisionalTarget = new("physical", "fabricated", physicalRecipe.Reference)
                })
            }};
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
                    }, CommitPhysicalFailureWithoutMagic: scenario == "physical-catastrophe-commit")),
                ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(scenario == "root-injected-provisional-target"
                    ? selection with { ProvisionalTarget = new("physical", "fabricated", physicalRecipe.Reference) } : selection)
            } : new Dictionary<string, JsonElement>());
        var actor = new NativeCraftingParticipant("actor", 1, new(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 14, ["dexterity"] = 10, ["constitution"] = 10,
                ["intelligence"] = 10, ["wisdom"] = 6, ["charisma"] = 10 }, [],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) }),
            competencyLevel is int level
                ? new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(level, false) }
                : new Dictionary<string, NativeCompetencyTrainingState>(), "actor-proof");
        var participants = new Dictionary<string, NativeCraftingParticipant> { ["actor"] = actor };
        if (separate)
            participants["mage"] = actor with { CharacterId = "mage", StateRevision = 2, EvidenceId = "mage-proof",
                Competencies = scenario == "rarity-physical-role-ineligible"
                    ? new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(1, false) }
                    : actor.Competencies };
        var authority = new Authority(new(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, "authority",
            participants,
            new Dictionary<string, NativeCraftingHolding> {
                ["material"] = new("material", material, retryPhysical ? 2 : 1), ["essence"] = new("essence", essence, 1)
            }, new HashSet<Guid>(), [new("crafter", "actor")],
            ActivityId: persistent ? "forging-activity" : null,
            ResourcePools: magicTimed ? [new("actor", new("fuel", 3, 3, "none"), "fuel-proof")] : null,
            InvocationRoles: separate ? [new(scenario == "rarity-physical-role-ineligible" ? "physical" : "magic",
                "crafter", NativeCraftingRoleScopeKind.Explicit, ["mage"], "child-role-proof")] : null),
            [rootRecipe, physicalRecipe, magicalRecipe]);
        var root = new ExistingHoldingTargetFixture(physicalRecipe.Reference, magicalRecipe.Reference, selection);
        var quality = new NativeManufacturingQuirkConfiguration(new("manufacturing-quality", "manufacturing", "physical", 3, 3),
            [physicalRule, magicalRule]);
        var magicHandler = new NativeEnchantingProcedure([physicalRule, magicalRule]);
        INativeCraftingProcedure enchanting = scenario is "duplicate-transformation" or "stale-transformation" or "lost-physical-quirk"
            ? new AdversarialTransformationFixture(magicHandler, scenario) : magicHandler;
        var framework = new NativeCraftingFramework(_catalog, authority, [
            useNativeForging ? (INativeCraftingProcedure)new NativeForgingProcedure() : root,
            new NativeManufacturingProcedure(_ => quality), enchanting
        ]);
        var request = new NativeCraftingRequest(_catalog.RulesetId, _catalog.Fingerprint, "actor", 1, Guid.NewGuid(),
            scenario == "direct-provisional-target" || ordinary ? new("enchanting", magicalRecipe.Reference) : new("forging", rootRecipe.Reference),
            ActivityId: persistent ? "forging-activity" : null,
            ParticipantRevisions: separate ? [new("mage", 2)] : null);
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
            string? physicalEvent = null;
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
                        "manufacturing-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(
                            operation.Selection.Definition == Ref("physical-rework") ? 20 :
                            physicalCatastrophe || (retryPhysical && start == 2) ? 1 :
                             scenario == "rarity-boundary" ? 17 - (competencyLevel ?? 0) : 15)),
                        "manufacturing-rework-target" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingReworkSelection("target", 3)),
                        "creator-spell-values" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingCreatorSpellValues(12, 7)),
                        "manufacturing-quirk" => JsonSerializer.SerializeToElement(1),
                        "enchanting-check" => NativeCraftingRecipeDefinitionCodec.Encode(new NativeEnchantingRoll(NativeRollMode.Normal,
                            operation.Selection.Definition == Ref("magic-rework") ? 19 :
                            catastrophe || (retryMagic && input.OccurrenceId == "period-first") ? 1 : 20)),
                        "quirk-roll" => JsonSerializer.SerializeToElement(1),
                        "qualification-fact" => JsonSerializer.SerializeToElement(!(input.InvocationId == "magic" &&
                            ((scenario == "deny-knowledge" && binding?.Context?.RequirementId == "recipe-knowledge") ||
                            (scenario == "deny-capability" && binding?.Context?.RequirementId == "spellcasting-capability")))),
                        "enchanting-target" => JsonSerializer.SerializeToElement(scenario != "deny-target"),
                        _ => throw new InvalidOperationException("Unexpected fixture input: " + key)
                    };
                    var n = authority.Context.Inputs?.Count ?? 0;
                    var eventId = operation.OperationId.ToString("N") + "-event-" + n;
                    if (key == "manufacturing-check") physicalEvent = eventId;
                    if (key == "enchanting-check" && scenario == "reused-event")
                        eventId = physicalEvent ?? throw new InvalidOperationException("Physical check must precede magic.");
                    authority.Context = authority.Context with { Inputs = [
                        .. authority.Context.Inputs ?? [],
                        new(input.InvocationId ?? input.Key.Split('/')[0], key, "proof-" + n,
                            key is "manufacturing-materials" or "manufacturing-stage-allocations" or "manufacturing-rework-target" or "forging-abandonment" ?
                                NativeCraftingInputOrigin.VerifiedChoice : NativeCraftingInputOrigin.VerifiedEvent,
                            value, binding?.ParticipantRole, binding?.CharacterId, binding?.ContributionKey,
                            input.OccurrenceId, eventId, binding?.Context)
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
            var pools = (authority.Context.ResourcePools ?? []).ToArray();
            foreach (var change in completed.PoolChanges ?? [])
            {
                var index = Array.FindIndex(pools, p => p.CharacterId == change.Spend.CharacterId &&
                    p.Resource.Id == change.Spend.ResourceId);
                Assert.True(index >= 0);
                pools[index] = pools[index] with { Resource = pools[index].Resource with { Current = change.Change.Current } };
            }
            authority.Context = authority.Context with {
                Activity = JsonSerializer.Deserialize<NativeCraftingActivityState>(JsonSerializer.Serialize(next)),
                Holdings = holdings, ResourcePools = pools, Inputs = [],
                CommittedOperations = authority.Context.CommittedOperations.Append(completed.Request.OperationId).ToHashSet(),
                PriorInputEventUses = (authority.Context.PriorInputEventUses ?? []).Concat(completed.InputEventUses ?? []).ToArray()
            };
            Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(completed.Request).Status);
            request = request with { ActivityRevision = next.Revision, OperationId = Guid.NewGuid() };
        }
        NativeCraftingPlan MagicWindow(string period, long start, long end) => Run(request, start, end,
            new("advance", new(period, "ritual", start, end,
                [new("period-fuel", "fuel-" + period, "actor", 1)])));
        NativeCraftingPlan MagicTerminal(string period) => Run(request, work: new("advance",
            new(period, null, 0, 0, [])));
        void AssertNoCommit(NativeCraftingPlan rejected, NativeCraftingPlanStatus expected = NativeCraftingPlanStatus.Unresolved)
        {
            Assert.Equal(expected, rejected.Status);
            Assert.Empty(rejected.Resources);
            Assert.Empty(rejected.Products);
            Assert.Empty(rejected.PoolChanges ?? []);
            Assert.Empty(rejected.InputEventUses ?? []);
            Assert.Empty(rejected.IntermediateTransformations ?? []);
            Assert.Empty(rejected.ItemChanges ?? []);
            Assert.Empty(rejected.IntermediateUses ?? []);
            Assert.Empty(rejected.PublishedIntermediates ?? []);
            Assert.Null(rejected.NextActivity);
        }
        void AssertPhysicalCatastrophe(NativeCraftingPlan failed)
        {
            Assert.True(failed.Status == NativeCraftingPlanStatus.Resolved, failed.Outcome);
            Assert.Equal("catastrophic-physical", failed.Outcome);
            Assert.Equal("material", Assert.Single(failed.Resources).HoldingId);
            Assert.Empty(failed.Products);
            Assert.Empty(failed.IntermediateTransformations ?? []);
            Assert.Empty(failed.PublishedIntermediates ?? []);
            Assert.Empty(failed.PoolChanges ?? []);
            Assert.DoesNotContain(failed.Invocations, i => i.InvocationId == "magic");
            if (persistent)
            {
                Assert.Equal("failed", failed.NextActivity!.Lifecycle);
                Assert.Empty(failed.NextActivity.Intermediates);
                if (concurrent)
                {
                    Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeForgingProgress>(
                        failed.NextActivity.Progress, out var progress));
                    Assert.NotNull(progress!.EnchantingChildren["magic"]);
                    Assert.Equal(1, Assert.Single(authority.Context.ResourcePools!).Resource.Current);
                }
                Commit(failed);
                Assert.Equal(0, authority.Context.Holdings["material"].AvailableQuantity);
                Assert.Equal(1, authority.Context.Holdings["essence"].AvailableQuantity);
                Assert.Single(committedResources);
                if (concurrent) Assert.Equal(1, Assert.Single(authority.Context.ResourcePools!).Resource.Current);
                AssertNoCommit(Run(request));
            }
            else Assert.Null(failed.NextActivity);
        }
        if (scenario == "rarity-magic-first-ineligible")
        {
            AssertNoCommit(MagicWindow("first", 0, 2), NativeCraftingPlanStatus.Ineligible);
            return;
        }
        NativeCraftingPlan plan;
        if (concurrent)
        {
            // Opposite invocation orders both work. The first physical and
            // magical work share game-time origin, not operation timestamps.
            var magicFirst = scenario is "concurrent-physical-longer" or "concurrent-physical-retry" or "concurrent-physical-catastrophe";
            var gap = scenario == "concurrent-interrupted" ? 2 : 0;
            if (magicFirst)
            {
                plan = MagicWindow("first", 0, 2);
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Empty(plan.NextActivity!.Intermediates);
                Assert.Equal(2, Assert.Single(plan.PoolChanges!).Change.Current);
                Commit(plan);
                AssertNoCommit(MagicTerminal("no-physical"));
                AssertNoCommit(Run(request, 1, 3));
                plan = Run(request, 0, 2);
            }
            else
            {
                plan = Run(request, 0, 2);
            }
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Empty(plan.Products);
            Assert.Empty(plan.NextActivity!.Intermediates);
            Commit(plan);
            if (!magicFirst)
            {
                AssertNoCommit(MagicWindow("wrong-start", 1, 3));
                plan = MagicWindow("first", 0, 2);
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.NextActivity!.Intermediates);
                Assert.Equal(2, Assert.Single(plan.PoolChanges!).Change.Current);
                Commit(plan);
            }
            AssertNoCommit(MagicTerminal("too-early"));
            if (magicFirst)
            {
                plan = MagicWindow("second", 2 + gap, magicalDuration + gap);
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Empty(plan.NextActivity!.Intermediates);
                Assert.Equal(1, Assert.Single(plan.PoolChanges!).Change.Current);
                Commit(plan);
                AssertNoCommit(MagicTerminal("still-no-physical"));
            }
            plan = Run(request, 2 + gap, physicalDuration + gap);
            if (physicalCatastrophe) { AssertPhysicalCatastrophe(plan); return; }
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Empty(plan.Products);
            if (retryPhysical)
            {
                Assert.Equal("manufacturing-stage-restart-required", plan.Outcome);
                Assert.Empty(plan.NextActivity!.Intermediates);
                Assert.Single(plan.Resources);
                Commit(plan);
                AssertNoCommit(MagicTerminal("physical-retry-incomplete"));
                plan = Run(request, physicalDuration, 2 * physicalDuration);
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
            }
            var stock = Assert.Single(plan.NextActivity!.Intermediates);
            Assert.Single(plan.Resources);
            Commit(plan);
            if (!magicFirst)
            {
                AssertNoCommit(MagicTerminal("magic-incomplete"));
                plan = MagicWindow("second", 2 + gap, magicalDuration + gap);
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Equal(stock.Product.ProductId, Assert.Single(plan.NextActivity!.Intermediates).Product.ProductId);
                Assert.Equal(1, Assert.Single(plan.PoolChanges!).Change.Current);
                Commit(plan);
                if (retryMagic)
                {
                    AssertNoCommit(MagicTerminal("magic-retry-incomplete"));
                    plan = MagicWindow("third", magicalDuration, magicalDuration + 2);
                    Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                    Assert.Empty(plan.Products);
                    Assert.Equal(0, Assert.Single(plan.PoolChanges!).Change.Current);
                    Commit(plan);
                }
            }
            plan = MagicTerminal("finish");
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeForgingProgress>(plan.NextActivity!.Progress, out var progress));
            Assert.Equal(0L, progress!.MagicFirstStart);
            Assert.Equal(0L, progress.PhysicalChild!.Progress!.FirstStart);
            var physicalEnd = retryPhysical ? 2 * physicalDuration : physicalDuration + gap;
            var magicalEnd = retryMagic ? magicalDuration + 2 : magicalDuration + gap;
            Assert.Equal((long)physicalEnd, progress.PhysicalChild.Progress.LastEnd);
            Assert.Equal((long)magicalEnd, progress.EnchantingChildren["magic"].Progress.Cursor);
            Assert.Equal((long)Math.Max(physicalEnd, magicalEnd),
                Math.Max(progress.PhysicalChild.Progress.LastEnd!.Value, progress.EnchantingChildren["magic"].Progress.Cursor!.Value));
            Assert.Empty(plan.PoolChanges ?? []);
        }
        else
        {
            plan = Run(request, 0, 2);
        }
        if (persistent && !concurrent)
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
                if (physicalCatastrophe) { AssertPhysicalCatastrophe(plan); return; }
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
                plan = Run(request, 0, 2, new("advance", new("first", "ritual", 0, 2,
                    [new("period-fuel", "fuel-first", "actor", 1)])));
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Equal(stock.Product.ProductId, Assert.Single(plan.NextActivity!.Intermediates).Product.ProductId);
                Assert.Empty(plan.IntermediateTransformations ?? []);
                Assert.Equal(2, Assert.Single(plan.PoolChanges!).Change.Current);
                Commit(plan);
                var early = Run(request, work: new("advance", new("early", null, 0, 0, [])));
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, early.Status);
                Assert.Null(early.NextActivity);
                plan = Run(request, 4, 6, new("advance", new("second", "ritual", 4, 6,
                    [new("period-fuel", "fuel-second", "actor", 1)])));
                Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
                Assert.Empty(plan.Products);
                Assert.Equal(stock.Product.ProductId, Assert.Single(plan.NextActivity!.Intermediates).Product.ProductId);
                Assert.Equal(1, Assert.Single(plan.PoolChanges!).Change.Current);
                Commit(plan);
                plan = Run(request, work: new("advance", new("finish", null, 0, 0, [])));
                Assert.Empty(plan.PoolChanges ?? []);
            }
            else plan = Run(request);
        }
        if (expectRarityIneligible || scenario is "rarity-additional-requirement" or "rarity-physical-role-ineligible")
        {
            AssertNoCommit(plan, NativeCraftingPlanStatus.Ineligible);
            return;
        }
        if (scenario == "ordinary-catastrophe-authorized")
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Equal("catastrophic", plan.Outcome);
            Assert.Equal("essence", Assert.Single(plan.Resources).HoldingId);
            Assert.Empty(plan.Products);
            return;
        }
        if (scenario is "wrong-ability" or "deny-target" or "deny-knowledge" or "deny-capability" or
            "reused-event" or "ordinary-catastrophe-unresolved" or "rarity-missing" or "rarity-unsupported" or
            "rarity-omitted-gate" or "rarity-wrong-competency" or
            "destination-conflict" or "duplicate-ordinary-property" or "duplicate-transformation" or
            "stale-transformation" or "lost-physical-quirk" or "direct-provisional-target" or "root-injected-provisional-target")
        {
            Assert.True(plan.Status == (scenario is "deny-target" or "deny-knowledge" or "deny-capability"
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
        if (physicalCatastrophe)
        {
            AssertPhysicalCatastrophe(plan);
            return;
        }
        if (catastrophe)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Equal(2, committedResources.Count + plan.Resources.Count);
            Assert.Equal(new[] { "essence", "material" }, committedResources.Concat(plan.Resources)
                .Select(r => r.HoldingId).Order(StringComparer.Ordinal).ToArray());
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
            if (persistent)
            {
                Assert.Equal("failed", plan.NextActivity!.Lifecycle);
                Assert.Empty(plan.NextActivity.Intermediates);
                Assert.Equal(Assert.Single(authority.Context.Activity!.Intermediates).Product.ProductId,
                    Assert.Single(plan.IntermediateUses!).ProductId);
                Assert.Empty(plan.PoolChanges ?? []);
                Commit(plan);
                Assert.Equal(0, authority.Context.Holdings["material"].AvailableQuantity);
                Assert.Equal(0, authority.Context.Holdings["essence"].AvailableQuantity);
                Assert.Equal(1, Assert.Single(authority.Context.ResourcePools!).Resource.Current);
                AssertNoCommit(Run(request));
            }
            else Assert.Null(plan.NextActivity);
            return;
        }
        if (useNativeForging)
        {
            Assert.True(plan.Status == NativeCraftingPlanStatus.Resolved, plan.Outcome);
            Assert.Equal("forged", plan.Outcome);
            if (separate)
            {
                var physicalEvidence = plan.Invocations.Single(i => i.InvocationId == "physical");
                var magicEvidence = plan.Invocations.Single(i => i.InvocationId == "magic");
                Assert.Equal("actor", Assert.Single(physicalEvidence.EffectiveRoles!).CharacterId);
                Assert.Equal("mage", Assert.Single(magicEvidence.EffectiveRoles!).CharacterId);
                Assert.Contains(physicalEvidence.Inputs, i => i.Key == "manufacturing-check" && i.CharacterId == "actor");
                Assert.Contains(magicEvidence.Inputs, i => i.Key == "enchanting-check" && i.CharacterId == "mage");
            }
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
            Assert.Equal(retryPhysical ? 3 : 2, committedResources.Count + plan.Resources.Count);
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
            if (scenario == "physical-rework" || scenario.StartsWith("magic-rework", StringComparison.Ordinal))
            {
                // Materialize the actual root award (never an independently
                // manufactured stand-in) at a verified inventory revision.
                var physical = award.Quirks.Single(q => q.OriginKind == "manufacturing");
                var magicQuirk = award.Quirks.Single(q => q.OriginKind == "enchanting");
                var physicalRework = scenario == "physical-rework";
                var freshEssence = scenario == "magic-rework-wrong-essence" ? Ref("item.crafting-essence.robust") : essence;
                var reworkParameters = physicalRecipe.Parameters.Where(p => p.Key != "products" && p.Key != "rarity")
                    .ToDictionary(p => p.Key, p => p.Value);
                reworkParameters["rework"] = NativeCraftingRecipeDefinitionCodec.Encode(
                    new NativeManufacturingReworkDefinition(item, [physicalRule.Definition.Reference]));
                var physicalReworkRecipe = new NativeCraftingRecipe(Ref("physical-rework"), "manufacturing", [], reworkParameters);
                var magicReworkProfile = magicalProfile with {
                    Materials = [new("essence", 1, new(Definitions: [freshEssence]))],
                    Essences = [freshEssence],
                    MaximumPotency = 5,
                    Check = new("skill.demo", 19, ["intelligence"]),
                    Transformation = new(NativeCraftingQuirkTransformation.Replace, item)
                };
                var magicReworkSelection = selection with {
                    Ability = "intelligence",
                    Target = new("target", 3, [scenario == "magic-rework-physical-occurrence" ?
                        physical.OccurrenceId : magicQuirk.OccurrenceId], magical.ReceiptId)
                };
                var magicalReworkRecipe = new NativeCraftingRecipe(Ref("magic-rework"), "enchanting", [],
                    new Dictionary<string, JsonElement> {
                        ["profile"] = NativeCraftingRecipeDefinitionCodec.Encode(magicReworkProfile),
                        ["selection"] = NativeCraftingRecipeDefinitionCodec.Encode(magicReworkSelection)
                    });
                authority.Recipes = [.. authority.Recipes, physicalReworkRecipe, magicalReworkRecipe];
                authority.Context = authority.Context with {
                    Holdings = new Dictionary<string, NativeCraftingHolding> {
                        ["target"] = new("target", item, 1),
                        ["material"] = new("material", material, 1),
                        ["essence"] = new("essence", freshEssence, 1)
                    },
                    ExistingItems = [new("target", 3, JsonSerializer.Deserialize<NativeCraftingProduct>(
                        JsonSerializer.Serialize(award))!)],
                    Inputs = [], CommittedOperations = new HashSet<Guid> { request.OperationId },
                    PriorInputEventUses = plan.InputEventUses
                };
                var rework = Run(request with { OperationId = Guid.NewGuid(),
                    Selection = physicalRework ? new("manufacturing", physicalReworkRecipe.Reference) :
                        new("enchanting", magicalReworkRecipe.Reference) });
                if (scenario is "magic-rework-wrong-essence" or "magic-rework-physical-occurrence")
                {
                    AssertNoCommit(rework);
                    Assert.Empty(rework.ItemChanges ?? []);
                    return;
                }
                Assert.True(rework.Status == NativeCraftingPlanStatus.Resolved, rework.Outcome);
                Assert.Empty(rework.Products);
                Assert.Empty(rework.IntermediateTransformations ?? []);
                Assert.Equal(physicalRework ? "material" : "essence", Assert.Single(rework.Resources).HoldingId);
                var change = Assert.Single(rework.ItemChanges!);
                Assert.Equal(3L, change.ExpectedRevision);
                var final = change.Result;
                Assert.Equal(award.ProductId, final.ProductId);
                Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(award.Properties),
                    JsonSerializer.SerializeToElement(final.Properties)));
                var retained = Assert.Single(final.Quirks);
                Assert.Equal(physicalRework ? magicQuirk.OccurrenceId : physical.OccurrenceId, retained.OccurrenceId);
                Assert.Equal(physicalRework ? magicQuirk.ProducerReceiptId : physical.ProducerReceiptId, retained.ProducerReceiptId);
                Assert.Equal(magical.ReceiptId, Assert.Single(final.ApplicableAllowanceReceiptIds!));
                Assert.Equal(3, final.ProductionReceipts!.Count);
                Assert.All(award.ProductionReceipts!, receipt =>
                    Assert.Contains(final.ProductionReceipts!, r => r.ReceiptId == receipt.ReceiptId && r.OperationId == receipt.OperationId));
                var reworkReceipt = final.ProductionReceipts!.Single(r => r.OperationId == rework.Request.OperationId);
                Assert.Equal(physicalRework ? "manufacturing" : "enchanting", reworkReceipt.ProcedureId);
                Assert.Empty(reworkReceipt.GeneratedOccurrenceIds);
                Assert.Equal(physicalRework ? null : magical.ReceiptId, reworkReceipt.OriginalAllowanceReceiptId);
                Assert.True(NativeCraftingProvenance.Valid(final));
            }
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

    // Test-only fault injection after the actual Enchanting resolver. No
    // parallel resolver or synthesized successful receipt is used.
    private sealed class AdversarialTransformationFixture(NativeEnchantingProcedure actual, string scenario)
        : INativeCraftingProcedure
    {
        public NativeCraftingProcedureDescriptor Descriptor => actual.Descriptor;
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => actual.DetermineExecution(scope);
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
            actual.PlanRequirements(scope);
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) =>
            actual.EvaluateRequirement(scope, requirement, participants, occurrence);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            var step = actual.Resolve(scope);
            if (step.Status != NativeCraftingPlanStatus.Resolved || step.IntermediateChanges is not { Count: 1 } changes)
                return step;
            var change = changes[0];
            return scenario switch {
                "duplicate-transformation" => step with { IntermediateChanges = [change, change] },
                "stale-transformation" => step with { IntermediateChanges = [change with {
                    Expected = change.Expected with { Product = change.Expected.Product with { Properties = [] } }
                }] },
                "lost-physical-quirk" => step with { IntermediateChanges = [change with {
                    Result = change.Result with { Quirks = change.Result.Quirks.Where(q => q.OriginKind != "manufacturing").ToArray() }
                }] },
                _ => step
            };
        }
    }

    private sealed class Authority(NativeCraftingVerifiedContext context, IReadOnlyList<NativeCraftingRecipe> recipes) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public IReadOnlyList<NativeCraftingRecipe> Recipes { get; set; } = recipes;
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            Recipes.SingleOrDefault(r => r.Reference == reference);
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
