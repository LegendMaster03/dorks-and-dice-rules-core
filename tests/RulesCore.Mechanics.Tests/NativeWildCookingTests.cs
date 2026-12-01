using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeWildCookingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "wild-cooking-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly NativeCraftingReference _cutDefinition;
    private static string ContentRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var root = Path.Combine(folder.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "items", "monster-meals.json")))
                return root;
        }
        throw new InvalidOperationException("Native Monster Meal content not found.");
    }
    private readonly NativeCraftingRequest _request;
    private readonly Authority _authority;
    private readonly Evidence _evidence = new();
    private readonly CutAuthority _cutAuthority;
    private readonly NativeHarvestingCutRequest _cutRequest;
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
            """[{"id":"skill.athletics","name":"Athletics","kind":"skill","defaultAbility":"strength"},{"id":"skill.survival","name":"Survival","kind":"skill","defaultAbility":"wisdom"},{"id":"skill.nature","name":"Nature","kind":"skill","defaultAbility":"intelligence"},{"id":"skill.arcana","name":"Arcana","kind":"skill","defaultAbility":"intelligence"},{"id":"skill.religion","name":"Religion","kind":"skill","defaultAbility":"intelligence"},{"id":"skill.investigation","name":"Investigation","kind":"skill","defaultAbility":"intelligence"},{"id":"skill.medicine","name":"Medicine","kind":"skill","defaultAbility":"wisdom"}]""");
        File.WriteAllText(Path.Combine(root, "native", "harvesting.json"), """
            {"id":"procedure.harvesting.loot-tavern-lite","name":"Harvesting","kind":"harvesting-procedure",
             "source":{"workKey":"fixture","workDisplayName":"Fixture","provider":"Fixture","gameEdition":"5e","releaseKind":"fixture","publicationDate":"2026-11-30","referenceUri":"https://example.test"},
             "procedure":{"assessment":{"mechanicKey":"assessment","abilityKey":"intelligence","abilityDisplayName":"Intelligence","defaultRollMode":"normal"},
                "carving":{"mechanicKey":"carving","abilityKey":"dexterity","abilityDisplayName":"Dexterity","defaultRollMode":"normal"},
                "totalMechanicKey":"total","sameActorRollMode":"disadvantage","componentDcAggregation":"cumulative-in-order","awardMode":"ordered-prefix",
                "helpers":{"maximumByCreatureSize":{"Large":4},"standardHelpActionApplies":false}},
             "creatureTypes":[{"key":"aberration","displayName":"Aberration","skillKey":"skill.arcana","defaultComponents":[]},{"key":"beast","displayName":"Beast","skillKey":"skill.survival","defaultComponents":[]},{"key":"celestial","displayName":"Celestial","skillKey":"skill.religion","defaultComponents":[]},{"key":"construct","displayName":"Construct","skillKey":"skill.investigation","defaultComponents":[]},{"key":"dragon","displayName":"Dragon","skillKey":"skill.survival","defaultComponents":[]},{"key":"elemental","displayName":"Elemental","skillKey":"skill.arcana","defaultComponents":[]},{"key":"fey","displayName":"Fey","skillKey":"skill.arcana","defaultComponents":[]},{"key":"fiend","displayName":"Fiend","skillKey":"skill.religion","defaultComponents":[]},{"key":"giant","displayName":"Giant","skillKey":"skill.medicine","defaultComponents":[]},{"key":"humanoid","displayName":"Humanoid","skillKey":"skill.medicine","defaultComponents":[]},{"key":"monstrosity","displayName":"Monstrosity","skillKey":"skill.survival","defaultComponents":[]},{"key":"ooze","displayName":"Ooze","skillKey":"skill.nature","defaultComponents":[]},{"key":"plant","displayName":"Plant","skillKey":"skill.nature","defaultComponents":[]},{"key":"undead","displayName":"Undead","skillKey":"skill.medicine","defaultComponents":[]}]}
            """);
        // Use the actual canonical creature taxonomy and attached meal policies.
        File.Copy(Path.Combine(ContentRoot(), "first-party-001", "native", "creature-types.json"),
            Path.Combine(root, "native", "creature-types.json"));
        File.Copy(Path.Combine(ContentRoot(), "first-party-001", "native", "items", "monster-meals.json"),
            Path.Combine(root, "native", "monster-meals.json"));
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _cutDefinition = NativeWildCookingCatalog.Cut(_catalog)!;
        Assert.NotNull(_cutDefinition);
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "cook", 4, Guid.NewGuid(),
            new(ProcedureId: NativeWildCookingProcedure.ProcedureId));
        var actor = new NativeCraftingParticipant("cook", 4,
            new(_catalog.RulesetId, _catalog.Fingerprint,
                new Dictionary<string, int> { ["strength"] = 14, ["dexterity"] = 10,
                    ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 10 },
                [], Skills: new Dictionary<string, NativeSkillTraining>()),
            new Dictionary<string, NativeCompetencyTrainingState> { ["competency.cooking"] = new(2, false) },
            "cook-proof");
        _cutRequest = new(_catalog.RulesetId, _catalog.Fingerprint, Guid.NewGuid(),
            "creature-occurrence", "cook", 4, "harvest-check");
        _cutAuthority = new(new(new(Ref("creature.fixture"), "creature-occurrence", ["creature-type.plant"], "Large",
            2, Start.AddMinutes(-20), Facts: new("5", ["piercing", "acid"],
                [new(NativeHarvestedCharacteristicKind.Movement, "climb", 30),
                    new(NativeHarvestedCharacteristicKind.Resistance, "acid", 25)])), actor, _cutDefinition, "harvest-occurrence",
            Start.AddMinutes(-15), Start.AddMinutes(-5),
            new("harvest-check", "skill.nature", "wisdom", NativeRollMode.Normal, 12),
            "harvest-proof", true, true, false));
        var prepared = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, prepared.Status);
        _evidence.Receipt = prepared.Receipt!;
        _authority = new(new(_catalog.RulesetId, _catalog.Fingerprint, "cook", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["cook"] = actor },
            new Dictionary<string, NativeCraftingHolding> { ["cut"] = new("cut", _cutDefinition, 1) },
            new HashSet<Guid>(), [new("cook", "cook")],
            Inputs: Inputs(), Contributions: Contributions(),
            ExistingItems: [new("cut", 1, new("harvest-occurrence", _cutDefinition, 1,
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
        var native = NativeWildCookingCatalog.Meal(_catalog)!;
        Assert.Equal(native.Definition, product.Definition);
        Assert.Equal(native.QualityPropertyDefinition, product.Properties.Single(p => p.PropertyId == "wild-cooking-quality").Definition);
        Assert.Equal(native.SourcePropertyDefinition, product.Properties.Single(p => p.PropertyId == "wild-cooking-source").Definition);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingOutcome>(
            product.Properties.Single(p => p.PropertyId == "wild-cooking-quality").Value!.Value, out var outcome));
        Assert.Equal(new NativeWildCookingOutcome(successes, quality), outcome);
        var originProperty = product.Properties.Single(p => p.PropertyId == "wild-cooking-source");
        Assert.Equal("harvest-occurrence", originProperty.SourceOccurrenceId);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealSource>(
            originProperty.Value!.Value, out var origin));
        Assert.Equal("creature.fixture", origin!.SourceCreatureId);
        Assert.Equal(_cutDefinition, origin.CutDefinition);
        Assert.Equal(NativeMonsterCutQuality.Prime, origin.CutQuality);
        Assert.Equal(3, origin.PortionEntitlement);
        Assert.Equal("creature-occurrence", origin.HarvestReceipt.Source.CreatureOccurrenceId);
        Assert.Equal(_cutRequest.OperationId, origin.HarvestReceipt.OperationId);
        Assert.Equal("skill.nature", origin.HarvestReceipt.Check.SkillId);
        Assert.Equal("5", origin.HarvestReceipt.Source.Facts!.ChallengeRating);
        Assert.Equal(["piercing", "acid"], origin.HarvestReceipt.Source.Facts.DamageTypes);
        var benefitProperty = product.Properties.Single(p => p.PropertyId == "wild-cooking-benefits");
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealBenefits>(
            benefitProperty.Value!.Value, out var benefits));
        Assert.Equal("harvest-occurrence", benefitProperty.SourceOccurrenceId);
        Assert.Equal(new NativeWildCookingDigestiveDie("acid", 6), benefits!.DigestiveDie);
        Assert.Equal("creature-type.plant", Assert.Single(benefits.CreatureTypeBenefits).CreatureType.DefinitionId);
        Assert.Equal(NativeWildCookingCatalog.TypeBenefit(_catalog, "creature-type.plant"), benefits.CreatureTypeBenefits[0].CreatureType);
        Assert.Equal(new NativeHarvestedCharacteristic(NativeHarvestedCharacteristicKind.Movement, "climb", 30),
            benefits.PrimeBenefit!.Characteristic);
        Assert.True(benefits.PrimeBenefit.RequiresExistingMovementMode);
        Assert.True(benefits.PrimeBenefit.RequiresHigherConsumerValue);
        Assert.Equal(quality == NativeWildCookingQuality.Enhanced ? 5m : (decimal?)null, benefits.EnhancedHealingHitPoints);
        Assert.False(benefits.EnhancedHealingApplicationRequiresResolution);
        Assert.Equal("harvest-check", origin.HarvestReceipt.Check.EventId);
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
        var hidden = NativeMealVisibility.Project(product, 0, new HashSet<string>(),
            new HashSet<string>(), new HashSet<NativeMealEffectDisclosure>())!;
        Assert.Empty(hidden.Shared);
        Assert.Empty(hidden.Individual);
        Assert.NotEmpty(NativeMealPortions.PropertiesFor(product, 0)!.Shared);
        var visible = NativeMealVisibility.Project(product, 0,
            new HashSet<string> { "wild-cooking-quality", "portion-first" },
            new HashSet<string>(), new HashSet<NativeMealEffectDisclosure>())!;
        Assert.Single(visible.Shared);
        Assert.Single(visible.Individual);
        Assert.Equal(product, selection.Batch);
    }

    [Theory]
    [InlineData("Tiny", null, 0)]
    [InlineData("Small", null, 1)]
    [InlineData("Medium", null, 2)]
    [InlineData("Large", null, 3)]
    [InlineData("Huge", null, 4)]
    [InlineData("Gargantuan", 20, 5)]
    [InlineData("Gargantuan", 30, 7)]
    [InlineData("Gargantuan", null, null)]
    [InlineData("Gargantuan", 23, null)]
    public void PortionsFollowApprovedSizePolicyWithoutGuessingUnknownSpace(string size, int? side, int? expected) =>
        Assert.Equal(expected, NativeHarvestingCuts.Portions(size, side));

    [Theory]
    [InlineData(11, NativeMonsterCutQuality.Prime)]
    [InlineData(10, NativeMonsterCutQuality.Basic)]
    public void HarvestingOwnsNativeCutCheckAndBothQualityResults(int die, NativeMonsterCutQuality quality)
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with { Check = context.Check with { First = die } };
        var plan = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(12, plan.Receipt!.Dc);
        Assert.Equal(die + 1, plan.Receipt.Total);
        Assert.Equal(quality, plan.Receipt.Quality);
        Assert.Equal(3, plan.Receipt.Portions);
        Assert.True(NativeHarvestingCuts.Valid(plan.Receipt));
        _evidence.Receipt = plan.Receipt;
        Assert.Equal(NativeCraftingPlanStatus.Resolved, Run().Status);
    }

    [Fact]
    public void EitherVerifiedCreatureTypeCanSupplyItsExistingSkill()
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with {
            Source = context.Source with { CreatureTypeIds = ["creature-type.plant", "creature-type.giant"] },
            Check = context.Check with { SkillId = "skill.medicine", Ability = "strength", First = 10 } };
        var plan = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(NativeMonsterCutQuality.Prime, plan.Receipt!.Quality);
    }

    [Theory]
    [InlineData("stale-creature")]
    [InlineData("too-late")]
    [InlineData("wrong-duration")]
    [InlineData("wrong-skill")]
    [InlineData("wrong-event")]
    [InlineData("reused-cut")]
    [InlineData("reused-check")]
    [InlineData("committed")]
    [InlineData("unknown-size")]
    [InlineData("wrong-revision")]
    [InlineData("wrong-cut-definition")]
    public void HarvestingRejectsUnverifiedIneligibleOrRepeatedPreparation(string scenario)
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = scenario switch {
            "stale-creature" => context with { Source = context.Source with { CreatureOccurrenceId = "other" } },
            "too-late" => context with { Source = context.Source with { DiedAt = Start.AddMinutes(-26) } },
            "wrong-duration" => context with { CompletedAt = Start },
            "wrong-skill" => context with { Check = context.Check with { SkillId = "skill.athletics" } },
            "wrong-event" => context with { Check = context.Check with { EventId = "other" } },
            "reused-cut" => context with { CutAvailable = false },
            "reused-check" => context with { CheckAvailable = false },
            "committed" => context with { OperationAlreadyCommitted = true },
            "unknown-size" => context with { Source = context.Source with { CreatureSize = "Gargantuan" } },
            "wrong-revision" => context with { Actor = context.Actor with { StateRevision = 3 } },
            "wrong-cut-definition" => context with { CutDefinition = Ref("item.raw-meat") },
            _ => context
        };
        var plan = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Null(plan.Receipt);
        if (scenario == "committed") Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, plan.Status);
    }

    [Fact]
    public void ActualCatalogProvidesInventoryCompatibleCutAndMealIdentities()
    {
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(ContentRoot(), "first-party-001"));
        var cut = NativeWildCookingCatalog.Cut(catalog);
        var meal = NativeWildCookingCatalog.Meal(catalog);
        Assert.NotNull(cut);
        Assert.NotNull(meal);
        Assert.Equal(catalog.Fingerprint, cut.Revision);
        Assert.Equal(catalog.Fingerprint, meal.Definition.Revision);
        Assert.Empty(meal.OtherProperties);
        Assert.Empty(meal.Derivations);
        Assert.NotNull(NativeWildCookingCatalog.BenefitProperty(catalog));
        foreach (var type in new[] { "creature-type.aberration", "creature-type.beast", "creature-type.celestial", "creature-type.construct", "creature-type.dragon", "creature-type.elemental", "creature-type.fey", "creature-type.fiend", "creature-type.giant", "creature-type.humanoid", "creature-type.monstrosity", "creature-type.ooze", "creature-type.plant", "creature-type.undead" })
            Assert.NotNull(NativeWildCookingCatalog.TypeBenefit(catalog, type));
        foreach (var type in new[] { "creature-type.outsider", "creature-type.magical-beast", "creature-type.vermin" })
        {
            Assert.True(catalog.TryGetById(type, out var existingType));
            Assert.Equal("creatureType", existingType!.Category);
            Assert.Null(NativeWildCookingCatalog.TypeBenefit(catalog, type));
        }
        Assert.Null(NativeWildCookingCatalog.TypeBenefit(catalog, "plant"));
        Assert.Equal(0, catalog.Search("item-property.monster-meal-type-", "item-property").Total);
        var baseProjection = new NativeCreatureProjector(catalog).Project("monster.ankheg");
        Assert.Equal("partial", baseProjection.Status);
        Assert.Equal("2", baseProjection.ChallengeRating);
        Assert.Equal(30, baseProjection.Values["movement.walk"].Value);
        Assert.Equal(10, baseProjection.Values["movement.burrow"].Value);
        Assert.Equal(2, baseProjection.Values["ability.constitution.modifier"].Value);
        // No automatic conversion from this partial stat-block projection to
        // an authenticated, complete effective creature occurrence snapshot.
        var inventory = NativeInventoryResolver.Project(catalog, [
            new("cut", cut.DefinitionId, 1, true, false, false),
            new("meal", meal.Definition.DefinitionId, 3, true, false, false)
        ]);
        Assert.Equal("harvest-component", inventory.Items[0].InventoryCategory);
        Assert.Equal("food", inventory.Items[1].InventoryCategory);
        Assert.Null(inventory.CarriedWeightPounds);
        Assert.All(inventory.Items, item => Assert.Null(item.UnitWeightPounds));
    }

    [Theory]
    [InlineData("creature-type.aberration", "skill.arcana")]
    [InlineData("creature-type.beast", "skill.survival")]
    [InlineData("creature-type.celestial", "skill.religion")]
    [InlineData("creature-type.construct", "skill.investigation")]
    [InlineData("creature-type.dragon", "skill.survival")]
    [InlineData("creature-type.elemental", "skill.arcana")]
    [InlineData("creature-type.fey", "skill.arcana")]
    [InlineData("creature-type.fiend", "skill.religion")]
    [InlineData("creature-type.giant", "skill.medicine")]
    [InlineData("creature-type.humanoid", "skill.medicine")]
    [InlineData("creature-type.monstrosity", "skill.survival")]
    [InlineData("creature-type.ooze", "skill.nature")]
    [InlineData("creature-type.plant", "skill.nature")]
    [InlineData("creature-type.undead", "skill.medicine")]
    public void EveryReferenceTypeProducesItsExactNativeBenefitThroughFoundation(string type, string skill)
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with {
            Source = context.Source with {
                CreatureTypeIds = [type],
                Facts = context.Source.Facts! with { HitDieSides = 10, ConstitutionModifier = 3 }
            },
            Check = context.Check with { SkillId = skill }
        };
        var prepared = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, prepared.Status);
        _evidence.Receipt = prepared.Receipt!;
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        var property = Assert.Single(Assert.Single(plan.Products).Properties.Where(p => p.PropertyId == "wild-cooking-benefits"));
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealBenefits>(property.Value!.Value, out var benefits));
        var selected = Assert.Single(benefits!.CreatureTypeBenefits);
        Assert.Equal(type, selected.CreatureType.DefinitionId);
        Assert.Equal(NativeWildCookingCatalog.TypeBenefit(_catalog, type), selected.CreatureType);
        Assert.Equal(type == "creature-type.beast" ? new NativeWildCookingBeastBenefit(2, 10, 3) : null,
            selected.BeastTemporaryHitPoints);
    }

    [Fact]
    public void PrimeMealPreservesActualNativeResistancePercentage()
    {
        var chosen = new NativeHarvestedCharacteristic(NativeHarvestedCharacteristicKind.Resistance, "acid", 25);
        _evidence.Choices = new(["creature-type.plant"], "acid", chosen);
        var meal = Assert.Single(Run().Products);
        var property = Assert.Single(meal.Properties.Where(p => p.PropertyId == "wild-cooking-benefits"));
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealBenefits>(
            property.Value!.Value, out var benefits));
        Assert.Equal(chosen, benefits!.PrimeBenefit!.Characteristic);
        _evidence.Choices = new(["creature-type.plant"], "acid", chosen with { Value = 50 });
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Run().Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(100)]
    public void ResistanceSnapshotCannotDiscardOrInventMagnitude(int? magnitude)
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with { Source = context.Source with {
            Facts = context.Source.Facts! with { Characteristics = [
                new(NativeHarvestedCharacteristicKind.Resistance, "acid", magnitude)
            ] }
        } };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority).Status);
    }

    [Fact]
    public void BeastRequiresActualHitDieAndConstitutionEvidence()
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with {
            Source = context.Source with { CreatureTypeIds = ["creature-type.beast"] },
            Check = context.Check with { SkillId = "skill.survival" }
        };
        var prepared = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, prepared.Status);
        _evidence.Receipt = prepared.Receipt!;
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.Resources);
    }

    [Theory]
    [InlineData(3, true, true)]
    [InlineData(0, true, false)]
    [InlineData(2, false, false)]
    public void SourceDependentBenefitUsesExactAuthoredDicePolicy(int count, bool includeModifier, bool resolves)
    {
        // Synthetic policy variations verify the source of truth, not new
        // first-party balance. Keep the historical verified cut unchanged.
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with {
            Source = context.Source with {
                CreatureTypeIds = ["creature-type.beast"],
                Facts = context.Source.Facts! with { HitDieSides = 10, ConstitutionModifier = 3 }
            },
            Check = context.Check with { SkillId = "skill.survival" }
        };
        var prepared = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, prepared.Status);
        var receipt = prepared.Receipt!;
        var path = Path.Combine(_directory, "first-party-001", "native", "creature-types.json");
        var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var beast = root["entries"]!.AsArray().Single(e =>
            e!["id"]!.GetValue<string>() == "creature-type.beast")!;
        var policy = beast["wildCookingMealBenefit"]!.AsObject();
        policy["dice"]!["count"] = count;
        if (!includeModifier) policy.Remove("modifierFrom");
        File.WriteAllText(path, root.ToJsonString());
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        var choices = new NativeWildCookingBenefitChoices(["creature-type.beast"], "acid",
            receipt.Source.Facts!.Characteristics![0]);
        var benefit = NativeWildCookingBenefits.Resolve(catalog, receipt,
            new(2, NativeWildCookingQuality.Standard), choices);
        if (!resolves) Assert.Null(benefit);
        else
        {
            Assert.NotNull(benefit);
            Assert.Equal(new NativeWildCookingBeastBenefit(count, 10, 3),
                Assert.Single(benefit!.CreatureTypeBenefits).BeastTemporaryHitPoints);
        }
    }

    [Theory]
    [InlineData("creature-type.outsider")]
    [InlineData("creature-type.magical-beast")]
    [InlineData("creature-type.vermin")]
    public void AdditionalNativeTypeDoesNotInheritUnapprovedReferenceBenefits(string type)
    {
        var receipt = _evidence.Receipt;
        var facts = receipt.Source.Facts!;
        Assert.Null(NativeWildCookingBenefits.Resolve(_catalog,
            receipt with { Source = receipt.Source with { CreatureTypeIds = [type] } },
            new(2, NativeWildCookingQuality.Standard), new([type], "acid", facts.Characteristics![0])));
    }

    [Theory]
    [InlineData("1/8", 4)]
    [InlineData("1/4", 4)]
    [InlineData("1/2", 4)]
    [InlineData("4", 4)]
    [InlineData("5", 6)]
    [InlineData("10", 6)]
    [InlineData("11", null)]
    [InlineData("12", 8)]
    [InlineData("16", 8)]
    [InlineData("17", 10)]
    [InlineData("19", 10)]
    [InlineData("20", null)]
    [InlineData("21", 12)]
    [InlineData("24", 12)]
    [InlineData("25", null)]
    [InlineData("26", 20)]
    [InlineData("30", 20)]
    [InlineData("31", null)]
    [InlineData("unknown", null)]
    public void DigestiveDieDoesNotInventBoundaryDecisions(string cr, int? expected) =>
        Assert.Equal(expected, NativeWildCookingBenefits.DigestiveDieSides(cr));

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    public void DualTypeMealBenefitsFollowVerifiedCutQuality(int preparationDie, bool prime)
    {
        var context = _cutAuthority.Context;
        _cutAuthority.Context = context with {
            Source = context.Source with { CreatureTypeIds = ["creature-type.plant", "creature-type.fey"] },
            Check = context.Check with { First = preparationDie - 1 }
        };
        // Wisdom modifier +1. Prime requires total >=12.
        var prepared = NativeHarvestingCuts.Resolve(_catalog, _cutRequest, _cutAuthority);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, prepared.Status);
        _evidence.Receipt = prepared.Receipt!;
        Assert.Equal(prime ? NativeMonsterCutQuality.Prime : NativeMonsterCutQuality.Basic, prepared.Receipt!.Quality);
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        var product = Assert.Single(plan.Products);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealBenefits>(
            product.Properties.Single(p => p.PropertyId == "wild-cooking-benefits").Value!.Value, out var benefits));
        Assert.Equal(prime ? new[] { "creature-type.fey", "creature-type.plant" } : new[] { "creature-type.plant" },
            benefits!.CreatureTypeBenefits.Select(t => t.CreatureType.DefinitionId));
        Assert.Equal(prime, benefits.PrimeBenefit is not null);
    }

    [Fact]
    public void FractionalEnhancedHealingPreservesSourceMagnitudeForDeferredApplication()
    {
        var receipt = _evidence.Receipt;
        _evidence.Receipt = receipt with { Source = receipt.Source with {
            Facts = receipt.Source.Facts! with { ChallengeRating = "1/2" }
        } };
        _authority.Context = _authority.Context with { Inputs = Inputs(20) };
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        var product = Assert.Single(plan.Products);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeWildCookingMealBenefits>(
            product.Properties.Single(p => p.PropertyId == "wild-cooking-benefits").Value!.Value, out var benefits));
        Assert.Equal(0.5m, benefits!.EnhancedHealingHitPoints);
        Assert.True(benefits.EnhancedHealingApplicationRequiresResolution);
        Assert.Equal(4, benefits.DigestiveDie.Sides);
    }

    [Theory]
    [InlineData("missing-facts")]
    [InlineData("missing-damage-types")]
    [InlineData("wrong-damage-type")]
    [InlineData("unknown-type")]
    [InlineData("wrong-prime-value")]
    [InlineData("missing-prime-selection")]
    [InlineData("ambiguous-cr")]
    [InlineData("duplicate-reserved")]
    [InlineData("wrong-meal-definition")]
    [InlineData("wrong-quality-definition")]
    [InlineData("wrong-source-definition")]
    public void UnsupportedOrUnverifiedBenefitsCannotPublishMeal(string scenario)
    {
        var receipt = _evidence.Receipt;
        var facts = receipt.Source.Facts!;
        switch (scenario)
        {
            case "missing-facts": receipt = receipt with { Source = receipt.Source with { Facts = null } }; break;
            case "missing-damage-types": receipt = receipt with { Source = receipt.Source with { Facts = facts with { DamageTypes = null } } }; break;
            case "ambiguous-cr": receipt = receipt with { Source = receipt.Source with { Facts = facts with { ChallengeRating = "11" } } }; break;
            case "wrong-damage-type":
                _evidence.Choices = new(["creature-type.plant"], "fire", facts.Characteristics![0]); break;
            case "unknown-type":
                _evidence.Choices = new(["creature-type.fey"], "acid", facts.Characteristics![0]); break;
            case "wrong-prime-value":
                _evidence.Choices = new(["creature-type.plant"], "acid", new(NativeHarvestedCharacteristicKind.Movement, "climb", 60)); break;
            case "missing-prime-selection":
                _evidence.Choices = new(["creature-type.plant"], "acid"); break;
            case "duplicate-reserved": _evidence.DuplicateBenefit = true; break;
            case "wrong-meal-definition": _evidence.InvalidDefinition = "meal"; break;
            case "wrong-quality-definition": _evidence.InvalidDefinition = "quality"; break;
            case "wrong-source-definition": _evidence.InvalidDefinition = "source"; break;
        }
        _evidence.Receipt = receipt;
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.Resources);
        Assert.Null(plan.NextActivity);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AssistantContributionIsIndependentlyVerifiedForTheAssignedCheck(bool authorized)
    {
        var cook = _authority.Context.Participants["cook"];
        var helper = cook with { CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-proof" };
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["cook"] = cook, ["helper"] = helper },
            Roles = [new("cook", "cook"), new("assistant", "helper")],
            Contributions = [.. Contributions(), new("root", "assist-2", "assistant", "helper", "assist-proof")]
        };
        _evidence.AssistanceAuthorized = authorized;
        var plan = Run(_request with { ParticipantRevisions = [new("helper", 7)] });
        Assert.Equal(authorized ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Equal(2, _evidence.WindowParticipants);
        Assert.Equal(["helper"], _evidence.ObservedAssistants);
        if (authorized)
        {
            Assert.Equal("standard-monster-meal", plan.Outcome);
            Assert.Single(plan.Products);
        }
        else
        {
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.Products);
        }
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
    [InlineData("wrong-cut-occurrence")]
    [InlineData("modified-cut-receipt")]
    [InlineData("cooking-before-preparation")]
    [InlineData("reused-harvest-check")]
    [InlineData("stacked-cut")]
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
            case "wrong-performer": inputs[3] = inputs[3] with { CharacterId = "creature-type.outsider" }; break;
            case "extra-check":
                inputs = [.. inputs, Check("check-4", "cook", new("skill.athletics", "wisdom", NativeRollMode.Normal, 20, null, 12))];
                break;
            case "alternative-ability-fails":
                inputs[3] = Check("check-2", "cook", new("skill.athletics", "intelligence", NativeRollMode.Normal, 11, null, 12));
                break;
            case "insufficient-cut":
                _authority.Context = _authority.Context with {
                    Holdings = new Dictionary<string, NativeCraftingHolding> { ["cut"] = new("cut", _cutDefinition, 0) },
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
            case "wrong-cut-occurrence":
                _evidence.Receipt = _evidence.Receipt with { CutOccurrenceId = "other-cut" };
                break;
            case "modified-cut-receipt":
                _evidence.Receipt = _evidence.Receipt with { Portions = 50 };
                break;
            case "cooking-before-preparation":
                inputs[1] = inputs[1] with { Value = NativeCraftingRecipeDefinitionCodec.Encode(
                    new NativeWildCookingWindow(Start.AddMinutes(-10), Start.AddMinutes(50))) };
                break;
            case "reused-harvest-check":
                inputs[2] = inputs[2] with { EventId = _cutRequest.CheckEventId };
                break;
            case "stacked-cut":
                _authority.Context = _authority.Context with {
                    Holdings = new Dictionary<string, NativeCraftingHolding> { ["cut"] = new("cut", _cutDefinition, 2) },
                    ExistingItems = [] };
                break;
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
    public void CheckEvidenceMustMatchTheExactCutAndWorkContext()
    {
        var inputs = Inputs();
        inputs[2] = inputs[2] with { Context = new(MechanicalContext: JsonSerializer.SerializeToElement(
            new { procedure = NativeWildCookingProcedure.ProcedureId, cutOccurrenceId = "other" })) };
        _authority.Context = _authority.Context with { Inputs = inputs };
        var plan = Run();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.Resources);
    }

    [Fact]
    public void SharedCheckArithmeticPreservesCallerQualificationAndSelectedDie()
    {
        var actor = _authority.Context.Participants["cook"];
        var recipe = NativeRecipeCookingChecks.Total(_catalog, actor, "strength",
            new(NativeRollMode.Advantage, 4, 8));
        var common = NativeCraftingCheckArithmetic.Competency(_catalog, actor, "competency.cooking",
            "strength", NativeRollMode.Advantage, 4, 8);
        Assert.NotNull(common);
        Assert.Equal(8, common.Value.SelectedDie);
        Assert.Equal(12, common.Value.Total);
        Assert.Equal(recipe, common.Value.Total);
        var untrained = NativeCraftingCheckArithmetic.Skill(_catalog, actor, "skill.athletics",
            "wisdom", NativeRollMode.Normal, 11);
        Assert.Equal(12, untrained!.Value.Total);
        Assert.Null(NativeEnchantingChecks.Total(_catalog, actor, "skill.athletics",
            "wisdom", NativeRollMode.Normal, 11));
    }

    [Fact]
    public void VerifiedSparseCompetencyMapUsesZeroLevelInWildAndRecipeCooking()
    {
        var actor = _authority.Context.Participants["cook"];
        actor = actor with { Competencies = new Dictionary<string, NativeCompetencyTrainingState>() };
        Assert.Equal("satisfied", NativeCompetencyTraining.CheckPrerequisite(_catalog,
            actor.Competencies, new("competency.cooking", 0)).Status);
        Assert.Equal(12, NativeRecipeCookingChecks.Total(_catalog, actor, "strength",
            new(NativeRollMode.Normal, 10)));
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["cook"] = actor },
            Inputs = Inputs()
        };
        // At level zero a roll of 8 plus Strength +2 does not meet DC 12;
        // use a distinct verified roll of 10 for the supported check.
        var inputs = Inputs();
        inputs[2] = Check("check-1", "cook",
            new("competency.cooking", "strength", NativeRollMode.Normal, 10, null, 12));
        _authority.Context = _authority.Context with { Inputs = inputs };
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal("standard-monster-meal", plan.Outcome);
        Assert.Single(plan.Resources);
        Assert.Single(plan.Products);
    }

    [Fact]
    public void OrdinaryProductionHistoryDoesNotRequireQualityDisposition()
    {
        var meal = Assert.Single(Run().Products);
        Assert.NotEmpty(meal.ProductionReceipts!);
        Assert.Empty(meal.Quirks);
        var plan = new NativeCraftingMaterialPlan(NativeCraftingPlanStatus.Resolved,
            [new("use", "holding", 1, 0)], [],
            [new(new("ingredient", "use", "holding", 1), meal.Definition, false, meal, null)]);
        Assert.True(NativeCraftingMaterialDisposition.AuthorizeConsumption(plan,
            _ => throw new InvalidOperationException("Ordinary history is not live quality."),
            _ => throw new InvalidOperationException("Ordinary history does not need a disposition.")));
    }

    [Fact]
    public void IndividualPortionMetadataNeverQualifiesTheSharedBatch()
    {
        _evidence.RequireScopedDestinations = true;
        var item = Assert.Single(_authority.Context.ExistingItems!);
        _authority.Context = _authority.Context with { ExistingItems = [item with {
            Product = item.Product with { Properties = [.. item.Product.Properties,
                new("source-portion", Ref("property.source-portion"), item.Product.ProductId,
                    JsonSerializer.SerializeToElement(new Dictionary<string, object> {
                        ["$mealPortionIndex"] = 0, ["value"] = new { fixture = true }
                    }))] }
        }] };
        var plan = Run();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        var meal = Assert.Single(plan.Products);
        Assert.NotEmpty(NativeMealPortions.PropertiesFor(meal, 0)!.Individual);
        Assert.Empty(NativeMealPortions.PropertiesFor(meal, 1)!.Individual);
        Assert.DoesNotContain(NativeCookingProduction.SharedProjection(meal).Properties,
            p => p.PropertyId == "portion-first");
    }

    [Fact]
    public void IndividualSourcePropertyCannotBecomeBatchWideDerivedProperty()
    {
        var item = Assert.Single(_authority.Context.ExistingItems!);
        var source = item.Product;
        var property = Assert.Single(source.Properties);
        _authority.Context = _authority.Context with { ExistingItems = [item with {
            Product = source with { Properties = [property with {
                Value = JsonSerializer.SerializeToElement(new Dictionary<string, object> {
                    ["$mealPortionIndex"] = 0, ["value"] = new { fixture = true }
                })
            }] }
        }] };
        var plan = Run();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Empty(plan.Products);
        Assert.Empty(plan.Resources);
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
            NativeCraftingRecipeDefinitionCodec.Encode(roll), "cook", actor, key, key, "event-" + key,
            new(MechanicalContext: JsonSerializer.SerializeToElement(new {
                procedure = NativeWildCookingProcedure.ProcedureId, cutHoldingId = "cut",
                cutOccurrenceId = "harvest-occurrence", baseDc = 12, check = key,
                windowEventId = "window", windowStart = Start, windowEnd = Start.AddHours(1)
            })));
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
    private sealed class CutAuthority(NativeHarvestingCutContext context) : INativeHarvestingCutAuthority
    {
        public NativeHarvestingCutContext Context { get; set; } = context;
        public NativeHarvestingCutContext? Load(NativeHarvestingCutRequest request) => Context;
    }
    private sealed class Evidence : INativeWildCookingEvidence
    {
        public NativeHarvestingCutReceipt Receipt { get; set; } = null!;
        public bool Eligible { get; set; } = true;
        public bool WrongSource { get; set; }
        public bool MealKnown { get; set; } = true;
        public bool Destination { get; set; } = true;
        public bool Derivation { get; set; } = true;
        public bool AssistanceAuthorized { get; set; } = true;
        public NativeWildCookingBenefitChoices? Choices { get; set; }
        public bool DuplicateBenefit { get; set; }
        public bool RequireScopedDestinations { get; set; }
        public string? InvalidDefinition { get; set; }
        public int WindowParticipants { get; private set; }
        public List<string> ObservedAssistants { get; } = [];
        public NativeWildCookingCut? Cut(NativeCraftingScope scope, NativeCraftingVerifiedInput selection) =>
            new(WrongSource ? "other-cut" : "cut", Receipt, "cut-holding-proof", Eligible);
        public bool? Window(NativeCraftingScope scope, NativeCraftingVerifiedInput input,
            NativeWildCookingWindow window, IReadOnlyList<NativeCraftingParticipant> participants)
        {
            WindowParticipants = participants.Count;
            return true;
        }
        public bool? Check(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeCraftingVerifiedInput input, NativeWildCookingRoll roll, int baseDc,
            NativeWildCookingWindowContext context, NativeCraftingParticipant performer,
            IReadOnlyList<NativeCraftingParticipant> assistants)
        {
            ObservedAssistants.AddRange(assistants.Select(a => a.CharacterId));
            return baseDc == 12 && roll.Dc == baseDc && (assistants.Count == 0 || AssistanceAuthorized);
        }
        public NativeWildCookingMealDefinition? Meal(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeWildCookingOutcome outcome, string batchId) => MealKnown
            && NativeWildCookingCatalog.Meal(scope.Catalog) is { } native
            ? native with {
                Definition = InvalidDefinition == "meal" ? Ref("item.raw-meat") : native.Definition,
                QualityPropertyDefinition = InvalidDefinition == "quality" ? Ref("property.invalid") : native.QualityPropertyDefinition,
                SourcePropertyDefinition = InvalidDefinition == "source" ? Ref("property.invalid") : native.SourcePropertyDefinition,
                BenefitChoices = Choices ?? new(
                    cut.Quality == NativeMonsterCutQuality.Prime ? cut.Receipt.Source.CreatureTypeIds :
                        [cut.Receipt.Source.CreatureTypeIds[0]], "acid",
                    cut.Quality == NativeMonsterCutQuality.Prime ?
                        cut.Receipt.Source.Facts?.Characteristics?.FirstOrDefault() : null),
                OtherProperties = [new("portion-first", Ref("property.individual"), batchId,
                    JsonSerializer.SerializeToElement(new Dictionary<string, object> {
                        ["$mealPortionIndex"] = 0, ["value"] = new { fixture = true } })),
                    .. (DuplicateBenefit ? new NativeCraftingProperty[] {
                        new("extra-benefit", NativeWildCookingCatalog.BenefitProperty(scope.Catalog)!, batchId,
                            JsonSerializer.SerializeToElement(new { forged = true })) } : [])],
                Derivations = [new("wild-cut-use", "cut-attribute", "meal", "derived-cut-attribute", Ref("property.cut-attribute"))]
            } : null;
        public bool? MealDefinitionEligible(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeWildCookingOutcome outcome, NativeCraftingReference definition) => true;
        public bool? MetadataApplicable(NativeCraftingScope scope, NativeWildCookingCut cut,
            NativeWildCookingOutcome outcome, NativeCraftingProperty property) => true;
        public bool? DestinationEligible(NativeCraftingScope scope, NativeCraftingProperty property,
            NativeCraftingProduct destination) => Destination &&
                (!RequireScopedDestinations || !destination.Properties.Any(p => p.PropertyId == "portion-first"));
        public bool? SourceApplicable(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            NativeCraftingProperty property) => !RequireScopedDestinations ||
                source.Product?.Properties.Any(p => p.PropertyId == "source-portion") != true;
        public bool? DerivationAuthorized(NativeCraftingScope scope, NativeCraftingMaterialBinding source,
            NativeCraftingProperty property, NativeCraftingProduct destination) => Derivation &&
                (!RequireScopedDestinations ||
                    (!destination.Properties.Any(p => p.PropertyId == "portion-first") &&
                        source.Product?.Properties.Any(p => p.PropertyId == "source-portion") != true));
    }

    public void Dispose() => Directory.Delete(_directory, true);
}
