using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEquipmentProfileTests
{
    [Theory]
    [InlineData(-4, 0, -5)]
    [InlineData(-4, 4, -5)]
    [InlineData(-4, 5, -4)]
    [InlineData(0, 0, -1)]
    [InlineData(0, 4, -1)]
    [InlineData(0, 5, 0)]
    [InlineData(0, 7, 0)]
    [InlineData(0, 14, 0)]
    [InlineData(0, 15, 1)]
    [InlineData(0, 24, 1)]
    [InlineData(0, 25, 2)]
    [InlineData(0, 34, 2)]
    [InlineData(0, 35, 3)]
    [InlineData(0, 44, 3)]
    [InlineData(0, 45, 4)]
    [InlineData(0, 54, 4)]
    [InlineData(0, 55, 5)]
    [InlineData(4, 15, 5)]
    [InlineData(4, 25, 6)]
    [InlineData(4, 100, 13)]
    [InlineData(8, 10, 8)]
    [InlineData(-8, 10, -8)]
    [InlineData(10000, 10, 10000)]
    [InlineData(-4, int.MaxValue, 214748360)]
    [InlineData(4, int.MaxValue, 214748368)]
    public void CapacityUsesSignedOrdinalAndStrengthThresholds(int size, int strength, int capacity)
        => Assert.Equal(capacity, NativeEquipmentHandling.Capacity(size, strength));

    [Theory]
    [InlineData(-132, NativeEquipmentHandlingCategory.Light)]
    [InlineData(-1, NativeEquipmentHandlingCategory.Light)]
    [InlineData(0, NativeEquipmentHandlingCategory.Normal)]
    [InlineData(1, NativeEquipmentHandlingCategory.Heavy)]
    [InlineData(2, NativeEquipmentHandlingCategory.Excessive)]
    [InlineData(132, NativeEquipmentHandlingCategory.Excessive)]
    public void HandlingCategoriesDoNotOverflow(int relative, NativeEquipmentHandlingCategory expected)
        => Assert.Equal(expected, NativeEquipmentHandling.Classify(relative));

    [Fact]
    public void StandardProfilesResolveGripAndMasteryWithoutChangingIntrinsicDamage()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var untrained = engine.Resolve(f.Request());
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var sword = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        Assert.Equal(new NativeEquipmentDamageDice(1, 8),
            engine.ResolveStandardAttackProfile(untrained, sword).Dice);
        Assert.Equal(new NativeEquipmentDamageDice(1, 10),
            engine.ResolveStandardAttackProfile(untrained, sword with { HandsUsed = 2 }).Dice);
        Assert.True(engine.ResolveStandardAttackProfile(trained, sword).VersatileBenefit);
        var small = engine.ResolveStandardAttackProfile(trained, sword with
            { SizeIndex = -1, HandsUsed = 2 });
        Assert.Equal(NativeEquipmentHandlingCategory.Heavy, small.Handling!.Handling);
        Assert.False(small.VersatileBenefit);
        Assert.Equal(new NativeEquipmentDamageDice(1, 8), small.Dice);
        Assert.Equal("insufficient-hands",
            engine.ResolveStandardAttackProfile(trained, sword with { SizeIndex = -1 }).Status);
        Assert.Equal("unusable",
            engine.ResolveStandardAttackProfile(trained, sword with { SizeIndex = -2 }).Status);
        Assert.Equal("invalid-attack-ability",
            engine.ResolveStandardAttackProfile(trained, sword with { Ability = "dexterity" }).Status);
        Assert.Equal("piercing",
            engine.ResolveStandardAttackProfile(trained, sword with { DamageType = "piercing" }).DamageType);
        Assert.Equal("out-of-range",
            engine.ResolveStandardAttackProfile(trained, sword with { DistanceFeet = 6 }).Status);
    }

    [Fact]
    public void InheritedBowPolicyAndRangeDoNotDependOnStrengthScaling()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var bow = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 18, 2,
            DistanceFeet: 120);
        var result = engine.ResolveStandardAttackProfile(trained, bow);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeEquipmentHandlingCategory.Light, result.Handling!.Handling);
        Assert.Equal(2, result.Handling.RequiredHands);
        Assert.Equal(120m, result.NormalRangeFeet);
        Assert.Equal(320m, result.MaximumRangeFeet);
        Assert.Equal("normal", result.DistanceBand);
        Assert.Equal("insufficient-hands",
            engine.ResolveStandardAttackProfile(trained, bow with { HandsUsed = 1 }).Status);
        Assert.Equal("unusable",
            engine.ResolveStandardAttackProfile(trained, bow with { SizeIndex = -4 }).Status);
    }

    [Fact]
    public void ConflictingPoliciesFailClosedAndTypeOverrideWins()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        Assert.Equal("unresolved-handling-policy",
            engine.AssessStandardHandling("equipment.weapon.conflict", 0, 10, 2).Status);
        var explicitType = engine.AssessStandardHandling("equipment.weapon.override", 0, 10, 1);
        Assert.Equal("resolved", explicitType.Status);
        Assert.Equal(1, explicitType.RequiredHands);
        Assert.Equal("resolved",
            engine.AssessStandardHandling("equipment.weapon.sword", 5, 10, 1).Status);
        Assert.Null(NativeEquipmentHandling.Capacity(int.MaxValue, 15));
        Assert.Null(NativeEquipmentHandling.Capacity(0, -1));
    }

    [Fact]
    public void ProfileMinimumsAndNonDamagingControlRemainDistinct()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(f.Request());
        var net = engine.ResolveStandardAttackProfile(projection, new("equipment.weapon.net",
            0, 10, 1, DistanceFeet: 10));
        Assert.Equal("control-effect-integration-pending", net.Status);
        Assert.Equal("touch", net.Defense);
        Assert.Equal("long", net.DistanceBand);
        Assert.Null(net.Dice);
        Assert.Null(net.FlatDamage);
        Assert.Equal("trait.equipment.entangling", net.EffectTraitId);
        var mixed = new NativeStandardEquipmentAttackRequest("equipment.weapon.mixed", 0, 10, 1,
            NaturalReachFeet: 5);
        Assert.Equal("unresolved-attack-profile",
            engine.ResolveStandardAttackProfile(projection, mixed).Status);
        Assert.Equal("insufficient-hands",
            engine.ResolveStandardAttackProfile(projection, mixed with { ProfileId = "projectile" }).Status);
        Assert.Equal("resolved",
            engine.ResolveStandardAttackProfile(projection, mixed with { ProfileId = "melee" }).Status);
        Assert.Equal("operation-mode-integration-pending",
            engine.ResolveStandardAttackProfile(projection, mixed with
            { ProfileId = "melee", OperatingMode = "combined", HandsUsed = 2 }).Status);
    }

    [Fact]
    public void IntegratedAmmunitionRequiresPreparationHandsButSeparateReloadDoesNot()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(f.Request());
        var sling = new NativeStandardEquipmentAttackRequest("equipment.weapon.sling", 0, 10, 1);
        Assert.Equal("insufficient-ammunition-hands",
            engine.ResolveStandardAttackProfile(projection, sling).Status);
        Assert.Equal("resolved",
            engine.ResolveStandardAttackProfile(projection, sling with { HandsUsed = 2 }).Status);
        var crossbow = engine.ResolveStandardAttackProfile(projection,
            new("equipment.weapon.crossbow", 0, 10, 1));
        Assert.Equal("resolved", crossbow.Status);
        Assert.Equal(1, crossbow.Handling!.RequiredHands);
        // Reference resolution does not assert a loaded bolt or authorize reloading.
        Assert.NotNull(crossbow.Ammunition);
    }

    [Fact]
    public void ConditionalMartialTrainingUsesActualRelativeLightOrIntrinsicFinesse()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.conditional", "one")));
        Assert.Equal("resolved", projection.Status);
        Assert.Null(engine.Covers(projection, "equipment.weapon.sword").TrainingLevel);
        Assert.Equal(1, engine.Covers(projection, "equipment.weapon.finesse").TrainingLevel);
        Assert.Equal(0, engine.Covers(projection, "equipment.weapon.sling").TrainingLevel);
        var sword = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5);
        Assert.Equal(0, engine.ResolveStandardAttackProfile(projection, sword).Training!.Coverage.TrainingLevel);
        Assert.Equal(0, engine.ResolveStandardAttackProfile(projection,
            sword with { Strength = 14 }).Training!.Coverage.TrainingLevel);
        Assert.Equal(1, engine.ResolveStandardAttackProfile(projection,
            sword with { Strength = 15 }).Training!.Coverage.TrainingLevel);
        var crossbow = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow", 0, 10, 1);
        Assert.Equal(1, engine.ResolveStandardAttackProfile(projection, crossbow).Training!.Coverage.TrainingLevel);
        Assert.Equal(0, engine.ResolveStandardAttackProfile(projection,
            crossbow with { SizeIndex = -1, HandsUsed = 2 }).Training!.Coverage.TrainingLevel);
        Assert.Equal(1, engine.ResolveStandardAttackProfile(projection,
            sword with { EquipmentTypeId = "equipment.weapon.finesse", Ability = "dexterity" })
            .Training!.Coverage.TrainingLevel);
    }

    [Theory]
    [InlineData(34, 2, "unusable", NativeEquipmentHandlingCategory.Excessive)]
    [InlineData(35, 1, "insufficient-hands", NativeEquipmentHandlingCategory.Heavy)]
    [InlineData(35, 2, "resolved", NativeEquipmentHandlingCategory.Heavy)]
    [InlineData(44, 2, "resolved", NativeEquipmentHandlingCategory.Heavy)]
    [InlineData(45, 1, "resolved", NativeEquipmentHandlingCategory.Normal)]
    [InlineData(54, 1, "resolved", NativeEquipmentHandlingCategory.Normal)]
    [InlineData(55, 1, "resolved", NativeEquipmentHandlingCategory.Light)]
    public void ExceptionalStrengthResolvesActualBulkWithoutChangingItemStatistics(
        int strength, int hands, string status, NativeEquipmentHandlingCategory handling)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(f.Request());
        var item = new NativeVerifiedEquipmentItem("holding", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            4, 40m, true);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0,
            strength, hands, NaturalReachFeet: 5, DistanceFeet: 5);
        var result = engine.ResolveVerifiedItemAttackProfile(projection, item, request);
        Assert.Equal(status, result.Status);
        Assert.Equal(handling, result.Profile!.Handling!.Handling);
        Assert.Equal((sbyte)4, result.Profile.Handling.Bulk);
        Assert.Equal(40m, result.Profile.Handling.ActualWeightPounds);
    }

    [Fact]
    public void ActualItemPhysicalCompositionAndRetainedTraitsUseOneTrainingResolution()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.conditional", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("holding", 3, Ref("item.sword"), -1, 4m, true);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5);
        var result = engine.ResolveVerifiedItemAttackProfile(projection, item, request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal("holding", result.HoldingId);
        Assert.Equal(3L, result.Revision);
        Assert.Equal((sbyte)-1, result.Profile!.Handling!.Bulk);
        Assert.Equal(3m, result.Profile.Handling.StandardWeightPounds);
        Assert.Equal(4m, result.Profile.Handling.ActualWeightPounds);
        Assert.Equal(1, result.Profile.Training!.Coverage.TrainingLevel);
        Assert.Equal(new NativeEquipmentDamageDice(1, 8), result.Profile.Dice);
        var normal = engine.ResolveVerifiedItemAttackProfile(projection, item with { Bulk = 0 }, request);
        Assert.Equal(0, normal.Profile!.Training!.Coverage.TrainingLevel);

        var product = new NativeCraftingProduct("product", item.Definition, 1,
            NativeCraftingProductKind.Final,
            [new NativeCraftingProperty("retained-finesse", Ref("trait.equipment.finesse"), "forge")], []);
        var crafted = new NativeCraftingExistingItem(item.HoldingId, item.Revision, product);
        var enhanced = item with { Bulk = 0, CraftedItem = crafted };
        var finesse = engine.ResolveVerifiedItemAttackProfile(projection, enhanced,
            request with { Ability = "dexterity" });
        Assert.Equal("resolved", finesse.Status);
        Assert.Equal(1, finesse.Profile!.Training!.Coverage.TrainingLevel);
        Assert.Equal("dexterity", finesse.Profile.GoverningAbility);
        var lost = engine.ResolveVerifiedItemAttackProfile(projection,
            enhanced with { CraftedItem = crafted with { Product = product with { Properties = [] } } },
            request);
        Assert.Equal(0, lost.Profile!.Training!.Coverage.TrainingLevel);

        Assert.Equal("unresolved-actual-equipment-holding",
            engine.ResolveVerifiedItemAttackProfile(projection, enhanced with { Revision = 4 }, request).Status);
        Assert.Equal("equipment-profile-composition-pending",
            engine.ResolveVerifiedItemAttackProfile(projection, item with { BaseProfilesAndPolicyVerified = false }, request).Status);
        Assert.Equal("equipment-profile-composition-pending",
            engine.ResolveVerifiedItemAttackProfile(projection, item with { Definition = Ref("item.modified-sword") }, request).Status);
        Assert.Equal("unresolved-actual-equipment",
            engine.ResolveVerifiedItemAttackProfile(projection, item with
            { Definition = item.Definition with { Revision = "stale" } }, request).Status);
    }

    private sealed class EquipmentLightOwner(NativePersonalLightEvidence evidence) : INativePersonalLightReadAuthority
    {
        internal NativePersonalLightEvidence Current = evidence;
        public NativePersonalLightEvidence? Load(NativePersonalLightScope scope) => Current;
    }

    [Fact]
    public void CanonicalLightTraitUsesActualEquipmentGrantRoutesAndPersonalPerception()
    {
        using var f = new Fixture(lightFixture: true);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "earned")));
        var untrained = engine.Resolve(f.Request());
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var property = new NativeCraftingProperty("retained-optics", Ref("trait.fixture.optics"), "forge");
        var product = new NativeCraftingProduct("product", Ref("item.sword"), 1,
            NativeCraftingProductKind.Final, [property], []);
        var crafted = new NativeCraftingExistingItem("holding", 3, product);
        var item = new NativeVerifiedEquipmentItem("holding", 3, product.Definition, 0, 3m, true, crafted);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 2,
            NaturalReachFeet: 5);
        var read = engine.ResolveVerifiedItemLowLight(trained, item, request);
        Assert.Equal("resolved", read.Status);
        var contribution = Assert.IsType<NativeEquipmentLowLightContribution>(read.Contribution);
        Assert.Equal("holding", contribution.HoldingId);
        Assert.Equal(3, contribution.HoldingRevision);
        var route = Assert.Single(contribution.ApplicableRoutes);
        Assert.Equal("retained-optics", route.OccurrenceId);
        Assert.Equal("trait.fixture.optics", route.RootTraitId);
        Assert.Equal(2, route.RequiredTrainingLevel);
        Assert.Equal("locked", engine.ResolveVerifiedItemLowLight(untrained, item, request).Status);
        Assert.Equal("inapplicable", engine.ResolveVerifiedItemLowLight(trained, item,
            request with { HandsUsed = 1 }).Status);
        Assert.Equal("none", engine.ResolveVerifiedItemLowLight(trained, item with {
            CraftedItem = crafted with { Product = product with { Properties = [] } } }, request).Status);
        Assert.Equal("unresolved-actual-equipment-holding", engine.ResolveVerifiedItemLowLight(trained,
            item with { Revision = 4 }, request).Status);
        // Training does not transfer an item property to personal possession.
        Assert.DoesNotContain(engine.DescribeTraining(trained, "item.sword").Traits.Traits,
            t => t.TraitId == "trait.low-light-vision");
        var character = Guid.NewGuid();
        var scope = new NativePersonalLightScope(character, 7, f.Catalog.RulesetId,
            f.Catalog.Fingerprint, "light-observation", "dim");
        var projection = new NativeCharacterProjection(1, f.Catalog.RulesetId, f.Catalog.Fingerprint,
            "partial", new Dictionary<string, NativeNumeric>(), [], [], [], []);
        var revisions = new NativeCombatExecutionRevision[] {
            new("character", character.ToString("D"), 7, 7), new("equipment-holding", "holding", 3, 3)
        };
        var evidence = new NativePersonalLightEvidence(scope, projection, [], [], true, revisions, [contribution]);
        var owner = new EquipmentLightOwner(evidence);
        var projector = new NativeCharacterProjector(f.Catalog);
        var perceived = projector.ProjectOwnerLoadedLightPerception(scope, owner);
        Assert.Equal("bright", perceived.PerceivedLightLevel);
        Assert.Equal(contribution, Assert.Single(perceived.EquipmentLowLight!));
        Assert.Null(projection.AcquiredPassiveTraits);
        owner.Current = evidence with { EquipmentLowLight = [] };
        Assert.Equal("dim", projector.ProjectOwnerLoadedLightPerception(scope, owner).PerceivedLightLevel);
        owner.Current = evidence with { ReadRevisions = [revisions[0]] };
        Assert.Equal("unresolved", projector.ProjectOwnerLoadedLightPerception(scope, owner).Status);
        owner.Current = evidence with { EquipmentLowLight = [contribution with { HoldingRevision = 4 }] };
        Assert.Equal("unresolved", projector.ProjectOwnerLoadedLightPerception(scope, owner).Status);
    }

    [Fact]
    public void AmmunitionStagesIntegratedSupplyOrSeparateLoadedExpenditure()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request());
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var supply = new NativeEquipmentAmmunitionSupply("supply", 1, Ref("item.arrow"), 3, true);
        var item = new NativeVerifiedEquipmentItem("bow", 2, Ref("item.bow"), 0, 2m, true);
        var context = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0), supply, AttackEventId: "bow-attack");
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2,
            DistanceFeet: 20);
        var shot = engine.StageAmmunition(training, item, request, context, NativeEquipmentAmmunitionOperation.Fire);
        Assert.Equal("staged", shot.Status);
        Assert.Equal(1L, shot.SupplyConsumed);
        Assert.Equal(1, shot.ProjectilesExpended);
        Assert.Equal(0, shot.After!.LoadedQuantity);
        Assert.True(shot.RequiresAttackCommitment);
        Assert.Null(shot.ReloadCost);
        Assert.Equal("bow-attack", shot.AttackEventId);
        Assert.Equal("projectile", shot.ProfileId);
        Assert.Equal("ammunition-attack-evidence-required", engine.StageAmmunition(training, item, request,
            context with { AttackEventId = null }, NativeEquipmentAmmunitionOperation.Fire).Status);
        Assert.Equal("unresolved-ammunition-supply", engine.StageAmmunition(training, item, request,
            context with { Supply = supply with { AvailableQuantity = 0 } }, NativeEquipmentAmmunitionOperation.Fire).Status);
        Assert.Equal("unresolved-ammunition-supply", engine.StageAmmunition(training, item, request,
            context with { Supply = supply with { Definition = Ref("item.other-ammunition") } }, NativeEquipmentAmmunitionOperation.Fire).Status);
        Assert.Equal("unresolved-ammunition-supply", engine.StageAmmunition(training, item, request,
            context with { Supply = supply with { StandardInterchangeableUnitsVerified = false } }, NativeEquipmentAmmunitionOperation.Fire).Status);

        item = new("crossbow", 3, Ref("item.crossbow"), -1, 3m, true);
        context = context with { Loaded = new(item.HoldingId, item.Revision, item.Definition, null, 0) };
        request = new("equipment.weapon.crossbow", 0, 10, 1);
        Assert.Equal("ammunition-not-loaded", engine.StageAmmunition(training, item, request,
            context, NativeEquipmentAmmunitionOperation.Fire).Status);
        Assert.Equal("insufficient-reload-hands", engine.StageAmmunition(training, item, request,
            context, NativeEquipmentAmmunitionOperation.Reload).Status);
        var load = engine.StageAmmunition(training, item, request with { HandsUsed = 2 },
            context, NativeEquipmentAmmunitionOperation.Reload);
        Assert.Equal("staged", load.Status);
        Assert.Equal("object-interaction", load.ReloadCost);
        Assert.Equal(1L, load.SupplyConsumed);
        Assert.Equal(0, load.ProjectilesExpended);
        Assert.False(load.RequiresAttackCommitment);
        Assert.Equal(1, load.After!.LoadedQuantity);
        Assert.True(load.After.StandardInterchangeableUnitsVerified);
        Assert.Null(load.AttackEventId);
        // Simulate owner committing the load, then use its new revision.
        item = item with { Revision = 4 };
        context = context with { Loaded = load.After with { HoldingRevision = 4 },
            Supply = null, OperationId = Guid.NewGuid(), AttackEventId = "crossbow-attack" };
        Assert.Equal("invalid-loaded-ammunition", engine.StageAmmunition(training, item, request,
            context with { Loaded = context.Loaded with { StandardInterchangeableUnitsVerified = false } },
            NativeEquipmentAmmunitionOperation.Fire).Status);
        shot = engine.StageAmmunition(training, item, request, context, NativeEquipmentAmmunitionOperation.Fire);
        Assert.Equal("staged", shot.Status);
        Assert.Equal(0L, shot.SupplyConsumed);
        Assert.Equal(1, shot.ProjectilesExpended);
        Assert.Null(shot.After!.LoadedDefinition);
        Assert.False(shot.After.StandardInterchangeableUnitsVerified);
        Assert.Equal("invalid-ammunition-context", engine.StageAmmunition(training, item, request,
            context with { OperationAlreadyCommitted = true }, NativeEquipmentAmmunitionOperation.Fire).Status);
        Assert.Equal("invalid-ammunition-context", engine.StageAmmunition(training, item, request,
            context with { Loaded = context.Loaded with { HoldingRevision = 3 } }, NativeEquipmentAmmunitionOperation.Fire).Status);
    }

    [Fact]
    public void ReloadMasteryUsesBaselineCostAndActorRefreshWithoutChaining()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("crossbow", 1, Ref("item.crossbow"), -1, 3m, true);
        var supply = new NativeEquipmentAmmunitionSupply("supply", 1, Ref("item.arrow"), 3, true);
        var context = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0), supply, CommittedMasteryUses: [], AttackEventId: "attack");
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow", 0, 10, 2);
        var shot = engine.StageAmmunition(training, item, request, context,
            NativeEquipmentAmmunitionOperation.SpeedLoadAndFire);
        Assert.Equal("staged", shot.Status);
        Assert.Equal("integrated", shot.ReloadCost);
        Assert.Equal("trait.equipment.speed-loader", shot.ConsumedTraitId);
        Assert.Equal(1L, shot.SupplyConsumed);
        Assert.Equal(1, shot.ProjectilesExpended);
        Assert.Equal(0, shot.After!.LoadedQuantity);
        Assert.NotNull(shot.MasteryUse);
        Assert.Equal("mastery-refresh-use-exhausted", engine.StageAmmunition(training, item, request,
            context with { OperationId = Guid.NewGuid(), AttackEventId = "another-attack",
                CommittedMasteryUses = [shot.MasteryUse!] }, NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
        Assert.Equal("mastery-usage-evidence-required", engine.StageAmmunition(training, item, request,
            context with { CommittedMasteryUses = null }, NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
        Assert.Equal("mastery-operation-replayed", engine.StageAmmunition(training, item, request,
            context with { CommittedMasteryUses = [shot.MasteryUse!] }, NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
        Assert.Equal("insufficient-reload-hands", engine.StageAmmunition(training, item,
            request with { HandsUsed = 1 }, context, NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
        item = new("other", 1, Ref("item.action-loader"), 0, 3m, true);
        request = request with { EquipmentTypeId = "equipment.weapon.action-loader" };
        context = context with { Loaded = new(item.HoldingId, item.Revision, item.Definition, null, 0) };
        var rapid = engine.StageAmmunition(training, item, request, context,
            NativeEquipmentAmmunitionOperation.Reload, useRapidReload: true);
        Assert.Equal("staged", rapid.Status);
        Assert.Equal("object-interaction", rapid.ReloadCost);
        Assert.Equal(2L, rapid.SupplyConsumed);
        Assert.Equal(2, rapid.After!.LoadedQuantity);
        Assert.Equal("speed-loader-inapplicable", engine.StageAmmunition(training, item, request, context,
            NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
        Assert.Equal("rapid-reload-inapplicable", engine.StageAmmunition(training, item, request, context,
            NativeEquipmentAmmunitionOperation.SpeedLoadAndFire, useRapidReload: true).Status);
        var partial = engine.StageAmmunition(training, item, request,
            context with { Supply = supply with { AvailableQuantity = 1 } },
            NativeEquipmentAmmunitionOperation.Reload);
        Assert.Equal("staged", partial.Status);
        Assert.Equal(1, partial.After!.LoadedQuantity);
        Assert.Equal("action", partial.ReloadCost);
    }

    [Fact]
    public void MasteryReceiptsAreActorWideAndRidersShareOriginatingAttack()
    {
        var prior = new NativeEquipmentMasteryUse(Guid.NewGuid(), "actor", "turn", "trait.equipment.slow",
            "event-1", "sword", 1, "attack-1", true, true);
        var other = prior with { OperationId = Guid.NewGuid(), HoldingId = "other", EventId = "event-2",
            OriginatingAttackId = "attack-2" };
        Assert.Equal("mastery-refresh-use-exhausted", NativeEquipmentMasteryUsage.Check(other, [prior]));
        Assert.Equal("mastery-attack-rider-already-used", NativeEquipmentMasteryUsage.Check(
            other with { TraitId = "trait.equipment.sap", OriginatingAttackId = "attack-1" }, [prior]));
        Assert.Equal("available", NativeEquipmentMasteryUsage.Check(
            other with { TurnRefreshId = "next-turn" }, [prior]));
        Assert.Equal("available", NativeEquipmentMasteryUsage.Check(
            other with { ActorId = "another" }, [prior]));
        Assert.Equal("mastery-operation-replayed", NativeEquipmentMasteryUsage.Check(prior, [prior]));
        Assert.Equal("mastery-usage-evidence-required", NativeEquipmentMasteryUsage.Check(other, null));
        Assert.Equal("mastery-event-already-used", NativeEquipmentMasteryUsage.Check(
            other with { OncePerRefresh = false, OptionalAttackRider = false, EventId = "event-1" }, [prior]));
        var critical = prior with { TraitId = "trait.equipment.vicious-strike",
            OncePerRefresh = false, OptionalAttackRider = false };
        Assert.Equal("mastery-attack-effect-already-used", NativeEquipmentMasteryUsage.Check(
            critical with { OperationId = Guid.NewGuid(), EventId = "different-effect" }, [critical]));
        Assert.Equal("available", NativeEquipmentMasteryUsage.Check(
            critical with { OperationId = Guid.NewGuid(), EventId = "different-effect",
                OriginatingAttackId = "another-attack" }, [critical]));
        Assert.Equal("mastery-usage-evidence-required", NativeEquipmentMasteryUsage.Check(
            other, [prior, prior]));
    }

    [Fact]
    public void MasteryStagesExactRiderEffectsWithoutExecutingCombat()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            0, 3m, true);
        var attack = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var evidence = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "event",
            "attack", "target", NativeEquipmentMasteryPhase.SettledDamagingHit, true, []);
        NativeEquipmentMasteryCandidate Stage(string trait, NativeEquipmentMasteryContext? context = null,
            NativeStandardEquipmentAttackRequest? selected = null) =>
            engine.StageMastery(trained, item, selected ?? attack, "trait.equipment." + trait, context ?? evidence);
        var slow = Stage("slow");
        Assert.Equal("staged", slow.Status);
        Assert.Equal(NativeEquipmentMasteryEffect.SpeedReduction, slow.Effect);
        Assert.Equal(10, slow.Magnitude);
        Assert.Equal(NativeEquipmentMasteryDeadline.WielderNextStart, slow.Deadline);
        Assert.Equal("target", slow.TargetId);
        Assert.True(slow.Use!.OptionalAttackRider);
        Assert.Equal("sword", slow.Use.HoldingId);
        Assert.Equal(3L, slow.Use.HoldingRevision);
        Assert.Equal("mastery-attack-rider-already-used", Stage("sap", evidence with
            { OperationId = Guid.NewGuid(), CommittedUses = [slow.Use] }).Status);
        Assert.Equal("mastery-rider-suppressed", Stage("slow",
            evidence with { ConstituentAttack = true }).Status);
        Assert.Equal("mastery-trigger-inapplicable", Stage("slow",
            evidence with { Phase = NativeEquipmentMasteryPhase.HitBeforeMitigation }).Status);
        Assert.Equal(NativeEquipmentMasteryEffect.PushContest, Stage("push").Effect);
        Assert.Equal(NativeEquipmentMasteryEffect.NextAttackDisadvantage, Stage("sap").Effect);
        Assert.Equal(NativeEquipmentMasteryDeadline.WielderNextEnd, Stage("vex").Deadline);
        Assert.Equal("mastery-trait-unavailable", engine.StageMastery(engine.Resolve(f.Request()),
            item, attack, "trait.equipment.slow", evidence).Status);
        Assert.Equal("invalid-mastery-context", Stage("slow",
            evidence with { SourceEventAndEligibilityVerified = false }).Status);

        var miss = evidence with { Phase = NativeEquipmentMasteryPhase.SettledOrdinaryMiss,
            GoverningAbilityModifier = 3 };
        var graze = Stage("graze", miss);
        Assert.Equal(NativeEquipmentMasteryEffect.MissDamage, graze.Effect);
        Assert.Equal(3, graze.Magnitude);
        Assert.Equal("slashing", graze.DamageType);
        Assert.Equal("mastery-trigger-inapplicable", Stage("graze", miss with
            { GoverningAbilityModifier = -1 }).Status);
        Assert.Equal("mastery-trigger-inapplicable", Stage("graze", evidence).Status);

        var beforeDamage = evidence with { Phase = NativeEquipmentMasteryPhase.HitBeforeMitigation };
        Assert.Equal(3, Stage("weak-spot", beforeDamage).Magnitude);
        Assert.Equal("mastery-trigger-inapplicable", Stage("weak-spot", evidence).Status);
        Assert.Equal(10, Stage("vicious-strike", beforeDamage with { QualifyingCritical = true }).Magnitude);
        Assert.Equal("mastery-trigger-inapplicable", Stage("vicious-strike", beforeDamage).Status);

        var beforeRoll = evidence with { Phase = NativeEquipmentMasteryPhase.BeforeAttackRoll,
            ExistingCriticalThreshold = 20 };
        Assert.Equal(19, Stage("deadeye", beforeRoll).Magnitude);
        Assert.Equal(18, Stage("deadeye", beforeRoll with { ExistingCriticalThreshold = 18 }).Magnitude);
        var extension = Stage("long-tether", evidence with
            { Phase = NativeEquipmentMasteryPhase.BeforeAttackEligibility }, attack with { DistanceFeet = 10 });
        Assert.Equal(5, extension.Magnitude);
        Assert.Equal(NativeEquipmentMasteryEffect.ReachExtension, extension.Effect);
        Assert.Equal("mastery-trigger-inapplicable", Stage("long-tether", evidence with
            { Phase = NativeEquipmentMasteryPhase.BeforeAttackEligibility }, attack with { DistanceFeet = 11 }).Status);
        var extendedHit = evidence with { OperationId = Guid.NewGuid(), EventId = "after-hit",
            CommittedUses = [extension.Use!] };
        Assert.Equal("staged", Stage("slow", extendedHit, attack with { DistanceFeet = 10 }).Status);
        Assert.Equal("out-of-range", Stage("slow", extendedHit with { CommittedUses = [] },
            attack with { DistanceFeet = 10 }).Status);
        Assert.Equal("out-of-range", Stage("slow", extendedHit with { CommittedUses =
            [extension.Use! with { ProfileId = "different" }] }, attack with { DistanceFeet = 10 }).Status);
        var maneuver = Stage("long-tether", evidence with
            { Phase = NativeEquipmentMasteryPhase.BeforeManeuverEligibility, OriginatingAttackId = null });
        Assert.Equal(5, maneuver.Magnitude);
        var focus = Stage("focused-strike", evidence with
            { Phase = NativeEquipmentMasteryPhase.BeforeFocusedAttack, OriginatingAttackId = null, TargetId = null });
        Assert.Equal("bonus-action", focus.RequiredActivity);
        Assert.Equal(NativeEquipmentMasteryDeadline.WielderCurrentEnd, focus.Deadline);
        var net = new NativeVerifiedEquipmentItem("net", 1,
            new NativeCraftingReference("item.net", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var netRequest = new NativeStandardEquipmentAttackRequest("equipment.weapon.net", 0, 10, 1);
        var netFocus = engine.StageMastery(trained, net, netRequest, "trait.equipment.focused-strike",
            evidence with { Phase = NativeEquipmentMasteryPhase.BeforeFocusedAttack,
                OriginatingAttackId = null, TargetId = null });
        Assert.Equal("staged", netFocus.Status);
        Assert.Equal("entangle", netFocus.ProfileId);
        Assert.Equal("control-effect-integration-pending",
            engine.ResolveVerifiedItemAttackProfile(trained, net, netRequest).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, "parry", false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "parry", false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, "parry", true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "parry", true, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, "block", false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "block", false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, "block", true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "block", true, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, "interception", true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "interception", true, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, "block", false, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, "block", true, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, "interception", true, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "block", false, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "block", true, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "interception", true, true)]
    public void EquipmentResponsePaysOnceAndDerivesActualScopedGrant(string policy, string name, bool trained, bool critical)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var parry = name == "parry";
        var ally = name == "interception";
        var training = parry && !trained ? engine.Resolve(f.Request()) :
            engine.Resolve(f.Request(new NativeEquipmentQualificationSource(
                parry ? "feature.training" : trained ? "feature.shield-training" : "feature.shield-proficiency", "one")));
        var item = new NativeVerifiedEquipmentItem(parry ? "sword" : "shield", 4,
            new NativeCraftingReference(parry ? "item.sword" : "item.test-shield",
                f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, parry ? 3m : 6m, true);
        var source = new NativeStandardEquipmentAttackRequest(parry ? "equipment.weapon.sword" : "equipment.shield.test",
            0, 10, 1);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var target = ally ? "ally" : "actor";
        var attacker = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "attacker", target, "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), critical ? 20 : parry ? 10 : 15, null,
            NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "attacker", "weapon", NativeCombatEventKind.Activity, "opening"),
            parry || critical ? NativeCombatEventPhase.Before : NativeCombatEventPhase.During,
            ProvisionalEvidenceId: parry || critical ? null : "hit")]);
        if (critical)
        {
            attacker = NativeCombatActivityResolution.Plan(attacker, new("attacker-start", attacker.Revision,
                "encounter", "attacker", "attack-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
            attacker = NativeCombatActivityResolution.Plan(attacker, new("attacker-sequence", attacker.Revision,
                "encounter", "attacker", "attack-turn", "attack", NativeCombatActivityKind.BeginAttackAction,
                NativeCombatPayment.PrimaryAction), authority).State!;
            var paid = NativeCombatCommitmentResolution.Plan(attacker, events,
                new("attack", attacker.Revision, "encounter", "attacker", "attack-turn", "weapon",
                    NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "attacker-sequence"),
                new("pay-attack", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "attack", EvidenceId: "paid-attack"), authority, authority);
            Assert.Equal("resolved", paid.Status);
            attacker = paid.Activity!;
            events = paid.Events!;
            var timed = NativeCombatTimedRoll.Plan(f.Catalog, attacker, events, 4,
                new("effects", 4, "hit",
                    new("encounter", "hit", "attacker", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: target),
                    new("hit-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "attack", EvidenceId: "hit"), attacker.Revision, Attack: attack), new TimedRollAuthority());
            Assert.Equal("ready-for-owner-commit", timed.Status);
            Assert.Equal("critical-resolution-required", timed.Attack!.Status);
            attack = timed.CommittedAttack!;
            events = timed.Events!;
            authority.HistoricalDefenseAttack = attack;
        }
        var holds = NativeGrappleResolution.Initialize("encounter");
        var context = new NativeEquipmentDefenseContext("actor", "turn", Guid.NewGuid(), "response",
            "attack", "attacker", target, parry ? NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome :
                NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage, true, true, true, [],
            ShieldAcBonus: parry ? null : 3, AdjacentAllyInterpositionVerified: ally);
        var equipment = new NativeEquipmentResponseSource(parry ? NativeEquipmentResponseKind.Parry :
            ally ? NativeEquipmentResponseKind.Interception : NativeEquipmentResponseKind.Block, source, context,
            new("encounter", "response", "actor", holds.Revision, [item.HoldingId], ["hand"]), true,
            ActualShieldStatistics: parry ? null : new(item.HoldingId, item.Revision, 3, -5));
        var response = new NativeDefensiveResponseRequest("encounter", "response", "open", events.Revision,
            actor.Revision, "actor", "attacker", target, "attack",
            parry ? "trait.equipment.parry" : ally ? "trait.equipment.interception" : "ordinary-block",
            "grant", parry ? "opening" : "hit", parry ? NativeDefensiveEffectKind.AttackArmorClass :
                NativeDefensiveEffectKind.FlatDamageReduction, parry ? null : "damage", item.HoldingId);
        var request = new NativeEquipmentResponseBeginRequest(equipment, response);
        Assert.Equal("unauthorized", engine.BeginEquipmentResponse(actor, events, training, item, holds,
            request, new TechniqueAttackAuthority(false)).Status);
        Assert.Equal("unavailable", engine.BeginEquipmentResponse(actor, events, training, item,
            holds with { Holds = [new("hold", "actor", "other", "hand")] }, request, authority).Status);
        if (!parry)
        {
            Assert.Equal("unresolved-actual-shield-statistics", engine.BeginEquipmentResponse(actor, events, training,
                item, holds, request with { Equipment = equipment with { ActualShieldStatistics = null } }, authority).Status);
            Assert.Equal("qualification-required", engine.BeginEquipmentResponse(actor, events, engine.Resolve(f.Request()),
                item, holds, request, authority).Status);
        }
        var begun = engine.BeginEquipmentResponse(actor, events, training, item, holds, request, authority);
        Assert.Equal("resolved", begun.Status);
        Assert.Null(begun.Grant);
        Assert.Null(begun.Use);
        actor = begun.Activity!;
        events = begun.Events!;
        Assert.False(actor.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, actor.Budget.BonusActionAvailable);
        Assert.Equal(parry ? null : trained ? 10 : 6, begun.Pending!.Candidate.DieSides);
        var settlement = new NativeEquipmentResponseSettleRequest(begun.Pending, equipment, actor.Revision,
            "settle", events.Revision, "rolled", parry ? null : trained ? 8 : 5);
        NativeEquipmentResponsePlan Settle(NativeEquipmentResponseSettleRequest r) =>
            engine.SettleEquipmentResponse(actor, events, training, item, holds, r, authority);
        Assert.Equal("invalid-input", Settle(settlement with { DieFace = 11 }).Status);
        Assert.Equal("stale-revision", Settle(settlement with { ExpectedActivityRevision = 0 }).Status);
        var result = Settle(settlement);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(parry ? trained ? 4 : 2 : trained ? 11 : 8, result.Grant!.Amount);
        Assert.Equal(target, result.Grant.ProtectedTargetId);
        Assert.Equal(item.HoldingId, result.Grant.EquipmentOccurrenceId);
        Assert.Equal(parry ? null : "damage", result.Grant.DamageEventId);
        Assert.Equal(actor, result.Activity);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(!trained ? null : ally ? "trait.equipment.interception" :
            parry ? "trait.equipment.quick-parry" : "trait.equipment.bulwark", result.Use?.TraitId);
        events = result.Events;
        Assert.Equal("invalid-timing", Settle(settlement with { ExpectedEventRevision = events.Revision }).Status);

        // Retain the actual paid response and source-resolved grant through
        // closure, parent reevaluation and the destination calculation.
        // This is a synthetic catalog and in-memory owner fixture, not
        // production equipment eligibility or a persistent transaction.
        var closed = NativeCombatEventResolution.Plan(events,
            new("close-response", events.Revision, "encounter", NativeCombatEventOperation.Close,
                "response", EvidenceId: "closed-response"), authority);
        Assert.Equal("resolved", closed.Status);
        Assert.Equal(result.Grant.SettlementEvidenceId, closed.ClosedEvent!.ResolutionEvidenceId);
        events = closed.State!;
        Assert.True(events.Stack[^1].NeedsReevaluation);
        events = NativeCombatEventResolution.Plan(events,
            new("reevaluate-attack", events.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                "attack", EvidenceId: "current-attack", Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
        Assert.False(events.Stack[^1].NeedsReevaluation);
        var ordinary = NativeVerifiedCombatAttack.Resolve(f.Catalog, attack, authority);
        Assert.Equal(critical ? "critical-resolution-required" : "resolved", ordinary.Status);
        Assert.True(ordinary.Attack!.Hit);
        if (parry)
        {
            var defended = NativeVerifiedCombatAttack.Resolve(f.Catalog,
                attack with { DefensiveAcGrant = result.Grant }, authority);
            Assert.Equal("resolved", defended.Status);
            Assert.Equal(ordinary.Attack.ArmorClass + result.Grant.Amount, defended.Attack!.ArmorClass);
            Assert.False(defended.Attack.Hit);
            Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
                attack with { DefensiveAcGrant = result.Grant with { ProtectedTargetId = "wrong" } }, authority).Status);
            events = NativeCombatEventResolution.Plan(events,
                new("complete-attack", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                    "attack", EvidenceId: "defended-miss", Outcome: NativeCombatEventOutcome.Completed), authority).State!;
        }
        else
        {
            var health = new NativeHealthState("health-owner", 5, 30, 20, null, false, false, []);
            var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint,
                "magic", 2, 1, [], [], []);
            var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId,
                f.Catalog.Fingerprint, 0, []);
            var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", target, health.OwnerId,
                health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 20,
                ApplicableDamageReduction: [2], Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
                DefensiveDamageGrant: result.Grant);
            var targetActivity = ally ? NativeCombatActivityResolution.Initialize("encounter", target, policy).State! : actor;
            var state = new NativeCombatHealthExecutionState(health, magic, conditions, holds, events,
                ally ? [attacker, actor, targetActivity] : [attacker, actor]);
            var requestHealth = new NativeCombatHealthExecutionRequest(
                new("complete-attack", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                    "attack", EvidenceId: "damage", Outcome: NativeCombatEventOutcome.Completed),
                magic.ScopeId, magic.Revision, conditions.Revision, holds.Revision,
                Damage: new(damage, magic.ScopeId, magic.Revision, []));
            if (critical)
            {
                // Exact actual timed critical and the same paid response.
                // Critical dice increase the originating groups; a scoped
                // reduction cannot spill to the unaffected fire group.
                var typed = new NativeTypedCriticalDamage(1, [
                    new("slashing", [new(1, 6, [[4]])], 0, []),
                    new("fire", [new(1, 6, [[3]])], 1, [])]);
                var criticalDamage = damage with {
                    AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
                    CriticalEvidenceId = "critical-receipt",
                    CriticalChain = new("encounter", "attack", "attacker", NativeCriticalRollScope.Attack,
                        false, false, 20, true, attack.CriticalThreatMinimum, [], target),
                    TypedCritical = typed, DefensiveGroupId = "slashing",
                    DamageGroups = [new("slashing", [10], Resistances: [50]), new("fire", [10])]
                };
                var criticalRequest = requestHealth with { Damage = requestHealth.Damage! with { Damage = criticalDamage } };
                NativeCombatHealthExecutionPlan? accepted = null;
                foreach (bool reverse in new[] { false, true })
                {
                    var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint,
                        "encounter", "roster", 3,
                        new("attacker", reverse ? "combatant-model.complex" : "combatant-model.standard", "size.medium"),
                        new(target, reverse ? "combatant-model.standard" : "combatant-model.complex", "size.medium"),
                        new(target, target, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                            health.OwnerId, health.Revision));
                    NativeCombatTargetExecutionPlan Critical(NativeCombatHealthExecutionRequest req) =>
                        NativeCombatTargetExecution.PlanOrdinary(f.Catalog, mapping, 3, state, req, authority);
                    Assert.Equal("invalid-input", Critical(criticalRequest with { Damage = criticalRequest.Damage! with {
                        Damage = criticalDamage with { DefensiveDamageGrant = result.Grant with { ProtectedTargetId = "wrong" } }
                    } }).Status);
                    Assert.Equal("invalid-input", Critical(criticalRequest with { Damage = criticalRequest.Damage! with {
                        Damage = criticalDamage with { TypedCritical = typed with { Tier = 2 } }
                    } }).Status);
                    authority.ReceiveGroupedHealth = false;
                    var refused = Critical(criticalRequest);
                    Assert.Equal("owner-transaction-unavailable", refused.Status);
                    Assert.Null(refused.Ordinary);
                    authority.ReceiveGroupedHealth = true;
                    var received = Critical(criticalRequest);
                    Assert.True(received.Status == "ready-for-owner-commit", received.Status + ": " + received.Reason);
                    accepted = received.Ordinary!;
                    Assert.Equal(8, accepted.GroupedMitigation!.FinalDamage);
                    Assert.Equal(0, accepted.GroupedMitigation.Groups![0].RemainingDamage);
                    Assert.Equal(10, accepted.GroupedMitigation.Groups[1].RemainingDamage);
                    Assert.Equal(12, accepted.Health!.CurrentHitPoints);
                    Assert.DoesNotContain("hit", accepted.Envelope!.NewReceiptIds);
                    Assert.DoesNotContain("critical-receipt", accepted.Envelope.NewReceiptIds);
                    Assert.DoesNotContain("rolled", accepted.Envelope.NewReceiptIds);
                    Assert.Equal(0, attacker.AttackSequences[0].Remaining);
                    Assert.False(actor.Budget.ReactionAvailable);
                }
                events = accepted!.Events!;
            }
            else
            {
                var invalid = NativeCombatHealthExecution.Plan(f.Catalog, state, requestHealth with
                    { Damage = requestHealth.Damage! with { Damage = damage with
                        { DefensiveDamageGrant = result.Grant with { DamageEventId = "wrong" } } } }, authority);
                Assert.Equal("invalid-input", invalid.Status);
                Assert.Null(invalid.Envelope);
                Assert.Null(invalid.Health);
                Assert.Null(invalid.Events);
                var denied = NativeCombatHealthExecution.Plan(f.Catalog, state, requestHealth, new TechniqueAttackAuthority(false));
                Assert.Equal("owner-transaction-unavailable", denied.Status);
                Assert.Null(denied.Envelope);
                Assert.Null(denied.Health);
                Assert.Null(denied.Events);
                var applied = NativeCombatHealthExecution.Plan(f.Catalog, state, requestHealth, authority);
                Assert.Equal("ready-for-owner-commit", applied.Status);
                Assert.Equal(18 - result.Grant.Amount, applied.Mitigation!.FinalDamage);
                Assert.Equal(2 + result.Grant.Amount, applied.Health!.CurrentHitPoints);
                Assert.Equal(target, applied.Envelope!.TargetId);
                Assert.Equal(new[] { "damage", "complete-attack" }, applied.Envelope.NewReceiptIds);
                Assert.Equal(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
                    applied.Envelope.Revisions.Single(x => x.Domain == "activity" && x.OwnerId == actor.ActorId));
                // The same actual paid Block/Bulwark/Interception grant is a
                // scoped reduction of one damage type, not a second global DR.
                // Excess reduction of the slashing group cannot spill into fire.
                var grouped = requestHealth with { Damage = requestHealth.Damage! with { Damage = damage with {
                    DamageGroups = [new("slashing", [10], Resistances: [50]), new("fire", [10])],
                    DefensiveGroupId = "slashing"
                } } };
                var groupedPlan = NativeCombatHealthExecution.Plan(f.Catalog, state, grouped, authority);
                Assert.Equal("ready-for-owner-commit", groupedPlan.Status);
                Assert.Equal(8, groupedPlan.GroupedMitigation!.FinalDamage);
                Assert.Equal(0, groupedPlan.GroupedMitigation.Groups![0].RemainingDamage);
                Assert.Equal(10, groupedPlan.GroupedMitigation.Groups[1].RemainingDamage);
                Assert.Equal(12, groupedPlan.Health!.CurrentHitPoints);
                Assert.Equal(applied.Envelope.NewReceiptIds, groupedPlan.Envelope!.NewReceiptIds);
                Assert.Equal("invalid-input", NativeCombatHealthExecution.Plan(f.Catalog, state,
                    grouped with { Damage = grouped.Damage! with { Damage = grouped.Damage.Damage with {
                        DefensiveGroupId = "unknown" } } }, authority).Status);
                authority.ReceiveGroupedHealth = false;
                var late = NativeCombatHealthExecution.Plan(f.Catalog, state, grouped, authority);
                Assert.Equal("owner-transaction-unavailable", late.Status);
                Assert.Null(late.Health);
                Assert.Null(late.Envelope);
                Assert.Null(late.Events);
                authority.ReceiveGroupedHealth = true;
                // Both combatant orientations use the same actual paid scoped
                // response and retained event evidence. No scheduler operation
                // occurs here; the current activity/event revisions govern.
                foreach (bool reverse in new[] { false, true })
                {
                    var mapped = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint,
                        "encounter", "roster", 3,
                        new("attacker", reverse ? "combatant-model.complex" : "combatant-model.standard", "size.medium"),
                        new(target, reverse ? "combatant-model.standard" : "combatant-model.complex", "size.medium"),
                        new(target, target, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                            health.OwnerId, health.Revision));
                    var mappedPlan = NativeCombatTargetExecution.PlanOrdinary(f.Catalog, mapped, 3, state, grouped, authority);
                    Assert.True(mappedPlan.Status == "ready-for-owner-commit", mappedPlan.Status + ": " + mappedPlan.Reason);
                    Assert.Equal(groupedPlan.Health!.CurrentHitPoints, mappedPlan.Ordinary!.Health!.CurrentHitPoints);
                    Assert.Equal(groupedPlan.GroupedMitigation!.FinalDamage, mappedPlan.Ordinary.GroupedMitigation!.FinalDamage);
                    Assert.Contains(new NativeCombatExecutionRevision("target-mapping", "roster", 3, 3),
                        mappedPlan.Ordinary.Envelope!.Revisions);
                    Assert.Equal("stale-revision", NativeCombatTargetExecution.PlanOrdinary(f.Catalog, mapped, 4,
                        state, grouped, authority).Status);
                    authority.ReceiveGroupedHealth = false;
                    var mappedRefused = NativeCombatTargetExecution.PlanOrdinary(f.Catalog, mapped, 3, state, grouped, authority);
                    Assert.Equal("owner-transaction-unavailable", mappedRefused.Status);
                    Assert.Null(mappedRefused.Ordinary);
                    authority.ReceiveGroupedHealth = true;
                }
                // Branch from the actual paid defense with its original grant.
                // One point each from general, typed and granted flat DR;
                // resistance and the other damage group remain unchanged.
                var weakSpotAttacker = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
                weakSpotAttacker = NativeCombatActivityResolution.Plan(weakSpotAttacker, new("weakSpotAttacker-start", weakSpotAttacker.Revision,
                    "encounter", "attacker", "attack-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
                var weapon = new NativeVerifiedEquipmentItem("sword", 3,
                    new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
                var weaponTraining = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
                const string weakSpot = "trait.equipment.weak-spot";
                var riderEvents = NativeCombatEventResolution.Plan(events, new("open-weak", events.Revision,
                    "encounter", NativeCombatEventOperation.Open, "weak", new("weak", "attacker", weakSpot,
                        NativeCombatEventKind.TriggeredEffect, "weak-opening", NativeCombatTriggerKind.Event,
                        "attack", NativeCombatEventPhase.During, "hit")), authority).State!;
                var mixed = damage with {
                    IncomingDamage = 40, ApplicableDamageReduction = [2],
                    DamageGroups = [new("slashing", [30], Resistances: [50], TypeDamageReduction: [1]),
                        new("fire", [10], ScopedDamageReduction: [1])], DefensiveGroupId = "slashing"
                };
                var bypassRequest = new NativeEquipmentWeakSpotRequest(
                    new("attacker", "attack-turn", Guid.NewGuid(), "weak", "attack", target,
                        NativeEquipmentMasteryPhase.HitBeforeMitigation, true, []),
                    new("equipment.weapon.sword", 0, 16, 1, NaturalReachFeet: 5, DistanceFeet: 5),
                    weakSpotAttacker.Revision, new("weak-finish", riderEvents.Revision, "encounter",
                        NativeCombatEventOperation.Resolve, "weak", EvidenceId: "weak-settled", Outcome: NativeCombatEventOutcome.Completed),
                    new(mixed, magic.ScopeId, magic.Revision, []), [1], DefensiveFlatBypass: 1,
                    GroupBypass: [new("slashing", [1], [])]);
                NativeEquipmentWeakSpotPlan Bypass(NativeEquipmentWeakSpotRequest r) =>
                    engine.PlanWeakSpot(weakSpotAttacker, riderEvents, weaponTraining, weapon, health, magic, r, authority);
                Assert.Equal("invalid-input", Bypass(bypassRequest with { DefensiveFlatBypass = 2 }).Status);
                Assert.Equal("invalid-input", Bypass(bypassRequest with { GroupBypass = [new("unknown", [1], [])] }).Status);
                authority.ReceiveDefensiveBypass = false;
                var blocked = Bypass(bypassRequest);
                Assert.Equal("unauthorized", blocked.Status);
                Assert.Null(blocked.Damage);
                Assert.Null(blocked.Events);
                authority.ReceiveDefensiveBypass = true;
                var bypassed = Bypass(bypassRequest);
                Assert.True(bypassed.Status == "resolved", bypassed.Status + ": " + bypassed.Reason);
                Assert.Equal(3, bypassed.BypassedReduction);
                Assert.Equal(24 - result.Grant.Amount, bypassed.Damage!.Damage!.GroupedMitigation!.FinalDamage);
                Assert.Equal(15, bypassed.Damage.Damage.GroupedMitigation.Groups![0].ModifiedDamage);
                Assert.Equal(9, bypassed.Damage.Damage.GroupedMitigation.Groups[1].RemainingDamage);
                Assert.Equal(20 - (24 - result.Grant.Amount), bypassed.Damage.Health!.CurrentHitPoints);
                Assert.Equal(result.Grant, mixed.DefensiveDamageGrant);
                Assert.Null(mixed.DefensiveBypass);
                Assert.False(actor.Budget.ReactionAvailable);
                events = applied.Events!;
            }
        }
        var completed = NativeCombatEventResolution.Plan(events,
            new("close-attack", events.Revision, "encounter", NativeCombatEventOperation.Close,
                "attack", EvidenceId: "closed-attack"), authority);
        Assert.Equal("resolved", completed.Status);
        Assert.Empty(completed.State!.Stack);
        Assert.False(actor.Budget.ReactionAvailable);
    }

    [Theory]
    [InlineData("shield-wall", 1)]
    [InlineData("nimble-duelist", 1)]
    [InlineData("fortified-position", 2)]
    public void PassiveEquipmentDefenseUsesExactLivePostureAndExistingAcCategories(string name, int increase)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one"),
            new NativeEquipmentQualificationSource("feature.shield-training", "two")));
        bool shield = name == "shield-wall", nimble = name == "nimble-duelist", fortified = name == "fortified-position";
        var item = new NativeVerifiedEquipmentItem(shield ? "shield" : "sword", 4,
            new NativeCraftingReference(shield ? "item.test-shield" : "item.sword",
                f.Catalog.RulesetId, f.Catalog.Fingerprint), (sbyte)(shield ? 0 : -1), shield ? 6m : 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(shield ? "equipment.shield.test" : "equipment.weapon.sword",
            0, 10, 1);
        var defender = NativeCombatActivityResolution.Initialize("encounter", "defender",
            NativeActionBudgetExperiment.Independent).State!;
        if (nimble)
            defender = defender with { DefensePosture = new("partial", "defense", NativeDefensePostureMode.Partial,
                new("defender", "next", NativeEffectBoundaryPhase.Start)) };
        var brace = NativeBraceResolution.Initialize("encounter", "defender");
        if (fortified)
            brace = brace with { Occurrence = new("brace", "brace-source", "wall", NativeBraceSupportKind.Surface,
                0, new("defender", "next", NativeEffectBoundaryPhase.Start)) };
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "attacker", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "attacker", "defender", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int> { ["shield"] = shield ? 2 : 0, ["dodge"] = 1 },
            DefenderPosture: defender.DefensePosture);
        var context = new NativeEquipmentDefenseContext("defender", "turn", Guid.NewGuid(), "attack", "attack",
            "attacker", "defender", NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome, true, true, true, [],
            MatchingWillingShieldWallAllyVerified: shield, PartialDefenseWithoutShieldVerified: nimble,
            BraceVerified: fortified, MeleeAttackVerified: true);
        var entry = new NativePassiveDefenseSource("trait.equipment." + name, item, source, context,
            new("encounter", "attack", "defender", holds.Revision, [item.HoldingId], ["hand"]));
        var request = new NativePassiveEquipmentDefenseRequest(attack, defender.Revision, events.Revision,
            brace.Revision, [entry]);
        var authority = new TechniqueAttackAuthority();
        NativePassiveEquipmentDefensePlan Plan(NativePassiveEquipmentDefenseRequest r,
            NativeCombatActivityState? activity = null, NativeBraceState? liveBrace = null) =>
            engine.PlanPassiveEquipmentDefense(activity ?? defender, events, trained, holds, liveBrace ?? brace, r, authority);
        Assert.Equal("unauthorized", engine.PlanPassiveEquipmentDefense(defender, events, trained, holds, brace,
            request, new TechniqueAttackAuthority(false)).Status);
        Assert.Equal("invalid-input", Plan(request with { Sources = [entry, entry] }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedEventRevision = 0 }).Status);
        if (nimble)
            Assert.Equal("ineligible", Plan(request with { Attack = attack with { DefenderPosture = null } },
                defender with { DefensePosture = null }).Status);
        if (fortified)
            Assert.Equal("ineligible", Plan(request, liveBrace: brace with { Occurrence = null }).Status);
        if (shield)
            Assert.Equal("mastery-defense-trigger-inapplicable", Plan(request with {
                Sources = [entry with { Context = context with { MatchingWillingShieldWallAllyVerified = false } }] }).Status);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        var grant = result.Grant!;
        var ordinary = NativeVerifiedCombatAttack.Resolve(f.Catalog, attack, authority);
        var enhanced = NativeVerifiedCombatAttack.Resolve(f.Catalog, attack with { PassiveEquipmentDefense = grant }, authority);
        Assert.Equal("resolved", enhanced.Status);
        Assert.Equal(ordinary.Attack!.ArmorClass + increase, enhanced.Attack!.ArmorClass);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            attack with { PassiveEquipmentDefense = grant with { AttackEventId = "other" } }, authority).Status);
        if (shield)
        {
            var touch = attack with { DefenseProfile = NativeDefenseProfile.Touch };
            Assert.Equal(NativeVerifiedCombatAttack.Resolve(f.Catalog, touch, authority).Attack!.ArmorClass,
                NativeVerifiedCombatAttack.Resolve(f.Catalog, touch with { PassiveEquipmentDefense = grant }, authority).Attack!.ArmorClass);
        }
        if (nimble)
        {
            var squeezed = attack with { PositionFacts = new(DefenderSqueezing: true) };
            Assert.Equal(NativeVerifiedCombatAttack.Resolve(f.Catalog, squeezed, authority).Attack!.ArmorClass,
                NativeVerifiedCombatAttack.Resolve(f.Catalog, squeezed with { PassiveEquipmentDefense = grant }, authority).Attack!.ArmorClass);
        }
    }

    [Fact]
    public void DefensiveMasteryStagesOnlyVerifiedSourceEffects()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one"),
            new NativeEquipmentQualificationSource("feature.shield-training", "two")));
        var sword = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            -1, 3m, true);
        var shield = new NativeVerifiedEquipmentItem("shield", 4,
            new NativeCraftingReference("item.test-shield", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            0, 6m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5);
        var incoming = new NativeEquipmentDefenseContext("actor", "turn", Guid.NewGuid(), "event",
            "incoming", "attacker", "actor", NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome,
            true, true, true, []);
        NativeEquipmentDefenseCandidate Stage(string name, NativeEquipmentDefenseContext facts, bool useShield = false) =>
            engine.StageDefensiveMastery(trained, useShield ? shield : sword,
                useShield ? source with { EquipmentTypeId = "equipment.shield.test" } : source,
                "trait.equipment." + name, facts);
        var parry = Stage("quick-parry", incoming);
        Assert.Equal("staged", parry.Status);
        Assert.Equal(4, parry.Amount);
        Assert.Equal("reaction", parry.RequiredActivity);
        Assert.False(parry.Use!.OptionalAttackRider);
        Assert.Equal("mastery-operation-replayed", Stage("quick-parry",
            incoming with { CommittedUses = [parry.Use] }).Status);
        Assert.Equal("mastery-defense-trigger-inapplicable", Stage("quick-parry",
            incoming with { MeleeWeaponAttack = false }).Status);
        Assert.Equal("invalid-defense-context", Stage("quick-parry",
            incoming with { SourceAndEventVerified = false }).Status);
        var nimble = Stage("nimble-duelist", incoming with { PartialDefenseWithoutShieldVerified = true });
        Assert.Equal(NativeEquipmentDefenseEffect.DodgeArmorClass, nimble.Effect);
        Assert.Equal(1, nimble.Amount);
        Assert.Null(nimble.Use);
        Assert.Equal(2, Stage("fortified-position", incoming with { BraceVerified = true }).Amount);
        var hit = incoming with { Window = NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage,
            ShieldAcBonus = 2 };
        var block = Stage("bulwark", hit, true);
        Assert.Equal(10, block.DieSides);
        Assert.Equal(2, block.Amount);
        Assert.Equal("reaction", block.RequiredActivity);
        Assert.Equal("mastery-defense-trigger-inapplicable", Stage("bulwark", incoming, true).Status);
        var ally = hit with { ProtectedTargetId = "ally", AdjacentAllyInterpositionVerified = true };
        var interception = Stage("interception", ally, true);
        Assert.Equal(10, interception.DieSides);
        Assert.Equal("ally", interception.TargetId);
        Assert.Equal("mastery-defense-trigger-inapplicable", Stage("interception",
            ally with { AdjacentAllyInterpositionVerified = false }, true).Status);
        var wall = Stage("shield-wall", incoming with { MatchingWillingShieldWallAllyVerified = true }, true);
        Assert.Equal(1, wall.Amount);
        Assert.Null(wall.RequiredActivity);
        var redirect = Stage("redirect-strike", hit with { Window = NativeEquipmentDefenseWindow.OwnBlockSettled,
            OwnBlockReducedMeleeDamageToZeroVerified = true, AttackerWithinRepositionReachVerified = true }, true);
        Assert.Equal(NativeEquipmentDefenseEffect.RepositionContest, redirect.Effect);
        Assert.Equal("attacker", redirect.TargetId);
        Assert.Equal(5, redirect.Amount);
        Assert.Null(redirect.RequiredActivity);
        Assert.Equal("mastery-trait-unavailable", engine.StageDefensiveMastery(engine.Resolve(f.Request()),
            sword, source, "trait.equipment.quick-parry", incoming).Status);
    }

    [Fact]
    public void AdvancedMasteryStagesFixedTechniquesAndExactFollowUps()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5);
        var a = new NativeEquipmentTechniqueTarget("a", 5);
        var b = new NativeEquipmentTechniqueTarget("b", 4);
        var c = new NativeEquipmentTechniqueTarget("c", 3);
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [a, a], []);
        NativeEquipmentTechniqueCandidate Stage(string name, NativeEquipmentTechniqueContext evidence) =>
            engine.StageAdvancedMastery(trained, item, source, "trait.equipment." + name, evidence);
        var battery = Stage("battery-strike", ctx);
        Assert.Equal("staged", battery.Status);
        Assert.Equal("replace-attack", battery.RequiredActivity);
        Assert.True(battery.RequiresBonusAction);
        Assert.Equal(2, battery.Steps!.Count);
        Assert.Equal("mastery-technique-trigger-inapplicable", Stage("battery-strike",
            ctx with { Targets = [a, b] }).Status);
        Assert.Equal("mastery-recursion-suppressed", Stage("battery-strike",
            ctx with { ConstituentAttack = true }).Status);
        Assert.Equal("mastery-refresh-use-exhausted", Stage("battery-strike", ctx with
            { EventId = "another", OperationId = Guid.NewGuid(), CommittedUses = [battery.Use!] }).Status);
        var outcome = new NativeEquipmentTechniqueOutcomeContext("actor", "turn", Guid.NewGuid(),
            "outcome", "second-attack", "a", 1, true, true, true, true, [battery.Use!]);
        var push = NativeEquipmentQualifications.StageTechniqueOutcome(battery, outcome, CanonicalEquipmentCatalog());
        Assert.Equal(NativeEquipmentTechniqueOutcomeEffect.PushContest, push.Effect);
        Assert.Equal(5, push.Magnitude);
        Assert.Equal(battery.Use!.OperationId, push.Use!.ParentActivationOperationId);
        Assert.Equal(1, push.Use.ConstituentStepIndex);
        Assert.Equal("melee", battery.Source!.ProfileId);
        Assert.Equal("strength", battery.Source.Ability);
        Assert.Equal("slashing", battery.Source.DamageType);
        Assert.Equal("mastery-technique-step-already-used",
            NativeEquipmentQualifications.StageTechniqueOutcome(battery, outcome with
            { OperationId = Guid.NewGuid(), EventId = "different-effect", AttackEventId = "different-child",
                CommittedUses = [battery.Use!, push.Use!] }, CanonicalEquipmentCatalog()).Status);
        Assert.Equal("mastery-technique-outcome-inapplicable",
            NativeEquipmentQualifications.StageTechniqueOutcome(battery, outcome with
            { FirstBatteryHitVerified = false }, CanonicalEquipmentCatalog()).Status);
        Assert.Equal("unverified-technique-outcome",
            NativeEquipmentQualifications.StageTechniqueOutcome(battery, outcome with
            { TargetId = "b" }, CanonicalEquipmentCatalog()).Status);
        var flurry = Stage("flurry", ctx with { Targets = [a, b, c] });
        Assert.Equal(3, flurry.Steps!.Count);
        Assert.False(flurry.Steps[0].OmitPositiveAbilityDamage);
        Assert.True(flurry.Steps[1].OmitPositiveAbilityDamage);
        Assert.True(flurry.Steps[2].OmitPositiveAbilityDamage);
        var whirl = Stage("whirling-strike", ctx with { Targets = [a, b, c] });
        Assert.Equal("action", whirl.RequiredActivity);
        Assert.False(whirl.RequiresBonusAction);
        Assert.Equal("mastery-technique-trigger-inapplicable",
            Stage("whirling-strike", ctx with { Targets = [a, a] }).Status);
        var shock = Stage("shockwave", ctx with { Targets = [a, b, c] });
        Assert.All(shock.Steps!, s =>
        {
            Assert.Equal(NativeEquipmentTechniqueStepKind.DisplacementContest, s.Kind);
            Assert.Equal(10, s.MaximumDisplacementFeet);
        });
        var trip = Stage("sweeping-trip", ctx with { Targets = [a, b] });
        Assert.All(trip.Steps!, s => Assert.Equal(NativeEquipmentTechniqueStepKind.TripContest, s.Kind));
        var hamstring = Stage("hamstring", ctx with { Targets = [a] });
        var slow = NativeEquipmentQualifications.StageTechniqueOutcome(hamstring, outcome with
            { StepIndex = 0, CommittedUses = [hamstring.Use!] });
        Assert.Equal(NativeEquipmentTechniqueOutcomeEffect.HalfSpeed, slow.Effect);
        Assert.Equal(NativeEquipmentMasteryDeadline.WielderNextStart, slow.Deadline);
        var cleaveContext = ctx with { Targets = [b], OriginatingAttackId = "original",
            OriginalTargetId = "a", OriginalHitVerified = true, AdjacentToOriginalTargetVerified = true,
            DistanceFromOriginalTargetFeet = 5 };
        var cleave = Stage("cleave", cleaveContext);
        Assert.Null(cleave.RequiredActivity);
        Assert.True(cleave.Use!.OptionalAttackRider);
        Assert.True(cleave.Steps![0].OmitPositiveAbilityDamage);
        Assert.Equal("mastery-trigger-inapplicable", Stage("cleave", cleaveContext with
            { DistanceFromOriginalTargetFeet = 6 }).Status);
        Assert.Equal("mastery-technique-trigger-inapplicable", Stage("heavy-cleave", cleaveContext).Status);
        var heavy = Stage("heavy-cleave", cleaveContext with
            { OriginalOrdinaryZeroHpDamageVerified = true, ExcessHpDamage = 7 });
        Assert.Equal(NativeEquipmentTechniqueStepKind.ExcessDamageTransferAttack, heavy.Steps![0].Kind);
        Assert.Equal(7, heavy.Steps[0].IncomingDamageCap);
    }

    [Fact]
    public void ProjectileTechniquesRequireNormalRangeAndExplicitDeliveryGeometry()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("bow", 3,
            new NativeCraftingReference("item.bow", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("a", 40), new("b", 60)], []);
        NativeEquipmentTechniqueCandidate Stage(string name, NativeEquipmentTechniqueContext evidence) =>
            engine.StageAdvancedMastery(trained, item, source, "trait.equipment." + name, evidence);
        var hail = Stage("hail-of-ammunition", ctx);
        Assert.Equal("action", hail.RequiredActivity);
        Assert.All(hail.Steps!, s => Assert.False(s.SharesPriorProjectile));
        Assert.Equal("mastery-technique-trigger-inapplicable", Stage("piercing-shot", ctx).Status);
        var piercing = Stage("piercing-shot", ctx with { AlignedDeliveryVerified = true });
        Assert.Equal("replace-attack", piercing.RequiredActivity);
        Assert.False(piercing.Steps![0].SharesPriorProjectile);
        Assert.True(piercing.Steps[1].SharesPriorProjectile);
        Assert.True(piercing.Steps[1].OmitPositiveAbilityDamage);
        Assert.Equal("mastery-technique-trigger-inapplicable", Stage("hail-of-ammunition",
            ctx with { Targets = [new("a", 121)] }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeHandlingOperation.Draw, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeHandlingOperation.Draw, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeHandlingOperation.Stow, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeHandlingOperation.Stow, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeHandlingOperation.Drop, NativeCombatPayment.None)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeHandlingOperation.Drop, NativeCombatPayment.None)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeHandlingOperation.Transfer, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeHandlingOperation.Transfer, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeHandlingOperation.DonShield, NativeCombatPayment.PrimaryAction)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeHandlingOperation.DoffShield, NativeCombatPayment.PrimaryAction)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeHandlingOperation.PickUp, NativeCombatPayment.ObjectInteraction)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeHandlingOperation.Retrieve, NativeCombatPayment.PrimaryAction)]
    public void OrdinaryHandlingReceivesExactGripAndCustodyWithPaymentAndEvent(
        string policy, NativeHandlingOperation operation, NativeCombatPayment payment)
    {
        using var f = new Fixture();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("handling", "actor", "source", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        bool acquire = operation is NativeHandlingOperation.Draw or NativeHandlingOperation.PickUp or
            NativeHandlingOperation.Retrieve or NativeHandlingOperation.DonShield;
        var before = new NativeGrappleEquipmentGrip("item", 3,
            operation == NativeHandlingOperation.PickUp ? null : "actor", acquire ? [] : ["hand"]);
        var after = new NativeGrappleEquipmentGrip("item", 4,
            operation == NativeHandlingOperation.Transfer ? "receiver" : operation == NativeHandlingOperation.Drop ? null : "actor",
            acquire || operation == NativeHandlingOperation.Transfer ? ["hand"] : []);
        var request = new NativeEquipmentHandlingExecutionRequest(
            new("encounter", "handling", "actor", "source", actor.Revision, "item", 3, operation,
                operation != NativeHandlingOperation.Retrieve, RecipientId: operation == NativeHandlingOperation.Transfer ? "receiver" : null,
                DestinationId: "destination"),
            new("encounter", "handling", "actor", grapples.Revision, ["item"], ["hand"]),
            before, after, new("resolve", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "handling", EvidenceId: "handled", Outcome: NativeCombatEventOutcome.Completed));
        NativeEquipmentHandlingExecutionPlan Plan(NativeEquipmentHandlingExecutionRequest r,
            NativeGrappleState? state = null, NativeCombatActivityState? current = null, NativeCombatEventState? eventState = null) =>
            NativeEquipmentHandlingExecution.Plan(f.Catalog, current ?? actor, eventState ?? events, state ?? grapples, r, authority);
        Assert.Equal("invalid-input", Plan(request with { After = after with { Revision = 5 } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Before = before with { HoldingId = "different" } }).Status);
        Assert.Equal("stale-revision", Plan(request with { Handling = request.Handling with
            { ExpectedActivityRevision = actor.Revision - 1 } }).Status);
        Assert.Equal("unavailable", Plan(request, grapples with
            { Holds = [new("grip", "actor", "target", "hand")] }).Status);
        Assert.Equal("reevaluation-required", Plan(request, eventState: events with
            { Stack = [events.Stack[0] with { NeedsReevaluation = true }] }).Status);
        authority.ReceiveHandling = false;
        var refused = Plan(request);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Activity);
        Assert.Null(refused.Handoff);
        Assert.Null(refused.Envelope);
        authority.ReceiveHandling = true;
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(payment, result.Payment);
        Assert.Equal(before, result.Before);
        Assert.Equal(after, result.After);
        Assert.Equal(operation, result.Handoff!.Operation);
        Assert.Equal(3, result.Handoff.ExpectedItemRevision);
        Assert.Contains(new NativeCombatExecutionRevision("equipment-holding", "item", 3, 4),
            result.Envelope!.Revisions);
        Assert.Equal(new[] { "handling", "resolve", "handled" }, result.Envelope.NewReceiptIds);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(payment != NativeCombatPayment.PrimaryAction, result.Activity!.PrimaryActionAvailable);
        Assert.Equal(payment != NativeCombatPayment.ObjectInteraction, result.Activity.ObjectInteractionAvailable);
        Assert.Equal(actor.Budget, result.Activity.Budget);
        Assert.Equal("invalid-timing", Plan(request with {
            Handling = request.Handling with { ExpectedActivityRevision = result.Activity.Revision },
            Resolution = request.Resolution with { ExpectedRevision = result.Events.Revision }
        }, current: result.Activity, eventState: result.Events).Status);
        if (operation == NativeHandlingOperation.Stow)
        {
            var spent = actor with { ObjectInteractionAvailable = false };
            Assert.Equal(NativeCombatPayment.PrimaryAction, Plan(request, current: spent).Payment);
        }
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void QuickDrawCommitsExactAccessibleHoldingOnceWithoutOrdinaryInteraction(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1);
        var authority = new TechniqueAttackAuthority();
        const string trait = "trait.equipment.quick-draw";
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("draw", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var context = new NativeEquipmentOperationalContext("actor", "turn", Guid.NewGuid(), "draw",
            NativeEquipmentOperationalWindow.Draw, true, [], AccessibleDrawAndOrdinaryTimingVerified: true);
        var handling = new NativeHandlingRequest("encounter", "draw", "actor", trait, actor.Revision,
            "sword", 3, NativeHandlingOperation.Draw, true, DestinationId: "hand");
        var request = new NativeEquipmentQuickDrawRequest(source, context, handling,
            new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "draw",
                EvidenceId: "drawn", Outcome: NativeCombatEventOutcome.Completed),
            new("encounter", "draw", "actor", holds.Revision, ["sword"], ["hand"]));
        NativeEquipmentQuickDrawPlan Plan(NativeEquipmentQuickDrawRequest r) =>
            engine.PlanQuickDraw(actor, events, trained, item, holds, r, authority);
        Assert.Equal("invalid-input", Plan(request with { Handling = handling with { Accessible = false } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Handling = handling with { Operation = NativeHandlingOperation.Stow } }).Status);
        Assert.Equal("stale-revision", Plan(request with { Handling = handling with { ExpectedActivityRevision = 0 } }).Status);
        Assert.Equal("unauthorized", engine.PlanQuickDraw(actor, events, trained, item, holds, request,
            new TechniqueAttackAuthority(false)).Status);
        Assert.Equal("unavailable", engine.PlanQuickDraw(actor, events, trained, item,
            holds with { Holds = [new("hold", "actor", "other", "hand")] }, request, authority).Status);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal("sword", result.Handoff!.ItemOccurrenceId);
        Assert.Equal(3, result.Handoff.ExpectedItemRevision);
        Assert.Equal("hand", result.Handoff.DestinationId);
        Assert.True(result.Activity!.PrimaryActionAvailable);
        Assert.True(result.Activity.ObjectInteractionAvailable);
        Assert.True(result.Activity.Budget.ReactionAvailable);
        Assert.True(result.Activity.Budget.BonusActionAvailable);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.True(result.Use!.OncePerRefresh);
        Assert.Equal("mastery-operation-replayed", Plan(request with { Context = context with {
            CommittedUses = [result.Use] } }).Status);
        actor = result.Activity;
        events = new NativeCombatEventState("encounter", result.Events.Revision + 1, [new(
            new("second", "actor", trait, NativeCombatEventKind.Activity, "second-open"), NativeCombatEventPhase.Before)]);
        Assert.Equal("mastery-refresh-use-exhausted", Plan(request with {
            Context = context with { EventId = "second", OperationId = Guid.NewGuid(), CommittedUses = [result.Use] },
            Handling = handling with { EventId = "second", ExpectedActivityRevision = actor.Revision },
            Resolution = request.Resolution with { ActivityId = "second", ExpectedRevision = events.Revision },
            Occupation = request.Occupation with { EventId = "second" }
        }).Status);
    }

    private static NativeCatalogSnapshot CanonicalEquipmentCatalog()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "data", "rulesets",
            "first-party-001", "native", "equipment-qualifications.json")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(directory!.FullName, "data", "rulesets"), "first-party-001"));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, null)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, null)]
    [InlineData(NativeActionBudgetExperiment.Independent, "staff-sling")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "staff-sling")]
    [InlineData(NativeActionBudgetExperiment.Independent, "hoopak")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "hoopak")]
    public void FlexibleWeaponryIncorporatesExactSuccessorConfigurationIntoPaidAttack(string policy, string? canonical)
    {
        using var f = new Fixture();
        var catalog = canonical is null ? f.Catalog : CanonicalEquipmentCatalog();
        var type = "equipment.weapon." + (canonical ?? "mixed");
        var engine = new NativeEquipmentQualifications(catalog);
        var trained = canonical is null
            ? engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")))
            : new NativeEquipmentQualificationProjection(1, catalog.RulesetId, catalog.Fingerprint, "resolved",
                [new(type, "weapon", [new("fixture.training", "earned-training", "training", 2)])], [], []);
        if (canonical is not null) Assert.Equal(2, engine.Covers(trained, type).TrainingLevel);
        var item = new NativeVerifiedEquipmentItem("mixed", 3,
            new NativeCraftingReference(canonical is null ? "item.mixed" : "baseitem." + canonical,
                catalog.RulesetId, catalog.Fingerprint), 0, canonical == "hoopak" ? 3m : 4m, true);
        var source = new NativeStandardEquipmentAttackRequest(type, 0, 10, 1,
            ProfileId: "melee", NaturalReachFeet: 5, DistanceFeet: 5);
        var prior = source with { ProfileId = "projectile", HandsUsed = 2, DistanceFeet = null };
        var authority = new TechniqueAttackAuthority();
        const string trait = "trait.equipment.flexible-weaponry";
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var context = new NativeEquipmentOperationalContext("actor", "turn", Guid.NewGuid(), "transition",
            NativeEquipmentOperationalWindow.AttackConfigurationTransition, true, [], AttackEventId: "attack",
            TargetId: "target", PriorConfiguration: prior, InteractionCostTransitionVerified: true);
        var handling = new NativeHandlingRequest("encounter", "transition", "actor", trait, actor.Revision,
            "mixed", 3, NativeHandlingOperation.ChangeGrip, true);
        var transition = new NativeFlexibleWeaponryTransition(context, item with { Revision = 4 }, handling,
            new("encounter", "transition", "actor", holds.Revision, ["mixed"], ["left", "right"]));
        var melee = new NativeMeleeCommitmentRequest("target", source,
            new("attack", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack", EvidenceId: "paid"),
            new("encounter", "attack", "actor", holds.Revision, ["mixed"], ["left"]));
        var request = new NativeFlexibleWeaponryRequest(transition, Melee: melee);
        NativeFlexibleWeaponryPlan Plan(NativeFlexibleWeaponryRequest r) =>
            engine.PlanFlexibleWeaponry(actor, events, trained, item, holds, r, authority);
        Assert.Equal("invalid-input", Plan(request with { Melee = null }).Status);
        Assert.Equal("invalid-input", Plan(request with { Transition = transition with { After = item } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Transition = transition with {
            After = transition.After with { WeightPounds = 5 } } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Transition = transition with {
            Context = context with { InteractionCostTransitionVerified = false } } }).Status);
        Assert.Equal("unauthorized", engine.PlanFlexibleWeaponry(actor, events, trained, item, holds,
            request, new TechniqueAttackAuthority(false)).Status);
        var denied = engine.PlanFlexibleWeaponry(actor, events, trained, item,
            holds with { Holds = [new("hold", "actor", "other", "right")] }, request, authority);
        Assert.Equal("unavailable", denied.Status);
        Assert.Null(denied.Activity);
        Assert.Null(denied.Handoff);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0, result.Activity!.AttackSequences[0].Remaining);
        Assert.True(result.Activity.ObjectInteractionAvailable);
        Assert.Equal(3, result.Handoff!.ExpectedItemRevision);
        Assert.Equal("attack", result.Handoff.IncorporatedActivityEventId);
        Assert.Equal(4, result.Melee!.HoldingRevision);
        Assert.Equal("melee", result.Melee.ProfileId);
        Assert.Equal(NativeCombatEventPhase.During, result.Events!.Stack[^1].Phase);
        Assert.True(result.Use!.OncePerRefresh);
        Assert.Null(result.Release);
        Assert.Equal("mastery-operation-replayed", Plan(request with { Transition = transition with {
            Context = context with { CommittedUses = [result.Use] } } }).Status);
        Assert.Equal("mastery-refresh-use-exhausted", Plan(request with { Transition = transition with {
            Context = context with { OperationId = Guid.NewGuid(), CommittedUses = [result.Use] } } }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, null)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, null)]
    [InlineData(NativeActionBudgetExperiment.Independent, "staff-sling")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "staff-sling")]
    [InlineData(NativeActionBudgetExperiment.Independent, "hoopak")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "hoopak")]
    public void FlexibleWeaponryReceivesRangedSuccessorAndExactSingleAmmunitionExpenditure(string policy, string? canonical)
    {
        using var f = new Fixture();
        var catalog = canonical is null ? f.Catalog : CanonicalEquipmentCatalog();
        var type = "equipment.weapon." + (canonical ?? "mixed");
        var engine = new NativeEquipmentQualifications(catalog);
        var training = canonical is null
            ? engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")))
            : new NativeEquipmentQualificationProjection(1, catalog.RulesetId, catalog.Fingerprint, "resolved",
                [new(type, "weapon", [new("fixture.training", "earned-training", "training", 2)])], [], []);
        if (canonical is not null) Assert.Equal(2, engine.Covers(training, type).TrainingLevel);
        var item = new NativeVerifiedEquipmentItem("mixed", 3,
            new NativeCraftingReference(canonical is null ? "item.mixed" : "baseitem." + canonical,
                catalog.RulesetId, catalog.Fingerprint), 0, canonical == "hoopak" ? 3m : 4m, true);
        var before = new NativeStandardEquipmentAttackRequest(type, 0, 10, 1,
            ProfileId: "melee", NaturalReachFeet: 5);
        var source = before with { ProfileId = "projectile", HandsUsed = 2, DistanceFeet = 20 };
        var authority = new TechniqueAttackAuthority();
        const string trait = "trait.equipment.flexible-weaponry";
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var context = new NativeEquipmentOperationalContext("actor", "turn", Guid.NewGuid(), "transition",
            NativeEquipmentOperationalWindow.AttackConfigurationTransition, true, [], AttackEventId: "attack",
            TargetId: "target", PriorConfiguration: before, InteractionCostTransitionVerified: true);
        var handling = new NativeHandlingRequest("encounter", "transition", "actor", trait, actor.Revision,
            "mixed", 3, NativeHandlingOperation.ChangeGrip, true);
        var after = item with { Revision = 4 };
        var transition = new NativeFlexibleWeaponryTransition(context, after, handling,
            new("encounter", "transition", "actor", holds.Revision, ["mixed"], ["left", "right"]));
        var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(after.HoldingId, after.Revision, after.Definition, null, 0),
            new("supply", 1, new NativeCraftingReference(canonical is null ? "item.arrow" : "baseitem.sling-bullet", catalog.RulesetId, catalog.Fingerprint), 3, true),
            AttackEventId: "attack");
        var projectile = new NativeProjectileReleaseRequest("target", source, ammo,
            new("attack", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack", EvidenceId: "paid"),
            new("encounter", "attack", "actor", holds.Revision, ["mixed", "supply"], ["left", "right"]));
        var request = new NativeFlexibleWeaponryRequest(transition, Projectile: projectile);
        NativeFlexibleWeaponryPlan Plan(NativeFlexibleWeaponryRequest r) =>
            engine.PlanFlexibleWeaponry(actor, events, training, item, holds, r, authority);
        Assert.Equal("invalid-input", Plan(request with { Projectile = projectile with {
            Ammunition = ammo with { OperationId = context.OperationId } } }).Status);
        var refused = engine.PlanFlexibleWeaponry(actor, events, training, item, holds,
            request, new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", refused.Status);
        Assert.Null(refused.Activity);
        Assert.Null(refused.Release);
        var result = Plan(request);
        Assert.True(result.Status == "resolved", result.Status + ": " + result.Reason);
        Assert.Null(result.Melee);
        Assert.Equal(1L, result.Release!.Ammunition!.SupplyConsumed);
        Assert.Equal(ammo.OperationId, result.Release.Ammunition.OperationId);
        Assert.Equal(0, result.Activity!.AttackSequences[0].Remaining);
        Assert.True(result.Activity.ObjectInteractionAvailable);
        Assert.Equal(3, result.Handoff!.ExpectedItemRevision);
        Assert.Equal("attack", result.Handoff.IncorporatedActivityEventId);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            catalog.RulesetId, catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                NativeCombatWeaponQualification.Proficient), 2, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var received = engine.PlanProjectileHit(result.Activity, result.Events!, health, magic,
            new(result.Release, result.Activity.Revision, attack,
                new("finish", result.Events!.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                    EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed)), authority);
        Assert.Equal("resolved", received.Status);
        Assert.False(received.Attack!.Attack!.Hit);
        Assert.Null(received.Damage);
        Assert.Equal(ammo.OperationId, received.ConsumedReleaseOperationId);
        Assert.Equal("mastery-operation-replayed", Plan(request with { Transition = transition with {
            Context = context with { CommittedUses = [result.Use!] } } }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ConstantVigilanceBindsActualEntryToOnePaidMeleeAttack(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var authority = new TechniqueAttackAuthority();
        const string trait = "trait.equipment.constant-vigilance";
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter", "mover",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var reactor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("move", "mover", "movement", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var context = new NativeEquipmentOperationalContext("actor", "refresh", Guid.NewGuid(), "reaction",
            NativeEquipmentOperationalWindow.MovementEntry, true, [], AttackEventId: "attack",
            TargetId: "mover", ActualMovementEntryVerified: true);
        var response = new NativeCombatMovementResponseRequest("encounter", "move", "checkpoint", "entry",
            NativeCombatMovementResponseKind.AuthoredMovementReaction, NativeCombatMovementCause.OwnMovementOrAction,
            false, true, true, true, false, AuthoredGrantId: trait, AuthoredTriggerSatisfied: true,
            AuthoredTiming: NativeCombatEventPhase.Before);
        var pay = new NativeCombatActivityCommand("reaction", reactor.Revision, "encounter", "actor",
            reactor.TurnId, trait, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var opening = new NativeCombatEventCommand("open-reaction", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "reaction", new("reaction", "actor", trait, NativeCombatEventKind.Reaction,
                "checkpoint", NativeCombatTriggerKind.Event, "move", NativeCombatEventPhase.Before, "entry", "resource"));
        var request = new NativeConstantVigilanceRequest(context, source,
            new("encounter", "reaction", "actor", holds.Revision, ["sword"], ["hand"]),
            new(response, mover.Revision, pay, opening));
        NativeConstantVigilancePlan Begin(NativeConstantVigilanceRequest r) =>
            engine.BeginConstantVigilance(mover, reactor, events, trained, item, holds, r, authority);
        Assert.Equal("not-triggered", Begin(request with { Interruption = request.Interruption with {
            Response = response with { WithinReachBefore = true } } }).Status);
        Assert.Equal("not-triggered", Begin(request with { Interruption = request.Interruption with {
            Response = response with { Cause = NativeCombatMovementCause.Teleportation } } }).Status);
        Assert.Equal("unauthorized", engine.BeginConstantVigilance(mover, reactor, events, trained, item, holds,
            request, new TechniqueAttackAuthority(false)).Status);
        Assert.Equal("unavailable", engine.BeginConstantVigilance(mover, reactor, events, trained, item,
            holds with { Holds = [new("hold", "actor", "other", "hand")] }, request, authority).Status);
        var begun = Begin(request);
        Assert.Equal("resolved", begun.Status);
        Assert.False(begun.Reactor!.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, begun.Reactor.Budget.BonusActionAvailable);
        Assert.Equal(0m, mover.MovementSpent);
        Assert.Equal("mastery-operation-replayed", Begin(request with { Context = context with {
            CommittedUses = [begun.Receipt!.Use] } }).Status);
        reactor = begun.Reactor;
        events = begun.Events!;
        NativeCombatEventState Advance(NativeCombatEventCommand command)
        {
            var result = NativeCombatEventResolution.Plan(events, command, authority);
            Assert.Equal("resolved", result.Status);
            return result.State!;
        }
        events = Advance(new("reaction-ready", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
            "reaction", EvidenceId: "paid"));
        events = Advance(new("open-attack", events.Revision, "encounter", NativeCombatEventOperation.Open,
            "attack", new("attack", "actor", trait, NativeCombatEventKind.Activity, "attack-evidence",
                ParentId: "reaction", Timing: NativeCombatEventPhase.During)));
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "mover", trait,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", trait, "mover", health.OwnerId,
            health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 4,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var settlement = new NativeMovementAttackSettlementRequest(begun.Receipt!.Attack, reactor.Revision, mover.Revision,
            attack, new("complete-attack", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed), new(damage, magic.ScopeId, magic.Revision, []));
        var attackRequest = new NativeConstantVigilanceAttackRequest(begun.Receipt, source,
            new("encounter", "attack", "actor", holds.Revision, ["sword"], ["hand"]), settlement);
        NativeMovementAttackSettlementPlan Settle(NativeConstantVigilanceAttackRequest r) =>
            engine.PlanConstantVigilanceAttack(mover, reactor, events, trained, item, holds, health, magic, r, authority);
        Assert.Equal("invalid-input", Settle(attackRequest with { Settlement = settlement with {
            Attack = attack with { EventId = "other" } } }).Status);
        var miss = Settle(attackRequest with { Settlement = settlement with {
            Attack = attack with { FirstDie = 2 }, Damage = null } });
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Attack!.Attack!.Hit);
        Assert.Null(miss.Damage);
        var hit = Settle(attackRequest);
        Assert.Equal("resolved", hit.Status);
        Assert.Equal(16, hit.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(begun.Receipt.Attack, hit.ConsumedGrant);
        Assert.False(reactor.Budget.ReactionAvailable);
        Assert.Equal(0m, mover.MovementSpent);
        events = hit.Events!;
        Assert.Equal("invalid-timing", Settle(attackRequest with { Settlement = settlement with {
            Resolution = settlement.Resolution with { ExpectedRevision = events.Revision } } }).Status);

        // Pike Wall consumes the already settled entry hit, not another attack.
        const string wallTrait = "trait.equipment.pike-wall";
        events = Advance(new("open-wall", events.Revision, "encounter", NativeCombatEventOperation.Open,
            "wall", new("wall", "actor", wallTrait, NativeCombatEventKind.TriggeredEffect, "wall-opening",
                NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.After, "outcome")));
        var brace = NativeBraceResolution.Initialize("encounter", "actor") with {
            Occurrence = new("brace", "brace-source", "support", NativeBraceSupportKind.Surface, 0,
                new("actor", "next", NativeEffectBoundaryPhase.Start)) };
        var deadline = new NativeEffectBoundary("mover", "turn", NativeEffectBoundaryPhase.End);
        var contest = new NativePhysicalContestRequest("encounter", "contest", wallTrait, NativePhysicalContestKind.Shove,
            new("actor", "size.medium", 18, 0, 0, 0), new("mover", "size.medium", 8, 0, 0, 0));
        var wall = new NativePikeWallRequest(begun.Receipt, settlement, hit,
            context with { OperationId = Guid.NewGuid(), EventId = "wall",
                Window = NativeEquipmentOperationalWindow.MovementEntryAttackSettled,
                AuthorizedEntryReactionHitVerified = true, BraceAndAdjacentBracedAllyVerified = true,
                CommittedUses = [begun.Receipt.Use] }, source,
            new("encounter", "wall", "actor", holds.Revision, ["sword"], ["hand"]),
            reactor.Revision, mover.Revision, brace.Revision,
            new("complete-wall", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "wall",
                EvidenceId: "wall-outcome", Outcome: NativeCombatEventOutcome.Completed),
            contest, EffectOccurrenceId: "stop", Deadline: deadline);
        NativePikeWallPlan Wall(NativePikeWallRequest r, NativeBraceState? live = null) =>
            engine.PlanPikeWall(mover, reactor, events, trained, item, holds, live ?? brace, r, authority);
        Assert.Equal("invalid-input", Wall(wall with { SettledAttack = miss }).Status);
        Assert.Equal("ineligible", Wall(wall, brace with { Occurrence = null }).Status);
        Assert.Equal("invalid-input", Wall(wall with { Deadline = deadline with { ActorId = "actor" } }).Status);
        var failed = Wall(wall with { Contest = contest with { Initiator = contest.Initiator with {
            NaturalFace = 2 } }, EffectOccurrenceId = null, Deadline = null });
        Assert.Equal("resolved", failed.Status);
        Assert.Null(failed.Occurrence);
        Assert.NotNull(failed.Use);
        var stopped = Wall(wall);
        Assert.Equal("resolved", stopped.Status);
        Assert.Equal("mastery-operation-replayed", Wall(wall with { Context = wall.Context with {
            CommittedUses = [begun.Receipt.Use, stopped.Use!] } }).Status);
        var occurrence = stopped.Occurrence!;
        NativeEquipmentTimedObservation Observe(NativeEffectCriterionState state) =>
            new(occurrence, new("encounter", "movement-use", 0,
                [new("mastery-deadline", state, "boundary", deadline)]));
        var effects = new NativeEquipmentTimedUseRequest("encounter", "movement-use", "mover",
            NativeEquipmentTimedUseKind.VoluntaryMovement, [Observe(NativeEffectCriterionState.Unsatisfied)]);
        Assert.True(NativeEquipmentMovementUse.Plan(new(NativeCombatMovementCause.OwnMovementOrAction, effects),
            authority, f.Catalog).VoluntaryMovementPrevented);
        foreach (var cause in new[] { NativeCombatMovementCause.ForcedDisplacement,
            NativeCombatMovementCause.Teleportation, NativeCombatMovementCause.CompelledUsingOwnMovementOrAction })
            Assert.False(NativeEquipmentMovementUse.Plan(new(cause, effects), authority, f.Catalog).VoluntaryMovementPrevented);
        var speed = NativeEquipmentTimedUse.Plan(effects with { Kind = NativeEquipmentTimedUseKind.Speed,
            ApplicableSpeed = 30 }, authority);
        Assert.Equal(30m, speed.Speed);
        var expired = NativeEquipmentMovementUse.Plan(new(NativeCombatMovementCause.OwnMovementOrAction,
            effects with { Effects = [Observe(NativeEffectCriterionState.Satisfied)] }), authority, f.Catalog);
        Assert.False(expired.VoluntaryMovementPrevented);
        Assert.Contains("stop", expired.ExpiredOccurrenceIds!);
        Assert.Equal(0m, mover.MovementSpent);
        Assert.False(reactor.Budget.ReactionAvailable);
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("mover", "combatant-model.complex", "size.medium"),
            new("mover", "mover", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, hit.Damage!.Health!.Revision));
        foreach (bool success in new[] { true, false })
        {
            var c = success ? contest : contest with { Initiator = contest.Initiator with { NaturalFace = 2 } };
            var aScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "a-effects", 3, []);
            var bScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "b-effects", 4, []);
            var history = NativeCombatTimedContest.Plan(f.Catalog, reactor, mover, events, 3, 4,
                new(c, aScope, bScope, new("actor", "strength", c.Initiator.NaturalFace, null, []),
                    new("mover", "strength", c.Opponent.NaturalFace, null, []), reactor.Revision, mover.Revision, "wall-roll",
                    new("wall-roll-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "wall", EvidenceId: "wall-roll")), new TimedContestAuthority());
            Assert.Equal("ready-for-owner-commit", history.Status);
            authority.WallHistory = history;
            var current = history.Events!;
            var adapted = wall with { Contest = c, EffectOccurrenceId = success ? "stop" : null,
                Deadline = success ? deadline : null, Resolution = wall.Resolution with { ExpectedRevision = current.Revision } };
            var execution = new NativePikeWallExecutionRequest(adapted, mapping, "wall-roll", "b-effects", 4);
            NativePikeWallExecutionPlan Execute(NativePikeWallExecutionRequest r, long rev = 4) =>
                engine.PlanPikeWallExecution(mover, reactor, current, trained, item, holds, brace, 4, rev, r, authority);
            var accepted = Execute(execution);
            Assert.Equal("ready-for-owner-commit", accepted.Status);
            Assert.Equal(success, accepted.Wall!.Contest!.Succeeded);
            Assert.Equal(success, accepted.Wall.Occurrence is not null);
            Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "b-effects", 4, success ? 5 : 4),
                accepted.Envelope!.Revisions);
            Assert.DoesNotContain("wall-roll", accepted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("reaction", accepted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("damage", accepted.Envelope.NewReceiptIds);
            Assert.Equal("stale-revision", Execute(execution, 5).Status);
            Assert.Equal("invalid-input", Execute(execution with { Wall = adapted with {
                Contest = c with { Initiator = c.Initiator with { NaturalFace = 19 } } } }).Status);
            Assert.Equal("duplicate-event", Execute(execution with { Wall = adapted with {
                Resolution = adapted.Resolution with { CommandId = "wall-roll-checkpoint" } } }).Status);
            authority.WallHistory = null;
            Assert.Equal("unauthorized", Execute(execution).Status);
            authority.WallHistory = history;
            authority.ReceiveWall = false;
            var refused = Execute(execution);
            Assert.Equal("owner-transaction-unavailable", refused.Status);
            Assert.Null(refused.Envelope);
            Assert.Null(refused.Wall);
            authority.ReceiveWall = true;
        }
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void SunderReceivesExactObjectDamageWithShatteredSteelAndImpactOnce(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("sunder", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var maneuver = new NativeEquipmentManeuverRequest("sunder", actor.Revision, "encounter", "actor",
            "target", "object", "weapon", "sequence", NativeEquipmentManeuverKind.Sunder,
            new("roll", 15, null, Training: new(NativeProficiencyPlaytest.PolicyId, [],
                NativeCombatAttackSourceKind.Weapon, 3, 0, NativeCombatWeaponQualification.Proficient)),
            ObjectArmorClass: 12, ObjectDamage: new("damage", "object", 7, 28, 50, [3]));
        var context = new NativeEquipmentOperationalContext("actor", "turn", Guid.NewGuid(), "damage",
            NativeEquipmentOperationalWindow.SunderBeforeDamage, true, [], AttackEventId: "roll",
            EligibleSunderVerified: true, ObjectOccurrenceId: "object", ExpectedObjectRevision: 7);
        var request = new NativeEquipmentSunderRequest(source, maneuver,
            new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "sunder",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed),
            new("encounter", "sunder", "actor", holds.Revision, ["sword"], ["hand"]),
            new(8, true, context, 6));
        NativeEquipmentSunderPlan Plan(NativeEquipmentSunderRequest r) =>
            engine.PlanEquipmentSunder(actor, events, trained, item, holds, r, authority);
        Assert.Equal("invalid-input", Plan(request with { Composition = request.Composition! with {
            AdditionalDieFace = 11 } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Composition = request.Composition! with {
            ShatteredSteel = null, AdditionalDieFace = null } }).Status);
        var untrained = engine.Resolve(f.Request());
        var untrainedManeuver = maneuver with { Attack = maneuver.Attack with {
            Training = maneuver.Attack.Training! with {
                WeaponQualification = NativeCombatWeaponQualification.Nonproficient } } };
        var denied = engine.PlanEquipmentSunder(actor, events, untrained, item, holds,
            request with { Maneuver = untrainedManeuver }, authority);
        Assert.Equal("mastery-trait-unavailable", denied.Status);
        Assert.Null(denied.Activity);
        Assert.Null(denied.Events);
        var deniedMiss = engine.PlanEquipmentSunder(actor, events, untrained, item, holds,
            request with { Maneuver = untrainedManeuver with { ObjectArmorClass = 30, ObjectDamage = null },
                Composition = null }, authority);
        Assert.Equal("mastery-trait-unavailable", deniedMiss.Status);
        Assert.Null(deniedMiss.Activity);
        Assert.Equal("invalid-input", Plan(request with { Maneuver = maneuver with {
            ObjectDamage = maneuver.ObjectDamage! with { IncomingDamage = 56 } } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Composition = request.Composition! with {
            ShatteredSteel = context with { ExpectedObjectRevision = 6 } } }).Status);
        Assert.Equal("unauthorized", engine.PlanEquipmentSunder(actor, events, trained, item, holds,
            request, new TechniqueAttackAuthority(false)).Status);
        var miss = Plan(request with { Maneuver = maneuver with { ObjectArmorClass = 30, ObjectDamage = null },
            Composition = null });
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Maneuver!.Succeeded);
        Assert.Null(miss.Maneuver.Damage);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(11, result.Maneuver!.Damage!.FinalDamage);
        Assert.Equal("object", result.Maneuver.Damage.ItemOccurrenceId);
        Assert.Equal(7L, result.Maneuver.Damage.ExpectedObjectRevision);
        Assert.Equal(0, result.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Null(result.Maneuver.Possession);

        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            "encounter", "mapping", 4, new("actor", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.complex", "size.medium"),
            new("object", "target", NativeCombatTargetKind.Component, NativeCombatDamageReceiverKind.SourceSpecific,
                "object-owner", 7, "fixture.object-durability"));
        var execution = new NativeSunderExecutionRequest(mapping, request,
            new(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effects", 0, []), target.Revision, conditions.Revision);
        NativeSunderExecutionPlan Execute(NativeSunderExecutionRequest r, long revision = 7) =>
            engine.PlanSunderExecution(actor, target, events, trained, item, holds, conditions, 4, revision, 0, r, authority);
        Assert.Equal("receiver-required", Execute(execution).Status);
        authority.SunderObject = new(result.Maneuver.Damage!, "object-owner", "fixture.object-durability", 8);
        var committed = Execute(execution);
        Assert.Equal("ready-for-owner-commit", committed.Status);
        Assert.Equal(11, committed.Object!.Damage.FinalDamage);
        Assert.Equal(0, committed.Sunder!.Activity!.AttackSequences[0].Remaining);
        Assert.Contains(committed.Envelope!.Revisions, x => x == new NativeCombatExecutionRevision("specialized-receiver", "object-owner", 7, 8));
        Assert.DoesNotContain(committed.Envelope.Revisions, x => x.Domain == "health");
        Assert.Equal("object", committed.Envelope.TargetId);
        authority.ActiveEffects = scope =>
        {
            NativeActiveTraitRollObservation Entry(string traitId, string id, string? source = null) =>
                new(traitId, new(id, "encounter", "feature.fixture", "source", "actor", "activation", 0,
                    [new("deadline", NativeEffectCriterionKind.FixedTime, Duration: 12)]),
                    new("encounter", scope.Roll.EventId, 6, []), RestrictedSourceOccurrenceId: source);
            return new(scope, [Entry("trait.equipment.sap", "other-sap"),
                Entry("trait.equipment.focused-strike", "other-focus", "sword")], "sword");
        };
        var sharedSunder = Execute(execution);
        Assert.Equal("ready-for-owner-commit", sharedSunder.Status);
        Assert.Equal(11, sharedSunder.Object!.Damage.FinalDamage);
        Assert.Equal(new[] { "other-sap", "other-focus" }, sharedSunder.Effects!.ConsumedOccurrenceIds);
        Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "effects", 0, 1),
            sharedSunder.Envelope!.Revisions);
        authority.ReceiveSunder = false;
        Assert.Null(Execute(execution).Envelope);
        authority.ReceiveSunder = true;
        authority.ActiveEffects = _ => null;
        Assert.Equal("active-trait-roll-evidence-required", Execute(execution).Status);
        authority.ActiveEffects = scope => new(scope, []);
        Assert.Equal("stale-revision", Execute(execution, 8).Status);
        Assert.Equal("invalid-input", Execute(execution with { Target = mapping with {
            Target = mapping.Target with { ReceiverKind = NativeCombatDamageReceiverKind.OrdinaryHealth } } }).Status);
        Assert.Equal("duplicate-event", Execute(execution with { Sunder = request with {
            Resolution = request.Resolution with { CommandId = "roll" } } }).Status);
        authority.SunderObject = authority.SunderObject with { ReceiverOwnerId = "wrong-owner" };
        Assert.Equal("invalid-input", Execute(execution).Status);
        authority.SunderObject = authority.SunderObject with { ReceiverOwnerId = "object-owner" };
        authority.ReceiveSunder = false;
        var refused = Execute(execution);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Sunder);
        Assert.Null(refused.Object);
        Assert.Null(refused.Envelope);
        authority.ReceiveSunder = true;
        var missed = Execute(execution with { Sunder = request with {
            Maneuver = maneuver with { ObjectArmorClass = 30, ObjectDamage = null }, Composition = null } });
        Assert.Equal("ready-for-owner-commit", missed.Status);
        Assert.False(missed.Sunder!.Maneuver!.Succeeded);
        Assert.Null(missed.Object);
        Assert.Contains(missed.Envelope!.Revisions, x => x == new NativeCombatExecutionRevision("specialized-receiver", "object-owner", 7, 7));
    }

    [Fact]
    public void ConcentratedShotRequiresTwoVerifiedOrdinaryOpportunitiesAndRetainsOneAttack()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("bow", 3,
            new NativeCraftingReference("item.bow", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        var payment = new NativeEquipmentOrdinaryAttackCommitment("action", ["attack-1", "attack-2"], true);
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 40)], [], OrdinaryAttackCommitment: payment);
        NativeEquipmentTechniqueCandidate Stage(NativeEquipmentTechniqueContext evidence) =>
            engine.StageAdvancedMastery(trained, item, source, "trait.equipment.concentrated-shot", evidence);
        var plan = Stage(context);
        Assert.Equal("staged", plan.Status);
        Assert.Equal("replace-two-ordinary-attacks", plan.RequiredActivity);
        Assert.False(plan.RequiresBonusAction);
        Assert.Equal("action", plan.OrdinaryAttackCommitment!.AttackActionId);
        Assert.Equal(new[] { "attack-1", "attack-2" }, plan.OrdinaryAttackCommitment.OpportunityIds);
        var step = Assert.Single(plan.Steps!);
        Assert.Equal(NativeEquipmentTechniqueStepKind.Attack, step.Kind);
        Assert.Equal(new NativeEquipmentDamageDice(1, 8), step.UnescalatedSupplementalDiceOnHit);
        Assert.Equal("piercing", step.SupplementalDamageType);
        Assert.False(step.OmitPositiveAbilityDamage);
        Assert.False(step.SharesPriorProjectile);
        foreach (var invalid in new NativeEquipmentOrdinaryAttackCommitment?[] {
            null, payment with { Verified = false }, payment with { AttackActionId = "" },
            payment with { OpportunityIds = ["attack-1"] },
            payment with { OpportunityIds = ["attack-1", "attack-1"] },
            payment with { OpportunityIds = ["attack-1", "attack-2", "attack-3"] } })
            Assert.Equal("mastery-technique-trigger-inapplicable",
                Stage(context with { OrdinaryAttackCommitment = invalid }).Status);
        Assert.Equal("mastery-recursion-suppressed", Stage(context with { ConstituentAttack = true }).Status);
        Assert.Equal("mastery-refresh-use-exhausted", Stage(context with
            { OperationId = Guid.NewGuid(), EventId = "next-declaration", CommittedUses = [plan.Use!] }).Status);
        Assert.Equal("mastery-trait-unavailable", engine.StageAdvancedMastery(engine.Resolve(f.Request()),
            item, source, "trait.equipment.concentrated-shot", context).Status);
    }

    [Fact]
    public void SuppressiveShotRequiresVerifiedResolvedAttackAndScopedReleaseEvidence()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("bow", 3,
            new NativeCraftingReference("item.bow", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 40)], [],
            OrdinaryAttackCommitment: new("action", ["attack-1"], true));
        NativeEquipmentTechniqueCandidate Stage(NativeEquipmentTechniqueContext evidence) =>
            engine.StageAdvancedMastery(trained, item, source, "trait.equipment.suppressive-shot", evidence);
        var plan = Stage(context);
        Assert.Equal("staged", plan.Status);
        Assert.Equal("replace-attack", plan.RequiredActivity);
        Assert.Null(Assert.Single(plan.Steps!).UnescalatedSupplementalDiceOnHit);
        Assert.Equal("mastery-technique-trigger-inapplicable",
            Stage(context with { Targets = [new("target", 121)] }).Status);
        Assert.Equal("mastery-technique-trigger-inapplicable",
            Stage(context with { OrdinaryAttackCommitment = null }).Status);
        var outcome = new NativeEquipmentTechniqueOutcomeContext("actor", "turn", Guid.NewGuid(),
            "outcome", "attack", "target", 0, true, false, false, false, [plan.Use!],
            OrdinaryMissVerified: true, TargetAwareOfAttackVerified: true, VerifiedTargetFootprintId: "footprint");
        var staged = NativeEquipmentQualifications.StageTechniqueOutcome(plan, outcome);
        Assert.Equal("staged", staged.Status);
        Assert.Equal(NativeEquipmentTechniqueOutcomeEffect.NextAttackDisadvantageUntilVoluntaryDeparture,
            staged.Effect);
        Assert.Equal("footprint", staged.ReleaseFootprintId);
        Assert.Equal(NativeEquipmentMasteryDeadline.WielderNextStart, staged.Deadline);
        Assert.Equal("staged", NativeEquipmentQualifications.StageTechniqueOutcome(plan, outcome with
            { Hit = true, OrdinaryMissVerified = false }).Status);
        foreach (var invalid in new[] {
            outcome with { OrdinaryMissVerified = false },
            outcome with { TargetAwareOfAttackVerified = false },
            outcome with { VerifiedTargetFootprintId = null },
            outcome with { ExactCommittedPlanAndAttackVerified = false },
            outcome with { Hit = true },
            outcome with { TargetId = "other" },
            outcome with { CommittedUses = [] } })
            Assert.NotEqual("staged", NativeEquipmentQualifications.StageTechniqueOutcome(plan, invalid).Status);
        Assert.NotEqual("staged", NativeEquipmentQualifications.StageTechniqueOutcome(plan, outcome with
            { OperationId = Guid.NewGuid(), EventId = "another-effect", CommittedUses = [plan.Use!, staged.Use!] }).Status);
    }

    [Fact]
    public void OperationalMasteryRespectsTimingAndExistingStateOwners()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("sword", 3, Ref("item.sword"), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5);
        var draw = new NativeEquipmentOperationalContext("actor", "turn", Guid.NewGuid(), "event",
            NativeEquipmentOperationalWindow.Draw, true, [], AccessibleDrawAndOrdinaryTimingVerified: true);
        NativeEquipmentOperationalCandidate Stage(string name, NativeEquipmentOperationalContext evidence) =>
            engine.StageOperationalMastery(trained, item, source, "trait.equipment." + name, evidence);
        var quick = Stage("quick-draw", draw);
        Assert.Equal(NativeEquipmentOperationalEffect.FreeDraw, quick.Effect);
        Assert.Equal("free-activity", quick.RequiredActivity);
        Assert.True(quick.Use!.OncePerRefresh);
        Assert.Equal("mastery-refresh-use-exhausted", Stage("quick-draw", draw with
            { EventId = "another", OperationId = Guid.NewGuid(), CommittedUses = [quick.Use!] }).Status);
        Assert.Equal("mastery-operational-trigger-inapplicable", Stage("quick-draw", draw with
            { AccessibleDrawAndOrdinaryTimingVerified = false }).Status);
        var entry = draw with { Window = NativeEquipmentOperationalWindow.MovementEntry,
            TargetId = "mover", ActualMovementEntryVerified = true };
        var reaction = Stage("constant-vigilance", entry);
        Assert.Equal("reaction", reaction.RequiredActivity);
        Assert.False(reaction.Use!.OncePerRefresh);
        var wall = Stage("pike-wall", entry with
            { Window = NativeEquipmentOperationalWindow.MovementEntryAttackSettled,
                AttackEventId = "entry-attack", AuthorizedEntryReactionHitVerified = true,
                BraceAndAdjacentBracedAllyVerified = true });
        Assert.Equal(NativeEquipmentOperationalEffect.MovementStopContest, wall.Effect);
        Assert.Null(wall.RequiredActivity);
        Assert.Equal(5, Stage("pole-vaulter", draw with { Window = NativeEquipmentOperationalWindow.Jump,
            OrdinaryJumpPrerequisitesVerified = true }).Amount);
        var sunder = Stage("shattered-steel", draw with { Window = NativeEquipmentOperationalWindow.SunderBeforeDamage,
            AttackEventId = "sunder", EligibleSunderVerified = true, ObjectOccurrenceId = "object",
            ExpectedObjectRevision = 2 });
        Assert.Equal(NativeEquipmentOperationalEffect.AdditionalObjectDamageDie, sunder.Effect);
        Assert.Equal(1, sunder.Amount);
        Assert.Equal(10, sunder.DieSides);
        Assert.Equal("object", sunder.ObjectOccurrenceId);

        item = new("crossbow", 3, Ref("item.crossbow"), -1, 3m, true);
        source = new("equipment.weapon.crossbow", 0, 10, 1);
        var close = Stage("close-quarters-combat", draw with { Window = NativeEquipmentOperationalWindow.BeforeRangedAttackRoll,
            AttackEventId = "attack", TargetId = "target", CloseRangePenaltyAppliesVerified = true });
        Assert.Equal(NativeEquipmentOperationalEffect.RemoveCloseRangePenalty, close.Effect);
        item = new("mixed", 3, Ref("item.mixed"), 0, 4m, true);
        source = new("equipment.weapon.mixed", 0, 10, 2, ProfileId: "projectile");
        var transition = draw with { Window = NativeEquipmentOperationalWindow.AttackConfigurationTransition,
            AttackEventId = "attack", InteractionCostTransitionVerified = true,
            PriorConfiguration = source with { ProfileId = "melee", HandsUsed = 1 } };
        var flexible = Stage("flexible-weaponry", transition);
        Assert.Equal(NativeEquipmentOperationalEffect.IntegratedConfigurationChange, flexible.Effect);
        Assert.True(flexible.Use!.OncePerRefresh);
        Assert.Equal("melee", flexible.BeforeConfiguration!.ProfileId);
        Assert.Equal("projectile", flexible.AfterConfiguration!.ProfileId);
        Assert.Equal("mastery-operational-trigger-inapplicable", Stage("flexible-weaponry",
            transition with { InteractionCostTransitionVerified = false }).Status);
    }

    [Fact]
    public void SteadyLoaderGrantAuthorizesOneHandedReloadAndRetainsCost()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("crossbow", 1, Ref("item.crossbow"), -1, 3m, true);
        var supply = new NativeEquipmentAmmunitionSupply("supply", 1, Ref("item.arrow"), 3, true);
        var context = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0), supply);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow", 0, 10, 1);
        var crossbowLoad = engine.StageAmmunition(training, item, request,
            context, NativeEquipmentAmmunitionOperation.Reload, useSteadyLoader: true);
        Assert.Equal("staged", crossbowLoad.Status);
        Assert.True(crossbowLoad.SteadyLoaderApplied);
        Assert.Equal("object-interaction", crossbowLoad.ReloadCost);
        Assert.Equal(1L, crossbowLoad.SupplyConsumed);
        var untrained = engine.Resolve(f.Request());
        Assert.Equal("steady-loader-inapplicable", engine.StageAmmunition(untrained, item, request,
            context, NativeEquipmentAmmunitionOperation.Reload, useSteadyLoader: true).Status);
        item = new("loader", 1, Ref("item.action-loader"), -1, 3m, true);
        request = request with { EquipmentTypeId = "equipment.weapon.action-loader" };
        context = context with { Loaded = new(item.HoldingId, item.Revision, item.Definition, null, 0) };
        var load = engine.StageAmmunition(training, item, request, context,
            NativeEquipmentAmmunitionOperation.Reload, useSteadyLoader: true);
        Assert.Equal("staged", load.Status);
        Assert.True(load.SteadyLoaderApplied);
        Assert.Equal("action", load.ReloadCost);
        Assert.Equal(2L, load.SupplyConsumed);
        Assert.Equal("insufficient-reload-hands", engine.StageAmmunition(training, item, request,
            context, NativeEquipmentAmmunitionOperation.Reload).Status);
    }

    [Fact]
    public void OrdinaryShieldAndParryUseActualStatisticsAndTraining()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one"),
            new NativeEquipmentQualificationSource("feature.shield-training", "two")));
        var untrained = engine.Resolve(f.Request());
        var shield = new NativeVerifiedEquipmentItem("shield", 4,
            new NativeCraftingReference("item.test-shield", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            0, 6m, true);
        var request = new NativeStandardEquipmentAttackRequest("equipment.shield.test", 0, 10, 1);
        var profile = engine.ResolveVerifiedShieldDefense(untrained, shield, request, true, true);
        Assert.Equal("resolved", profile.Status);
        Assert.Equal(2, profile.ShieldAcBonus);
        Assert.True(profile.Untrained);
        Assert.False(profile.BlockEligibleByTraining);
        var untrainedActual = engine.ResolveVerifiedShieldDefense(untrained, shield, request, true, false,
            new("shield", 4, 3, -5));
        Assert.Equal("resolved", untrainedActual.Status);
        Assert.Equal(3, untrainedActual.ShieldAcBonus);
        Assert.Equal(-5, untrainedActual.SpeedAdjustmentFeet);
        Assert.True(untrainedActual.Untrained);
        Assert.False(untrainedActual.BlockEligibleByTraining);
        Assert.Equal("unresolved-actual-shield-statistics",
            engine.ResolveVerifiedShieldDefense(trained, shield, request, true, false).Status);
        var actual = engine.ResolveVerifiedShieldDefense(trained, shield, request, true, false,
            new("shield", 4, 3, -5));
        Assert.Equal(3, actual.ShieldAcBonus);
        Assert.Equal(-5, actual.SpeedAdjustmentFeet);
        Assert.True(actual.BlockEligibleByTraining);
        Assert.Equal("unresolved-actual-shield-statistics",
            engine.ResolveVerifiedShieldDefense(trained, shield, request, true, false,
                new("shield", 3, 3, -5)).Status);
        var context = new NativeEquipmentDefenseContext("actor", "turn", Guid.NewGuid(), "event",
            "incoming", "attacker", "actor", NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage,
            true, true, true, [], ShieldAcBonus: actual.ShieldAcBonus);
        var block = engine.StageOrdinaryEquipmentDefense(trained, shield, request,
            NativeEquipmentOrdinaryDefense.Block, context);
        Assert.Equal(10, block.DieSides);
        Assert.Equal(3, block.Amount);
        Assert.Equal("trait.equipment.bulwark", block.Use!.TraitId);
        Assert.Equal("mastery-defense-trigger-inapplicable", engine.StageOrdinaryEquipmentDefense(
            untrained, shield, request, NativeEquipmentOrdinaryDefense.Block, context).Status);
        var sword = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            0, 3m, true);
        request = request with { EquipmentTypeId = "equipment.weapon.sword" };
        context = context with { Window = NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome };
        Assert.Equal(2, engine.StageOrdinaryEquipmentDefense(untrained, sword, request,
            NativeEquipmentOrdinaryDefense.Parry, context).Amount);
        Assert.Equal(4, engine.StageOrdinaryEquipmentDefense(trained, sword, request,
            NativeEquipmentOrdinaryDefense.Parry, context).Amount);
    }

    [Fact]
    public void ControlRidersAndWeaponMediatedTechniquesRequireVerifiedSources()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one"),
            new NativeEquipmentQualificationSource("feature.shield-training", "two")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("flexible", 3, Ref("item.flexible-test"), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.flexible-test", 0, 10, 1,
            NaturalReachFeet: 5);
        var hit = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "hit",
            "attack", "target", NativeEquipmentMasteryPhase.SettledDamagingHit, true, []);
        NativeEquipmentMasteryCandidate Rider(string name, NativeEquipmentMasteryContext context) =>
            engine.StageMastery(trained, item, source, "trait.equipment." + name, context);
        Assert.Equal(NativeEquipmentMasteryEffect.PullContest, Rider("pull", hit).Effect);
        Assert.Equal(NativeEquipmentMasteryEffect.TripContest, Rider("topple", hit).Effect);
        Assert.Equal(NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage,
            Rider("concussive-blow", hit).Effect);
        Assert.Equal("mastery-trigger-inapplicable", Rider("disarming-strike", hit).Status);
        Assert.Equal("held-object", Rider("disarming-strike", hit with
            { EligibleHeldTargetItemId = "held-object" }).TargetItemId);
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 5)], []);
        NativeEquipmentTechniqueCandidate Stage(string name) =>
            engine.StageAdvancedMastery(trained, item, source, "trait.equipment." + name, context);
        var wrap = Stage("wrap");
        Assert.Equal("replace-attack", wrap.RequiredActivity);
        Assert.Equal(NativeEquipmentTechniqueStepKind.WeaponGrappleContest, wrap.Steps![0].Kind);
        item = new("sword", 3, Ref("item.sword"), 0, 3m, true);
        source = source with { EquipmentTypeId = "equipment.weapon.sword", DamageType = "piercing" };
        var skewer = Stage("skewer");
        var outcome = new NativeEquipmentTechniqueOutcomeContext("actor", "turn", Guid.NewGuid(),
            "outcome", "attack", "target", 0, true, true, true, false, [skewer.Use!]);
        Assert.Equal(NativeEquipmentTechniqueOutcomeEffect.WeaponGrappleContest,
            NativeEquipmentQualifications.StageTechniqueOutcome(skewer, outcome).Effect);
        var reeling = Stage("reeling-blow");
        Assert.Equal(NativeEquipmentTechniqueOutcomeEffect.PreventReactions,
            NativeEquipmentQualifications.StageTechniqueOutcome(reeling, outcome with
                { CommittedUses = [reeling.Use!] }).Effect);
        Assert.Equal("mastery-technique-outcome-inapplicable",
            NativeEquipmentQualifications.StageTechniqueOutcome(reeling, outcome with
                { CommittedUses = [reeling.Use!], DamagingHit = false }).Status);
        item = new("shield", 3, Ref("item.test-shield"), 0, 6m, true);
        source = source with { EquipmentTypeId = "equipment.shield.test", DamageType = "bludgeoning" };
        var slam = Stage("shield-slam");
        Assert.Equal(NativeEquipmentTechniqueOutcomeEffect.PushAndProneContest,
            NativeEquipmentQualifications.StageTechniqueOutcome(slam, outcome with
                { CommittedUses = [slam.Use!] }, CanonicalEquipmentCatalog()).Effect);
    }

    [Fact]
    public void HarpoonOrdinaryProfilesDoNotAuthorizeRemoteTether()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("harpoon", 1,
            new NativeCraftingReference("item.harpoon", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 5m, true);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.harpoon", 0, 10, 1,
            ProfileId: "melee", NaturalReachFeet: 5, DistanceFeet: 5);
        Assert.Equal("resolved", engine.ResolveVerifiedItemAttackProfile(trained, item, request).Status);
        Assert.Equal("resolved", engine.ResolveVerifiedItemAttackProfile(trained, item,
            request with { ProfileId = "thrown", DistanceFeet = 20 }).Status);
        Assert.Equal("unresolved-operation-mode", engine.ResolveVerifiedItemAttackProfile(trained, item,
            request with { ProfileId = "thrown", OperatingMode = "remote-tether" }).Status);
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 5)], []);
        Assert.Equal("staged", engine.StageAdvancedMastery(trained, item, request,
            "trait.equipment.skewer", context).Status);
        Assert.Equal("mastery-technique-trigger-inapplicable", engine.StageAdvancedMastery(trained, item,
            request with { ProfileId = "thrown" }, "trait.equipment.skewer", context).Status);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "equipment-profile-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public Fixture(bool thrownFlurry = false, bool lightFixture = false,
            Func<string, string>? rewriteTraits = null)
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(native, "skills.json"), """
                {"skills":[{"id":"skill.tumble","name":"Tumble","kind":"skill","defaultAbility":"dexterity"},
                    {"id":"skill.insight","name":"Insight","kind":"skill","defaultAbility":"wisdom"},
                    {"id":"skill.jump","name":"Jump","kind":"skill","defaultAbility":"strength"}]}
                """);
            File.WriteAllText(Path.Combine(native, "equipment.json"), """
            {
              "equipmentGroups": [
                {"id":"equipment.group.shield.all","name":"Shields","kind":"equipment-group","equipmentCategory":"shield","handlingPolicy":{"light":1,"normal":1,"heavy":1,"excessive":null}},
                {"id":"equipment.group.weapon.flexible","name":"Flexible","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                {"id":"equipment.group.weapon.all","name":"Weapons","kind":"equipment-group","equipmentCategory":"weapon","handlingPolicy":{"light":1,"normal":1,"heavy":2,"excessive":null}},
                {"id":"equipment.group.weapon.martial","name":"Martial","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                {"id":"equipment.group.weapon.martial-finesse-or-light","name":"Conditional Martial","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.martial"],"membershipCondition":"martial-finesse-or-relative-light"},
                {"id":"equipment.group.weapon.bow","name":"Bow","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"],"handlingPolicy":{"light":2,"normal":2,"heavy":2,"excessive":null}},
                {"id":"equipment.group.weapon.other","name":"Other","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"],"handlingPolicy":{"light":1,"normal":2,"heavy":2,"excessive":null}}
              ],
              "equipmentTypes":[
                {"id":"equipment.weapon.harpoon","name":"Harpoon","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"traitGrants":[{"traitId":"trait.equipment.deadeye","requiredTrainingLevel":2},{"traitId":"trait.equipment.slow","requiredTrainingLevel":2},{"traitId":"trait.equipment.skewer","requiredTrainingLevel":2},{"traitId":"trait.equipment.hamstring","requiredTrainingLevel":2}],"bulk":0,"weight":5,"weightUnit":"lb","remoteTetherStatus":"pending","attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":8},"damageTypes":["piercing"]},{"id":"thrown","delivery":"thrown","governingAbility":"strength","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":20,"maximum":60}}]},
                {"id":"equipment.weapon.flexible-test","name":"Flexible Test","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.flexible"],"bulk":0,"weight":2,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.pull","requiredTrainingLevel":2},{"traitId":"trait.equipment.topple","requiredTrainingLevel":2},{"traitId":"trait.equipment.disarming-strike","requiredTrainingLevel":2},{"traitId":"trait.equipment.concussive-blow","requiredTrainingLevel":2},{"traitId":"trait.equipment.wrap","requiredTrainingLevel":2},{"traitId":"trait.equipment.long-tether","requiredTrainingLevel":2}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":4},"damageTypes":["bludgeoning"]}]},
                {"id":"equipment.shield.test","name":"Test Shield","kind":"equipment-type","equipmentCategory":"shield","groupIds":["equipment.group.shield.all"],"bulk":0,"weight":6,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.bulwark","requiredTrainingLevel":2},{"traitId":"trait.equipment.interception","requiredTrainingLevel":2},{"traitId":"trait.equipment.shield-wall","requiredTrainingLevel":2},{"traitId":"trait.equipment.redirect-strike","requiredTrainingLevel":2},{"traitId":"trait.equipment.shield-slam","requiredTrainingLevel":2}],"shieldStatistics":{"acBonus":2,"speedAdjustmentFeet":0},"attackProfiles":[{"id":"bash","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":4},"damageTypes":["bludgeoning"]}]},
                {"id":"equipment.weapon.sword","name":"Sword","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial"],"bulk":0,"weight":3,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.versatile"},{"traitId":"trait.equipment.flex","requiredTrainingLevel":2},{"traitId":"trait.equipment.slow","requiredTrainingLevel":2},{"traitId":"trait.equipment.sap","requiredTrainingLevel":2},{"traitId":"trait.equipment.vex","requiredTrainingLevel":2},{"traitId":"trait.equipment.graze","requiredTrainingLevel":2},{"traitId":"trait.equipment.weak-spot","requiredTrainingLevel":2},{"traitId":"trait.equipment.deadeye","requiredTrainingLevel":2},{"traitId":"trait.equipment.long-tether","requiredTrainingLevel":2},{"traitId":"trait.equipment.focused-strike","requiredTrainingLevel":2},{"traitId":"trait.equipment.push","requiredTrainingLevel":2},{"traitId":"trait.equipment.vicious-strike","requiredTrainingLevel":2},{"traitId":"trait.equipment.parry"},{"traitId":"trait.equipment.quick-parry","requiredTrainingLevel":2},{"traitId":"trait.equipment.nimble-duelist","requiredTrainingLevel":2},{"traitId":"trait.equipment.fortified-position","requiredTrainingLevel":2},{"traitId":"trait.equipment.battery-strike","requiredTrainingLevel":2},{"traitId":"trait.equipment.flurry","requiredTrainingLevel":2},{"traitId":"trait.equipment.hamstring","requiredTrainingLevel":2},{"traitId":"trait.equipment.reeling-blow","requiredTrainingLevel":2},{"traitId":"trait.equipment.skewer","requiredTrainingLevel":2},{"traitId":"trait.equipment.cleave","requiredTrainingLevel":2},{"traitId":"trait.equipment.heavy-cleave","requiredTrainingLevel":2},{"traitId":"trait.equipment.whirling-strike","requiredTrainingLevel":2},{"traitId":"trait.equipment.shockwave","requiredTrainingLevel":2},{"traitId":"trait.equipment.sweeping-trip","requiredTrainingLevel":2},{"traitId":"trait.equipment.quick-draw","requiredTrainingLevel":2},{"traitId":"trait.equipment.constant-vigilance","requiredTrainingLevel":2},{"traitId":"trait.equipment.pike-wall","requiredTrainingLevel":2},{"traitId":"trait.equipment.pole-vaulter","requiredTrainingLevel":2},{"traitId":"trait.equipment.shattered-steel","requiredTrainingLevel":2},{"traitId":"trait.equipment.impact"}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":8},"damageTypes":["slashing","piercing"],"versatileDice":{"count":1,"sides":10}}]},
                {"id":"equipment.weapon.bow","name":"Bow","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.bow"],"bulk":0,"weight":2,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.distant-striker","requiredTrainingLevel":2},{"traitId":"trait.equipment.hail-of-ammunition","requiredTrainingLevel":2},{"traitId":"trait.equipment.piercing-shot","requiredTrainingLevel":2},{"traitId":"trait.equipment.hamstring","requiredTrainingLevel":2},{"traitId":"trait.equipment.reeling-blow","requiredTrainingLevel":2},{"traitId":"trait.equipment.concentrated-shot","requiredTrainingLevel":2},{"traitId":"trait.equipment.suppressive-shot","requiredTrainingLevel":2}],"attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":80,"maximum":320}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"integrated","minimumHands":2}}},
                {"id":"equipment.weapon.sling","name":"Sling","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"bulk":-2,"weight":0.25,"weightUnit":"lb","attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":4},"damageTypes":["bludgeoning"],"rangeFeet":{"normal":30,"maximum":120}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"integrated","minimumHands":2}}},
                {"id":"equipment.weapon.crossbow","name":"Crossbow","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.other","equipment.group.weapon.martial"],"traitGrants":[{"traitId":"trait.equipment.deadeye","requiredTrainingLevel":2},{"traitId":"trait.equipment.speed-loader","requiredTrainingLevel":2},{"traitId":"trait.equipment.steady-loader","requiredTrainingLevel":2},{"traitId":"trait.equipment.close-quarters-combat","requiredTrainingLevel":2}],"bulk":-1,"weight":3,"weightUnit":"lb","attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":30,"maximum":120}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"object-interaction","capacity":1,"quantity":1,"minimumHands":2}}},
                {"id":"equipment.weapon.action-loader","name":"Test Action Loader","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.other"],"traitGrants":[{"traitId":"trait.equipment.rapid-reload","requiredTrainingLevel":2},{"traitId":"trait.equipment.speed-loader","requiredTrainingLevel":2},{"traitId":"trait.equipment.steady-loader","requiredTrainingLevel":2}],"bulk":0,"weight":3,"weightUnit":"lb","attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":30,"maximum":120}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"action","capacity":2,"quantity":2,"minimumHands":2}}},
                {"id":"equipment.weapon.finesse","name":"Finesse","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial"],"bulk":0,"weight":2,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.finesse"}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","alternativeAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"]}]},
                {"id":"equipment.weapon.conflict","name":"Conflict","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.bow","equipment.group.weapon.other"],"bulk":0,"weight":1,"weightUnit":"lb"},
                {"id":"equipment.weapon.override","name":"Override","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.bow","equipment.group.weapon.other"],"bulk":0,"weight":1,"weightUnit":"lb","handlingPolicy":{"light":1,"normal":1,"heavy":2,"excessive":null}},
                {"id":"equipment.weapon.net","name":"Net","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"bulk":0,"weight":3,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.entangling"},{"traitId":"trait.equipment.focused-strike","requiredTrainingLevel":2}],"attackProfiles":[{"id":"entangle","delivery":"thrown","governingAbility":"strength","defense":"touch","rangeFeet":{"normal":5,"maximum":15},"effectTraitId":"trait.equipment.entangling"}]},
                {"id":"equipment.weapon.mixed","name":"Mixed","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"bulk":0,"weight":4,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.flexible-weaponry","requiredTrainingLevel":2}],"operationRequirements":[{"mode":"combined","minimumHands":2}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":6},"damageTypes":["bludgeoning"]},{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":6},"damageTypes":["bludgeoning"],"rangeFeet":{"normal":30,"maximum":120},"minimumHands":2}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"integrated","minimumHands":2}}}
              ]
            }
            """);
            File.WriteAllText(Path.Combine(native, "traits.json"), """
            [
              {"id":"trait.equipment.speed-loader","name":"Speed Loader","kind":"trait"},
              {"id":"trait.equipment.parry","name":"Parry","kind":"trait","traitCategory":"equipment-property","defenseEffect":{"kind":"reaction-armor-class","amount":2}},
              {"id":"trait.equipment.pull","name":"pull","kind":"trait","traitCategory":"equipment-mastery","spatialEffect":{"kind":"pull","feet":5}},
              {"id":"trait.equipment.topple","name":"topple","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.disarming-strike","name":"disarming-strike","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.concussive-blow","name":"concussive-blow","kind":"trait","traitCategory":"equipment-mastery","rollModeEffect":{"mode":"disadvantage","window":"ability-check","restriction":"physical-ability","consumption":"next-matching-roll"}},
              {"id":"item.flexible-test","name":"Flexible Test","kind":"item","equipmentTypeId":"equipment.weapon.flexible-test"},
              {"id":"trait.equipment.quick-draw","name":"quick-draw","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.constant-vigilance","name":"constant-vigilance","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.pike-wall","name":"pike-wall","kind":"trait","traitCategory":"equipment-mastery","activityRestriction":{"kind":"voluntary-movement"}},
              {"id":"trait.equipment.pole-vaulter","name":"pole-vaulter","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.shattered-steel","name":"shattered-steel","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.impact","name":"Impact","kind":"trait","traitCategory":"equipment-property"},
              {"id":"trait.equipment.steady-loader","name":"steady-loader","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.close-quarters-combat","name":"close-quarters-combat","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.flexible-weaponry","name":"flexible-weaponry","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"item.mixed","name":"Mixed","kind":"item","equipmentTypeId":"equipment.weapon.mixed"},
              {"id":"trait.equipment.battery-strike","name":"battery-strike","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":true,"minimumSteps":2,"maximumSteps":2,"targetPolicy":"same","stepKind":"attack","verifiedOrdinaryOpportunities":0},"spatialEffect":{"kind":"push","feet":5}},
              {"id":"trait.equipment.flurry","name":"flurry","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":true,"minimumSteps":3,"maximumSteps":3,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.hamstring","name":"hamstring","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":0},"speedEffect":{"operation":"multiply","value":0.5,"stacking":"once-same-trait"}},
              {"id":"trait.equipment.reeling-blow","name":"reeling-blow","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":0},"activityRestriction":{"kind":"reaction"}},
              {"id":"trait.equipment.skewer","name":"skewer","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.cleave","name":"cleave","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"triggered","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.heavy-cleave","name":"heavy-cleave","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"triggered","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"excess-damage-transfer-attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.whirling-strike","name":"whirling-strike","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"action","bonusAction":false,"minimumSteps":1,"maximumSteps":3,"targetPolicy":"distinct","stepKind":"attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.shockwave","name":"shockwave","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"action","bonusAction":false,"minimumSteps":1,"maximumSteps":3,"targetPolicy":"distinct","stepKind":"displacement-contest","verifiedOrdinaryOpportunities":0},"spatialEffect":{"kind":"push","feet":10}},
              {"id":"trait.equipment.sweeping-trip","name":"sweeping-trip","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"action","bonusAction":false,"minimumSteps":1,"maximumSteps":3,"targetPolicy":"distinct","stepKind":"trip-contest","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.hail-of-ammunition","name":"hail-of-ammunition","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"action","bonusAction":false,"minimumSteps":1,"maximumSteps":3,"targetPolicy":"distinct","stepKind":"attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.piercing-shot","name":"piercing-shot","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":2,"targetPolicy":"distinct","stepKind":"attack","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.concentrated-shot","name":"concentrated-shot","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-two-ordinary-attacks","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":2}},
              {"id":"trait.equipment.suppressive-shot","name":"suppressive-shot","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":1}},
              {"id":"trait.equipment.shield-slam","name":"shield-slam","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"attack","verifiedOrdinaryOpportunities":0},"spatialEffect":{"kind":"push-and-prone","feet":5}},
              {"id":"trait.equipment.wrap","name":"wrap","kind":"trait","traitCategory":"equipment-mastery","techniquePattern":{"activity":"replace-attack","bonusAction":false,"minimumSteps":1,"maximumSteps":1,"targetPolicy":"any","stepKind":"weapon-grapple-contest","verifiedOrdinaryOpportunities":0}},
              {"id":"trait.equipment.quick-parry","name":"quick-parry","kind":"trait","traitCategory":"equipment-mastery","defenseEffect":{"kind":"reaction-armor-class","amount":4}},
              {"id":"trait.equipment.nimble-duelist","name":"nimble-duelist","kind":"trait","traitCategory":"equipment-mastery","defenseEffect":{"kind":"dodge-armor-class","amount":1}},
              {"id":"trait.equipment.fortified-position","name":"fortified-position","kind":"trait","traitCategory":"equipment-mastery","defenseEffect":{"kind":"brace-armor-class","amount":2}},
              {"id":"trait.equipment.bulwark","name":"bulwark","kind":"trait","traitCategory":"equipment-mastery","defenseEffect":{"kind":"block-die-replacement","sides":10}},
              {"id":"trait.equipment.interception","name":"interception","kind":"trait","traitCategory":"equipment-mastery"},
              {"id":"trait.equipment.shield-wall","name":"shield-wall","kind":"trait","traitCategory":"equipment-mastery","defenseEffect":{"kind":"shield-armor-class","amount":1}},
              {"id":"trait.equipment.redirect-strike","name":"redirect-strike","kind":"trait","traitCategory":"equipment-mastery","spatialEffect":{"kind":"reposition","feet":5}},
              {"id":"item.test-shield","name":"Test Shield","kind":"item","equipmentTypeId":"equipment.shield.test"},
              {"id":"feature.shield-training","name":"Shield Training","kind":"feature","equipmentTrainingGrants":{"fixed":[{"id":"all","targetId":"equipment.group.shield.all","minimumLevel":2}]}},
              {"id":"feature.shield-proficiency","name":"Shield Proficiency","kind":"feature","equipmentTrainingGrants":{"fixed":[{"id":"all","targetId":"equipment.group.shield.all","minimumLevel":1}]}},
              {"id":"trait.equipment.rapid-reload","name":"Rapid Reload","kind":"trait"},
              {"id":"trait.equipment.slow","name":"slow","kind":"trait","traitCategory":"equipment-mastery","speedEffect":{"operation":"subtract","value":10,"stacking":"strongest-same-trait"}},
              {"id":"trait.equipment.sap","name":"sap","kind":"trait","traitCategory":"equipment-mastery","rollModeEffect":{"mode":"disadvantage","window":"attack","restriction":"any","consumption":"next-matching-roll"}},
              {"id":"trait.equipment.vex","name":"vex","kind":"trait","traitCategory":"equipment-mastery","rollModeEffect":{"mode":"advantage","window":"attack","restriction":"target","consumption":"next-matching-roll"}},
              {"id":"trait.equipment.graze","name":"graze","kind":"trait","traitCategory":"equipment-mastery","attackEffect":{"kind":"ordinary-miss-damage","basis":"positive-governing-ability-modifier"}},
              {"id":"trait.equipment.weak-spot","name":"weak-spot","kind":"trait","traitCategory":"equipment-mastery","attackEffect":{"kind":"flat-reduction-bypass","maximum":3}},
              {"id":"trait.equipment.deadeye","name":"deadeye","kind":"trait","traitCategory":"equipment-mastery","attackEffect":{"kind":"critical-threshold","minimumFace":19}},
              {"id":"trait.equipment.long-tether","name":"long-tether","kind":"trait","traitCategory":"equipment-mastery","spatialEffect":{"kind":"reach-extension","feet":5}},
              {"id":"trait.equipment.focused-strike","name":"focused-strike","kind":"trait","traitCategory":"equipment-mastery","rollModeEffect":{"mode":"advantage","window":"attack","restriction":"source-occurrence","consumption":"next-matching-roll"}},
              {"id":"trait.equipment.push","name":"push","kind":"trait","traitCategory":"equipment-mastery","spatialEffect":{"kind":"push","feet":5}},
              {"id":"trait.equipment.vicious-strike","name":"vicious-strike","kind":"trait","traitCategory":"equipment-mastery","attackEffect":{"kind":"supplemental-critical-die","count":1,"basis":"base-die-size","escalation":"none"}},
              {"id":"trait.equipment.finesse","name":"Finesse","kind":"trait"},
              {"id":"feature.conditional","name":"Conditional Training","kind":"feature","equipmentTrainingGrants":{"fixed":[{"id":"scope","targetId":"equipment.group.weapon.martial-finesse-or-light","minimumLevel":1}]}},
              {"id":"trait.equipment.versatile","name":"Versatile","kind":"trait"},
              {"id":"trait.equipment.flex","name":"Flex","kind":"trait"},
              {"id":"trait.equipment.distant-striker","name":"Distant Striker","kind":"trait"},
              {"id":"trait.equipment.entangling","name":"Entangling","kind":"trait"},
              {"id":"item.net","name":"Net","kind":"item","inventoryCategory":"weapon","equipmentTypeId":"equipment.weapon.net"},
              {"id":"item.harpoon","name":"Harpoon","kind":"item","inventoryCategory":"weapon","equipmentTypeId":"equipment.weapon.harpoon"},
              {"id":"item.sword","name":"Sword","kind":"item","inventoryCategory":"weapon","equipmentTypeId":"equipment.weapon.sword"},
              {"id":"item.modified-sword","name":"Modified Sword","kind":"item","inventoryCategory":"weapon","equipmentTypeId":"equipment.weapon.sword","attackProfiles":[]},
              {"id":"item.bow","name":"Bow","kind":"item","equipmentTypeId":"equipment.weapon.bow"},
              {"id":"item.crossbow","name":"Crossbow","kind":"item","equipmentTypeId":"equipment.weapon.crossbow"},
              {"id":"item.action-loader","name":"Action Loader","kind":"item","equipmentTypeId":"equipment.weapon.action-loader"},
              {"id":"item.other-ammunition","name":"Other Ammunition","kind":"item"},
              {"id":"item.arrow","name":"Arrow","kind":"item"},
              {"id":"feature.training","name":"Training","kind":"feature","equipmentTrainingGrants":{"fixed":[{"id":"all","targetId":"equipment.group.weapon.all","minimumLevel":2}]}}
            ]
            """);
            File.WriteAllText(Path.Combine(native, "conditions.json"),
                """{"conditions":[{"id":"condition.prone","name":"Prone","kind":"condition","effects":[]},{"id":"condition.grappled","name":"Grappled","kind":"condition","effects":[]},{"id":"condition.entangled","name":"Entangled","kind":"condition","effects":[]}]}""");
            if (thrownFlurry)
            {
                // Isolate the synthetic fixture grant and profile from all
                // other tests; production definitions are not modified.
                var equipment = Path.Combine(native, "equipment.json");
                var types = File.ReadAllText(equipment);
                var index = types.IndexOf("{\"id\":\"equipment.weapon.harpoon\"", StringComparison.Ordinal);
                var end = types.IndexOf("\n", index, StringComparison.Ordinal);
                var harpoon = types[index..end];
                var revised = harpoon.Replace("\"bulk\":0", "\"bulk\":-1")
                    .Replace("\"traitGrants\":[", "\"traitGrants\":[{\"traitId\":\"trait.equipment.flurry\",\"requiredTrainingLevel\":2},");
                File.WriteAllText(equipment, types[..index] + revised + types[end..]);
            }
            if (lightFixture)
            {
                DirectoryInfo? source = new(AppContext.BaseDirectory);
                const string relative = "data/rulesets/first-party-001/native";
                while (source is not null && !Directory.Exists(Path.Combine(source.FullName,
                    relative, "origination", "biological", "genes"))) source = source.Parent;
                if (source is null) throw new InvalidOperationException("Canonical light definition unavailable.");
                File.Copy(Path.Combine(source.FullName, relative, "origination", "biological", "genes",
                    "trait.low-light-vision.json"), Path.Combine(native, "canonical-light.json"));
                File.Copy(Path.Combine(source.FullName, relative, "rules", "low-light-vision.json"),
                    Path.Combine(native, "light-rule.json"));
                File.WriteAllText(Path.Combine(native, "fixture-optics.json"), """
                    {"id":"trait.fixture.optics","name":"Fixture optics","kind":"trait","traitGrants":[
                      {"traitId":"trait.low-light-vision","requiredTrainingLevel":2,
                       "requiredFactIds":["equipment.handling.two-handed-grip"]}]}
                    """);
            }
            if (rewriteTraits is not null)
            {
                var path = Path.Combine(native, "traits.json");
                File.WriteAllText(path, rewriteTraits(File.ReadAllText(path)));
            }
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        public NativeEquipmentQualificationRequest Request(params NativeEquipmentQualificationSource[] sources)
            => new("first-party-001", Catalog.Fingerprint, sources);
        public void Dispose() => Directory.Delete(root, recursive: true);
    }

    private sealed class TechniqueCommitmentAuthority(bool allowEvent = true,
        Func<NativeCombatActivityCommand, bool>? authorizeActivity = null) : INativeEquipmentTechniqueCommitmentAuthority
    {
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => authorizeActivity?.Invoke(c) ?? true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeStandardEquipmentAttackRequest s, NativeEquipmentTechniqueCommitmentRequest r) => true;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void AdvancedTechniqueCommitsAllCostsAndFixedChildPlanAtomically(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1, NaturalReachFeet: 5);
        var authority = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var attack = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), authority).State!;
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("a", 5), new("a", 5)], []);
        const string trait = "trait.equipment.battery-strike";
        NativeCombatEventState Events(string t) => new("encounter", 1,
            [new(new("declaration", "actor", t, NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var e = Events(trait);
        var checkpoint = new NativeCombatEventCommand("commit", 1, "encounter",
            NativeCombatEventOperation.Provisional, "declaration", EvidenceId: "verified");
        var request = new NativeEquipmentTechniqueCommitmentRequest(trait, ctx, attack.Revision, checkpoint,
            ["first", "second"], AttackSequenceId: "sequence", BonusPaymentEventId: "bonus");
        var result = engine.PlanTechniqueCommitment(attack, e, trained, item, source, request, authority);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(2, result.Activity!.AttackSequences[0].Remaining);
        Assert.False(result.Activity.Budget.BonusActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Activity.Budget.ReactionAvailable);
        Assert.Equal(NativeCombatEventPhase.During, result.Events!.Stack[^1].Phase);
        Assert.Equal(2, result.Children!.Count);
        Assert.All(result.Children, x => Assert.Equal(result.Technique!.Use!.OperationId, x.ParentOperationId));
        Assert.Equal(new[] { "first", "second" }, result.Children.Select(x => x.ChildEventId));
        Assert.Equal("bonus", result.BonusPaymentEventId);
        Assert.Equal(3, attack.AttackSequences[0].Remaining);
        Assert.True(attack.Budget.BonusActionAvailable);
        var spent = NativeCombatActivityResolution.Plan(attack, new("spent", attack.Revision, "encounter", "actor",
            "turn", "other", NativeCombatActivityKind.BonusActivity, NativeCombatPayment.BonusAction), authority).State!;
        var denied = engine.PlanTechniqueCommitment(spent, e, trained, item, source,
            request with { ExpectedActivityRevision = spent.Revision }, authority);
        Assert.Equal("unavailable", denied.Status);
        Assert.Null(denied.Activity);
        Assert.Null(denied.Events);
        Assert.Null(denied.Children);
        Assert.Equal(3, spent.AttackSequences[0].Remaining);
        Assert.Equal("invalid-input", engine.PlanTechniqueCommitment(attack, e, trained, item, source,
            request with { ChildEventIds = ["first", "bonus"] }, authority).Status);
        Assert.Equal("mastery-operation-replayed", engine.PlanTechniqueCommitment(attack, e, trained, item, source,
            request with { Context = ctx with { CommittedUses = [result.Technique!.Use!] } }, authority).Status);
        var failed = engine.PlanTechniqueCommitment(attack, e, trained, item, source, request,
            new TechniqueCommitmentAuthority(false));
        Assert.Equal("unauthorized", failed.Status);
        Assert.Null(failed.Technique);
        Assert.Null(failed.Activity);
        const string whirl = "trait.equipment.whirling-strike";
        var actionRequest = request with { TraitId = whirl, ExpectedActivityRevision = actor.Revision,
            Context = ctx with { Targets = [new("a", 5), new("b", 4)] },
            AttackSequenceId = null, BonusPaymentEventId = null };
        result = engine.PlanTechniqueCommitment(actor, Events(whirl), trained, item, source, actionRequest, authority);
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Activity!.PrimaryActionAvailable);
        Assert.True(result.Activity.Budget.BonusActionAvailable);
        Assert.Empty(result.Activity.AttackSequences);
        Assert.Equal(2, result.Children!.Count);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, "concentrated-shot", 2)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "concentrated-shot", 2)]
    [InlineData(NativeActionBudgetExperiment.Independent, "suppressive-shot", 1)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "suppressive-shot", 1)]
    public void ProjectileMasteriesCommitExactOrdinaryOpportunitiesAtomically(string policy, string mastery, int cost)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("bow", 3,
            new NativeCraftingReference("item.bow", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        NativeCombatActivityCommand? observed = null;
        var authority = new TechniqueCommitmentAuthority(authorizeActivity: command =>
        {
            if (command.AttackOpportunityIds is not null) observed = command;
            return true;
        });
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var attack = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), authority).State!;
        var trait = "trait.equipment." + mastery;
        string[] opportunities = cost == 2 ? ["ordinary-one", "ordinary-two"] : ["ordinary-one"];
        var payment = new NativeEquipmentOrdinaryAttackCommitment("sequence", opportunities, true);
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 40)], [], OrdinaryAttackCommitment: payment);
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var request = new NativeEquipmentTechniqueCommitmentRequest(trait, ctx, attack.Revision,
            new("commit", 1, "encounter", NativeCombatEventOperation.Provisional, "declaration",
                EvidenceId: "verified"), ["child"], AttackSequenceId: "sequence");
        NativeEquipmentTechniqueCommitmentPlan Plan(NativeCombatActivityState state,
            NativeEquipmentTechniqueCommitmentRequest r, TechniqueCommitmentAuthority? verifier = null) =>
            engine.PlanTechniqueCommitment(state, events, trained, item, source, r, verifier ?? authority);
        var result = Plan(attack, request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3 - cost, Assert.Single(result.Activity!.AttackSequences).Remaining);
        Assert.True(result.Activity.AttackSequences[0].Attempted);
        Assert.Equal(attack.Revision + 1, result.Activity.Revision);
        Assert.Equal(attack.Budget, result.Activity.Budget);
        Assert.Equal(NativeCombatEventPhase.During, result.Events!.Stack[^1].Phase);
        Assert.Single(result.Children!);
        Assert.Equal("sequence", result.Technique!.OrdinaryAttackCommitment!.AttackActionId);
        Assert.Equal(opportunities, result.Technique.OrdinaryAttackCommitment.OpportunityIds);
        Assert.NotNull(observed);
        Assert.Equal(NativeCombatActivityKind.ReplaceAttack, observed!.Kind);
        Assert.Equal("sequence", observed.AttackSequenceId);
        Assert.Equal(opportunities, observed.AttackOpportunityIds!);
        Assert.Equal(3, attack.AttackSequences[0].Remaining);
        Assert.Equal(NativeCombatEventPhase.Before, events.Stack[^1].Phase);

        void Rejected(string expected, NativeEquipmentTechniqueCommitmentPlan rejected)
        {
            Assert.Equal(expected, rejected.Status);
            Assert.Null(rejected.Activity);
            Assert.Null(rejected.Events);
            Assert.Null(rejected.Technique);
            Assert.Null(rejected.Children);
        }
        var insufficient = attack with { AttackSequences = [new("sequence", cost - 1)] };
        Rejected("unavailable", Plan(insufficient, request));
        Rejected("invalid-input", Plan(attack, request with { Context = ctx with {
            OrdinaryAttackCommitment = payment with { AttackActionId = "different-action" } } }));
        Rejected("invalid-input", Plan(attack, request with { ChildEventIds = ["ordinary-one"] }));
        // Staging owns the authored constituent and explicit opportunity
        // counts. The commitment owner must never pay a malformed plan.
        Rejected("mastery-technique-trigger-inapplicable", Plan(attack, request with { Context = ctx with
            { Targets = [new("target", 40), new("other", 40)] }, ChildEventIds = ["child", "other-child"] }));
        Rejected("mastery-technique-trigger-inapplicable", Plan(attack, request with { Context = ctx with
            { OrdinaryAttackCommitment = payment with { OpportunityIds = cost == 2
                ? new[] { "ordinary-one" } : new[] { "ordinary-one", "ordinary-two" } } } }));
        if (cost == 2)
            Rejected("mastery-technique-trigger-inapplicable", Plan(attack, request with { Context = ctx with
                { OrdinaryAttackCommitment = payment with { OpportunityIds = ["ordinary-one", "ordinary-one"] } } }));
        Rejected("unauthorized", Plan(attack, request, new TechniqueCommitmentAuthority(false)));
        Rejected("unauthorized", Plan(attack, request, new TechniqueCommitmentAuthority(
            authorizeActivity: command => command.AttackOpportunityIds is null)));
        Rejected("stale-revision", Plan(result.Activity, request));
        Rejected("mastery-operation-replayed", Plan(attack, request with { Context = ctx with {
            CommittedUses = [result.Technique.Use!] } }));
        Assert.Equal("invalid-input", NativeCombatActivityResolution.Plan(attack,
            observed with { Kind = NativeCombatActivityKind.IndividualAttack }, authority).Status);
        Assert.Equal("invalid-input", NativeCombatActivityResolution.Plan(attack,
            observed with { AttackOpportunityIds = ["same", "same"] }, authority).Status);
        Assert.Equal(3, attack.AttackSequences[0].Remaining);
    }

    private sealed class TechniqueAttackAuthority(bool allow = true) : INativeEquipmentTechniqueAttackAuthority, INativeEquipmentGrazeAuthority, INativeEquipmentWeakSpotAuthority, INativeEquipmentViciousStrikeAuthority, INativeEquipmentProjectileAuthority, INativeEquipmentReloadAuthority, INativeEquipmentMeleeAuthority, INativeEquipmentThrownAuthority, INativeEntanglingOutcomeAuthority, INativeEntanglingEscapeAuthority, INativeDefensiveResponseAuthority, INativeEquipmentResponseAuthority, INativePassiveEquipmentDefenseAuthority, INativeEquipmentQuickDrawAuthority, INativeFlexibleWeaponryAuthority, INativeConstantVigilanceAuthority, INativePikeWallExecutionAuthority, INativeEquipmentMovementUseAuthority, INativeSunderExecutionAuthority, INativeEquipmentHitExecutionAuthority, INativeEquipmentTechniqueCompletionAuthority, INativePrecisionMeleeRollAuthority, INativePrecisionMeleeOutcomeAuthority, INativeReleasedPrecisionAuthority,
        INativeManeuverPrecisionAuthority, INativePhysicalManeuverExecutionAuthority, INativeCombatTimedContestAuthority,
        INativeEquipmentTechniquePrecisionRollAuthority, INativeEquipmentHandlingExecutionAuthority,
        INativeGroupedCombatDamageAuthority, INativeCriticalAuthority, INativeThrownFlurryAuthority, INativeDefensiveBypassAuthority,
        INativeCombatBoundaryExecutionAuthority, INativeActiveTraitRollAuthority
    {
        public Func<NativeActiveTraitRollScope, NativeActiveTraitRollEvidence?> ActiveEffects { get; set; } =
            scope => new(scope, []);
        public NativeActiveTraitRollEvidence? LoadActiveTraitRoll(NativeActiveTraitRollScope scope) => ActiveEffects(scope);

        public NativeDelayInitiativeMode? ExpectedInitiativeMode { get; set; }
        public bool Authorizes(NativeReadyState r, NativeCombatActivityState a, NativeReadyCommand c) => allow;
        public bool Authorizes(NativeDelayState d, NativeCombatActivityState a, NativeDelayCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d,
            NativeTurnBoundaryCommand c) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r) =>
            allow && r.InitiativeMode == ExpectedInitiativeMode && r.ScheduleOwnerId == "schedule" &&
            r.ExpectedScheduleRevision == schedule;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r,
            NativeCombatBoundaryExecutionPlan p) => allow;
        public bool ReceiveDefensiveBypass { get; set; } = true;
        public bool AuthorizesDefensiveBypass(NativeCatalogSnapshot c, NativeHealthState h,
            NativeVerifiedDamageRequest r, NativeVerifiedDefensiveBypass bypass) => allow && ReceiveDefensiveBypass;
        public bool ReceiveFlurryContinuity { get; set; } = true;
        public bool AuthorizesFlurryContinuity(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, NativeVerifiedEquipmentItem i, NativeThrownReleaseRequest r) => allow && ReceiveFlurryContinuity;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r,
            NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => allow;
        public bool ReceiveHandling { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeGrappleState g, NativeEquipmentHandlingExecutionRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeGrappleState g, NativeEquipmentHandlingExecutionRequest r, NativeEquipmentHandlingExecutionPlan p) =>
            allow && ReceiveHandling;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeGrappleState g, long mapping, long effects,
            NativeEquipmentTechniquePrecisionRollRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeGrappleState g, long mapping, long effects,
            NativeEquipmentTechniquePrecisionRollRequest r, NativeEquipmentTechniquePrecisionRollPlan p) => allow && ReceivePrecision;
        public NativeManeuverHistoricalEvidence? ManeuverHistory { get; set; }
        public bool Authorizes(NativeCombatActivityState a, NativePhysicalManeuverRequest r) => allow;
        public NativePhysicalManeuverCapability? LoadCapability(NativeCombatActivityState a,
            NativePhysicalManeuverRequest r) => r.TripAttackReplacementGrantId is { } grant
                ? new(grant, r.EncounterId, r.ActorId, r.TargetId, r.SourceId, r.EventId, r.Kind, a.Revision) : null;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a, NativeForcedDisplacementRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a,
            NativePhysicalManeuverSettlementRequest r) => allow;
        public NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativePhysicalManeuverExecutionRequest r) => ManeuverHistory;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, NativeCombatEventState e,
            IReadOnlyList<NativeCombatActivityState> activities, long revision, NativePhysicalManeuverExecutionRequest r,
            NativePhysicalManeuverExecutionPlan p) => allow && ReceivePrecision;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r, NativeCombatTimedContestPlan p) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeGrappleState g, long mapping, long effects,
            NativeManeuverPrecisionContactRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeGrappleState g, long mapping, long effects,
            NativeManeuverPrecisionContactRequest r, NativeManeuverPrecisionContactPlan p) => allow && ReceivePrecision;
        public NativeReleasedPrecisionRollPlan? ReleasedPrecisionHistory { get; set; }
        public NativeReleasedPrecisionRollPlan? LoadReleasedPrecisionRoll(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, NativeProjectileHitRequest r) => ReleasedPrecisionHistory;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long mapping, long effects, NativeReleasedPrecisionRollRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long mapping, long effects, NativeReleasedPrecisionRollRequest r,
            NativeReleasedPrecisionRollPlan candidate) => allow && ReceivePrecision;
        public NativePrecisionMeleeRollPlan? PrecisionHistory { get; set; }
        public NativePrecisionMeleeRollPlan? LoadPrecisionRoll(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeMeleeOutcomeRequest r) => PrecisionHistory;
        public bool ReceivePrecision { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeEquipmentPrecisionCommitmentRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeEquipmentPrecisionApplicationRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long effects, NativeCombatTimedRollRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long effects, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, long mapping, long effects, NativePrecisionMeleeRollRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, long mapping, long effects, NativePrecisionMeleeRollRequest r,
            NativePrecisionMeleeRollPlan candidate) => allow && ReceivePrecision;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeCombatEventState e, NativeCombatActivityState a, NativeDefensiveResponseRequest r) => allow;
        public bool Authorizes(NativeCombatEventState e, NativePendingDefensiveResponse p, NativeDefensiveResponseSettlement s) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeEquipmentResponseBeginRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeEquipmentResponseSettleRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeGrappleState g, NativeBraceState b,
            NativePassiveEquipmentDefenseRequest r) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeHandlingRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeEquipmentQuickDrawRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeFlexibleWeaponryRequest r) => allow;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => allow;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState r, NativeCombatActivityState m,
            NativeCombatEventState e, NativeHealthState h, NativeMagicLifecycleSnapshot magic,
            NativeMovementAttackSettlementRequest request) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, NativeConstantVigilanceRequest request) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, NativeHealthState h, NativeMagicLifecycleSnapshot magic,
            NativeConstantVigilanceAttackRequest request) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, NativeBraceState b, NativePikeWallRequest request) => allow;
        public NativeCombatTimedContestPlan? WallHistory { get; set; }
        public bool ReceiveWall { get; set; } = true;
        public NativeCombatTimedContestPlan? Load(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatActivityState a, NativeCombatEventState e, NativePikeWallExecutionRequest r) => WallHistory;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatActivityState a, NativeCombatEventState e, NativeEquipmentQualificationProjection p,
            NativeVerifiedEquipmentItem i, NativeGrappleState g, NativeBraceState b, long mapping, long effects,
            NativePikeWallExecutionRequest r, NativePikeWallExecutionPlan candidate) => allow && ReceiveWall;
        public bool Authorizes(NativeEquipmentMovementUseRequest r) => allow;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeEquipmentManeuverRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeEquipmentSunderRequest r) => allow;
        internal NativeSunderObjectReceiving? SunderObject { get; set; }
        internal bool ReceiveSunder { get; set; } = true;
        internal bool ReceiveTechniqueCompletion { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentTechniqueCompletionRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentTechniqueCompletionRequest r, NativeEquipmentTechniqueCompletionPlan candidate) =>
            allow && ReceiveTechniqueCompletion;
        public bool AuthorizesExecution(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, long mapping, long receiver, long effects,
            NativeSunderExecutionRequest r) => allow;
        public NativeSunderObjectReceiving? PrepareObject(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeObjectDamageHandoff damage, NativeGrappleState g, NativeConditionOccurrenceSnapshot s) => SunderObject;
        public bool CanReceiveSunderAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, long mapping, long receiver, long effects,
            NativeSunderExecutionRequest r, NativeSunderExecutionPlan candidate) => allow && ReceiveSunder;
        public NativeVerifiedCombatAttackRequest? HistoricalDefenseAttack { get; set; }
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) =>
            HistoricalDefenseAttack is null || HistoricalDefenseAttack == r;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot m, NativeMagicConcentrationDamageEvidence e) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot m, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan d) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeHealthState h,
            NativeMagicLifecycleSnapshot m, NativeEquipmentTechniqueAttackRequest r) => allow &&
                (r.Prefix?.Interrupted is not { Count: > 0 } || VerifiedInterruptedPrefix == r.Prefix);
        public NativeEquipmentTechniquePrefix? VerifiedInterruptedPrefix { get; set; }
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeHealthState h,
            NativeMagicLifecycleSnapshot m, NativeEquipmentGrazeRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeHealthState h,
            NativeMagicLifecycleSnapshot m, NativeEquipmentWeakSpotRequest r, NativeCombatHealthSettlementRequest adjusted) => allow;
        public bool Authorizes(NativeCriticalChainRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeHealthState h,
            NativeMagicLifecycleSnapshot m, NativeEquipmentViciousStrikeRequest r, NativeCombatHealthSettlementRequest adjusted) => allow;
        public bool Authorizes(NativeGrappleState s, NativeGrappleEquipmentUse r) => allow;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => allow;
        public bool Authorizes(NativePhysicalContestRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState s, NativeConditionOccurrenceSnapshot conditions,
            NativeCombatActivityState a, NativeGrappleEquipmentLossRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeProjectileReleaseRequest r, NativeEquipmentAmmunitionCandidate ammunition) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeHealthState h, NativeMagicLifecycleSnapshot m, NativeProjectileHitRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeEquipmentReloadRequest r, NativeEquipmentAmmunitionCandidate ammunition) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeProjectileContinuationRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeThrownReleaseRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeConditionOccurrenceSnapshot s, NativeEntanglingOutcomeRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeConditionOccurrenceSnapshot s, NativeEntanglingEscapeRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeMeleeCommitmentRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeHealthState h, NativeMagicLifecycleSnapshot m, NativeMeleeOutcomeRequest r) => allow;
        public bool AllowHitReceive { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeEquipmentHitExecutionRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeEquipmentHitExecutionRequest r, NativeEquipmentHitExecutionPlan p) => allow && AllowHitReceive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult p) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => allow;
        public bool ReceiveGroupedHealth { get; set; } = true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => allow && ReceiveGroupedHealth;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r,
            NativeCombatHealthExecutionPlan p) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long revision, NativeCombatSpecializedDamageRequest r) => allow;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    public void OrdinaryShieldBashUsesShieldTrainingAndOneAttackSlot(string policy, bool proficient)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        // Ordinary weapon training alone is not shield training.
        var projection = proficient
            ? engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.shield-training", "shield-training")))
            : engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "weapon-training")));
        var item = new NativeVerifiedEquipmentItem("shield", 4,
            new NativeCraftingReference("item.test-shield", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 6m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.shield.test", 0, 10, 1,
            ProfileId: "bash", NaturalReachFeet: 5, DistanceFeet: 5);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var shield = engine.ResolveVerifiedShieldDefense(projection, item, source, true, false,
            new(item.HoldingId, item.Revision, 3, -5));
        Assert.Equal("resolved", shield.Status);
        Assert.Equal(proficient, shield.BlockEligibleByTraining);
        Assert.Equal(!proficient, shield.Untrained);
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        void Event(NativeCombatEventCommand cp)
        {
            var planned = NativeCombatEventResolution.Plan(events, cp, authority);
            Assert.Equal("resolved", planned.Status);
            events = planned.State!;
        }
        void Open(string id, string who, string origin) =>
            Event(new("open-" + id, events.Revision, "encounter", NativeCombatEventOperation.Open,
                id, new(id, who, origin, NativeCombatEventKind.Activity, "opening-" + id)));
        void Finish(string id)
        {
            Event(new("finish-" + id, events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                id, EvidenceId: "terminal-" + id, Outcome: NativeCombatEventOutcome.Completed));
            Event(new("close-" + id, events.Revision, "encounter", NativeCombatEventOperation.Close,
                id, EvidenceId: "closed-" + id));
        }

        // Same actual equipped shield supplies ordinary protection and Speed
        // even without training. The fixture owner verifies the holding;
        // the common AC and Speed receivers consume its resolved statistics.
        var attacker = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        attacker = NativeCombatActivityResolution.Plan(attacker, new("enemy-start", attacker.Revision, "encounter",
            "attacker", "enemy-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        attacker = NativeCombatActivityResolution.Plan(attacker, new("enemy-sequence", attacker.Revision, "encounter",
            "attacker", "enemy-turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        Open("incoming", "attacker", "enemy-weapon");
        var enemyPaid = NativeCombatCommitmentResolution.Plan(attacker, events,
            new("incoming", attacker.Revision, "encounter", "attacker", "enemy-turn", "enemy-weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "enemy-sequence"),
            new("enemy-pay", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "incoming", EvidenceId: "enemy-paid"), authority, authority);
        Assert.Equal("resolved", enemyPaid.Status);
        attacker = enemyPaid.Activity!;
        events = enemyPaid.Events!;
        var incoming = new NativeVerifiedCombatAttackRequest("encounter", "incoming", "attacker", "actor", "enemy-weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 0, 0,
                NativeCombatWeaponQualification.Proficient), 10, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int> { ["shield"] = shield.ShieldAcBonus!.Value });
        var baseline = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            incoming with { DefenderContributions = new Dictionary<string, int>() }, authority);
        var defended = NativeCombatTimedRoll.Plan(f.Catalog, attacker, events, 4,
            new("effects", 4, "incoming-roll",
                new("encounter", "incoming-roll", "attacker", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "actor"),
                new("incoming-roll-cp", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "incoming", EvidenceId: "incoming-roll"), attacker.Revision, Attack: incoming), new TimedRollAuthority());
        Assert.Equal("ready-for-owner-commit", defended.Status);
        Assert.True(baseline.Attack!.Hit);
        Assert.Equal(baseline.Attack.ArmorClass + shield.ShieldAcBonus.Value, defended.Attack!.Attack!.ArmorClass);
        Assert.False(defended.Attack.Attack.Hit);
        events = defended.Events!;
        Finish("incoming");

        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        Open("move", "actor", "movement");
        var scope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effects", 4, []);
        var speed = new NativeMovementSpeedRequest("encounter", "actor", "path", "movement.walk",
            actor.Revision, scope, 30, [new(item.Definition.DefinitionId, item.HoldingId,
                NativeMovementSpeedOperation.Add, shield.SpeedAdjustmentFeet!.Value)], []);
        var movement = new NativeCombatTimedMovementRequest(scope, new("move", actor.Revision, "encounter",
            "actor", "turn", "movement", NativeCombatActivityKind.Move, MovementCost: 25, MovementLimit: 25),
            new("move-cp", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "move", EvidenceId: "path"),
            30, new(NativeCombatMovementCause.OwnMovementOrAction, "path", []), speed);
        var movementAuthority = new TimedActivityAuthority { ExpectedSpeed = speed };
        Assert.Equal("unauthorized", NativeCombatTimedActivity.PlanMovement(f.Catalog, actor, events, 4,
            movement with { StructuredSpeed = speed with { Adjustments = [] } }, movementAuthority).Status);
        Assert.Equal("invalid-input", NativeCombatTimedActivity.PlanMovement(f.Catalog, actor, events, 4,
            movement with { Movement = movement.Movement with { MovementLimit = 30 } }, movementAuthority).Status);
        var moved = NativeCombatTimedActivity.PlanMovement(f.Catalog, actor, events, 4, movement, movementAuthority);
        Assert.Equal("ready-for-owner-commit", moved.Status);
        Assert.Equal(25m, moved.Activity!.MovementSpent);
        Assert.Equal(25m, moved.Effects!.Speed);
        Assert.Equal(actor.Budget, moved.Activity.Budget);
        actor = moved.Activity;
        events = moved.Events!;
        Finish("move");

        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), authority).State!;
        Open("bash", "actor", "shield-source");
        var holds = NativeGrappleResolution.Initialize("encounter");
        var occupation = new NativeGrappleEquipmentUse("encounter", "bash", "actor", holds.Revision, ["shield"], ["left"]);
        var request = new NativeMeleeCommitmentRequest("target", source,
            new("bash", actor.Revision, "encounter", "actor", "turn", "shield-source",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "bash", EvidenceId: "paid"),
            occupation);
        Assert.Equal("unavailable", engine.PlanMeleeCommitment(actor, events, projection, item,
            holds with { Holds = [new("hold", "actor", "other", "left")] }, request, authority).Status);
        var committed = engine.PlanMeleeCommitment(actor, events, projection, item, holds, request, authority);
        Assert.Equal("resolved", committed.Status);
        Assert.Equal("bash", committed.Receipt!.ProfileId);
        Assert.Equal("bludgeoning", committed.Receipt.DamageType);
        actor = committed.Activity!;
        events = committed.Events!;
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var qualification = proficient ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Nonproficient;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "bash", "actor", "target", "shield-source",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, qualification), 15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "shield-source", "target", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 4,
                Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), magic.ScopeId, magic.Revision, []);
        var outcome = new NativeMeleeOutcomeRequest(committed.Receipt, actor.Revision, source, occupation, attack,
            new("resolve", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "bash",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed), damage);
        NativeMeleeOutcomePlan Settle(NativeMeleeOutcomeRequest r) =>
            engine.PlanMeleeOutcome(actor, events, projection, item, holds, health, magic, r, authority);
        Assert.Equal("qualification-required", Settle(outcome with { Attack = attack with {
            Training = attack.Training with { WeaponQualification = proficient
                ? NativeCombatWeaponQualification.Nonproficient : NativeCombatWeaponQualification.Proficient } } }).Status);
        var result = Settle(outcome);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(proficient ? 0 : -2, result.Attack!.Training!.AttackBonus);
        Assert.Equal(16, result.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        Assert.Equal("commit", result.ConsumedCommitmentId);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        health = result.Damage.Health;
        magic = result.Damage.Magic!;
        events = result.Events!;
        Event(new("close-bash", events.Revision, "encounter", NativeCombatEventOperation.Close,
            "bash", EvidenceId: "closed-bash"));

        // A separately qualified sword uses the other hand and the second
        // slot, not a free shield-granted attack. The shield remains equipped.
        var swordTraining = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "weapon-training")));
        var sword = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var swordSource = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        Open("sword-attack", "actor", "sword-source");
        var swordOccupation = new NativeGrappleEquipmentUse("encounter", "sword-attack", "actor", holds.Revision,
            [sword.HoldingId], ["right"]);
        var swordPaid = engine.PlanMeleeCommitment(actor, events, swordTraining, sword, holds,
            new("target", swordSource, new("sword-attack", actor.Revision, "encounter", "actor", "turn",
                "sword-source", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
                new("sword-pay", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "sword-attack", EvidenceId: "sword-paid"), swordOccupation), authority);
        Assert.Equal("resolved", swordPaid.Status);
        Assert.Equal(0, swordPaid.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(25m, swordPaid.Activity.MovementSpent);
        actor = swordPaid.Activity;
        events = swordPaid.Events!;
        var swordAttack = attack with { EventId = "sword-attack", SourceId = "sword-source", FirstDie = 2,
            Training = attack.Training with { WeaponQualification = NativeCombatWeaponQualification.Proficient } };
        var swordResult = engine.PlanMeleeOutcome(actor, events, swordTraining, sword, holds, health, magic,
            new(swordPaid.Receipt!, actor.Revision, swordSource, swordOccupation, swordAttack,
                new("sword-resolve", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "sword-attack",
                    EvidenceId: "sword-outcome", Outcome: NativeCombatEventOutcome.Completed)), authority);
        Assert.Equal("resolved", swordResult.Status);
        Assert.False(swordResult.Attack!.Attack!.Hit);
        Assert.Null(swordResult.Damage);
        Assert.Equal("sword-pay", swordResult.ConsumedCommitmentId);
        Assert.Equal(16, health.CurrentHitPoints);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        events = swordResult.Events!;
        Event(new("close-sword", events.Revision, "encounter", NativeCombatEventOperation.Close,
            "sword-attack", EvidenceId: "closed-sword"));
        Assert.Empty(events.Stack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false, NativeDelayInitiativeMode.Standard, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, NativeDelayInitiativeMode.Standard, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, NativeDelayInitiativeMode.Standard, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, NativeDelayInitiativeMode.Block, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, NativeDelayInitiativeMode.Block, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, NativeDelayInitiativeMode.Standard, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, NativeDelayInitiativeMode.Standard, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, NativeDelayInitiativeMode.Standard, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, NativeDelayInitiativeMode.Block, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, NativeDelayInitiativeMode.Block, true)]
    public void OrdinaryMeleeCommitsEachSlotOnceAndReceivesExactOutcome(string policy, bool switchWeapon,
        NativeDelayInitiativeMode mode, bool reverse)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var authority = new TechniqueAttackAuthority { ExpectedInitiativeMode = mode };
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var ready = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var delay = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var start = new NativeCombatBoundaryExecutionRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            mode, "schedule", 0, events.Revision, "effects", 0, magic.Revision,
            new("start", "encounter", "initiative", new("actor", "turn", NativeEffectBoundaryPhase.Start),
                0, actor.Revision, ready.Revision, delay.Revision, []));
        var boundaryState = new NativeCombatBoundaryExecutionState(actor, ready, delay, events, magic);
        Assert.Equal("stale-revision", NativeCombatBoundaryExecution.Plan(f.Catalog, boundaryState, 1, 0,
            start, authority).Status);
        var otherMode = mode == NativeDelayInitiativeMode.Standard ? NativeDelayInitiativeMode.Block : NativeDelayInitiativeMode.Standard;
        Assert.Equal("unauthorized", NativeCombatBoundaryExecution.Plan(f.Catalog, boundaryState, 0, 0,
            start with { InitiativeMode = otherMode }, authority).Status);
        var started = NativeCombatBoundaryExecution.Plan(f.Catalog, boundaryState, 0, 0, start, authority);
        Assert.Equal("ready-for-owner-commit", started.Status);
        Assert.Contains(new NativeCombatExecutionRevision("schedule", "schedule", 0, 0), started.Envelope!.Revisions);
        actor = started.Boundary!.Activity!;
        magic = started.Magic!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), authority).State!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var health = new NativeHealthState("owner", 5, 30, 20, new("temporary", 2), false, false, []);
        var opened = NativeCombatEventResolution.Plan(events, new("open-first", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "first",
            new("first", "actor", "weapon", NativeCombatEventKind.Activity, "opening")), authority);
        Assert.Equal("resolved", opened.Status);
        events = opened.State!;
        // Distinct wielded holdings use the same ordinary attack sequence.
        string hand = "left";
        NativeMeleeCommitmentRequest Commit(string id) => new("target", source,
            new(id, actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("commit-" + id, events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                id, EvidenceId: "paid-" + id), new("encounter", id, "actor", holds.Revision, [item.HoldingId], [hand]));
        NativeMeleeCommitmentPlan Begin(NativeMeleeCommitmentRequest r) =>
            engine.PlanMeleeCommitment(actor, events, trained, item, holds, r, authority);
        var first = Commit("first");
        Assert.Equal("out-of-range", Begin(first with { Source = source with { DistanceFeet = 6 } }).Status);
        var blocked = engine.PlanMeleeCommitment(actor, events, trained, item,
            holds with { Holds = [new("hold", "actor", "other", "left")] }, first, authority);
        Assert.Equal("unavailable", blocked.Status);
        Assert.Null(blocked.Activity);
        Assert.Null(blocked.Receipt);
        var launched = Begin(first);
        Assert.Equal("resolved", launched.Status);
        Assert.Equal(1, launched.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(2, actor.AttackSequences[0].Remaining);
        actor = launched.Activity;
        events = launched.Events!;
        Assert.Equal("invalid-timing", Begin(Commit("first")).Status);
        NativeVerifiedCombatAttackRequest Attack(string id, int die) => new("encounter", id, "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), die, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        NativeMeleeOutcomeRequest Outcome(NativeMeleeCommitmentPlan plan, string id, int die) =>
            new(plan.Receipt!, actor.Revision, source,
                new("encounter", id, "actor", holds.Revision, [item.HoldingId], [hand]), Attack(id, die),
                new("resolve-" + id, events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                    id, EvidenceId: "outcome-" + id, Outcome: NativeCombatEventOutcome.Completed));
        NativeMeleeOutcomePlan Settle(NativeMeleeOutcomeRequest r) =>
            engine.PlanMeleeOutcome(actor, events, trained, item, holds, health, magic, r, authority);
        var missRequest = Outcome(launched, "first", 2);
        Assert.Equal("stale-revision", Settle(missRequest with { ExpectedActivityRevision = actor.Revision - 1 }).Status);
        Assert.Equal("qualification-required", Settle(missRequest with { Attack = missRequest.Attack with {
            Training = missRequest.Attack.Training with { WeaponQualification = NativeCombatWeaponQualification.Nonproficient } } }).Status);
        Assert.Equal("invalid-input", Settle(missRequest with { Attack = missRequest.Attack with { DefenderId = "other" } }).Status);
        Assert.Equal("unauthorized", engine.PlanMeleeOutcome(actor, events, trained, item, holds, health, magic,
            missRequest, new TechniqueAttackAuthority(false)).Status);
        var miss = Settle(missRequest);
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Attack!.Attack!.Hit);
        Assert.Null(miss.Damage);
        Assert.Equal("commit-first", miss.ConsumedCommitmentId);
        events = miss.Events!;
        Assert.Equal("invalid-timing", Settle(missRequest with {
            Resolution = missRequest.Resolution with { ExpectedRevision = events.Revision } }).Status);
        events = NativeCombatEventResolution.Plan(events, new("close-first", events.Revision, "encounter",
            NativeCombatEventOperation.Close, "first", EvidenceId: "closed"), authority).State!;
        events = NativeCombatEventResolution.Plan(events, new("open-second", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "second",
            new("second", "actor", "weapon", NativeCombatEventKind.Activity, "opening-second")), authority).State!;
        if (switchWeapon)
        {
            item = new NativeVerifiedEquipmentItem("second-weapon", 4,
                new NativeCraftingReference("item.harpoon", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 5m, true);
            source = source with { EquipmentTypeId = "equipment.weapon.harpoon", ProfileId = "melee" };
            hand = "right";
        }
        var second = Begin(Commit("second"));
        Assert.Equal("resolved", second.Status);
        Assert.Equal(item.HoldingId, second.Receipt!.HoldingId);
        if (switchWeapon)
        {
            Assert.NotEqual(launched.Receipt!.HoldingId, second.Receipt.HoldingId);
            Assert.Equal("piercing", second.Receipt.DamageType);
            Assert.Equal("equipment.weapon.harpoon", second.Receipt.Source.EquipmentTypeId);
        }
        actor = second.Activity!;
        events = second.Events!;
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        var hit = Outcome(second, "second", 15);
        Assert.Equal("damage-required", Settle(hit).Status);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "target", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 8,
                Attack: hit.Attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var result = Settle(hit with { Damage = damage });
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Attack!.Attack!.Hit);
        Assert.Equal(14, result.Damage!.Health!.CurrentHitPoints);
        Assert.Null(result.Damage.Health.TemporaryHitPoints);
        Assert.Equal("commit-second", result.ConsumedCommitmentId);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(20, health.CurrentHitPoints);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);

        // Use the actual paid commitment and actual timed roll receiver.
        var rollAuthority = new TimedRollAuthority();
        var roll = NativeCombatTimedRoll.Plan(f.Catalog, actor, events, 4,
            new("effects", 4, "roll", new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack,
                [], AttackTargetId: "target", HoldingId: item.HoldingId),
                new("roll-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "second", EvidenceId: "roll"), actor.Revision, Attack: hit.Attack), rollAuthority);
        Assert.Equal("ready-for-owner-commit", roll.Status);
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var context = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", reverse ? "combatant-model.complex" : "combatant-model.standard", "size.medium"),
            new("target", reverse ? "combatant-model.standard" : "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        var current = new NativeCombatHealthExecutionState(health, magic,
            new("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []), holds, roll.Events!, [actor, target]);
        var composed = new NativeEquipmentHitExecutionRequest(context, 4, "roll", Melee: hit with {
            Attack = roll.CommittedAttack!, Resolution = hit.Resolution with { ExpectedRevision = roll.Events!.Revision },
            Damage = damage with { Damage = damage.Damage with { Attack = roll.CommittedAttack } } });
        var received = engine.PlanHitExecution(current, 4, composed, authority, trained, item);
        Assert.Equal("ready-for-owner-commit", received.Status);
        Assert.Equal(14, received.Health!.Health!.CurrentHitPoints);
        Assert.Equal("commit-second", received.ConsumedMeleeCommitmentId);
        Assert.Null(received.ConsumedReleaseOperationId);
        Assert.Equal(new NativeCombatExecutionRevision("equipment-holding", item.HoldingId, item.Revision, item.Revision),
            received.Health.Envelope!.Revisions.Single(x => x.Domain == "equipment-holding"));
        Assert.DoesNotContain("roll", received.Health.Envelope.NewReceiptIds);
        var closedSecond = NativeCombatEventResolution.Plan(received.Health.Events!, new("close-second",
            received.Health.Events!.Revision, "encounter", NativeCombatEventOperation.Close, "second",
            EvidenceId: "closed-second"), authority);
        Assert.Equal("resolved", closedSecond.Status);
        var thirdOpen = NativeCombatEventResolution.Plan(closedSecond.State!, new("open-third",
            closedSecond.State!.Revision, "encounter", NativeCombatEventOperation.Open, "third",
            new("third", "actor", "weapon", NativeCombatEventKind.Activity, "opening-third")), authority);
        Assert.Equal("resolved", thirdOpen.Status);
        var third = Commit("third") with { Checkpoint = new("commit-third", thirdOpen.State!.Revision,
            "encounter", NativeCombatEventOperation.Provisional, "third", EvidenceId: "paid-third") };
        var exhausted = engine.PlanMeleeCommitment(actor, thirdOpen.State, trained, item, holds, third, authority);
        Assert.NotEqual("resolved", exhausted.Status);
        Assert.Null(exhausted.Activity);
        Assert.Null(exhausted.Receipt);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal("invalid-timing", engine.PlanHitExecution(current, 4, composed with { RollReceiptId = "wrong" },
            authority, trained, item).Status);
        authority.AllowHitReceive = false;
        var denied = engine.PlanHitExecution(current, 4, composed, authority, trained, item);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Health);
        Assert.Null(denied.ConsumedMeleeCommitmentId);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void FlexSelectedOneHandProfileReceivesPaidOrdinaryDamage(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var untrained = engine.Resolve(f.Request());
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var profile = engine.ResolveStandardAttackProfile(trained, source);
        Assert.Equal("resolved", profile.Status);
        Assert.True(profile.VersatileBenefit);
        Assert.Equal(new NativeEquipmentDamageDice(1, 10), profile.Dice);
        Assert.Equal(new NativeEquipmentDamageDice(1, 8), engine.ResolveStandardAttackProfile(untrained, source).Dice);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var occupation = new NativeGrappleEquipmentUse("encounter", "attack", "actor", holds.Revision, ["sword"], ["left"]);
        var request = new NativeMeleeCommitmentRequest("target", source,
            new("attack", actor.Revision, "encounter", "actor", "turn", "weapon", NativeCombatActivityKind.IndividualAttack,
                NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack", EvidenceId: "paid"),
            occupation);
        var paid = engine.PlanMeleeCommitment(actor, events, trained, item, holds, request, authority);
        Assert.Equal("resolved", paid.Status);
        Assert.Equal(0, paid.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(1, paid.Receipt!.Source.HandsUsed);
        Assert.Equal(profile.ProfileId, paid.Receipt.ProfileId);
        Assert.Equal(profile.DamageType, paid.Receipt.DamageType);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        // The verified damage owner supplies a face of ten on the selected
        // d10. The ordinary receiver does not independently validate dice faces.
        var damage = new NativeCombatHealthSettlementRequest(new("encounter", "damage", "weapon", "target",
            h.OwnerId, h.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack,
            profile.Dice!.Sides, Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var outcome = new NativeMeleeOutcomeRequest(paid.Receipt, paid.Activity.Revision, source, occupation, attack,
            new("resolve", paid.Events!.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "hit", Outcome: NativeCombatEventOutcome.Completed), damage);
        var result = engine.PlanMeleeOutcome(paid.Activity, paid.Events, trained, item, holds, h, magic, outcome, authority);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(10, result.Damage!.Health!.CurrentHitPoints);
        Assert.Equal("commit", result.ConsumedCommitmentId);
        Assert.Equal(0, paid.Activity.AttackSequences[0].Remaining);
        Assert.Equal("invalid-input", engine.PlanMeleeOutcome(paid.Activity, paid.Events, trained, item, holds, h, magic,
            outcome with { Source = source with { HandsUsed = 2 } }, authority).Status);
        Assert.Equal("unauthorized", engine.PlanMeleeOutcome(paid.Activity, paid.Events, trained, item, holds, h, magic,
            outcome, new TechniqueAttackAuthority(false)).Status);
        Assert.Equal(20, h.CurrentHitPoints);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void DistantStrikerExtendedNormalRangeReceivesOneProjectile(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var untrained = engine.Resolve(f.Request());
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("bow", 2, Ref("item.bow"), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2, DistanceFeet: 120);
        var profile = engine.ResolveStandardAttackProfile(trained, source);
        Assert.Equal("resolved", profile.Status);
        Assert.Equal(120m, profile.NormalRangeFeet);
        Assert.Equal(320m, profile.MaximumRangeFeet);
        Assert.Equal("normal", profile.DistanceBand);
        Assert.Equal(80m, engine.ResolveStandardAttackProfile(untrained, source).NormalRangeFeet);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("shot", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0, false),
            new("supply", 1, Ref("item.arrow"), 3, true), AttackEventId: "shot");
        var request = new NativeProjectileReleaseRequest("target", source, ammo,
            new("shot", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "shot", EvidenceId: "fired"),
            new("encounter", "shot", "actor", 0, ["bow", "supply"], ["left", "right"]));
        var paid = engine.PlanProjectileRelease(actor, events, trained, item, holds, request, authority);
        Assert.Equal("resolved", paid.Status);
        Assert.Equal(120m, paid.Receipt!.NormalRangeFeet);
        Assert.Equal(1, paid.Receipt.Ammunition!.ProjectilesExpended);
        Assert.Equal(1L, paid.Receipt.Ammunition.SupplyConsumed);
        Assert.Equal(0, paid.Activity!.AttackSequences[0].Remaining);
        Assert.Equal("out-of-range", engine.PlanProjectileRelease(actor, events, trained, item, holds,
            request with { Source = source with { DistanceFeet = 321 } }, authority).Status);
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "shot", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeCombatHealthSettlementRequest(new("encounter", "damage", "weapon", "target",
            h.OwnerId, h.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 6,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), magic.ScopeId, magic.Revision, []);
        var outcome = new NativeProjectileHitRequest(paid.Receipt, paid.Activity.Revision, attack,
            new("resolve", paid.Events!.Revision, "encounter", NativeCombatEventOperation.Resolve, "shot",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed), damage);
        var hit = engine.PlanProjectileHit(paid.Activity, paid.Events, h, magic, outcome, authority);
        Assert.Equal("resolved", hit.Status);
        Assert.Equal(14, hit.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(ammo.OperationId, hit.ConsumedReleaseOperationId);
        var miss = engine.PlanProjectileHit(paid.Activity, paid.Events, h, magic,
            outcome with { Attack = attack with { FirstDie = 2 }, Damage = null }, authority);
        Assert.Equal("resolved", miss.Status);
        Assert.Null(miss.Damage);
        Assert.Equal(ammo.OperationId, miss.ConsumedReleaseOperationId);
        Assert.Equal(0, paid.Activity.AttackSequences[0].Remaining);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false, false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, true, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, false, false, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, false, true)]
    public void WhirlingStrikeResolvesOrderedDistinctTargetsWithoutAnotherPayment(string policy, bool extend, bool critical, bool interruptFirst)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1, NaturalReachFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        const string trait = "trait.equipment.whirling-strike";
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("a", 5), new("b", extend ? 10 : 4)], [], LongTetherStepIndex: extend ? 1 : null);
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        if (extend)
        {
            Assert.Equal("mastery-technique-trigger-inapplicable", engine.StageAdvancedMastery(trained, item, source, trait,
                ctx with { Targets = [new("a", 10), new("b", 10)] }).Status);
            Assert.Equal("mastery-technique-trigger-inapplicable", engine.StageAdvancedMastery(trained, item, source, trait,
                ctx with { Targets = [new("a", 5), new("b", 11)] }).Status);
        }
        var committed = engine.PlanTechniqueCommitment(actor, events, trained, item, source,
            new(trait, ctx, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["first", "second"]), pay);
        Assert.Equal("resolved", committed.Status);
        actor = committed.Activity!;
        events = committed.Events!;
        Assert.False(actor.PrimaryActionAvailable);
        Assert.True(actor.Budget.BonusActionAvailable);
        Assert.Empty(actor.AttackSequences);
        var declared = committed.Technique!.Source!;
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        NativeCombatEventState Advance(NativeCombatEventCommand command)
        {
            var next = NativeCombatEventResolution.Plan(events, command, authority);
            Assert.Equal("resolved", next.Status);
            return next.State!;
        }
        var history = new List<NativeEquipmentCompletedChild>();
        var dispositionsHistory = new List<NativeCombatConstituentHistory>();
        var interruptedHistory = new List<NativeEquipmentInterruptedChild>();
        NativeEquipmentTechniquePrefix Prefix() => interruptFirst
            ? new(history.ToArray(), dispositionsHistory.ToArray(), interruptedHistory.ToArray())
            : new(history.ToArray());
        for (var i = 0; i < committed.Children!.Count; i++)
        {
            var child = committed.Children[i];
            var id = child.ChildEventId;
            var target = child.Step.TargetId;
            Assert.False(child.Step.OmitPositiveAbilityDamage);
            events = Advance(new("open-" + id, events.Revision, "encounter", NativeCombatEventOperation.Open, id,
                new(id, "actor", trait, NativeCombatEventKind.Activity, "opening-" + id,
                    ParentId: "declaration", Timing: NativeCombatEventPhase.During)));
            var attack = new NativeVerifiedCombatAttackRequest("encounter", id, "actor", target, trait,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                    3, 0, NativeCombatWeaponQualification.Proficient), i == 0 ? 2 : critical ? 20 : 15, null, NativeDefenseProfile.Normal,
                new Dictionary<string, int>());
            var health = new NativeHealthState("owner-" + target, 5, 30, 20, null, false, false, []);
            if (interruptFirst && i == 0)
            {
                // Receive an actual first roll, then interrupt delivery.
                // Its paid history is not a completed miss. A later target
                // remains eligible only under verified source-owner authority.
                var rolled = NativeCombatTimedRoll.Plan(f.Catalog, actor, events, 4,
                    new("effects", 4, "first-roll",
                        new("encounter", "first-roll", "actor", NativeEquipmentTimedUseKind.Attack,
                            [], AttackTargetId: target, HoldingId: item.HoldingId),
                        new("first-roll-cp", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                            id, EvidenceId: "first-roll"), actor.Revision, Attack: attack), new TimedRollAuthority());
                Assert.Equal("ready-for-owner-commit", rolled.Status);
                events = rolled.Events!;
                var terminal = Advance(new("stop-first", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                    id, EvidenceId: "first-cancelled", Outcome: NativeCombatEventOutcome.Cancelled));
                var interruptedClosure = NativeCombatEventResolution.Plan(terminal,
                    new("close-interrupted-first", terminal.Revision, "encounter", NativeCombatEventOperation.Close,
                        id, EvidenceId: "first-closed"), authority);
                Assert.Equal("resolved", interruptedClosure.Status);
                dispositionsHistory.Add(new([id], NativeCombatConstituentDisposition.Cancelled,
                    "first-cancelled", "first-roll", interruptedClosure.ClosedEvent!, "first-closed"));
                interruptedHistory.Add(new(child, terminal, interruptedClosure.State!,
                    "close-interrupted-first", "first-closed", ["first-roll-cp"]));
                events = interruptedClosure.State!;
                Assert.True(events.Stack[^1].NeedsReevaluation);
                events = Advance(new("resume-first", events.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                    "declaration", EvidenceId: "first-current", Reevaluation: NativeCombatReevaluation.Continue));
                Assert.False(actor.PrimaryActionAvailable);
                Assert.Empty(actor.AttackSequences);
                Assert.Equal(20, health.CurrentHitPoints);
                continue;
            }
            NativeEquipmentTechniquePrecisionRollPlan? scoped = null;
            NativeEquipmentPrecisionEvidence? precision = null;
            IReadOnlyList<NativeEquipmentMasteryUse> uses = [committed.Technique.Use!];
            var selected = declared with { DistanceFeet = i == 0 ? 5 : extend ? 10 : 4 };
            Assert.Equal(extend && i == 1, child.Step.LongTetherSelected);
            if (child.Step.LongTetherSelected)
            {
                events = Advance(new("tether-open", events.Revision, "encounter", NativeCombatEventOperation.Open, "tether",
                    new("tether", "actor", "trait.equipment.long-tether", NativeCombatEventKind.TriggeredEffect,
                        "tether-opening", NativeCombatTriggerKind.Event, id, NativeCombatEventPhase.Before, "opening-" + id)));
                var declaration = engine.PlanPrecisionCommitment(actor, events, trained, item,
                    new("trait.equipment.long-tether", new("actor", "turn", Guid.NewGuid(), "tether", id, target,
                        NativeEquipmentMasteryPhase.BeforeAttackEligibility, true, uses),
                        selected, actor.Revision, new("tether-resolve", events.Revision, "encounter",
                            NativeCombatEventOperation.Resolve, "tether", EvidenceId: "tether-result",
                            Outcome: NativeCombatEventOutcome.Completed), [], [], committed, child), authority);
                Assert.Equal("resolved", declaration.Status);
                events = declaration.Events!;
                events = Advance(new("tether-close", events.Revision, "encounter", NativeCombatEventOperation.Close,
                    "tether", EvidenceId: "tether-closed"));
                events = Advance(new("tether-reevaluate", events.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                    id, EvidenceId: "tether-current", Reevaluation: NativeCombatReevaluation.Continue));
                uses = [committed.Technique.Use!, declaration.Grant!.Use];
                precision = new(uses, [declaration.Grant]);
                var targetState = NativeCombatActivityResolution.Initialize("encounter", target, policy).State!;
                var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
                    new("actor", "combatant-model.standard", "size.medium"), new(target, "combatant-model.complex", "size.medium"),
                    new(target, target, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                        health.OwnerId, health.Revision));
                var grapples = NativeGrappleResolution.Initialize("encounter");
                var roll = new NativeEquipmentTechniquePrecisionRollRequest(mapping, targetState.Revision, committed, child,
                    committed.Children.Take(i).Select(x => x.ChildEventId).ToArray(),
                    new(trained, item, selected, precision, new("encounter", id, "actor", grapples.Revision, [item.HoldingId], ["hand"])),
                    new("effects", 4, "tether-roll", new("encounter", "tether-roll", "actor", NativeEquipmentTimedUseKind.Attack,
                        [], AttackTargetId: target, HoldingId: item.HoldingId),
                        new("tether-roll-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                            id, EvidenceId: "tether-roll"), actor.Revision, Attack: attack),
                    Prefix: Prefix());
                scoped = engine.PlanTechniquePrecisionRoll(actor, targetState, events, grapples, 4, 4, roll, authority);
                Assert.Equal("ready-for-owner-commit", scoped.Status);
                events = scoped.Roll!.Events!;
                attack = scoped.Roll.CommittedAttack!;
            }
            var damage = i == 0 ? null : new NativeCombatHealthSettlementRequest(
                new("encounter", "damage-" + id, trait, target, health.OwnerId, health.Revision,
                    f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 8,
                    Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), magic.ScopeId, magic.Revision, []);
            if (i == 1 && critical)
            {
                // Actual historical Long Tether roll, one originating d8,
                // single critical, typed mitigation and one general DR.
                // No additional attack or independently invented rider.
                damage = damage! with { Damage = damage.Damage with {
                    IncomingDamage = 13,
                    AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
                    CriticalEvidenceId = "critical-chain-second",
                    CriticalChain = new("encounter", id, "actor", NativeCriticalRollScope.Attack,
                        false, false, 20, true, attack.CriticalThreatMinimum, [], target),
                    TypedCritical = new(1, [new("slashing", [new(1, 8, [[5]])], 0, [])]),
                    DamageGroups = [new("slashing", [13], Resistances: [25])],
                    ApplicableDamageReduction = [1]
                } };
            }
            var request = new NativeEquipmentTechniqueAttackRequest(committed, child,
                committed.Children.Take(i).Select(x => x.ChildEventId).ToArray(), uses,
                actor.Revision, selected, attack,
                new("resolve-" + id, events.Revision, "encounter", NativeCombatEventOperation.Resolve, id,
                    EvidenceId: "result-" + id, Outcome: NativeCombatEventOutcome.Completed), damage, Precision: precision, PrecisionRoll: scoped,
                Prefix: Prefix());
            if (i == 1)
                Assert.Equal("invalid-child-order", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
                    request with { SettledChildEventIds = [] }, authority).Status);
            if (interruptFirst)
            {
                NativeEquipmentTechniqueAttackPlan Try(NativeEquipmentTechniqueAttackRequest r) =>
                    engine.PlanTechniqueAttack(actor, events, trained, item, health, magic, r, authority);
                var prefix = request.Prefix!;
                Assert.Equal("incomplete-procedure", Try(request with { Prefix = null }).Status);
                Assert.Equal("incomplete-procedure", Try(request with { Prefix = prefix with { Interrupted = [] } }).Status);
                Assert.Equal("invalid-input", Try(request with { Prefix = prefix with {
                    Interrupted = [interruptedHistory[0] with { TerminalEvents = committed.Events! }] } }).Status);
                Assert.Equal("duplicate-event", Try(request with { Resolution = request.Resolution with {
                    EvidenceId = "first-roll-cp" } }).Status);
                Assert.Equal("unauthorized", Try(request).Status);
                authority.VerifiedInterruptedPrefix = prefix;
            }
            if (scoped is not null)
                Assert.Equal("invalid-input", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
                    request with { PrecisionRoll = null }, authority).Status);
            var result = engine.PlanTechniqueAttack(actor, events, trained, item, health, magic, request, authority);
            Assert.Equal("resolved", result.Status);
            Assert.Equal(i == 1, result.Attack!.Attack!.Hit);
            if (i == 0) Assert.Null(result.Damage);
            else Assert.Equal(12, result.Damage!.Health!.CurrentHitPoints);
            if (i == 1 && critical)
            {
                Assert.Equal("critical-resolution-required", result.Attack!.Status);
                Assert.Equal(13, result.Damage!.Damage!.GroupedMitigation!.IncomingDamage);
                Assert.Equal(8, result.Damage.Damage.GroupedMitigation.FinalDamage);
                Assert.Equal("invalid-input", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
                    request with { Damage = damage! with { Damage = damage.Damage with {
                        TypedCritical = damage.Damage.TypedCritical! with { Tier = 2 } } } }, authority).Status);
            }
            Assert.Equal(child, result.ConsumedChild);
            Assert.Equal(actor.Revision + 1, result.Activity!.Revision);
            Assert.True(result.Activity.AttackAttemptedThisTurn);
            Assert.Equal(actor.Budget, result.Activity.Budget);
            Assert.Equal(actor.PrimaryActionAvailable, result.Activity.PrimaryActionAvailable);
            Assert.Equal(actor.MovementSpent, result.Activity.MovementSpent);
            Assert.Empty(result.Activity.AttackSequences);
            actor = result.Activity;
            events = result.Events!;
            var closed = NativeCombatEventResolution.Plan(events,
                new("close-" + id, events.Revision, "encounter", NativeCombatEventOperation.Close, id,
                    EvidenceId: "closed-" + id), authority);
            Assert.Equal("resolved", closed.Status);
            history.Add(new(child, closed.ClosedEvent!, "close-" + id, "closed-" + id, Attack: result));
            if (interruptFirst)
                dispositionsHistory.Add(new([id], NativeCombatConstituentDisposition.Completed,
                    closed.ClosedEvent!.ResolutionEvidenceId!, id, closed.ClosedEvent, "closed-" + id));
            events = closed.State!;
            if (i == 0)
            {
                // Branch from actual paid declaration and first resolved miss.
                // The owner has recorded the second opportunity as unused.
                // Neither cancellation nor closure supplies another attack.
                var dispositions = new NativeCombatConstituentHistory[] {
                    new([child.ChildEventId], NativeCombatConstituentDisposition.Completed,
                        closed.ClosedEvent!.ResolutionEvidenceId!, child.ChildEventId, closed.ClosedEvent, "closed-" + id),
                    new([committed.Children[1].ChildEventId], NativeCombatConstituentDisposition.Unused, "unused-second")
                };
                var interrupted = new NativeEquipmentTechniqueCompletionRequest(f.Catalog.RulesetId,
                    f.Catalog.Fingerprint, actor.Revision, committed, history.ToArray(),
                    new("cancel-parent", events.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                        "declaration", EvidenceId: "cancel-result", Reevaluation: NativeCombatReevaluation.Cancel),
                    dispositions);
                NativeEquipmentTechniqueCompletionPlan Interrupt(NativeEquipmentTechniqueCompletionRequest r) =>
                    engine.PlanTechniqueCompletion(actor, events, r, authority);
                Assert.Equal("incomplete-procedure", Interrupt(interrupted with { Dispositions = [dispositions[0]] }).Status);
                Assert.Equal("invalid-child-order", Interrupt(interrupted with {
                    Dispositions = [dispositions[1], dispositions[0]] }).Status);
                Assert.Equal("invalid-input", Interrupt(interrupted with { Dispositions = [dispositions[0],
                    dispositions[1] with { CommitmentReceiptId = "imaginary-payment" }] }).Status);
                Assert.Equal("invalid-input", Interrupt(interrupted with { Checkpoint = interrupted.Checkpoint with {
                    EvidenceId = "unused-second" } }).Status);
                authority.ReceiveTechniqueCompletion = false;
                var denied = Interrupt(interrupted);
                Assert.Equal("owner-transaction-unavailable", denied.Status);
                Assert.Null(denied.Envelope);
                Assert.Null(denied.Events);
                authority.ReceiveTechniqueCompletion = true;
                var cancelled = Interrupt(interrupted);
                Assert.Equal("ready-for-owner-commit", cancelled.Status);
                Assert.Equal(NativeCombatEventOutcome.Cancelled, cancelled.Events!.Stack[^1].Outcome);
                Assert.Equal(new[] { "cancel-parent", "cancel-result" }, cancelled.Envelope!.NewReceiptIds);
                var closedParent = engine.PlanTechniqueCompletion(actor, cancelled.Events, interrupted with {
                    Checkpoint = new("cancel-close", cancelled.Events.Revision, "encounter", NativeCombatEventOperation.Close,
                        "declaration", EvidenceId: "cancel-closed") }, authority);
                Assert.Equal("ready-for-owner-commit", closedParent.Status);
                Assert.Equal(NativeCombatEventOutcome.Cancelled, closedParent.ClosedEvent!.Outcome);
                Assert.Empty(closedParent.Events!.Stack);
                Assert.False(actor.PrimaryActionAvailable);
                Assert.True(actor.Budget.BonusActionAvailable);
                Assert.Empty(actor.AttackSequences);
            }
            events = Advance(new("reevaluate-" + id, events.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                "declaration", EvidenceId: "current-" + id, Reevaluation: NativeCombatReevaluation.Continue));
        }
        var complete = new NativeEquipmentTechniqueCompletionRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            actor.Revision, committed, history.ToArray(),
            new("complete-parent", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "declaration", EvidenceId: "all-children-settled", Outcome: interruptFirst ? NativeCombatEventOutcome.Cancelled : NativeCombatEventOutcome.Completed),
            interruptFirst ? dispositionsHistory.ToArray() : null,
            interruptFirst ? interruptedHistory.ToArray() : null);
        NativeEquipmentTechniqueCompletionPlan Complete(NativeEquipmentTechniqueCompletionRequest r,
            TechniqueAttackAuthority? verifier = null, NativeCombatEventState? state = null) =>
            engine.PlanTechniqueCompletion(actor, state ?? events, r, verifier ?? authority);
        if (interruptFirst)
        {
            Assert.Equal("incomplete-procedure", Complete(complete with { InterruptedChildren = [] }).Status);
            Assert.Equal("duplicate-event", Complete(complete with { Checkpoint = complete.Checkpoint with {
                CommandId = "first-roll-cp" } }).Status);
        }
        else
        {
            Assert.Equal("incomplete-procedure", Complete(complete with { Children = [history[0]] }).Status);
            Assert.Equal("invalid-child-order", Complete(complete with { Children = [history[1], history[0]] }).Status);
            Assert.Equal("invalid-input", Complete(complete with { Children = [
                history[0] with { Attack = null }, history[1]] }).Status);
            Assert.Equal("duplicate-event", Complete(complete with { Checkpoint = complete.Checkpoint with {
                CommandId = "close-first" } }).Status);
        }
        Assert.Equal("stale-revision", Complete(complete with { ExpectedActivityRevision = actor.Revision - 1 }).Status);
        Assert.Equal("reevaluation-required", Complete(complete, state: events with {
            Stack = [events.Stack[0] with { NeedsReevaluation = true }] }).Status);
        Assert.Equal("unauthorized", Complete(complete, new TechniqueAttackAuthority(false)).Status);
        authority.ReceiveTechniqueCompletion = false;
        var refused = Complete(complete);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        Assert.Null(refused.Events);
        authority.ReceiveTechniqueCompletion = true;
        var completed = Complete(complete);
        Assert.Equal("ready-for-owner-commit", completed.Status);
        Assert.Equal(new[] { "complete-parent", "all-children-settled" }, completed.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            completed.Envelope.Revisions);
        events = completed.Events!;
        Assert.Equal("invalid-timing", Complete(complete with { Checkpoint = complete.Checkpoint with {
            ExpectedRevision = events.Revision } }).Status);
        var closure = Complete(complete with { Checkpoint = new("close-parent", events.Revision, "encounter",
            NativeCombatEventOperation.Close, "declaration", EvidenceId: "parent-closed") });
        Assert.Equal("ready-for-owner-commit", closure.Status);
        Assert.Equal(interruptFirst ? NativeCombatEventOutcome.Cancelled : NativeCombatEventOutcome.Completed, closure.ClosedEvent!.Outcome);
        events = closure.Events!;
        Assert.Empty(events.Stack);
        Assert.False(actor.PrimaryActionAvailable);
        Assert.True(actor.Budget.BonusActionAvailable);
        Assert.Empty(actor.AttackSequences);
    }

    [Theory]
    [InlineData(false, NativeActionBudgetExperiment.Independent)]
    [InlineData(true, NativeActionBudgetExperiment.Independent)]
    [InlineData(false, NativeActionBudgetExperiment.SharedEndTurn)]
    [InlineData(true, NativeActionBudgetExperiment.SharedEndTurn)]
    public void CleaveConstituentBindsOriginalHitAndHeavyCleaveTransfersOnlyActualExcess(bool heavy, string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1, NaturalReachFeet: 5);
        var authority = new TechniqueAttackAuthority();
        var payAuthority = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("original", actor.Revision, "encounter", "actor",
            "turn", "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), authority).State!;
        var trait = heavy ? "trait.equipment.heavy-cleave" : "trait.equipment.cleave";
        var health = new NativeHealthState("original-owner", 5, 30, 5, new("temporary", 2), false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        NativeVerifiedCombatAttackRequest Attack(string eventId, string target, string attackSource, int die) =>
            new("encounter", eventId, "actor", target, attackSource, f.Catalog.RulesetId, f.Catalog.Fingerprint,
                "melee", "size.medium", "size.medium", new(NativeProficiencyPlaytest.PolicyId, [],
                    NativeCombatAttackSourceKind.Weapon, 3, 0, NativeCombatWeaponQualification.Proficient),
                die, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var original = new NativeVerifiedDamageRequest("encounter", "original-damage", "weapon", "original-target",
            health.OwnerId, health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack,
            14, Attack: Attack("original", "original-target", "weapon", 15),
            AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var originalPlan = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            new(original, magic.ScopeId, magic.Revision, [],
                OrdinaryZeroPolicyId: NativeHealthResolution.OrdinaryDeathSavePolicy, ZeroConditionOccurrenceId: "zero"), authority);
        Assert.Equal("resolved", originalPlan.Status);
        Assert.Equal(7, originalPlan.Damage!.Health!.ExcessDamage);
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("recipient", 5)], [], OriginatingAttackId: "original", OriginalTargetId: "original-target",
            OriginalHitVerified: true, AdjacentToOriginalTargetVerified: true,
            OriginalOrdinaryZeroHpDamageVerified: true, ExcessHpDamage: 7, DistanceFromOriginalTargetFeet: 5);
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var committed = engine.PlanTechniqueCommitment(actor, events, trained, item, source,
            new(trait, context, actor.Revision, new("commit", events.Revision, "encounter",
                NativeCombatEventOperation.Provisional, "declaration", EvidenceId: "paid"), ["child"]), payAuthority);
        Assert.Equal("resolved", committed.Status);
        Assert.Equal(actor, committed.Activity);
        events = committed.Events!;
        events = NativeCombatEventResolution.Plan(events, new("open-child", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait, NativeCombatEventKind.Activity,
                "child-opening", ParentId: "declaration", Timing: NativeCombatEventPhase.During)), authority).State!;
        var recipient = new NativeHealthState("recipient-owner", 1, 30, 20, null, false, false, []);
        var attack = Attack("child", "recipient", trait, 15);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "recipient-damage", trait, "recipient", recipient.OwnerId, recipient.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 7,
                ApplicableDamageReduction: [2], Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var request = new NativeEquipmentTechniqueAttackRequest(committed, committed.Children![0], [],
            [committed.Technique!.Use!], actor.Revision, committed.Technique.Source! with { DistanceFeet = 5 },
            attack, new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed),
            damage, heavy ? null : new(7, 0), new(original, originalPlan));
        NativeEquipmentTechniqueAttackPlan Settle(NativeEquipmentTechniqueAttackRequest r) =>
            engine.PlanTechniqueAttack(actor, events, trained, item, recipient, magic, r, authority);
        Assert.Equal("invalid-input", Settle(request with { OriginatingHit = null }).Status);
        Assert.Equal("invalid-input", Settle(request with { OriginatingHit = new(original with {
            Attack = original.Attack! with { EventId = "wrong" } }, originalPlan) }).Status);
        if (heavy)
            Assert.Equal("invalid-input", Settle(request with { Damage = damage with {
                Damage = damage.Damage with { IncomingDamage = 8 } } }).Status);
        var miss = Settle(request with { Attack = attack with { FirstDie = 2 }, Damage = null, AbilityDamage = null });
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Attack!.Attack!.Hit);
        Assert.Null(miss.Damage);
        var result = Settle(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(15, result.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(1, result.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(committed.Children[0], result.ConsumedChild);
        Assert.Equal(5, health.CurrentHitPoints);
        Assert.Equal(20, recipient.CurrentHitPoints);
        VerifyCompletedTechnique(f.Catalog, engine, result.Activity!, committed, result.Events!, attack: result);

        // Branch from the same paid Cleave constituent. Critical dice come
        // from the shared A evaluator; the omitted positive ability term
        // is bound to the actual static group, not reintroduced afterward.
        var criticalAttack = attack with { FirstDie = 20 };
        var criticalDamage = damage with { Damage = damage.Damage with {
            IncomingDamage = 13, Attack = criticalAttack,
            AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
            CriticalEvidenceId = "cleave-critical",
            CriticalChain = new("encounter", "child", "actor", NativeCriticalRollScope.Attack,
                false, false, 20, true, criticalAttack.CriticalThreatMinimum, [], "recipient"),
            TypedCritical = new(1, [new("slashing", [new(1, 8, [[5]])], 0, [])]),
            DamageGroups = [new("slashing", [13])]
        } };
        var critical = request with { Attack = criticalAttack, Damage = criticalDamage,
            AbilityDamage = heavy ? null : new(13, 0, "slashing", 0) };
        if (heavy)
        {
            Assert.Equal("critical-resolution-required", Settle(critical).Status);
        }
        else
        {
            Assert.Equal("adjudication-required", Settle(critical with { Damage = criticalDamage with {
                Damage = criticalDamage.Damage with { TypedCritical = null, DamageGroups = null, CriticalChain = null } } }).Status);
            Assert.Equal("invalid-input", Settle(critical with { AbilityDamage = new(13, 0, "slashing", 3) }).Status);
            Assert.Equal("invalid-input", Settle(critical with { AbilityDamage = new(10, 3, "slashing", 0) }).Status);
            var received = Settle(critical);
            Assert.Equal("resolved", received.Status);
            Assert.Equal(9, received.Damage!.Health!.CurrentHitPoints);
            Assert.Equal(1, received.Activity!.AttackSequences[0].Remaining);
            VerifyCompletedTechnique(f.Catalog, engine, received.Activity, committed, received.Events!, attack: received);
        }
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TechniqueChildUsesPaidPlanAndSettlesExactAttackWithoutExtraSlot(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1, NaturalReachFeet: 5);
        var payAuthority = new TechniqueCommitmentAuthority();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), payAuthority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), payAuthority).State!;
        const string trait = "trait.equipment.flurry";
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("a", 5), new("b", 4), new("c", 3)], []);
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, trained, item, source,
            new(trait, ctx, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["first", "second", "third"], "sequence",
                BonusPaymentEventId: "bonus"), payAuthority);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = paid.Events!;
        var health = new NativeHealthState("owner", 5, 30, 20, new("temporary", 2), false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        NativeCombatEventState Advance(NativeCombatEventState e, NativeCombatEventCommand command)
        {
            var next = NativeCombatEventResolution.Plan(e, command, authority);
            Assert.Equal("resolved", next.Status);
            return next.State!;
        }
        NativeCombatEventState Open(NativeCombatEventState e, string id) =>
            Advance(e, new("open-" + id, e.Revision, "encounter", NativeCombatEventOperation.Open, id,
                new(id, "actor", trait, NativeCombatEventKind.Activity, "attack-evidence-" + id,
                    ParentId: "declaration", Timing: NativeCombatEventPhase.During)));
        NativeVerifiedCombatAttackRequest Attack(string id, string target, int die) =>
            new("encounter", id, "actor", target, trait, f.Catalog.RulesetId, f.Catalog.Fingerprint,
                "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                    3, 0, NativeCombatWeaponQualification.Proficient), die, null,
                NativeDefenseProfile.Normal, new Dictionary<string, int>());
        NativeCombatEventCommand Resolve(NativeCombatEventState e, string id) =>
            new("resolve-" + id, e.Revision, "encounter", NativeCombatEventOperation.Resolve, id,
                EvidenceId: "result-" + id, Outcome: NativeCombatEventOutcome.Completed);
        var declared = paid.Technique!.Source!;
        var first = paid.Children![0];
        events = Open(events, first.ChildEventId);
        var miss = new NativeEquipmentTechniqueAttackRequest(paid, first, [], [paid.Technique.Use!], actor.Revision,
            declared with { DistanceFeet = 5 }, Attack("first", "a", 2), Resolve(events, "first"));
        var result = engine.PlanTechniqueAttack(actor, events, trained, item, health, magic, miss, authority);
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Attack!.Attack!.Hit);
        Assert.Null(result.Damage);
        Assert.Equal(first, result.ConsumedChild);
        Assert.Equal(2, result.Activity!.AttackSequences[0].Remaining);
        var firstTerminal = result;
        actor = result.Activity;
        events = Advance(result.Events!, new("close-first", result.Events!.Revision, "encounter",
            NativeCombatEventOperation.Close, "first", EvidenceId: "closed"));
        events = Advance(events, new("reevaluate", events.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "current",
            Reevaluation: NativeCombatReevaluation.Continue));
        var second = paid.Children[1];
        events = Open(events, second.ChildEventId);
        var attack = Attack("second", "b", 15);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", trait, "b", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 8,
                Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var hit = new NativeEquipmentTechniqueAttackRequest(paid, second, ["first"], [paid.Technique.Use!],
            actor.Revision, declared with { DistanceFeet = 4 }, attack, Resolve(events, "second"),
            damage, new(8, 0), Prefix: new([new(first, firstTerminal.Events!.Stack[^1], "close-first", "closed", Attack: firstTerminal)]));
        Assert.Equal("incomplete-procedure", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { Prefix = null }, authority).Status);
        Assert.Equal("invalid-child-order", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { Prefix = new([]) }, authority).Status);
        Assert.Equal("invalid-input", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { Prefix = new([hit.Prefix!.Completed[0] with { Attack = null }]) }, authority).Status);
        Assert.Equal("duplicate-event", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { Resolution = hit.Resolution with { EvidenceId = "closed" } }, authority).Status);
        result = engine.PlanTechniqueAttack(actor, events, trained, item, health, magic, hit, authority);
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Attack!.Attack!.Hit);
        Assert.Equal(14, result.Damage!.Health!.CurrentHitPoints);
        Assert.Null(result.Damage.Health.TemporaryHitPoints);
        Assert.Equal(second, result.ConsumedChild);
        Assert.Equal(2, result.Activity!.AttackSequences[0].Remaining);
        Assert.False(result.Activity.Budget.BonusActionAvailable);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(20, health.CurrentHitPoints);
        Assert.Equal("invalid-child-order", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { SettledChildEventIds = [] }, authority).Status);
        Assert.Equal("invalid-input", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { AbilityDamage = new(5, 3) }, authority).Status);
        Assert.Equal("invalid-input", engine.PlanTechniqueAttack(actor, events, trained, item with { Revision = 4 },
            health, magic, hit, authority).Status);
        Assert.Equal("invalid-input", engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            hit with { Attack = attack with { DefenderId = "other" } }, authority).Status);
        var rejected = engine.PlanTechniqueAttack(actor, events, trained, item, health, magic, hit,
            new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", rejected.Status);
        Assert.Null(rejected.ConsumedChild);
        Assert.Null(rejected.Activity);
        Assert.Null(rejected.Damage);
        Assert.Null(rejected.Events);
        var secondTerminal = result;
        actor = result.Activity!;
        events = Advance(result.Events!, new("close-second", result.Events!.Revision, "encounter",
            NativeCombatEventOperation.Close, "second", EvidenceId: "closed-second"));
        events = Advance(events, new("reevaluate-second", events.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "current-second",
            Reevaluation: NativeCombatReevaluation.Continue));
        var third = paid.Children[2];
        events = Open(events, third.ChildEventId);
        var final = engine.PlanTechniqueAttack(actor, events, trained, item, health, magic,
            new(paid, third, ["first", "second"], [paid.Technique.Use!], actor.Revision,
                declared with { DistanceFeet = 3 }, Attack("third", "c", 2), Resolve(events, "third"),
                Prefix: new([new(first, firstTerminal.Events!.Stack[^1], "close-first", "closed", Attack: firstTerminal),
                    new(second, secondTerminal.Events!.Stack[^1], "close-second", "closed-second", Attack: secondTerminal)])), authority);
        Assert.Equal("resolved", final.Status);
        Assert.False(final.Attack!.Attack!.Hit);
        Assert.Equal(2, final.Activity!.AttackSequences[0].Remaining);
        Assert.False(final.Activity.Budget.BonusActionAvailable);
        VerifyCompletedTechnique(f.Catalog, engine, final.Activity!, paid, final.Events!, attack: final,
            prefix: [new(first, firstTerminal.Events!.Stack[^1], "close-first", "closed", Attack: firstTerminal),
                new(second, secondTerminal.Events!.Stack[^1], "close-second", "closed-second", Attack: secondTerminal)]);
    }

    private sealed class TechniqueContestAuthority(bool allowCondition = true) : INativeEquipmentTechniqueContestExecutionAuthority, INativeEquipmentFollowUpExecutionAuthority, INativeEquipmentPrecisionAuthority,
        INativeGrappleEquipmentAuthority
    {
        public bool Authorizes(NativeGrappleState g, NativeGrappleEquipmentUse r) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatActivityState holder, NativeGrappleEquipmentLossRequest r) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeEquipmentPrecisionCommitmentRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeEquipmentPrecisionApplicationRequest r) => true;
        public NativeManeuverHistoricalEvidence? ChildHistory { get; set; }
        public NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentTechniqueContestExecutionRequest r) => ChildHistory;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentQualificationProjection p,
            NativeVerifiedEquipmentItem i, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> activities, long mapping, long? position,
            NativeEquipmentTechniqueContestExecutionRequest r, NativeEquipmentTechniqueContestExecutionPlan candidate) => Receive;
        public NativeCombatTimedContestPlan? History { get; set; }
        public bool Receive { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => true;
        public NativeCombatTimedContestPlan? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentFollowUpExecutionRequest r) => History;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentQualificationProjection p,
            NativeVerifiedEquipmentItem i, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> activities, long mapping, long? position,
            NativeEquipmentFollowUpExecutionRequest r, NativeEquipmentFollowUpExecutionPlan candidate) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> activities,
            NativeEquipmentRedirectStrikeRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, NativeEquipmentSkewerRequest r) => true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allowCondition;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a, NativeForcedDisplacementRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a,
            NativeEquipmentTechniqueContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a,
            NativeBatteryStrikeRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a,
            NativeShieldSlamRequest r) => true;
    }

    [Theory]
    [InlineData(false, NativeActionBudgetExperiment.Independent)]
    [InlineData(false, NativeActionBudgetExperiment.SharedEndTurn)]
    [InlineData(true, NativeActionBudgetExperiment.Independent)]
    [InlineData(true, NativeActionBudgetExperiment.SharedEndTurn)]
    public void PushTechniquesReceiveCommittedHitsAndConsequencesWithoutAnotherPayment(bool shield, string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource(shield ? "feature.shield-training" : "feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem(shield ? "shield" : "sword", 3,
            new NativeCraftingReference(shield ? "item.test-shield" : "item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            (sbyte)(shield ? 0 : -1), shield ? 6m : 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(shield ? "equipment.shield.test" : "equipment.weapon.sword",
            0, 16, 1, NaturalReachFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var hitAuthority = new TechniqueAttackAuthority();
        var authority = new TechniqueContestAuthority();
        string trait = shield ? "trait.equipment.shield-slam" : "trait.equipment.battery-strike";
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), pay).State!;
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, shield ? [new("target", 5)] : [new("target", 5), new("target", 5)], []);
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, training, item, source,
            new(trait, context, actor.Revision, new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), shield ? ["second"] : ["first", "second"], "sequence", BonusPaymentEventId: shield ? null : "bonus"), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = paid.Events!;
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var prefix = new List<NativeEquipmentCompletedChild>();
        NativeBatteryStrikeHit Hit(int index)
        {
            var child = paid.Children![index];
            var id = child.ChildEventId;
            events = NativeCombatEventResolution.Plan(events, new("open-" + id, events.Revision, "encounter",
                NativeCombatEventOperation.Open, id, new(id, "actor", trait, NativeCombatEventKind.Activity,
                    "opening-" + id, ParentId: "declaration", Timing: NativeCombatEventPhase.During)), pay).State!;
            var attack = new NativeVerifiedCombatAttackRequest("encounter", id, "actor", "target", trait,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                    NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
            var damage = new NativeVerifiedDamageRequest("encounter", "damage-" + id, trait, "target", health.OwnerId,
                health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 4,
                Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
            var settled = engine.PlanTechniqueAttack(actor, events, training, item, health, magic,
                new(paid, child, paid.Children.Take(index).Select(x => x.ChildEventId).ToArray(),
                    [paid.Technique!.Use!], actor.Revision, paid.Technique.Source! with { DistanceFeet = 5 }, attack,
                    new("resolve-" + id, events.Revision, "encounter", NativeCombatEventOperation.Resolve, id,
                        EvidenceId: "result-" + id, Outcome: NativeCombatEventOutcome.Completed),
                    new(damage, magic.ScopeId, magic.Revision, []),
                    Prefix: new(prefix.ToArray())), hitAuthority);
            Assert.Equal("resolved", settled.Status);
            actor = settled.Activity!;
            events = settled.Events!;
            health = settled.Damage!.Health!;
            magic = settled.Damage.Magic!;
            return new(damage, settled);
        }
        var first = Hit(0);
        if (!shield)
        {
            var close = new NativeCombatEventCommand("close-first", events.Revision, "encounter",
                NativeCombatEventOperation.Close, "first", EvidenceId: "closed");
            var closed = NativeCombatEventResolution.Plan(events, close, pay);
            Assert.Equal("resolved", closed.Status);
            Assert.Equal(first.Settlement.Events!.Stack[^1], closed.ClosedEvent);
            prefix.Add(new(paid.Children![0], closed.ClosedEvent!, close.CommandId, close.EvidenceId!,
                Attack: first.Settlement));
            events = closed.State!;
            events = NativeCombatEventResolution.Plan(events, new("reevaluate", events.Revision, "encounter",
                NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "current",
                Reevaluation: NativeCombatReevaluation.Continue), pay).State!;
        }
        var second = shield ? first : Hit(1);
        events = NativeCombatEventResolution.Plan(events, new("open-outcome", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "outcome", new("outcome", "actor", trait,
                NativeCombatEventKind.TriggeredEffect, "opening-outcome", NativeCombatTriggerKind.Event,
                "second", NativeCombatEventPhase.After, "damage-second")), pay).State!;
        var holds = new NativeGrappleState("encounter", 0, []);
        var existing = new NativeConditionOccurrence("target", "condition.prone", "other-source");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, [existing]);
        var checkpoint = new NativeCombatEventCommand("complete", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "outcome", EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed);
        var contest = new NativePhysicalContestRequest("encounter", "contest", trait, NativePhysicalContestKind.Shove,
            new("actor", "size.medium", 18, 0, 0, 0), new("target", "size.medium", 8, 0, 0, 0));
        var request = new NativeBatteryStrikeRequest(paid, first, second,
            new("actor", "turn", Guid.NewGuid(), "outcome", "second", "target", shield ? 0 : 1,
                true, true, true, !shield, [paid.Technique!.Use!]), paid.Technique.Source! with { DistanceFeet = 5 },
            actor.Revision, 0, 0, checkpoint, contest, Displacement: new("encounter", "outcome", "actor", trait,
                "target", "path", 5, 3, true, 0, 0, [], checkpoint));
        NativeShieldSlamRequest ShieldRequest(NativeBatteryStrikeRequest r) =>
            new(r.Commitment, r.Second, r.Context, r.Source, r.ExpectedActivityRevision,
                r.ExpectedGrappleRevision, r.ExpectedConditionRevision, r.Resolution, r.Contest,
                r.VerifiedSizeException, r.Displacement, r.Displacement is null ? null : "prone");
        NativeBatteryStrikePlan Settle(NativeBatteryStrikeRequest r) => shield
            ? engine.PlanShieldSlam(actor, events, training, item, holds, conditions, [], ShieldRequest(r), authority)
            : engine.PlanBatteryStrike(actor, events, training, item, holds, conditions, [], r, authority);
        if (shield)
        {
            Assert.Equal("invalid-input", engine.PlanShieldSlam(actor, events, training, item, holds, conditions,
                [], ShieldRequest(request) with { ProneEventId = null }, authority).Status);
            var denied = engine.PlanShieldSlam(actor, events, training, item, holds, conditions,
                [], ShieldRequest(request), new TechniqueContestAuthority(false));
            Assert.Equal("unauthorized", denied.Status);
            Assert.Null(denied.Displacement);
            Assert.Null(denied.Events);
        }
        else
        {
            Assert.Equal("invalid-input", Settle(request with { First = second }).Status);
            Assert.Equal("invalid-input", Settle(request with { First = first with { Settlement =
                first.Settlement with { Damage = null } } }).Status);
        }
        Assert.Equal("invalid-input", Settle(request with { Displacement = request.Displacement! with {
            RequestedDistance = 6 } }).Status);
        var fail = Settle(request with { Contest = contest with { Initiator = contest.Initiator with {
            NaturalFace = 2 } }, Displacement = null });
        Assert.Equal("resolved", fail.Status);
        Assert.False(fail.Contest!.Succeeded);
        Assert.NotNull(fail.Use);
        Assert.Null(fail.Displacement);
        var result = Settle(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3m, result.Displacement!.Position!.Distance);
        Assert.Equal(shield ? 16 : 12, health.CurrentHitPoints);
        Assert.Null(fail.Prone);
        if (shield)
        {
            Assert.Contains(existing, result.Prone!.Snapshot!.Roots);
            Assert.Contains(new NativeConditionOccurrence("target", "condition.prone", "outcome"), result.Prone.Snapshot.Roots);
        }
        else Assert.Null(result.Prone);
        Assert.Single(conditions.Roots);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        Assert.Equal(shield, actor.Budget.BonusActionAvailable);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal("mastery-operation-replayed", Settle(request with { Context = request.Context with {
            CommittedUses = [paid.Technique.Use!, result.Use!] } }).Status);
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        foreach (bool success in new[] { true, false })
        {
            var follow = success ? request : request with { Contest = contest with {
                Initiator = contest.Initiator with { NaturalFace = 2 } }, Displacement = null };
            var accepted = VerifyFollowUp(f.Catalog, engine, actor, target, events, training, item, holds, conditions, mapping,
                follow.Contest, success, shield ? null : follow, shield ? ShieldRequest(follow) : null, null, authority);
            VerifyCompletedTechnique(f.Catalog, engine, actor, paid, accepted.Push!.Events!, attack: second.Settlement,
                follow: accepted, prefix: prefix.ToArray());
        }
    }

    [Theory]
    [InlineData("shockwave", false, NativeActionBudgetExperiment.Independent)]
    [InlineData("shockwave", false, NativeActionBudgetExperiment.SharedEndTurn)]
    [InlineData("sweeping-trip", true, NativeActionBudgetExperiment.Independent)]
    [InlineData("sweeping-trip", true, NativeActionBudgetExperiment.SharedEndTurn)]
    public void TechniqueContestReceivesExactContactAndConsequenceWithoutAnotherPayment(string name, bool trip, string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1, NaturalReachFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        var trait = "trait.equipment." + name;
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 5)], []);
        var e = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, e, trained, item, source,
            new(trait, ctx, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["child"]), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        e = NativeCombatEventResolution.Plan(paid.Events!, new("open", paid.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait,
                NativeCombatEventKind.Activity, "contact", ParentId: "declaration",
                Timing: NativeCombatEventPhase.During)), pay).State!;
        var g = new NativeGrappleState("encounter", 0, []);
        var s = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var checkpoint = new NativeCombatEventCommand("complete", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "child", EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed);
        var contest = new NativePhysicalContestRequest("encounter", "contest", trait,
            trip ? NativePhysicalContestKind.Trip : NativePhysicalContestKind.Shove,
            new("actor", "size.medium", 18, 0, 0, 0), new("target", "size.medium", 8, 0, 0, 0));
        var d = new NativeForcedDisplacementRequest("encounter", "child", "actor", trait, "target", "path",
            10, 7, true, 0, 0, [], checkpoint);
        var request = new NativeEquipmentTechniqueContestRequest(paid, paid.Children![0], [],
            [paid.Technique!.Use!], actor.Revision, paid.Technique.Source! with { DistanceFeet = 5 },
            checkpoint, "size.medium", "size.medium", new("touch", true), contest, 0, 0,
            ConditionEventId: trip ? "prone" : null, Displacement: trip ? null : d);
        var result = engine.PlanTechniqueContest(actor, e, trained, item, g, s, [], request, new TechniqueContestAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Succeeded);
        Assert.False(result.Activity!.PrimaryActionAvailable);
        Assert.True(result.Activity.Budget.BonusActionAvailable);
        Assert.Empty(result.Activity.AttackSequences);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(paid.Children[0], result.ConsumedChild);
        if (trip)
            Assert.Contains(new NativeConditionOccurrence("target", "condition.prone", "child"),
                result.Conditions!.Snapshot!.Roots);
        else Assert.Equal(7m, result.Position!.Distance);
        void Finish(NativeEquipmentTechniqueContestPlan terminal)
        {
            var authority = new TechniqueAttackAuthority();
            var activity = terminal.Activity!;
            var childEvents = terminal.Events!;
            var close = NativeCombatEventResolution.Plan(childEvents, new("close-child", childEvents.Revision,
                "encounter", NativeCombatEventOperation.Close, "child", EvidenceId: "child-closed"), authority);
            Assert.Equal("resolved", close.Status);
            var current = NativeCombatEventResolution.Plan(close.State!, new("reevaluate-parent", close.State!.Revision,
                "encounter", NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "parent-current",
                Reevaluation: NativeCombatReevaluation.Continue), authority);
            Assert.Equal("resolved", current.Status);
            var events = current.State!;
            var history = new NativeEquipmentCompletedChild(paid.Children![0], close.ClosedEvent!,
                "close-child", "child-closed", Contest: terminal);
            var completion = new NativeEquipmentTechniqueCompletionRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
                activity.Revision, paid, [history], new("complete-parent", events.Revision, "encounter",
                    NativeCombatEventOperation.Resolve, "declaration", EvidenceId: "all-children-settled",
                    Outcome: NativeCombatEventOutcome.Completed));
            NativeEquipmentTechniqueCompletionPlan Complete(NativeEquipmentTechniqueCompletionRequest r) =>
                engine.PlanTechniqueCompletion(activity, events, r, authority);
            Assert.Equal("invalid-input", Complete(completion with { Children = [
                history with { Contest = terminal with { Succeeded = null } }] }).Status);
            Assert.Equal("duplicate-event", Complete(completion with { Checkpoint = completion.Checkpoint with {
                CommandId = "close-child" } }).Status);
            authority.ReceiveTechniqueCompletion = false;
            Assert.Equal("owner-transaction-unavailable", Complete(completion).Status);
            authority.ReceiveTechniqueCompletion = true;
            var completed = Complete(completion);
            Assert.Equal("ready-for-owner-commit", completed.Status);
            Assert.Contains(new NativeCombatExecutionRevision("activity", activity.ActorId, activity.Revision, activity.Revision),
                completed.Envelope!.Revisions);
            Assert.Equal(new[] { "complete-parent", "all-children-settled" }, completed.Envelope.NewReceiptIds);
            events = completed.Events!;
            var closed = Complete(completion with { Checkpoint = new("close-parent", events.Revision, "encounter",
                NativeCombatEventOperation.Close, "declaration", EvidenceId: "parent-closed") });
            Assert.Equal("ready-for-owner-commit", closed.Status);
            Assert.Empty(closed.Events!.Stack);
        }
        Finish(result);
        var miss = request with { Contact = new("touch", false), Contest = null,
            Displacement = null, ConditionEventId = null };
        result = engine.PlanTechniqueContest(actor, e, trained, item, g, s, [], miss, new TechniqueContestAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Succeeded);
        Assert.Null(result.Position);
        Assert.Null(result.Conditions);
        Finish(result);
        Assert.Equal("invalid-input", engine.PlanTechniqueContest(actor, e, trained, item, g, s, [],
            request with { Contest = null }, new TechniqueContestAuthority()).Status);
        Assert.Equal("invalid-child-order", engine.PlanTechniqueContest(actor, e, trained, item, g, s, [],
            request with { SettledChildEventIds = ["child"] }, new TechniqueContestAuthority()).Status);
        if (trip)
        {
            var denied = engine.PlanTechniqueContest(actor, e, trained, item, g, s, [], request,
                new TechniqueContestAuthority(false));
            Assert.Equal("unauthorized", denied.Status);
            Assert.Null(denied.Activity);
            Assert.Null(denied.ConsumedChild);
        }
        else
            Assert.Equal("invalid-input", engine.PlanTechniqueContest(actor, e, trained, item, g, s, [],
                request with { Displacement = d with { RequestedDistance = 15 } },
                new TechniqueContestAuthority()).Status);
        VerifyTechniqueContestExecution(f.Catalog, engine, actor, e, trained, item, g, s, request, true);
        VerifyTechniqueContestExecution(f.Catalog, engine, actor, e, trained, item, g, s, miss, false);
    }

    private sealed class RiderContestAuthority(bool allowCondition = true) : INativeEquipmentRiderContestExecutionAuthority, INativeEquipmentRedirectStrikeAuthority
    {
        public NativeCombatTimedContestPlan? History { get; set; }
        public bool Receive { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => true;
        public NativeCombatTimedContestPlan? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentRiderContestExecutionRequest r) => History;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentQualificationProjection p,
            NativeVerifiedEquipmentItem i, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> activities, long mapping, long? position,
            NativeEquipmentRiderContestExecutionRequest r, NativeEquipmentRiderContestExecutionPlan candidate) => Receive;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => false;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allowCondition;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a, NativeForcedDisplacementRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a,
            NativeEquipmentRiderContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState actor, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a,
            NativeEquipmentRedirectStrikeRequest r) => true;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void RedirectStrikeRequiresActualOwnBlockToBeNecessaryForZeroDamage(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.shield-training", "one")));
        var item = new NativeVerifiedEquipmentItem("shield", 4,
            new NativeCraftingReference("item.test-shield", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 6m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.shield.test", 0, 10, 1);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "attacker", "weapon", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        var blockContext = new NativeEquipmentDefenseContext("actor", "turn", Guid.NewGuid(), "block",
            "attack", "attacker", "actor", NativeEquipmentDefenseWindow.PhysicalWeaponHitBeforeDamage,
            true, true, true, [], ShieldAcBonus: 2);
        var block = engine.StageOrdinaryEquipmentDefense(training, item, source, NativeEquipmentOrdinaryDefense.Block, blockContext);
        Assert.Equal("staged", block.Status);
        Assert.Equal(10, block.DieSides);
        var started = NativeDefensiveResponseResolution.Begin(events, actor,
            new("encounter", "block", "open-block", events.Revision, actor.Revision, "actor", "attacker",
                "actor", "attack", "ordinary-block", "grant", "hit", NativeDefensiveEffectKind.FlatDamageReduction,
                "damage", "shield"), authority);
        Assert.Equal("resolved", started.Status);
        actor = started.Activity!;
        Assert.False(actor.Budget.ReactionAvailable);
        var response = NativeDefensiveResponseResolution.Settle(started.Events!, started.Pending!,
            new("settle-block", started.Events!.Revision, "rolled", 7), authority);
        Assert.Equal("resolved", response.Status);
        var close = NativeCombatEventResolution.Plan(response.Events!,
            new("close-block", response.Events!.Revision, "encounter", NativeCombatEventOperation.Close,
                "block", EvidenceId: "closed"), authority);
        Assert.Equal("resolved", close.Status);
        events = NativeCombatEventResolution.Plan(close.State!, new("reevaluate", close.State!.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "attack", EvidenceId: "current",
            Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "attacker", "actor", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "actor", health.OwnerId,
            health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 9,
            ApplicableDamageReduction: [2], Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DefensiveDamageGrant: response.Grant);
        NativeCombatHealthSettlementPlan Damage(NativeVerifiedDamageRequest r) =>
            NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
                new(r, magic.ScopeId, magic.Revision, []), authority);
        var settled = Damage(damage);
        Assert.Equal("resolved", settled.Status);
        Assert.Equal(0, settled.Damage!.Mitigation!.FinalDamage);
        Assert.Equal(20, settled.Health!.CurrentHitPoints);
        events = NativeCombatEventResolution.Plan(events, new("complete-attack", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "attack", EvidenceId: "damage", Outcome: NativeCombatEventOutcome.Completed), authority).State!;
        const string trait = "trait.equipment.redirect-strike";
        events = NativeCombatEventResolution.Plan(events, new("open-outcome", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "outcome", new("outcome", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "opening-outcome", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.After, "damage")), authority).State!;
        var holds = new NativeGrappleState("encounter", 0, []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var checkpoint = new NativeCombatEventCommand("complete", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "outcome", EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed);
        var contest = new NativePhysicalContestRequest("encounter", "contest", trait, NativePhysicalContestKind.Reposition,
            new("actor", "size.medium", 18, 0, 0, 0), new("attacker", "size.medium", 8, 0, 0, 0));
        var evidence = new NativeCommittedBlockEvidence(started.Pending!, block, response.Grant!, close.ClosedEvent!, 5);
        var request = new NativeEquipmentRedirectStrikeRequest(evidence, damage, settled,
            blockContext with { OperationId = Guid.NewGuid(), EventId = "outcome",
                Window = NativeEquipmentDefenseWindow.OwnBlockSettled, OwnBlockReducedMeleeDamageToZeroVerified = true,
                AttackerWithinRepositionReachVerified = true, CommittedUses = [block.Use!] }, source,
            actor.Revision, 0, 0, checkpoint, contest, Displacement: new("encounter", "outcome", "actor", trait,
                "attacker", "path", 5, 3, true, 0, 0, [], checkpoint));
        NativeEquipmentRiderContestPlan Settle(NativeEquipmentRedirectStrikeRequest r) =>
            engine.PlanRedirectStrike(actor, events, training, item, holds, conditions, [], r, new RiderContestAuthority());
        var alreadyZero = damage with { ApplicableDamageReduction = [9] };
        Assert.Equal("mastery-defense-trigger-inapplicable", Settle(request with {
            OriginatingDamage = alreadyZero, SettledDamage = Damage(alreadyZero) }).Status);
        Assert.Equal("invalid-input", Settle(request with { Block = evidence with { DieFace = 4 } }).Status);
        // A face that fits both dice does not authorize substituting the
        // ordinary die for Bulwark, or removing the actual improvement use.
        Assert.Equal("invalid-input", Settle(request with { Block = evidence with
            { Block = block with { DieSides = 6 } } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Block = evidence with
            { Block = block with { Use = null } } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Block = evidence with
            { Block = block with { Use = block.Use! with { TraitId = "trait.equipment.interception" } } } }).Status);
        Assert.Equal("invalid-input", Settle(request with { OriginatingDamage = damage with {
            DefensiveDamageGrant = null } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Displacement = request.Displacement! with {
            RequestedDistance = 6 } }).Status);
        var fail = Settle(request with { Contest = contest with { Initiator = contest.Initiator with {
            NaturalFace = 2 } }, Displacement = null });
        Assert.Equal("resolved", fail.Status);
        Assert.False(fail.Contest!.Succeeded);
        Assert.NotNull(fail.Use);
        Assert.Null(fail.Position);
        var result = Settle(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3m, result.Position!.Distance);
        Assert.Equal("attacker", result.Position.TargetId);
        Assert.False(actor.Budget.ReactionAvailable);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal("mastery-operation-replayed", Settle(request with { Context = request.Context with {
            CommittedUses = [block.Use!, result.Use!] } }).Status);
        var target = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("attacker", "combatant-model.complex", "size.medium"),
            new("attacker", "attacker", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                "attacker-health", 2));
        foreach (bool success in new[] { true, false })
        {
            var follow = success ? request : request with { Contest = contest with {
                Initiator = contest.Initiator with { NaturalFace = 2 } }, Displacement = null };
            VerifyFollowUp(f.Catalog, engine, actor, target, events, training, item, holds, conditions, mapping,
                follow.Contest, success, null, null, follow, new TechniqueContestAuthority());
        }
    }


    private static void VerifyCompletedTechnique(NativeCatalogSnapshot catalog, NativeEquipmentQualifications engine,
        NativeCombatActivityState actor, NativeEquipmentTechniqueCommitmentPlan paid, NativeCombatEventState terminal,
        NativeEquipmentTechniqueAttackPlan? attack = null, NativeProjectileHitPlan? projectile = null,
        NativeEquipmentTechniqueContestPlan? contest = null, NativeEquipmentFollowUpExecutionPlan? follow = null,
        NativeEquipmentTimedMasteryPlan? timed = null, IReadOnlyList<NativeEquipmentCompletedChild>? prefix = null)
    {
        var authority = new TechniqueAttackAuthority();
        var child = paid.Children![^1];
        var events = terminal;
        NativeEquipmentCompletedFollowUp? history = null;
        if (follow is not null || timed is not null)
        {
            var closedFollow = NativeCombatEventResolution.Plan(events, new("follow-close", events.Revision, "encounter",
                NativeCombatEventOperation.Close, events.Stack[^1].Opening.ActivityId, EvidenceId: "follow-closed"), authority);
            Assert.Equal("resolved", closedFollow.Status);
            history = new(closedFollow.ClosedEvent!, "follow-close", "follow-closed", follow, timed);
            events = closedFollow.State!;
        }
        var close = NativeCombatEventResolution.Plan(events, new("child-close", events.Revision, "encounter",
            NativeCombatEventOperation.Close, child.ChildEventId, EvidenceId: "child-closed"), authority);
        Assert.Equal("resolved", close.Status);
        events = close.State!;
        var resume = NativeCombatEventResolution.Plan(events, new("parent-resume", events.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, paid.Technique!.Use!.EventId, EvidenceId: "parent-current",
            Reevaluation: NativeCombatReevaluation.Continue), authority);
        Assert.Equal("resolved", resume.Status);
        events = resume.State!;
        var completed = new NativeEquipmentCompletedChild(child, close.ClosedEvent!, "child-close", "child-closed",
            attack, projectile, contest, history);
        var children = (prefix ?? []).Append(completed).ToArray();
        var cp = new NativeCombatEventCommand("parent-resolve", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
            child.DeclarationEventId, EvidenceId: "parent-done", Outcome: NativeCombatEventOutcome.Completed);
        var request = new NativeEquipmentTechniqueCompletionRequest(catalog.RulesetId, catalog.Fingerprint,
            actor.Revision, paid, children, cp);
        NativeEquipmentTechniqueCompletionPlan Plan(NativeEquipmentTechniqueCompletionRequest r) =>
            engine.PlanTechniqueCompletion(actor, events, r, authority);
        if (history is not null)
        {
            NativeEquipmentTechniqueCompletionRequest With(NativeEquipmentCompletedChild c) =>
                request with { Children = children.Take(children.Length - 1).Append(c).ToArray() };
            Assert.Equal("incomplete-procedure", Plan(With(completed with { FollowUp = null })).Status);
            Assert.Equal("duplicate-event", Plan(With(completed with { FollowUp = history with { CloseCommandId = "child-close" } })).Status);
            Assert.Equal("invalid-input", Plan(With(completed with { FollowUp = history with {
                ClosedEvent = history.ClosedEvent with { Opening = history.ClosedEvent.Opening with { ParentId = "other" } } } })).Status);
            if (timed is not null)
                Assert.Equal("invalid-input", Plan(With(completed with { FollowUp = null,
                    NoFollowUp = new(child, NativeEquipmentFollowUpDisposition.Declined, "decline") })).Status);
        }
        var reserved = new List<string> { paid.Technique.Use.OperationId.ToString("D") };
        reserved.AddRange(children.Where(x => x.Projectile?.ConsumedReleaseOperationId is not null)
            .Select(x => x.Projectile!.ConsumedReleaseOperationId!.Value.ToString("D")));
        void Reject(NativeEquipmentTechniqueCompletionPlan rejected, string status)
        {
            Assert.Equal(status, rejected.Status);
            Assert.Null(rejected.Envelope);
            Assert.Null(rejected.Events);
            Assert.Null(rejected.ClosedEvent);
        }
        foreach (var id in reserved)
        {
            Reject(Plan(request with { Checkpoint = cp with { CommandId = id } }), "duplicate-event");
            Reject(Plan(request with { Checkpoint = cp with { EvidenceId = id } }), "duplicate-event");
        }
        authority.ReceiveTechniqueCompletion = false;
        Reject(Plan(request), "owner-transaction-unavailable");
        authority.ReceiveTechniqueCompletion = true;
        var resolved = Plan(request);
        Assert.Equal("ready-for-owner-commit", resolved.Status);
        Assert.Equal(new[] { "parent-resolve", "parent-done" }, resolved.Envelope!.NewReceiptIds);
        Assert.Equal(actor.Revision, resolved.Envelope.Revisions.Single(x => x.Domain == "activity").CandidateRevision);
        var closeRequest = request with {
            Checkpoint = new("parent-close", resolved.Events!.Revision, "encounter", NativeCombatEventOperation.Close,
                child.DeclarationEventId, EvidenceId: "parent-closed") };
        NativeEquipmentTechniqueCompletionPlan CloseParent(NativeEquipmentTechniqueCompletionRequest r) =>
            engine.PlanTechniqueCompletion(actor, resolved.Events!, r, authority);
        foreach (var id in reserved.Append("parent-done"))
            Reject(CloseParent(closeRequest with { Checkpoint = closeRequest.Checkpoint with { CommandId = id } }),
                "duplicate-event");
        authority.ReceiveTechniqueCompletion = false;
        Reject(CloseParent(closeRequest), "owner-transaction-unavailable");
        authority.ReceiveTechniqueCompletion = true;
        var finished = CloseParent(closeRequest);
        Assert.Equal("ready-for-owner-commit", finished.Status);
        Assert.Equal(NativeCombatEventOutcome.Completed, finished.ClosedEvent!.Outcome);
        Assert.Equal(new[] { "parent-close", "parent-closed" }, finished.Envelope!.NewReceiptIds);
        Assert.Empty(finished.Events!.Stack);
        Reject(engine.PlanTechniqueCompletion(actor, finished.Events, closeRequest, authority), "stale-revision");
    }

    private static NativeEquipmentFollowUpExecutionPlan VerifyFollowUp(NativeCatalogSnapshot catalog, NativeEquipmentQualifications engine,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        NativeEquipmentQualificationProjection training, NativeVerifiedEquipmentItem item, NativeGrappleState holds,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatTargetContext mapping, NativePhysicalContestRequest contest,
        bool success, NativeBatteryStrikeRequest? battery, NativeShieldSlamRequest? slam,
        NativeEquipmentRedirectStrikeRequest? redirect, TechniqueContestAuthority authority)
    {
        var aScope = new NativeCombatTimedActivityScope(catalog.RulesetId, catalog.Fingerprint, "a-effects", 3, []);
        var bScope = new NativeCombatTimedActivityScope(catalog.RulesetId, catalog.Fingerprint, "b-effects", 4, []);
        var history = NativeCombatTimedContest.Plan(catalog, actor, target, events, 3, 4,
            new(contest, aScope, bScope, new(actor.ActorId, "strength", contest.Initiator.NaturalFace, null, []),
                new(target.ActorId, "strength", contest.Opponent.NaturalFace, null, []), actor.Revision, target.Revision,
                "roll", new("roll-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "outcome", EvidenceId: "roll")), new TimedContestAuthority());
        Assert.Equal("ready-for-owner-commit", history.Status);
        authority.History = history;
        var current = history.Events!;
        var cp = (battery?.Resolution ?? slam?.Resolution ?? redirect!.Resolution) with { ExpectedRevision = current.Revision };
        NativeEquipmentFollowUpExecutionRequest Request(NativeCombatEventCommand checkpoint) =>
            new(mapping, target.Revision, "roll", success ? "positions" : null, success ? 5L : null,
                battery is null ? null : battery with { Resolution = checkpoint,
                    Displacement = battery.Displacement is { } bd ? bd with { Resolution = checkpoint } : null },
                slam is null ? null : slam with { Resolution = checkpoint,
                    Displacement = slam.Displacement is { } sd ? sd with { Resolution = checkpoint } : null },
                redirect is null ? null : redirect with { Resolution = checkpoint,
                    Displacement = redirect.Displacement is { } rd ? rd with { Resolution = checkpoint } : null });
        NativeEquipmentFollowUpExecutionPlan Execute(NativeEquipmentFollowUpExecutionRequest r, long? position = null) =>
            engine.PlanFollowUpExecution(actor, target, current, training, item, holds, conditions,
                [actor, target], 4, position ?? (success ? 5L : null), r, authority);
        var request = Request(cp);
        var accepted = Execute(request);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(success, (accepted.Push?.Contest ?? accepted.Redirect?.Contest)!.Succeeded);
        Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            accepted.Envelope!.Revisions);
        Assert.DoesNotContain("roll", accepted.Envelope.NewReceiptIds);
        Assert.DoesNotContain("contest", accepted.Envelope.NewReceiptIds);
        Assert.DoesNotContain("roll-checkpoint", accepted.Envelope.NewReceiptIds);
        Assert.DoesNotContain("damage", accepted.Envelope.NewReceiptIds);
        Assert.DoesNotContain("damage-second", accepted.Envelope.NewReceiptIds);
        if (success)
        {
            Assert.Contains(new NativeCombatExecutionRevision("position", "positions", 5, 6), accepted.Envelope.Revisions);
            Assert.Equal("stale-revision", Execute(request, 6).Status);
            if (slam is not null)
            {
                Assert.NotNull(accepted.Push!.Prone);
                Assert.Contains("prone", accepted.Envelope.NewReceiptIds);
            }
        }
        else Assert.DoesNotContain(accepted.Envelope.Revisions, x => x.Domain == "position");
        Assert.Equal("invalid-timing", Execute(request with { HistoricalRollReceiptId = "wrong" }).Status);
        Assert.Equal("duplicate-event", Execute(Request(cp with { CommandId = "roll-checkpoint" })).Status);
        authority.History = null;
        Assert.Equal("unauthorized", Execute(request).Status);
        authority.History = history;
        authority.Receive = false;
        var refused = Execute(request);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        Assert.Null(refused.Push);
        Assert.Null(refused.Redirect);
        authority.Receive = true;
        return accepted;
    }

    [Theory]
    [InlineData("push", NativeActionBudgetExperiment.Independent)]
    [InlineData("push", NativeActionBudgetExperiment.SharedEndTurn)]
    [InlineData("pull", NativeActionBudgetExperiment.Independent)]
    [InlineData("pull", NativeActionBudgetExperiment.SharedEndTurn)]
    [InlineData("topple", NativeActionBudgetExperiment.Independent)]
    [InlineData("topple", NativeActionBudgetExperiment.SharedEndTurn)]
    public void FoundationalRiderReceivesExactCompletedDamageAndCommitsUseOnContestFailure(string name, string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        bool trip = name == "topple";
        bool flexible = name != "push";
        var item = new NativeVerifiedEquipmentItem("holding", 3,
            new NativeCraftingReference(flexible ? "item.flexible-test" : "item.sword",
                f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(
            flexible ? "equipment.weapon.flexible-test" : "equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("attack", actor.Revision, "encounter", "actor",
            "turn", "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), pay).State!;
        var trait = "trait.equipment." + name;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 5,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var settled = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, m,
            new(damage, m.ScopeId, m.Revision, []), new TechniqueAttackAuthority());
        Assert.Equal("resolved", settled.Status);
        var e = new NativeCombatEventState("encounter", 4, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed, ResolutionEvidenceId: "hit")]);
        e = NativeCombatEventResolution.Plan(e, new("open-rider", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "rider", new("rider", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "rider-evidence", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.After, "damage")), pay).State!;
        var ctx = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "rider", "attack", "target",
            NativeEquipmentMasteryPhase.SettledDamagingHit, true, []);
        var g = new NativeGrappleState("encounter", 0, []);
        var s = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var checkpoint = new NativeCombatEventCommand("complete", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "rider", EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed);
        var contest = new NativePhysicalContestRequest("encounter", "contest", trait,
            trip ? NativePhysicalContestKind.Trip : NativePhysicalContestKind.Shove,
            new("actor", "size.medium", 18, 0, 0, 0), new("target", "size.medium", 8, 0, 0, 0));
        var d = new NativeForcedDisplacementRequest("encounter", "rider", "actor", trait, "target", "path",
            5, 3, true, 0, 0, [], checkpoint);
        var request = new NativeEquipmentRiderContestRequest(trait, ctx, actor.Revision, source, damage, settled,
            checkpoint, contest, 0, 0, ConditionEventId: trip ? "prone" : null, Displacement: trip ? null : d);
        var authority = new RiderContestAuthority();
        var result = engine.PlanRiderContest(actor, e, trained, item, g, s, [], request, authority);
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Contest!.Succeeded);
        Assert.True(result.Use!.OptionalAttackRider);
        Assert.Equal("attack", result.Use.OriginatingAttackId);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(15, settled.Health!.CurrentHitPoints);
        if (trip)
            Assert.Contains(new NativeConditionOccurrence("target", "condition.prone", "rider"),
                result.Conditions!.Snapshot!.Roots);
        else Assert.Equal(3m, result.Position!.Distance);
        var fail = request with { Contest = contest with { Initiator = contest.Initiator with { NaturalFace = 2 } },
            ConditionEventId = null, Displacement = null };
        result = engine.PlanRiderContest(actor, e, trained, item, g, s, [], fail, authority);
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Contest!.Succeeded);
        Assert.NotNull(result.Use);
        Assert.Null(result.Conditions);
        Assert.Null(result.Position);
        Assert.Equal("mastery-operation-replayed", engine.PlanRiderContest(actor, e, trained, item, g, s, [],
            request with { Context = ctx with { CommittedUses = [result.Use!] } }, authority).Status);
        Assert.Equal("mastery-rider-suppressed", engine.PlanRiderContest(actor, e, trained, item, g, s, [],
            request with { Context = ctx with { ConstituentAttack = true } }, authority).Status);
        Assert.Equal("invalid-input", engine.PlanRiderContest(actor, e, trained, item, g, s, [],
            request with { OriginatingDamage = damage with { TargetId = "other" } }, authority).Status);
        if (trip)
        {
            var denied = engine.PlanRiderContest(actor, e, trained, item, g, s, [], request, new RiderContestAuthority(false));
            Assert.Equal("unauthorized", denied.Status);
            Assert.Null(denied.Use);
            Assert.Null(denied.Events);
        }
        else Assert.Equal("invalid-input", engine.PlanRiderContest(actor, e, trained, item, g, s, [],
            request with { Displacement = d with { RequestedDistance = 10 } }, authority).Status);

        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                h.OwnerId, settled.Health!.Revision));
        var aScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "a-effects", 3, []);
        var bScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "b-effects", 4, []);
        NativeCombatTimedContestPlan Roll(NativePhysicalContestRequest c) =>
            NativeCombatTimedContest.Plan(f.Catalog, actor, target, e, 3, 4,
                new(c, aScope, bScope, new("actor", "strength", c.Initiator.NaturalFace, null, []),
                    new("target", "strength", c.Opponent.NaturalFace, null, []), actor.Revision, target.Revision, "roll",
                    new("roll-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "rider", EvidenceId: "roll")), new TimedContestAuthority());
        void Finish(NativeEquipmentRiderContestRequest rider, bool expected)
        {
            var history = Roll(rider.Contest);
            Assert.Equal("ready-for-owner-commit", history.Status);
            authority.History = history;
            var current = history.Events!;
            var terminal = rider.Resolution with { ExpectedRevision = current.Revision };
            var displaced = rider.Displacement is not null;
            var adapted = rider with { Resolution = terminal,
                Displacement = rider.Displacement is { } movement ? movement with { Resolution = terminal } : null };
            var execution = new NativeEquipmentRiderContestExecutionRequest(adapted, mapping, target.Revision,
                "roll", displaced ? "positions" : null, displaced ? 5L : null);
            NativeEquipmentRiderContestExecutionPlan Execute(NativeEquipmentRiderContestExecutionRequest r, long? position = null) =>
                engine.PlanRiderContestExecution(actor, target, current, trained, item, g, s,
                    [actor, target], 4, position ?? (displaced ? 5L : null), r, authority);
            var accepted = Execute(execution);
            Assert.Equal("ready-for-owner-commit", accepted.Status);
            Assert.Equal(expected, accepted.Rider!.Contest!.Succeeded);
            Assert.DoesNotContain("contest", accepted.Envelope!.NewReceiptIds);
            Assert.DoesNotContain("roll", accepted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("roll-checkpoint", accepted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("attack", accepted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("damage", accepted.Envelope.NewReceiptIds);
            Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
                accepted.Envelope.Revisions);
            if (displaced)
            {
                Assert.Equal(3m, accepted.Rider.Position!.Distance);
                Assert.Contains(new NativeCombatExecutionRevision("position", "positions", 5, 6), accepted.Envelope.Revisions);
                Assert.Equal("stale-revision", Execute(execution, 6).Status);
            }
            else Assert.DoesNotContain(accepted.Envelope.Revisions, x => x.Domain == "position");
            Assert.Equal("invalid-timing", Execute(execution with { HistoricalRollReceiptId = "other-roll" }).Status);
            Assert.Equal("invalid-input", Execute(execution with { Rider = adapted with {
                Contest = adapted.Contest with { Initiator = adapted.Contest.Initiator with { NaturalFace = 19 } } } }).Status);
            Assert.Equal("duplicate-event", Execute(execution with { Rider = adapted with {
                Resolution = terminal with { CommandId = "roll-checkpoint" },
                Displacement = adapted.Displacement is { } movement2 ? movement2 with {
                    Resolution = terminal with { CommandId = "roll-checkpoint" } } : null } }).Status);
            authority.History = null;
            Assert.Equal("unauthorized", Execute(execution).Status);
            authority.History = history;
            authority.Receive = false;
            var refused = Execute(execution);
            Assert.Equal("owner-transaction-unavailable", refused.Status);
            Assert.Null(refused.Rider);
            Assert.Null(refused.Envelope);
            authority.Receive = true;
        }
        Finish(request, true);
        Finish(fail, false);
    }

    private sealed class TimedAuthority(bool allow = true) :
        INativeEquipmentTimedMasteryAuthority, INativeEquipmentTimedUseAuthority, INativeEquipmentTimedTechniqueAuthority,
        INativeEquipmentSuppressionAuthority
    {
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeEquipmentTimedMasteryRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeEquipmentTimedTechniqueRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeEquipmentSuppressionRequest r) => allow;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, "slow")]
    [InlineData(NativeActionBudgetExperiment.Independent, "sap")]
    [InlineData(NativeActionBudgetExperiment.Independent, "vex")]
    [InlineData(NativeActionBudgetExperiment.Independent, "concussive-blow")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "slow")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "sap")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "vex")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "concussive-blow")]
    public void FoundationalTimedRiderReceivesActualPaidHitAndSubsequentUse(string policy, string name)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        bool concussion = name == "concussive-blow", vex = name == "vex";
        var item = new NativeVerifiedEquipmentItem("holding", 3,
            new NativeCraftingReference(concussion ? "item.flexible-test" : "item.sword",
                f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, concussion ? 2m : 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(
            concussion ? "equipment.weapon.flexible-test" : "equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var authority = new TechniqueAttackAuthority();
        var timed = new TimedAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), authority).State!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var equipment = new NativeGrappleEquipmentUse("encounter", "attack", "actor", holds.Revision, ["holding"], ["hand"]);
        var committed = engine.PlanMeleeCommitment(actor, events, trained, item, holds,
            new("target", source, new("attack", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
                new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack", EvidenceId: "paid"),
                equipment), authority);
        Assert.Equal("resolved", committed.Status);
        actor = committed.Activity!;
        events = committed.Events!;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var roll = NativeCombatTimedRoll.Plan(f.Catalog, actor, events, 0,
            new("origin-effects", 0, "origin-roll", new("encounter", "origin-roll", "actor",
                NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target", HoldingId: "holding"),
                new("origin-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "attack", EvidenceId: "origin-roll"), actor.Revision, Attack: attack), new TimedRollAuthority());
        Assert.Equal("ready-for-owner-commit", roll.Status);
        events = roll.Events!;
        attack = roll.CommittedAttack!;
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 4,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var outcome = new NativeMeleeOutcomeRequest(committed.Receipt!, actor.Revision, source, equipment, attack,
            new("resolve-hit", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "hit", Outcome: NativeCombatEventOutcome.Completed),
            Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var hit = engine.PlanMeleeOutcome(actor, events, trained, item, holds, h, magic, outcome, authority);
        Assert.Equal("resolved", hit.Status);
        Assert.Equal(16, hit.Damage!.Health!.CurrentHitPoints);
        var trait = "trait.equipment." + name;
        var opened = NativeCombatEventResolution.Plan(hit.Events!, new("open-rider", hit.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "rider", new("rider", "actor", trait,
                NativeCombatEventKind.TriggeredEffect, "rider-opening", NativeCombatTriggerKind.Event,
                "attack", NativeCombatEventPhase.After, "damage")), authority);
        Assert.Equal("resolved", opened.Status);
        events = opened.State!;
        var ctx = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "rider", "attack", "target",
            NativeEquipmentMasteryPhase.SettledDamagingHit, true, []);
        var deadline = new NativeEffectBoundary("actor", "next", vex ? NativeEffectBoundaryPhase.End : NativeEffectBoundaryPhase.Start);
        var request = new NativeEquipmentTimedMasteryRequest(trait, ctx, source, actor.Revision,
            new("complete-rider", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "rider",
                EvidenceId: "activated", Outcome: NativeCombatEventOutcome.Completed),
            "effect", 12, deadline, damage, hit.Damage);
        NativeEquipmentTimedMasteryPlan Activate(NativeEquipmentTimedMasteryRequest r, TimedAuthority? verifier = null) =>
            engine.PlanTimedMastery(actor, events, trained, item, r, verifier ?? timed);
        Assert.Equal("invalid-input", Activate(request with { SettledDamage = null }).Status);
        Assert.Equal("invalid-input", Activate(request with { OriginatingDamage = damage with {
            Attack = attack with { DefenderId = "other" } } }).Status);
        Assert.Equal("invalid-input", Activate(request with { Deadline = deadline with { OccurrenceId = "turn" } }).Status);
        Assert.Equal("mastery-rider-suppressed", Activate(request with { Context = ctx with { ConstituentAttack = true } }).Status);
        Assert.Equal("unauthorized", Activate(request, new TimedAuthority(false)).Status);
        var activated = Activate(request);
        Assert.Equal("resolved", activated.Status);
        Assert.Same(actor, activated.Activity);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        var occurrence = activated.Occurrence!;
        Assert.Equal(vex ? "actor" : "target", occurrence.RecipientId);
        Assert.Equal(vex ? "target" : null, occurrence.RestrictedTargetId);
        Assert.Equal(deadline, Assert.Single(occurrence.Timing.Criteria).Boundary);
        Assert.Equal("attack", occurrence.Use.OriginatingAttackId);
        Assert.Equal("mastery-operation-replayed", Activate(request with {
            Context = ctx with { CommittedUses = [occurrence.Use] } }).Status);

        // Exact historical receipt owner verifies that the original hit was
        // committed; use the actual resulting occurrence, not a synthetic one.
        var closed = NativeCombatEventResolution.Plan(activated.Events!, new("close-rider", activated.Events!.Revision,
            "encounter", NativeCombatEventOperation.Close, "rider", EvidenceId: "rider-closed"), authority);
        Assert.Equal("resolved", closed.Status);
        closed = NativeCombatEventResolution.Plan(closed.State!, new("close-hit", closed.State!.Revision,
            "encounter", NativeCombatEventOperation.Close, "attack", EvidenceId: "hit-closed"), authority);
        Assert.Equal("resolved", closed.Status);
        var recipient = vex ? actor : NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        if (!vex)
            recipient = NativeCombatActivityResolution.Plan(recipient, new("target-start", recipient.Revision, "encounter",
                "target", "target-turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var recipientId = recipient.ActorId;
        if (name is "sap" or "vex")
        {
            if (!vex)
                recipient = NativeCombatActivityResolution.Plan(recipient, new("target-sequence", recipient.Revision,
                    "encounter", recipientId, recipient.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction,
                    NativeCombatPayment.PrimaryAction), authority).State!;
            var paid = NativeCombatActivityResolution.Plan(recipient, new("use", recipient.Revision, "encounter",
                recipientId, recipient.TurnId, "follow-up", NativeCombatActivityKind.IndividualAttack,
                NativeCombatPayment.AttackSlot, AttackSequenceId: vex ? "sequence" : "target-sequence"), authority);
            Assert.Equal("resolved", paid.Status);
            recipient = paid.State!;
            Assert.Equal(0, recipient.AttackSequences[0].Remaining);
        }
        var useEvent = NativeCombatEventResolution.Plan(closed.State!, new("open-use", closed.State!.Revision, "encounter",
            NativeCombatEventOperation.Open, "use", new("use", recipientId, "follow-up", NativeCombatEventKind.Activity,
                "use-opening")), authority).State!;
        NativeEquipmentTimedObservation Observe(string receipt, bool expired = false) => new(occurrence,
            new("encounter", receipt, 13, [new("mastery-deadline", expired ?
                NativeEffectCriterionState.Satisfied : NativeEffectCriterionState.Unsatisfied, "boundary", deadline)]));
        NativeCombatTimedActivityScope Scope(string receipt, bool expired = false) =>
            new(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effect-owner", 4, [Observe(receipt, expired)]);
        NativeCombatEventCommand Checkpoint(string receipt) => new("use-checkpoint", useEvent.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "use", EvidenceId: receipt);
        if (name == "slow")
        {
            var move = new NativeCombatActivityCommand("use", recipient.Revision, "encounter", recipientId,
                recipient.TurnId, "follow-up", NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 20);
            var r = new NativeCombatTimedMovementRequest(Scope("segment"), move, Checkpoint("segment"), 30,
                new(NativeCombatMovementCause.OwnMovementOrAction, "segment", []));
            var used = NativeCombatTimedActivity.PlanMovement(f.Catalog, recipient, useEvent, 4, r, new TimedActivityAuthority());
            Assert.Equal("ready-for-owner-commit", used.Status);
            Assert.Equal(20m, used.Effects!.Speed);
            Assert.Empty(used.Effects.ConsumedOccurrenceIds!);
            Assert.Equal(5m, used.Activity!.MovementSpent);
            var expired = NativeCombatTimedActivity.PlanMovement(f.Catalog, recipient, useEvent, 4,
                r with { Scope = Scope("segment", true), Movement = move with { MovementLimit = 30 } }, new TimedActivityAuthority());
            Assert.Equal("ready-for-owner-commit", expired.Status);
            Assert.Equal(30m, expired.Effects!.Speed);
            Assert.Equal("effect", Assert.Single(expired.Effects.ExpiredOccurrenceIds!));
            Assert.Equal("owner-transaction-unavailable", NativeCombatTimedActivity.PlanMovement(f.Catalog, recipient,
                useEvent, 4, r, new TimedActivityAuthority(receive: false)).Status);
        }
        else if (concussion)
        {
            var check = new NativeCombatTimedAbilityCheckRequest(Scope("check-roll"),
                new(recipientId, "strength", 16, 5, []), "follow-up", "check-roll", recipient.Revision, 2,
                Checkpoint("check-roll"));
            var used = NativeCombatTimedAbilityCheck.Plan(f.Catalog, recipient, useEvent, 4, check, new TimedAbilityCheckAuthority());
            Assert.Equal("ready-for-owner-commit", used.Status);
            Assert.Equal(7, used.Total);
            Assert.Equal(NativeRollMode.Disadvantage, used.Check!.Mode);
            Assert.Equal("effect", Assert.Single(used.Check.Effects.ConsumedOccurrenceIds!));
            var mental = NativeCombatTimedAbilityCheck.Plan(f.Catalog, recipient, useEvent, 4,
                check with { Check = new(recipientId, "wisdom", 16, null, []) }, new TimedAbilityCheckAuthority());
            Assert.Equal("ready-for-owner-commit", mental.Status);
            Assert.Empty(mental.Check!.Effects.ConsumedOccurrenceIds!);
            var expired = NativeCombatTimedAbilityCheck.Plan(f.Catalog, recipient, useEvent, 4,
                check with { Scope = Scope("check-roll", true), Check = new(recipientId, "strength", 16, null, []) },
                new TimedAbilityCheckAuthority());
            Assert.Equal("ready-for-owner-commit", expired.Status);
            Assert.Equal("effect", Assert.Single(expired.Check!.Effects.ExpiredOccurrenceIds!));
        }
        else
        {
            var defender = vex ? "target" : "actor";
            var nextAttack = attack with { EventId = "use", AttackerId = recipientId, DefenderId = defender,
                SourceId = "follow-up", FirstDie = 16, SecondDie = 5 };
            var effects = new NativeEquipmentTimedUseRequest("encounter", "next-roll", recipientId,
                NativeEquipmentTimedUseKind.Attack, [Observe("next-roll")], AttackTargetId: defender, HoldingId: "holding");
            var r = new NativeCombatTimedRollRequest("effect-owner", 4, "next-roll", effects,
                Checkpoint("next-roll"), recipient.Revision, Attack: nextAttack);
            var used = NativeCombatTimedRoll.Plan(f.Catalog, recipient, useEvent, 4, r, new TimedRollAuthority());
            Assert.Equal("ready-for-owner-commit", used.Status);
            Assert.Equal(vex ? NativeRollMode.Advantage : NativeRollMode.Disadvantage, used.Attack!.Attack!.RollMode);
            Assert.Equal(vex ? 16 : 5, used.Attack.Attack.NaturalDie);
            Assert.Equal("effect", Assert.Single(used.Effects!.ConsumedOccurrenceIds!));
            Assert.DoesNotContain("damage", used.Envelope!.NewReceiptIds);
            if (vex)
            {
                var wrong = NativeCombatTimedRoll.Plan(f.Catalog, recipient, useEvent, 4,
                    r with { Effects = effects with { AttackTargetId = "other" },
                        Attack = nextAttack with { DefenderId = "other", SecondDie = null } }, new TimedRollAuthority());
                Assert.Equal("ready-for-owner-commit", wrong.Status);
                Assert.Empty(wrong.Effects!.ConsumedOccurrenceIds!);
            }
            var expired = NativeCombatTimedRoll.Plan(f.Catalog, recipient, useEvent, 4,
                r with { Effects = effects with { Effects = [Observe("next-roll", true)] },
                    Attack = nextAttack with { SecondDie = null } }, new TimedRollAuthority());
            Assert.Equal("ready-for-owner-commit", expired.Status);
            Assert.Equal("effect", Assert.Single(expired.Effects!.ExpiredOccurrenceIds!));
            Assert.Equal("owner-transaction-unavailable", NativeCombatTimedRoll.Plan(f.Catalog, recipient,
                useEvent, 4, r, new TimedRollAuthority(receive: false)).Status);
        }
        Assert.Equal(20, h.CurrentHitPoints);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void FocusedStrikePaysBonusActionAndConsumesOnlyExactWeaponBeforeLogicalEnd(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1, NaturalReachFeet: 5);
        var authority = new TimedAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        const string trait = "trait.equipment.focused-strike";
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("focus", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var context = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "focus", null, null,
            NativeEquipmentMasteryPhase.BeforeFocusedAttack, true, []);
        var deadline = new NativeEffectBoundary("actor", "turn", NativeEffectBoundaryPhase.End);
        var r = new NativeEquipmentTimedMasteryRequest(trait, context, source, actor.Revision,
            new("complete", 1, "encounter", NativeCombatEventOperation.Resolve, "focus",
                EvidenceId: "prepared", Outcome: NativeCombatEventOutcome.Completed), "effect", 12, deadline);
        var result = engine.PlanTimedMastery(actor, e, trained, item, r, authority);
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Activity!.Budget.BonusActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Activity.Budget.ReactionAvailable);
        Assert.True(result.Activity.PrimaryActionAvailable);
        var o = result.Occurrence!;
        Assert.Equal(deadline, Assert.Single(o.Timing.Criteria).Boundary);
        Assert.Equal("actor", o.RecipientId);
        NativeEquipmentTimedObservation Observe(NativeEffectCriterionState state) => new(o,
            new("encounter", "attack", 12, [new("mastery-deadline", state, "boundary", deadline)]));
        var use = new NativeEquipmentTimedUseRequest("encounter", "attack", "actor",
            NativeEquipmentTimedUseKind.Attack, [Observe(NativeEffectCriterionState.Unsatisfied)],
            AttackTargetId: "target", HoldingId: "sword");
        var applied = NativeEquipmentTimedUse.Plan(use, authority, f.Catalog);
        Assert.Equal("resolved", applied.Status);
        Assert.True(applied.Advantage);
        Assert.Equal("effect", Assert.Single(applied.ConsumedOccurrenceIds!));
        applied = NativeEquipmentTimedUse.Plan(use with { HoldingId = "another" }, authority, f.Catalog);
        Assert.False(applied.Advantage);
        Assert.Empty(applied.ConsumedOccurrenceIds!);
        applied = NativeEquipmentTimedUse.Plan(use with { Effects = [Observe(NativeEffectCriterionState.Satisfied)] }, authority, f.Catalog);
        Assert.False(applied.Advantage);
        Assert.Equal("effect", Assert.Single(applied.ExpiredOccurrenceIds!));
        Assert.Equal("evidence-required", NativeEquipmentTimedUse.Plan(use with
            { Effects = [Observe(NativeEffectCriterionState.Unknown)] }, authority, f.Catalog).Status);
        Assert.Equal("invalid-input", engine.PlanTimedMastery(actor, e, trained, item,
            r with { Deadline = deadline with { OccurrenceId = "later" } }, authority).Status);
        var denied = engine.PlanTimedMastery(actor, e, trained, item, r, new TimedAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Occurrence);
        Assert.Null(denied.Activity);
    }

    [Theory]
    [InlineData("hamstring", "melee")]
    [InlineData("reeling-blow", "melee")]
    [InlineData("hamstring", "projectile")]
    [InlineData("reeling-blow", "projectile")]
    [InlineData("hamstring", "thrown")]
    public void TimedTechniqueReceivesCommittedChildAndExpiresAtWielderNextStart(string name, string delivery)
    {
        bool ranged = delivery != "melee", thrown = delivery == "thrown";
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem(thrown ? "harpoon" : ranged ? "bow" : "sword", 3,
            new NativeCraftingReference(thrown ? "item.harpoon" : ranged ? "item.bow" : "item.sword",
                f.Catalog.RulesetId, f.Catalog.Fingerprint), (sbyte)(ranged ? 0 : -1),
            thrown ? 5m : ranged ? 2m : 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(thrown ? "equipment.weapon.harpoon" :
            ranged ? "equipment.weapon.bow" : "equipment.weapon.sword",
            0, 16, ranged && !thrown ? 2 : 1, ProfileId: thrown ? "thrown" : null, NaturalReachFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var authority = new TimedAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), pay).State!;
        var trait = "trait.equipment." + name;
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 5)], []);
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, training, item, source,
            new(trait, context, actor.Revision, new("commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["child"], "sequence"), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = NativeCombatEventResolution.Plan(paid.Events!, new("open-child", paid.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait, NativeCombatEventKind.Activity,
                "opening-child", ParentId: "declaration", Timing: NativeCombatEventPhase.During)), pay).State!;
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "child", "actor", "target", trait,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, ranged ? "ranged" : "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", trait, "target", health.OwnerId,
            health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 7,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var child = paid.Children![0];
        var actualSource = paid.Technique!.Source! with { DistanceFeet = 5 };
        NativeEquipmentTechniqueAttackPlan? hit = null;
        NativeTimedProjectileEvidence? evidence = null;
        NativeCombatHealthSettlementPlan settled;
        var attackAuthority = new TechniqueAttackAuthority();
        if (ranged)
        {
            var holds = NativeGrappleResolution.Initialize("encounter");
            NativeProjectileReleasePlan released;
            if (thrown)
            {
                var release = new NativeThrownWeaponRelease(Guid.NewGuid(), item.HoldingId, item.Revision, "released-unit");
                var thrownRequest = new NativeThrownReleaseRequest("target", actualSource,
                    new("child", actor.Revision, "encounter", "actor", "turn", trait, NativeCombatActivityKind.IndividualAttack),
                    new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "child", EvidenceId: "fired"),
                    new("encounter", "child", "actor", holds.Revision, ["harpoon"], ["hand"]), release,
                    Technique: new(paid, child, [], [paid.Technique.Use!]));
                Assert.Equal("invalid-input", engine.PlanThrownRelease(actor, events, training, item, holds,
                    thrownRequest with { Weapon = release with { OperationId = paid.Technique.Use!.OperationId } },
                    attackAuthority).Status);
                Assert.Equal("invalid-input", engine.PlanThrownRelease(actor, events, training, item, holds,
                    thrownRequest with { Entangling = new("size.medium", true) }, attackAuthority).Status);
                released = engine.PlanThrownRelease(actor, events, training, item, holds, thrownRequest, attackAuthority);
                Assert.Equal("resolved", released.Status);
                Assert.Equal(release, released.Receipt!.ThrownWeapon);
                Assert.Null(released.Receipt.Ammunition);
                Assert.Equal(child, released.Receipt.Child);
            }
            else
            {
                var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
                    new(item.HoldingId, item.Revision, item.Definition, null, 0),
                    new("supply", 1, new("item.arrow", f.Catalog.RulesetId, f.Catalog.Fingerprint), 3, true),
                    AttackEventId: "child");
                released = engine.PlanProjectileRelease(actor, events, training, item, holds,
                    new("target", actualSource, ammo, new("child", actor.Revision, "encounter", "actor", "turn",
                        trait, NativeCombatActivityKind.IndividualAttack),
                        new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                            "child", EvidenceId: "fired"), new("encounter", "child", "actor", holds.Revision,
                            ["bow", "supply"], ["left", "right"]),
                        Technique: new(paid, child, [], [paid.Technique.Use!])), attackAuthority);
                Assert.Equal("resolved", released.Status);
                Assert.Equal(1L, released.Receipt!.Ammunition!.SupplyConsumed);
            }
            actor = released.Activity!;
            events = released.Events!;
            var received = engine.PlanProjectileHit(actor, events, health, magic,
                new(released.Receipt, actor.Revision, attack,
                    new("settle-child", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                        EvidenceId: "hit", Outcome: NativeCombatEventOutcome.Completed),
                    new(damage, magic.ScopeId, magic.Revision, [])), attackAuthority);
            Assert.Equal("resolved", received.Status);
            Assert.Equal(child, received.ConsumedChild);
            if (thrown) Assert.Equal(released.Receipt!.ThrownWeapon!.OperationId, received.ConsumedReleaseOperationId);
            evidence = new(released.Receipt!, received);
            settled = received.Damage!;
            events = received.Events!;
        }
        else
        {
            hit = engine.PlanTechniqueAttack(actor, events, training, item, health, magic,
                new(paid, child, [], [paid.Technique.Use!], actor.Revision, actualSource, attack,
                    new("settle-child", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                        EvidenceId: "hit", Outcome: NativeCombatEventOutcome.Completed),
                    new(damage, magic.ScopeId, magic.Revision, [])), attackAuthority);
            Assert.Equal("resolved", hit.Status);
            actor = hit.Activity!;
            settled = hit.Damage!;
            events = hit.Events!;
        }
        events = NativeCombatEventResolution.Plan(events, new("open-outcome", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "outcome", new("outcome", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "outcome-evidence", NativeCombatTriggerKind.Event, "child", NativeCombatEventPhase.After, "damage")), pay).State!;
        var deadline = new NativeEffectBoundary("actor", "next", NativeEffectBoundaryPhase.Start);
        var request = new NativeEquipmentTimedTechniqueRequest(paid, child, hit, damage,
            new("actor", "turn", Guid.NewGuid(), "outcome", "child", "target", 0, true, true, true, false,
                [paid.Technique.Use!]), actualSource, actor.Revision,
            new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "outcome",
                EvidenceId: "done", Outcome: NativeCombatEventOutcome.Completed), "effect", 0, deadline, evidence);
        NativeEquipmentTimedMasteryPlan Settle(NativeEquipmentTimedTechniqueRequest r) =>
            engine.PlanTimedTechnique(actor, events, training, item, r, authority);
        Assert.Equal("invalid-input", Settle(request with { Deadline = deadline with { OccurrenceId = "turn" } }).Status);
        if (ranged)
        {
            Assert.Equal("invalid-input", Settle(request with { Projectile = evidence! with {
                Settlement = evidence!.Settlement with { ConsumedReleaseOperationId = Guid.NewGuid() } } }).Status);
            Assert.Equal("invalid-input", Settle(request with { Projectile = evidence! with {
                Settlement = evidence!.Settlement with { Damage = null } } }).Status);
        }
        else Assert.Equal("invalid-input", Settle(request with { SettledAttack = hit! with { Damage = null } }).Status);
        var result = Settle(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(actor, result.Activity);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(13, settled.Health!.CurrentHitPoints);
        var effect = result.Occurrence!;
        Assert.Equal("mastery-operation-replayed", Settle(request with { Context = request.Context with {
            CommittedUses = [paid.Technique.Use!, effect.Use] } }).Status);
        NativeEquipmentTimedObservation Observe(NativeEquipmentTimedOccurrence o, NativeEffectCriterionState state) =>
            new(o, new("encounter", "use", 6, [new("mastery-deadline", state, "boundary", deadline)]));
        var duplicateUse = effect.Use with { OperationId = Guid.NewGuid(), EventId = "second-outcome" };
        var duplicate = effect with { Use = duplicateUse, Timing = effect.Timing with {
            Id = "duplicate", SourceOccurrenceId = duplicateUse.EventId, ActivationEventId = duplicateUse.EventId } };
        var use = new NativeEquipmentTimedUseRequest("encounter", "use", "target",
            name == "hamstring" ? NativeEquipmentTimedUseKind.Speed : NativeEquipmentTimedUseKind.Reaction,
            [Observe(effect, NativeEffectCriterionState.Unsatisfied), Observe(duplicate, NativeEffectCriterionState.Unsatisfied)],
            ApplicableSpeed: name == "hamstring" ? 25 : null);
        var live = NativeEquipmentTimedUse.Plan(use, authority, f.Catalog);
        Assert.Equal("resolved", live.Status);
        Assert.Equal(name == "hamstring" ? 12.5m : (decimal?)null, live.Speed);
        Assert.Equal(name == "reeling-blow", live.ReactionsPrevented);
        Assert.Empty(live.ConsumedOccurrenceIds!);
        var expired = NativeEquipmentTimedUse.Plan(use with { Effects = [
            Observe(effect, NativeEffectCriterionState.Satisfied), Observe(duplicate, NativeEffectCriterionState.Satisfied)] }, authority);
        Assert.Equal("resolved", expired.Status);
        Assert.Equal(name == "hamstring" ? 25m : (decimal?)null, expired.Speed);
        Assert.False(expired.ReactionsPrevented);
        Assert.Equal(2, expired.ExpiredOccurrenceIds!.Count);
        VerifyCompletedTechnique(f.Catalog, engine, actor, paid, result.Events!, attack: hit,
            projectile: evidence?.Settlement, timed: result);
    }

    [Fact]
    public void TimedRidersKeepExactRecipientScopeAndNonadditiveSlow()
    {
        var authority = new TimedAuthority();
        NativeEquipmentTimedObservation Effect(string id, string trait, NativeEquipmentMasteryEffect effect,
            string wielder, string recipient, string? target = null, int? magnitude = null)
        {
            var deadline = new NativeEffectBoundary(wielder, "next", trait == "vex"
                ? NativeEffectBoundaryPhase.End : NativeEffectBoundaryPhase.Start);
            var use = new NativeEquipmentMasteryUse(Guid.NewGuid(), wielder, "turn", "trait.equipment." + trait,
                "apply-" + id, "sword", 3, "original-" + id, true, true);
            var timing = new NativeEffectTimingOccurrence(id, "encounter", use.TraitId, use.EventId, recipient,
                use.EventId, 0, [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]);
            return new(new(use, effect, recipient, target, magnitude, timing),
                new("encounter", "use", 6, [new("mastery-deadline", NativeEffectCriterionState.Unsatisfied,
                    "before", deadline)]));
        }
        var slow = Effect("slow-one", "slow", NativeEquipmentMasteryEffect.SpeedReduction, "a", "target", magnitude: 10);
        var slowTwo = Effect("slow-two", "slow", NativeEquipmentMasteryEffect.SpeedReduction, "b", "target", magnitude: 10);
        var sap = Effect("sap", "sap", NativeEquipmentMasteryEffect.NextAttackDisadvantage, "a", "target");
        var vex = Effect("vex", "vex", NativeEquipmentMasteryEffect.NextAttackAgainstTargetAdvantage, "target", "target", "a");
        var concuss = Effect("concuss", "concussive-blow", NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage, "a", "target");
        var effects = new[] { slow, slowTwo, sap, vex, concuss };
        var r = new NativeEquipmentTimedUseRequest("encounter", "use", "target", NativeEquipmentTimedUseKind.Speed,
            effects, ApplicableSpeed: 25);
        var result = NativeEquipmentTimedUse.Plan(r, authority, CanonicalEquipmentCatalog());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(15m, result.Speed);
        Assert.Empty(result.ConsumedOccurrenceIds!);
        Assert.Equal(0m, NativeEquipmentTimedUse.Plan(r with { ApplicableSpeed = 5 }, authority,
            CanonicalEquipmentCatalog()).Speed);
        var attack = r with { Kind = NativeEquipmentTimedUseKind.Attack, ApplicableSpeed = null, AttackTargetId = "a" };
        result = NativeEquipmentTimedUse.Plan(attack, authority, CanonicalEquipmentCatalog());
        Assert.True(result.Advantage);
        Assert.True(result.Disadvantage);
        Assert.Equal(new[] { "sap", "vex" }, result.ConsumedOccurrenceIds);
        result = NativeEquipmentTimedUse.Plan(attack with { AttackTargetId = "b" }, authority, CanonicalEquipmentCatalog());
        Assert.False(result.Advantage);
        Assert.True(result.Disadvantage);
        Assert.Equal("sap", Assert.Single(result.ConsumedOccurrenceIds!));
        var check = r with { Kind = NativeEquipmentTimedUseKind.AbilityCheck, ApplicableSpeed = null, Ability = "strength" };
        result = NativeEquipmentTimedUse.Plan(check, authority, CanonicalEquipmentCatalog());
        Assert.True(result.Disadvantage);
        Assert.Equal("concuss", Assert.Single(result.ConsumedOccurrenceIds!));
        result = NativeEquipmentTimedUse.Plan(check with { Kind = NativeEquipmentTimedUseKind.SavingThrow }, authority, CanonicalEquipmentCatalog());
        Assert.False(result.Disadvantage);
        Assert.Empty(result.ConsumedOccurrenceIds!);
        Assert.Equal("unauthorized", NativeEquipmentTimedUse.Plan(attack, new TimedAuthority(false)).Status);
        Assert.Equal("mastery-effect-unresolved", NativeEquipmentTimedUse.Plan(attack, authority).Status);
        var catalog = CanonicalEquipmentCatalog();
        Assert.True(NativeTraitRollMode.TryRead(catalog, "trait.equipment.vex", out var targetComponent));
        Assert.True(targetComponent!.Matches(NativeTraitRollWindow.Attack, null, "other", "any-source", "other", null));
        Assert.False(targetComponent.Matches(NativeTraitRollWindow.Attack, null, "different", "any-source", "other", null));
        Assert.True(NativeTraitRollMode.TryRead(catalog, "trait.equipment.focused-strike", out var sourceComponent));
        Assert.True(sourceComponent!.Matches(NativeTraitRollWindow.Attack, null, "other", "fixture-source", null, "fixture-source"));
        Assert.False(sourceComponent.Matches(NativeTraitRollWindow.Attack, null, "other", "different", null, "fixture-source"));
        Assert.False(sourceComponent.Matches(NativeTraitRollWindow.SavingThrow, "strength", null, "fixture-source", null, "fixture-source"));
        Assert.False(NativeTraitRollMode.TryRead(catalog, "trait.equipment.cleave", out _));
    }

    [Fact]
    public void CanonicalTechniquePatternsPreservePaymentAndConstituentContracts()
    {
        var catalog = CanonicalEquipmentCatalog();
        Assert.True(NativeTraitTechniquePatterns.TryRead(catalog, "trait.equipment.battery-strike", out var battery));
        Assert.Equal("replace-attack", battery!.Activity);
        Assert.True(battery.BonusAction);
        Assert.True(battery.MatchesTargets(["a", "a"]));
        Assert.False(battery.MatchesTargets(["a", "b"]));
        Assert.False(battery.MatchesTargets(["a"]));
        Assert.True(NativeTraitTechniquePatterns.TryRead(catalog, "trait.equipment.shockwave", out var shockwave));
        Assert.Equal("action", shockwave!.Activity);
        Assert.Equal(NativeEquipmentTechniqueStepKind.DisplacementContest, shockwave.StepKind);
        Assert.True(shockwave.MatchesTargets(["a", "b", "c"]));
        Assert.False(shockwave.MatchesTargets(["a", "a"]));
        Assert.True(NativeTraitTechniquePatterns.TryRead(catalog, "trait.equipment.concentrated-shot", out var concentrated));
        Assert.Equal(2, concentrated!.VerifiedOrdinaryOpportunities);
        Assert.Equal(1, concentrated.MaximumSteps);
        var payment = new NativeEquipmentOrdinaryAttackCommitment("sequence", ["one", "two"], true);
        var candidate = new NativeEquipmentTechniqueCandidate("staged",
            RequiredActivity: concentrated.Activity,
            Steps: [new("a", NativeEquipmentTechniqueStepKind.Attack, "profile")],
            OrdinaryAttackCommitment: payment);
        Assert.True(concentrated.MatchesDeclaration(candidate));
        Assert.False(concentrated.MatchesDeclaration(candidate with { OrdinaryAttackCommitment = null }));
        Assert.False(concentrated.MatchesDeclaration(candidate with { RequiresBonusAction = true }));
        Assert.False(concentrated.MatchesDeclaration(candidate with { Steps = [new("a", NativeEquipmentTechniqueStepKind.TripContest, "profile")] }));
        Assert.False(NativeTraitTechniquePatterns.TryRead(catalog, "trait.equipment.sap", out _));
    }

    [Fact]
    public void CanonicalSpatialComponentsPreserveReviewedMechanics()
    {
        var catalog = CanonicalEquipmentCatalog();
        Assert.Equal(5, NativeTraitSpatialEffects.ReachExtension(catalog));
        Assert.True(NativeTraitSpatialEffects.WithinExtendedReach(catalog, 10, 15));
        Assert.False(NativeTraitSpatialEffects.WithinExtendedReach(catalog, 10, 16));
        Assert.Equal(5, NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.push", "push"));
        Assert.Equal(5, NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.pull", "pull"));
        Assert.Equal(10, NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.shockwave", "push"));
        Assert.Equal(5, NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.battery-strike", "push"));
        Assert.Equal(5, NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.shield-slam", "push-and-prone"));
        Assert.Equal(5, NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.redirect-strike", "reposition"));
        Assert.Null(NativeTraitSpatialEffects.Feet(catalog, "trait.equipment.pull", "push"));
        Assert.Null(NativeTraitSpatialEffects.Feet(null, "trait.equipment.push", "push"));
    }

    [Fact]
    public void ExistingMasteryStagesUseAuthoredAttackAndSpatialMagnitudes()
    {
        // Alter only existing typed values in a disposable test catalog. The
        // production definitions and source eligibility remain unchanged.
        using var f = new Fixture(rewriteTraits: json => json
            .Replace("\"maximum\":3", "\"maximum\":4", StringComparison.Ordinal)
            .Replace("\"minimumFace\":19", "\"minimumFace\":18", StringComparison.Ordinal)
            .Replace("\"kind\":\"push\",\"feet\":5", "\"kind\":\"push\",\"feet\":10", StringComparison.Ordinal)
            .Replace("\"kind\":\"reach-extension\",\"feet\":5", "\"kind\":\"reach-extension\",\"feet\":10", StringComparison.Ordinal));
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint),
            0, 3m, true);
        var attack = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var evidence = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "event",
            "attack", "target", NativeEquipmentMasteryPhase.SettledDamagingHit, true, []);
        NativeEquipmentMasteryCandidate Stage(string name, NativeEquipmentMasteryContext context,
            NativeStandardEquipmentAttackRequest? source = null) =>
            engine.StageMastery(trained, item, source ?? attack, "trait.equipment." + name, context);

        Assert.Equal(10, Stage("push", evidence).Magnitude);
        Assert.Equal(10, NativeTraitSpatialEffects.Feet(f.Catalog, "trait.equipment.battery-strike", "push"));
        Assert.Equal(5, NativeTraitSpatialEffects.Feet(f.Catalog, "trait.equipment.pull", "pull"));
        Assert.Equal(4, Stage("weak-spot", evidence with
            { Phase = NativeEquipmentMasteryPhase.HitBeforeMitigation }).Magnitude);
        Assert.Equal(18, Stage("deadeye", evidence with
            { Phase = NativeEquipmentMasteryPhase.BeforeAttackRoll, ExistingCriticalThreshold = 20 }).Magnitude);
        Assert.Equal(10, Stage("long-tether", evidence with
            { Phase = NativeEquipmentMasteryPhase.BeforeAttackEligibility }, attack with { DistanceFeet = 15 }).Magnitude);
        Assert.False(NativeTraitSpatialEffects.WithinExtendedReach(f.Catalog, 5, 16));
        Assert.Equal("mastery-trait-unavailable", engine.StageMastery(engine.Resolve(f.Request()), item, attack,
            "trait.equipment.push", evidence).Status);
    }

    [Fact]
    public void InvalidAuthoredAttackAndSpatialMagnitudesRemainUnresolved()
    {
        using var f = new Fixture(rewriteTraits: json => json
            .Replace("\"maximum\":3", "\"maximum\":-1", StringComparison.Ordinal)
            .Replace("\"minimumFace\":19", "\"minimumFace\":1", StringComparison.Ordinal)
            .Replace("\"kind\":\"push\",\"feet\":5", "\"kind\":\"push\",\"feet\":0", StringComparison.Ordinal)
            .Replace("\"kind\":\"reach-extension\",\"feet\":5", "\"kind\":\"reach-extension\",\"feet\":1.5", StringComparison.Ordinal));
        Assert.Null(NativeTraitAttackEffects.FlatBypassLimit(f.Catalog, "trait.equipment.weak-spot"));
        Assert.Null(NativeTraitAttackEffects.CriticalThreshold(f.Catalog, "trait.equipment.deadeye", 20));
        Assert.Null(NativeTraitSpatialEffects.Feet(f.Catalog, "trait.equipment.push", "push"));
        Assert.Null(NativeTraitSpatialEffects.Feet(f.Catalog, "trait.equipment.battery-strike", "push"));
        Assert.Null(NativeTraitSpatialEffects.ReachExtension(f.Catalog));
        Assert.Null(NativeTraitSpatialEffects.Feet(f.Catalog, "trait.equipment.pull", "push"));
    }

    [Fact]
    public void CanonicalActivityAndDefenseComponentsPreserveReviewedMechanics()
    {
        var catalog = CanonicalEquipmentCatalog();
        Assert.Equal(NativeEquipmentTimedUseKind.Reaction,
            NativeTraitActivityDefenseEffects.Restriction(catalog, "trait.equipment.reeling-blow"));
        Assert.Equal(NativeEquipmentTimedUseKind.VoluntaryMovement,
            NativeTraitActivityDefenseEffects.Restriction(catalog, "trait.equipment.pike-wall"));
        Assert.Null(NativeTraitActivityDefenseEffects.Restriction(catalog, "trait.equipment.slow"));
        Assert.Equal(2, NativeTraitActivityDefenseEffects.ArmorClass(catalog, "trait.equipment.parry"));
        Assert.Equal(4, NativeTraitActivityDefenseEffects.ArmorClass(catalog, "trait.equipment.quick-parry"));
        Assert.Equal(1, NativeTraitActivityDefenseEffects.ArmorClass(catalog, "trait.equipment.shield-wall"));
        Assert.Equal(1, NativeTraitActivityDefenseEffects.ArmorClass(catalog, "trait.equipment.nimble-duelist"));
        Assert.Equal(2, NativeTraitActivityDefenseEffects.ArmorClass(catalog, "trait.equipment.fortified-position"));
        Assert.Equal(6, NativeTraitActivityDefenseEffects.BlockDieSides(catalog, false));
        Assert.Equal(10, NativeTraitActivityDefenseEffects.BlockDieSides(catalog, true));
        Assert.Equal(9, NativeTraitActivityDefenseEffects.BlockReduction(3, 10, 6));
        Assert.Null(NativeTraitActivityDefenseEffects.BlockReduction(3, 6, 7));
        Assert.Null(NativeTraitActivityDefenseEffects.BlockReduction(int.MaxValue, 10, 1));
    }

    [Fact]
    public void CanonicalAttackEffectComponentsPreserveReviewedMechanics()
    {
        var catalog = CanonicalEquipmentCatalog();
        Assert.Equal(19, NativeTraitAttackEffects.CriticalThreshold(catalog, "trait.equipment.deadeye", 20));
        Assert.Equal(18, NativeTraitAttackEffects.CriticalThreshold(catalog, "trait.equipment.deadeye", 18));
        Assert.Null(NativeTraitAttackEffects.CriticalThreshold(catalog, "trait.equipment.deadeye", 1));
        Assert.Null(NativeTraitAttackEffects.CriticalThreshold(catalog, "trait.equipment.graze", 20));
        Assert.Equal(3, NativeTraitAttackEffects.FlatBypassLimit(catalog, "trait.equipment.weak-spot"));
        Assert.True(NativeTraitAttackEffects.TryAllocateFlatBypass([2, 3], [2, 1], out var remaining));
        Assert.Equal(new[] { 0, 2 }, remaining);
        Assert.False(NativeTraitAttackEffects.TryAllocateFlatBypass([2, 3], [3, 0], out _));
        Assert.Equal(4, NativeTraitAttackEffects.OrdinaryMissDamage(catalog, "trait.equipment.graze", 4));
        Assert.Null(NativeTraitAttackEffects.OrdinaryMissDamage(catalog, "trait.equipment.graze", 0));
        Assert.Equal(6, NativeTraitAttackEffects.SupplementalDieSides(catalog, "trait.equipment.vicious-strike", 6));
        Assert.Equal(15, NativeTraitAttackEffects.AddSupplementalDie(10, 6, 5));
        Assert.Null(NativeTraitAttackEffects.AddSupplementalDie(10, 6, 7));
        Assert.Null(NativeTraitAttackEffects.AddSupplementalDie(int.MaxValue, 6, 1));
    }

    [Fact]
    public void GrazeReceivesOnlyOrdinaryMissDamageWithoutHitOrAdditionalPayment()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("attack", actor.Revision, "encounter", "actor",
            "turn", "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), pay).State!;
        const string trait = "trait.equipment.graze";
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 2, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var h = new NativeHealthState("owner", 5, 30, 20, new("temporary", 1), false, false, []);
        var m = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", trait, "target", h.OwnerId, h.Revision,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Other, 3,
            ApplicableDamageReduction: [1]);
        var e = new NativeCombatEventState("encounter", 4, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed, ResolutionEvidenceId: "miss")]);
        e = NativeCombatEventResolution.Plan(e, new("open-rider", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "rider", new("rider", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "rider-evidence", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.After, "miss")), pay).State!;
        var ctx = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "rider", "attack", "target",
            NativeEquipmentMasteryPhase.SettledOrdinaryMiss, true, [], GoverningAbilityModifier: 3);
        var request = new NativeEquipmentGrazeRequest(ctx, source, actor.Revision, attack,
            new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "rider",
                EvidenceId: "grazed", Outcome: NativeCombatEventOutcome.Completed),
            new(damage, m.ScopeId, m.Revision, []), "slashing");
        NativeEquipmentGrazePlan Plan(NativeEquipmentGrazeRequest r) =>
            engine.PlanGraze(actor, e, trained, item, h, m, r, authority);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal("attack", result.Use!.OriginatingAttackId);
        Assert.True(result.Use.OptionalAttackRider);
        Assert.Null(result.Damage!.Damage!.Attack);
        Assert.Equal(2, result.Damage.Damage.Mitigation!.FinalDamage);
        Assert.Equal(19, result.Damage.Health!.CurrentHitPoints);
        Assert.Null(result.Damage.Health.TemporaryHitPoints);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(20, h.CurrentHitPoints);
        Assert.Equal("invalid-input", Plan(request with { MissedAttack = attack with { FirstDie = 15 } }).Status);
        Assert.Equal("critical-resolution-required", Plan(request with { MissedAttack = attack with { FirstDie = 1 } }).Status);
        Assert.Equal("invalid-input", Plan(request with { DamageType = "piercing" }).Status);
        Assert.Equal("invalid-input", Plan(request with
            { Damage = request.Damage with { Damage = damage with { IncomingDamage = 4 } } }).Status);
        Assert.Equal("invalid-input", Plan(request with
            { Context = ctx with { GoverningAbilityModifier = 2 } }).Status);
        Assert.Equal("mastery-operation-replayed", Plan(request with
            { Context = ctx with { CommittedUses = [result.Use] } }).Status);
        Assert.Equal("mastery-rider-suppressed", Plan(request with
            { Context = ctx with { ConstituentAttack = true } }).Status);
        var rejected = engine.PlanGraze(actor, e, trained, item, h, m, request, new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", rejected.Status);
        Assert.Null(rejected.Damage);
        Assert.Null(rejected.Events);
        Assert.Null(rejected.Use);
    }

    [Theory]
    [InlineData(50, 3)]
    [InlineData(100, 0)]
    public void WeakSpotIgnoresOnlyEligibleFlatReductionWithoutChangingPercentOrHitDamage(int percent, int final)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("attack", actor.Revision, "encounter", "actor",
            "turn", "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), pay).State!;
        const string trait = "trait.equipment.weak-spot";
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 10, percent, [2, 3],
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var e = new NativeCombatEventState("encounter", 4, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        e = NativeCombatEventResolution.Plan(e, new("open-rider", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "rider", new("rider", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "rider-evidence", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.During, "hit")), pay).State!;
        var ctx = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "rider", "attack", "target",
            NativeEquipmentMasteryPhase.HitBeforeMitigation, true, []);
        var request = new NativeEquipmentWeakSpotRequest(ctx, source, actor.Revision,
            new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "rider",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            new(damage, m.ScopeId, m.Revision, []), [2, 1]);
        NativeEquipmentWeakSpotPlan Plan(NativeEquipmentWeakSpotRequest r) =>
            engine.PlanWeakSpot(actor, e, trained, item, h, m, r, authority);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3, result.BypassedReduction);
        Assert.True(result.Use!.OptionalAttackRider);
        Assert.True(result.Damage!.Damage!.Attack!.Attack!.Hit);
        Assert.Equal(final, result.Damage.Damage.Mitigation!.FinalDamage);
        Assert.Equal(20 - final, result.Damage.Health!.CurrentHitPoints);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(NativeCombatEventPhase.During, result.Events.Stack[^2].Phase);
        Assert.Equal(new[] { 2, 3 }, damage.ApplicableDamageReduction);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(20, h.CurrentHitPoints);
        Assert.Equal("invalid-input", Plan(request with { FlatBypass = [2, 2] }).Status);
        Assert.Equal("invalid-input", Plan(request with { FlatBypass = [3, 0] }).Status);
        Assert.Equal("invalid-input", Plan(request with { FlatBypass = [3] }).Status);
        Assert.Equal("invalid-input", Plan(request with { Damage = request.Damage with
            { Damage = damage with { Attack = attack with { FirstDie = 2 } } } }).Status);
        Assert.Equal("mastery-operation-replayed", Plan(request with
            { Context = ctx with { CommittedUses = [result.Use] } }).Status);
        Assert.Equal("mastery-rider-suppressed", Plan(request with
            { Context = ctx with { ConstituentAttack = true } }).Status);
        var rejected = engine.PlanWeakSpot(actor, e, trained, item, h, m, request, new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", rejected.Status);
        Assert.Null(rejected.Damage);
        Assert.Null(rejected.Use);
        Assert.Null(rejected.Events);
    }

    private sealed class PrecisionAuthority(bool allow = true) : INativeEquipmentPrecisionAuthority
    {
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeEquipmentPrecisionCommitmentRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i,
            NativeEquipmentPrecisionApplicationRequest r) => allow;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void PrecisionDeclarationsBindExactAttackBeforeRollWithoutChangingPersistentReachOrBetterThreshold(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 10);
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new TechniqueCommitmentAuthority()).State!;
        var authority = new PrecisionAuthority();
        NativeCombatEventState Advance(NativeCombatEventState e, NativeCombatEventCommand c)
        {
            var result = NativeCombatEventResolution.Plan(e, c, authority);
            Assert.Equal("resolved", result.Status);
            return result.State!;
        }
        NativeCombatEventState Open(NativeCombatEventState e, string id, string trait) =>
            Advance(e, new("open-" + id, e.Revision, "encounter", NativeCombatEventOperation.Open, id,
                new(id, "actor", trait, NativeCombatEventKind.TriggeredEffect, "source-evidence",
                    NativeCombatTriggerKind.Event, e.Stack[^1].Opening.ActivityId, NativeCombatEventPhase.Before,
                    e.Stack[^1].Opening.EvidenceId)));
        NativeCombatEventState Resume(NativeCombatEventState e, string id)
        {
            e = Advance(e, new("close-" + id, e.Revision, "encounter", NativeCombatEventOperation.Close, id,
                EvidenceId: "closed"));
            return Advance(e, new("resume-" + id, e.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                e.Stack[^1].Opening.ActivityId, EvidenceId: "current", Reevaluation: NativeCombatReevaluation.Continue));
        }
        NativeCombatEventState Root(string id) => new("encounter", 1,
            [new(new(id, "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        NativeCombatEventCommand Complete(NativeCombatEventState e, string id) => new("complete-" + id,
            e.Revision, "encounter", NativeCombatEventOperation.Resolve, id, EvidenceId: "declared",
            Outcome: NativeCombatEventOutcome.Completed);
        const string tether = "trait.equipment.long-tether", deadeye = "trait.equipment.deadeye";
        var e = Open(Root("attack"), "tether", tether);
        var context = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "tether", "attack", "target",
            NativeEquipmentMasteryPhase.BeforeAttackEligibility, true, []);
        var declaration = new NativeEquipmentPrecisionCommitmentRequest(tether, context, source, actor.Revision,
            Complete(e, "tether"), []);
        var first = engine.PlanPrecisionCommitment(actor, e, trained, item, declaration, authority);
        Assert.Equal("resolved", first.Status);
        Assert.Equal(5, first.Grant!.Magnitude);
        e = Resume(first.Events!, "tether");
        var stale = engine.ApplyPrecision(actor, e, trained, item,
            new("attack", "target", true, source, actor.Revision, e.Revision - 1, [], []), authority);
        Assert.Equal("stale-revision", stale.Status);
        e = Open(e, "deadeye", deadeye);
        var criticalContext = context with { EventId = "deadeye", OperationId = Guid.NewGuid(),
            Phase = NativeEquipmentMasteryPhase.BeforeAttackRoll, ExistingCriticalThreshold = 20,
            CommittedUses = [first.Grant.Use] };
        var secondRequest = new NativeEquipmentPrecisionCommitmentRequest(deadeye, criticalContext, source,
            actor.Revision, Complete(e, "deadeye"), [first.Grant]);
        var second = engine.PlanPrecisionCommitment(actor, e, trained, item, secondRequest, authority);
        Assert.Equal("resolved", second.Status);
        Assert.Equal(19, second.Grant!.Magnitude);
        var denied = engine.PlanPrecisionCommitment(actor, e, trained, item, secondRequest, new PrecisionAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grant);
        Assert.Null(denied.Events);
        e = Resume(second.Events!, "deadeye");
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 19, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var request = new NativeEquipmentPrecisionApplicationRequest("attack", "target", false, source, actor.Revision,
            e.Revision, [first.Grant.Use, second.Grant.Use], [first.Grant, second.Grant], attack);
        NativeEquipmentPrecisionApplicationPlan Apply(NativeEquipmentPrecisionApplicationRequest r) =>
            engine.ApplyPrecision(actor, e, trained, item, r, authority);
        var result = Apply(request);
        Assert.Equal("critical-resolution-required", result.Status);
        Assert.True(result.Attack!.Attack!.Hit);
        Assert.Equal(19, result.AttackRequest!.CriticalThreatMinimum);
        Assert.Equal(10m, result.EffectiveReach);
        Assert.Equal(5m, result.BaseProfile!.ReachFeet);
        Assert.Equal(20, attack.CriticalThreatMinimum);
        Assert.Equal("out-of-range", engine.ResolveVerifiedItemAttackProfile(trained, item, source).Status);
        result = Apply(request with { Attack = attack with { CriticalThreatMinimum = 18, FirstDie = 18 } });
        Assert.Equal(18, result.AttackRequest!.CriticalThreatMinimum);
        result = Apply(request with { Attack = attack with { DefenderContributions =
            new Dictionary<string, int> { ["armor"] = 30 } } });
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Attack!.Attack!.Hit);
        Assert.Equal("out-of-range", Apply(request with { Source = source with { DistanceFeet = 11 } }).Status);
        Assert.Equal("invalid-input", Apply(request with { Grants = [second.Grant] }).Status);
        Assert.Equal("invalid-input", Apply(request with { TargetId = "other",
            Attack = attack with { DefenderId = "other" } }).Status);
        Assert.Equal("invalid-input", engine.ApplyPrecision(actor, e, trained, item with { Revision = 4 },
            request, authority).Status);
        Assert.Equal("invalid-timing", engine.ApplyPrecision(actor, e with { Stack = [e.Stack[0] with
            { Phase = NativeCombatEventPhase.During, ProvisionalEvidenceId = "rolled" }] },
            trained, item, request, authority).Status);
        var later = Open(Root("next-attack"), "again", deadeye);
        Assert.Equal("mastery-refresh-use-exhausted", engine.PlanPrecisionCommitment(actor, later, trained, item,
            new(deadeye, criticalContext with { EventId = "again", OriginatingAttackId = "next-attack",
                OperationId = Guid.NewGuid(), CommittedUses = [first.Grant.Use, second.Grant.Use] },
                source with { DistanceFeet = 5 }, actor.Revision, Complete(later, "again"), []), authority).Status);

        // The original declaration grants now travel through the real paid
        // ordinary melee source, actual timed roll and terminal outcome.
        var execute = new TechniqueAttackAuthority();
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), execute).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var occupation = new NativeGrappleEquipmentUse("encounter", "attack", "actor", holds.Revision, ["sword"], ["hand"]);
        var precision = new NativeEquipmentPrecisionEvidence(request.CommittedUses, request.Grants);
        var commitment = new NativeMeleeCommitmentRequest("target", source,
            new("attack", actor.Revision, "encounter", "actor", "turn", "weapon", NativeCombatActivityKind.IndividualAttack,
                NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("pay", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack", EvidenceId: "paid"),
            occupation, precision);
        Assert.Equal("out-of-range", engine.PlanMeleeCommitment(actor, e, trained, item, holds,
            commitment with { Precision = null }, execute).Status);
        var paid = engine.PlanMeleeCommitment(actor, e, trained, item, holds, commitment, execute);
        Assert.Equal("resolved", paid.Status);
        Assert.Equal(precision, paid.Receipt!.Precision);
        actor = paid.Activity!;
        e = paid.Events!;
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        var roll = new NativeCombatTimedRollRequest("effects", 3, "roll",
            new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target", HoldingId: "sword"),
            new("roll-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack", EvidenceId: "roll"),
            actor.Revision, Attack: attack with { FirstDie = 15 });
        var execution = new NativePrecisionMeleeRollRequest(paid.Receipt, mapping, target.Revision, source, occupation, roll);
        NativePrecisionMeleeRollPlan Roll(NativePrecisionMeleeRollRequest r) =>
            engine.PlanPrecisionMeleeRoll(actor, target, e, trained, item, holds, 4, 3, r, execute);
        var critical = Roll(execution with { Roll = roll with { Attack = attack } });
        Assert.Equal("ready-for-owner-commit", critical.Status);
        Assert.Equal("critical-resolution-required", critical.Roll!.Attack!.Status);
        Assert.Equal(19, critical.Roll.CommittedAttack!.CriticalThreatMinimum);
        var actual = Roll(execution);
        Assert.Equal("ready-for-owner-commit", actual.Status);
        Assert.Equal(19, actual.Roll!.CommittedAttack!.CriticalThreatMinimum);
        Assert.Equal("resolved", actual.Roll.Attack!.Status);
        Assert.Equal("duplicate-event", Roll(execution with { Roll = roll with {
            Checkpoint = roll.Checkpoint with { CommandId = "tether" } } }).Status);
        execute.ReceivePrecision = false;
        Assert.Equal("owner-transaction-unavailable", Roll(execution).Status);
        execute.ReceivePrecision = true;
        e = actual.Roll.Events!;
        Assert.Equal("invalid-timing", Roll(execution with { Roll = roll with {
            Checkpoint = roll.Checkpoint with { ExpectedRevision = e.Revision } } }).Status);
        var hit = actual.Roll.CommittedAttack;
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target", health.OwnerId,
            health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 5,
            Attack: hit, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var terminal = new NativeMeleeOutcomeRequest(paid.Receipt, actor.Revision, source, occupation, hit,
            new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "damage-settled", Outcome: NativeCombatEventOutcome.Completed), new(damage, magic.ScopeId, magic.Revision, []), "roll");
        Assert.Equal("unauthorized", engine.PlanMeleeOutcome(actor, e, trained, item, holds, health, magic, terminal, execute).Status);
        execute.PrecisionHistory = actual;
        Assert.Equal("invalid-timing", engine.PlanMeleeOutcome(actor, e, trained, item, holds, health, magic,
            terminal with { HistoricalPrecisionRollReceiptId = "paid" }, execute).Status);
        Assert.Equal("invalid-input", engine.PlanMeleeOutcome(actor, e, trained, item, holds, health, magic,
            terminal with { Attack = hit with { CriticalThreatMinimum = 20 } }, execute).Status);
        var resolved = engine.PlanMeleeOutcome(actor, e, trained, item, holds, health, magic, terminal, execute);
        Assert.Equal("resolved", resolved.Status);
        Assert.Equal(15, resolved.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(paid.Receipt.CommandId, resolved.ConsumedCommitmentId);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void LongTetherManeuverUsesExactSelectedProcedureWithoutFabricatingAttackIdentity(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 10);
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var authority = new TechniqueAttackAuthority();
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        const string trait = "trait.equipment.long-tether";
        var parent = new NativeCombatEventFrame(new("maneuver", "actor", "trip", NativeCombatEventKind.Activity,
            "opening"), NativeCombatEventPhase.Before);
        var e = new NativeCombatEventState("encounter", 2, [parent, new(new("tether", "actor", trait,
            NativeCombatEventKind.TriggeredEffect, "declared", NativeCombatTriggerKind.Event,
            "maneuver", NativeCombatEventPhase.Before, "opening"), NativeCombatEventPhase.Before)]);
        var context = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "tether", null, "target",
            NativeEquipmentMasteryPhase.BeforeManeuverEligibility, true, []);
        var result = engine.PlanPrecisionCommitment(actor, e, trained, item, new(trait, context, source, actor.Revision,
            new("complete", 2, "encounter", NativeCombatEventOperation.Resolve, "tether",
                EvidenceId: "verified", Outcome: NativeCombatEventOutcome.Completed), []), authority);
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.Grant!.Use.OriginatingAttackId);
        var closed = NativeCombatEventResolution.Plan(result.Events!, new("close", result.Events!.Revision,
            "encounter", NativeCombatEventOperation.Close, "tether", EvidenceId: "closed"), authority).State!;
        var current = NativeCombatEventResolution.Plan(closed, new("resume", closed.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "maneuver", EvidenceId: "current",
            Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
        var application = new NativeEquipmentPrecisionApplicationRequest("maneuver", "target", true, source,
            actor.Revision, current.Revision, [result.Grant.Use], [result.Grant]);
        var eligible = engine.ApplyPrecision(actor, current, trained, item, application, authority);
        Assert.Equal("resolved", eligible.Status);
        Assert.Equal(10m, eligible.EffectiveReach);
        Assert.Null(eligible.Attack);
        Assert.Equal("out-of-range", engine.ApplyPrecision(actor, current, trained, item,
            application with { Grants = [] }, authority).Status);
        Assert.Equal("invalid-input", engine.ApplyPrecision(actor, current, trained, item,
            application with { TargetId = "other" }, authority).Status);
        Assert.Equal("invalid-input", engine.ApplyPrecision(actor, current, trained, item,
            application with { Grants = [result.Grant with { TechniqueParentId = "other-technique" }] }, authority).Status);
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, "target-health", 0));
        var evidence = new NativeManeuverPrecisionSource(trained, item, source,
            new(application.CommittedUses, application.Grants),
            new("encounter", "maneuver", "actor", holds.Revision, ["sword"], ["hand"]));
        foreach (bool hit in new[] { true, false })
        {
            var attack = new NativeVerifiedCombatAttackRequest("encounter", "maneuver", "actor", "target", "trip",
                f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                    3, 0, NativeCombatWeaponQualification.Proficient), hit ? 15 : 2, null, NativeDefenseProfile.Touch,
                new Dictionary<string, int>());
            var roll = new NativeCombatTimedRollRequest("a-effects", 3, "contact",
                new("encounter", "contact", "actor", NativeEquipmentTimedUseKind.Attack, [],
                    AttackTargetId: "target", HoldingId: "sword"),
                new("contact-checkpoint", current.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "maneuver", EvidenceId: "contact"), actor.Revision, Attack: attack);
            var request = new NativeManeuverPrecisionContactRequest(mapping, target.Revision, "sequence", evidence, roll);
            NativeManeuverPrecisionContactPlan Contact(NativeManeuverPrecisionContactRequest r) =>
                engine.PlanManeuverPrecisionContact(actor, target, current, holds, 4, 3, r, authority);
            Assert.Equal("out-of-range", Contact(request with { Source = evidence with {
                Source = source with { DistanceFeet = 11 } } }).Status);
            authority.ReceivePrecision = false;
            Assert.Equal("owner-transaction-unavailable", Contact(request).Status);
            authority.ReceivePrecision = true;
            var contact = Contact(request);
            Assert.Equal("ready-for-owner-commit", contact.Status);
            Assert.Equal(hit, contact.Contact!.Attack!.Attack!.Hit);
            Assert.Equal(1, actor.AttackSequences[0].Remaining);
            var events = contact.Contact.Events!;
            NativeCombatTimedContestPlan? opposed = null;
            NativePhysicalContestRequest? contest = null;
            if (hit)
            {
                contest = new("encounter", "contest", "trip", NativePhysicalContestKind.Trip,
                    new("actor", "size.medium", 18, 3, 0, 0), new("target", "size.medium", 8, 0, 0, 0));
                var aScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "a-effects", 3, []);
                var bScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "b-effects", 4, []);
                opposed = NativeCombatTimedContest.Plan(f.Catalog, actor, target, events, 3, 4,
                    new(contest, aScope, bScope, new("actor", "strength", 18, null, []),
                        new("target", "strength", 8, null, []), actor.Revision, target.Revision, "contest-roll",
                        new("contest-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                            "maneuver", EvidenceId: "contest-roll")), authority);
                Assert.Equal("ready-for-owner-commit", opposed.Status);
                events = opposed.Events!;
            }
            authority.ManeuverHistory = new(contact.Contact, opposed, PrecisionContact: contact);
            var maneuver = new NativePhysicalManeuverRequest("encounter", "maneuver", "actor", "target", "trip",
                actor.Revision, NativePhysicalManeuverKind.Trip, "size.medium", "size.medium", "sequence",
                Contact: new("contact", hit), Contest: contest,
                TripAttackReplacementGrantId: "fixture-explicit-trip-grant");
            var terminal = new NativePhysicalManeuverExecutionRequest(mapping, new(maneuver,
                new("finish", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "maneuver",
                    EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
                conditions.Revision, holds.Revision, ConditionEventId: hit ? "prone" : null),
                hit ? "contest-roll" : "contact", evidence);
            NativePhysicalManeuverExecutionPlan Finish(NativePhysicalManeuverExecutionRequest r) =>
                NativePhysicalManeuverExecution.Plan(f.Catalog, actor, target, holds, conditions, events, [actor, target], 4, r, authority);
            Assert.Equal("invalid-input", Finish(terminal with { Precision = null }).Status);
            Assert.Equal("out-of-range", Finish(terminal with { Precision = evidence with {
                Source = source with { DistanceFeet = 11 } } }).Status);
            var final = Finish(terminal);
            Assert.Equal("ready-for-owner-commit", final.Status);
            Assert.Equal(hit, final.Settlement!.Maneuver!.Succeeded);
            Assert.Equal(0, final.Settlement.Maneuver.ActivityState!.AttackSequences[0].Remaining);
            Assert.DoesNotContain("tether", final.Envelope!.NewReceiptIds);
            Assert.DoesNotContain("contact", final.Envelope.NewReceiptIds);
            Assert.Contains(new NativeCombatExecutionRevision("equipment-holding", "sword", 3, 3), final.Envelope.Revisions);
            authority.ReceivePrecision = false;
            Assert.Equal("owner-transaction-unavailable", Finish(terminal).Status);
            authority.ReceivePrecision = true;
        }
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void ViciousStrikeAddsExactlyOneIndependentBaseSizeDieBeforeMitigation(bool escalation, int tier)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("sword", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("attack", actor.Revision, "encounter", "actor",
            "turn", "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), pay).State!;
        const string trait = "trait.equipment.vicious-strike";
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 20, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var h = new NativeHealthState("owner", 5, 50, 40, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        // Base composition is independently verified. Only the Vicious
        // Strike die is computed here; do not assume ordinary critical math.
        int subtotal = tier == 2 ? 18 : 12;
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, subtotal, 50, [1],
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.ResolvedCriticalHit,
            CriticalEvidenceId: "critical");
        var e = new NativeCombatEventState("encounter", 4, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        e = NativeCombatEventResolution.Plan(e, new("open-rider", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "rider", new("rider", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "rider-evidence", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.During, "hit")), pay).State!;
        var context = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "rider", "attack", "target",
            NativeEquipmentMasteryPhase.HitBeforeMitigation, true, [], QualifyingCritical: true);
        var chain = new NativeCriticalChainRequest("encounter", "attack", "actor", NativeCriticalRollScope.Attack,
            escalation, true, 20, true, 20, !escalation ? [] : tier == 2 ? [20, 2] : [2], "target");
        var request = new NativeEquipmentViciousStrikeRequest(context, source, actor.Revision,
            new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "rider",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            new(damage, m.ScopeId, m.Revision, []), chain, "supplemental", 4, "slashing");
        NativeEquipmentViciousStrikePlan Plan(NativeEquipmentViciousStrikeRequest r) =>
            engine.PlanViciousStrike(actor, e, trained, item, h, m, r, authority);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(tier, result.Critical!.Tier);
        Assert.Equal(4, result.SupplementalDamage);
        Assert.False(result.Use!.OptionalAttackRider);
        Assert.Equal((subtotal + 4) / 2 - 1, result.Damage!.Damage!.Mitigation!.FinalDamage);
        Assert.Equal(40 - ((subtotal + 4) / 2 - 1), result.Damage.Health!.CurrentHitPoints);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(40, h.CurrentHitPoints);
        // Flex makes this one-handed versatile profile a d10. Apply
        // the approved integer percentage mitigation to the odd subtotal.
        var rounded = Plan(request with { SupplementalFace = 9 });
        Assert.Equal("resolved", rounded.Status);
        Assert.Equal((subtotal + 9) / 2 - 1, rounded.Damage!.Damage!.Mitigation!.FinalDamage);
        Assert.Equal("invalid-input", Plan(request with { SupplementalFace = 11 }).Status);
        Assert.Equal("invalid-input", Plan(request with { SupplementalDamageType = "piercing" }).Status);
        Assert.Equal("invalid-input", Plan(request with { SupplementalRollId = "damage" }).Status);
        Assert.Equal("invalid-input", Plan(request with { Critical = chain with { InitialNaturalFace = 19 } }).Status);
        Assert.Equal("adjudication-required", Plan(request with { Critical = chain with
            { Enabled = true, EscalationFaces = [20, 20] } }).Status);
        Assert.Equal("roll-required", Plan(request with { Critical = chain with
            { Enabled = true, EscalationFaces = [] } }).Status);
        Assert.Equal("mastery-operation-replayed", Plan(request with
            { Context = context with { CommittedUses = [result.Use] } }).Status);
        var denied = engine.PlanViciousStrike(actor, e, trained, item, h, m, request, new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Use);
        Assert.Null(denied.Damage);
        Assert.Null(denied.Events);
    }

    private sealed class DisarmingStrikeAuthority(bool allow = true) : INativeDisarmingStrikeExecutionAuthority, INativeActiveTraitRollAuthority
    {
        public Func<NativeActiveTraitRollScope, NativeActiveTraitRollEvidence?> ActiveEffects { get; set; } =
            scope => new(scope, []);
        public NativeActiveTraitRollEvidence? LoadActiveTraitRoll(NativeActiveTraitRollScope scope) => ActiveEffects(scope);
        public bool Receive { get; set; } = true;
        public bool ReceiveCondition { get; set; } = true;
        public bool ReceiveDefense { get; set; } = true;
        public NativeDisarmingStrikeDefensePlan? DefenseHistory { get; set; }
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
        public bool AuthorizesDefense(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, long holding, long effects,
            NativeDisarmingStrikeDefenseRequest r) => allow;
        public bool CanReceiveDefenseAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, long holding, long effects,
            NativeDisarmingStrikeDefenseRequest r, NativeDisarmingStrikeDefensePlan candidate) => allow && ReceiveDefense;
        public NativeDisarmingStrikeDefensePlan? LoadDefense(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeDisarmingStrikeExecutionRequest r) => DefenseHistory;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeDisarmingStrikeRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => allow;
        public bool Authorizes(NativeGrappleState s, NativeGrappleEquipmentUse r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState s, NativeConditionOccurrenceSnapshot conditions,
            NativeCombatActivityState a, NativeGrappleEquipmentLossRequest r) => allow;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand r) => false;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allow && ReceiveCondition;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeEquipmentQualificationProjection p,
            NativeVerifiedEquipmentItem i, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            long mapping, long holding, NativeDisarmingStrikeExecutionRequest r, NativeDisarmingStrikeExecutionPlan candidate) =>
            allow && Receive;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void DisarmingStrikeReusesCommittedAttackTotalAndDropsExactHeldOccurrenceWithoutAdditionalCost(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("holding", 3,
            new NativeCraftingReference("item.flexible-test",
                f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(
            "equipment.weapon.flexible-test", 0, 10, 1,
            NaturalReachFeet: 5, DistanceFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("attack", actor.Revision, "encounter", "actor",
            "turn", "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), pay).State!;
        const string trait = "trait.equipment.disarming-strike";
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 5,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var settled = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, m,
            new(damage, m.ScopeId, m.Revision, []), new TechniqueAttackAuthority());
        Assert.Equal("resolved", settled.Status);
        var e = new NativeCombatEventState("encounter", 4, [new(
            new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed, ResolutionEvidenceId: "hit")]);
        e = NativeCombatEventResolution.Plan(e, new("open-rider", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "rider", new("rider", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "rider-evidence", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.After, "damage")), pay).State!;
        var ctx = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "rider", "attack", "target",
            NativeEquipmentMasteryPhase.SettledDamagingHit, true, [], EligibleHeldTargetItemId: "held-item");
        var checkpoint = new NativeCombatEventCommand("complete", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "rider", EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed);
        var holding = new NativeDisarmingTargetHolding("held-item", "target", 7, NativeHeldItemGrip.Ordinary);
        var defense = new NativeEquipmentManeuverRoll("defender-roll", 10, null, VerifiedOtherAttackBonus: 0);
        var request = new NativeDisarmingStrikeRequest(ctx, source, actor.Revision, damage, settled,
            checkpoint, holding, defense, NativeDisarmDisposition.Drop, "drop");
        var authority = new DisarmingStrikeAuthority();
        NativeDisarmingStrikePlan Plan(NativeDisarmingStrikeRequest r) =>
            engine.PlanDisarmingStrike(actor, e, trained, item, r, authority);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(settled.Damage!.Attack!.Attack!.AttackTotal, result.Contest!.AttackTotal);
        Assert.True(result.Contest.Succeeded);
        Assert.Equal(10, result.Contest.DefenseTotal);
        Assert.True(result.Use!.OptionalAttackRider);
        Assert.Equal("held-item", result.Possession!.Change.ItemOccurrenceId);
        Assert.Equal("target", result.Possession.Change.PreviousHolderId);
        Assert.Null(result.Possession.Change.NewHolderId);
        Assert.Equal(7L, result.Possession.ExpectedHoldingRevision);
        Assert.Equal("drop", result.Possession.EventId);
        Assert.Null(result.Contest.ActivityState);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Equal(15, settled.Health!.CurrentHitPoints);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        var failed = request with { TargetHolding = holding with { Grip = NativeHeldItemGrip.TwoHanded },
            Defense = defense with { SecondDie = 18 }, Disposition = null, PossessionEventId = null };
        result = Plan(failed);
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Contest!.Succeeded);
        Assert.NotNull(result.Use);
        Assert.Null(result.Possession);
        var tied = Plan(request with { Defense = defense with
            { VerifiedOtherAttackBonus = settled.Damage.Attack.Attack.AttackTotal!.Value - 10 },
            Disposition = null, PossessionEventId = null });
        Assert.Equal("resolved", tied.Status);
        Assert.False(tied.Contest!.Succeeded);
        Assert.Null(tied.Possession);
        Assert.Equal("adjudication-required", Plan(request with { TargetHolding = holding with { Secured = true } }).Status);
        Assert.Equal("ineligible", Plan(request with { TargetHolding = holding with { NaturalOrIntegrated = true } }).Status);
        Assert.Equal("invalid-input", Plan(request with { TargetHolding = holding with { ItemOccurrenceId = "different" } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Disposition = NativeDisarmDisposition.Take }).Status);
        Assert.Equal("invalid-input", Plan(request with { PossessionEventId = "damage" }).Status);
        Assert.Equal("mastery-operation-replayed", Plan(request with { Context = ctx with { CommittedUses = [result.Use] } }).Status);
        Assert.Equal("mastery-rider-suppressed", Plan(request with { Context = ctx with { ConstituentAttack = true } }).Status);

        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                h.OwnerId, settled.Health.Revision));
        var weapon = new NativeGrappleWeaponBinding("held-item", 7, "melee", "trait.equipment.wrap", ["left"]);
        var grapples = new NativeGrappleState("encounter", 4, [
            new("hold", "target", "other", null, Weapon: weapon),
            new("independent", "third", "other", "right")]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 2, [
            new("other", "condition.grappled", "hold"),
            new("other", "condition.grappled", "independent")]);
        var loss = new NativeGrappleEquipmentLossRequest("encounter", "drop", trait, 4, 2,
            new("held-item", 7, "target", ["left"]), new("held-item", 8, null, []), "break", "condition");
        NativeDisarmingStrikeDefenseRequest DefenseRequest(NativeDisarmingStrikeRequest r) =>
            new(r, mapping, target.Revision,
                new(f.Catalog.RulesetId, f.Catalog.Fingerprint, "defender-effects", 3, []), "roll",
                new("roll-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "rider", EvidenceId: "roll"));
        NativeDisarmingStrikeDefensePlan Roll(NativeDisarmingStrikeDefenseRequest r) =>
            engine.PlanDisarmingStrikeDefense(actor, target, e, 4, 7, 3, r, authority);
        var defenseRequest = DefenseRequest(request);
        // A defender-only next-attack effect must be consumed on the actual
        // defending roll; no new attacker roll or effect-owner claim.
        var sap = TimedActivityEffect("defense-sap", "sap", NativeEquipmentMasteryEffect.NextAttackDisadvantage,
            "target", "defender-roll");
        var affected = Roll(defenseRequest with {
            Rider = request with { Defense = defense with { SecondDie = 8 } },
            DefenderScope = defenseRequest.DefenderScope with { Effects = [sap] } });
        Assert.Equal("ready-for-owner-commit", affected.Status);
        Assert.True(affected.Defense!.DisadvantageGranted);
        Assert.Contains("defense-sap", affected.Effects!.ConsumedOccurrenceIds!);
        Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "defender-effects", 3, 4),
            affected.Envelope!.Revisions);
        authority.ActiveEffects = scope => new(scope, [new("trait.equipment.vex",
            new("other-vex", "encounter", "feature.fixture", "source", "target", "activation", 0,
                [new("deadline", NativeEffectCriterionKind.FixedTime, Duration: 12)]),
            new("encounter", scope.Roll.EventId, 6, []), RestrictedTargetId: "actor")]);
        var sharedDefense = Roll(defenseRequest with
            { DefenderScope = defenseRequest.DefenderScope with { Effects = [sap] } });
        Assert.Equal("ready-for-owner-commit", sharedDefense.Status);
        Assert.True(sharedDefense.Defense!.AdvantageGranted);
        Assert.True(sharedDefense.Defense.DisadvantageGranted);
        Assert.Equal(new[] { "defense-sap", "other-vex" }, sharedDefense.Effects!.ConsumedOccurrenceIds);
        authority.ReceiveDefense = false;
        Assert.Null(Roll(defenseRequest with
            { DefenderScope = defenseRequest.DefenderScope with { Effects = [sap] } }).Envelope);
        authority.ReceiveDefense = true;
        authority.ActiveEffects = scope => new(scope, []);
        var history = Roll(defenseRequest);
        Assert.Equal("ready-for-owner-commit", history.Status);
        Assert.Equal(new[] { "defender-roll", "roll", "roll-checkpoint" }, history.Envelope!.NewReceiptIds);
        Assert.DoesNotContain(history.Envelope.Revisions, x => x.Domain == "timed-effects" && x.OwnerId != "defender-effects");
        authority.ReceiveDefense = false;
        Assert.Equal("owner-transaction-unavailable", Roll(defenseRequest).Status);
        authority.ReceiveDefense = true;
        authority.DefenseHistory = history;
        var current = history.Events!;
        var adapted = request with { Defense = history.Defense!, Resolution = checkpoint with { ExpectedRevision = current.Revision } };
        var execution = new NativeDisarmingStrikeExecutionRequest(adapted, mapping, target.Revision, 4, 2, loss, "roll");
        NativeDisarmingStrikeExecutionPlan Execute(NativeDisarmingStrikeExecutionRequest r, long revision = 7) =>
            engine.PlanDisarmingStrikeExecution(actor, target, current, trained, item, grapples, roots, 4, revision, r, authority);
        var received = Execute(execution);
        Assert.Equal("ready-for-owner-commit", received.Status);
        Assert.Equal("drop", received.Rider!.Possession!.EventId);
        Assert.Equal("independent", Assert.Single(received.Loss!.Grapples!.Holds).Id);
        Assert.Equal(new NativeConditionOccurrence("other", "condition.grappled", "independent"),
            Assert.Single(received.Loss.Conditions!.Snapshot!.Roots));
        Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            received.Envelope!.Revisions);
        Assert.Contains(new NativeCombatExecutionRevision("holding", "held-item", 7, 8), received.Envelope.Revisions);
        Assert.DoesNotContain("attack", received.Envelope.NewReceiptIds);
        Assert.DoesNotContain("damage", received.Envelope.NewReceiptIds);
        Assert.Contains("break", received.Envelope.NewReceiptIds);
        Assert.Contains("condition", received.Envelope.NewReceiptIds);
        Assert.DoesNotContain("defender-roll", received.Envelope.NewReceiptIds);
        Assert.DoesNotContain("roll", received.Envelope.NewReceiptIds);
        Assert.Equal("invalid-input", Execute(execution with { Rider = adapted with { Defense = defense with { FirstDie = 11 } } }).Status);
        Assert.Equal("duplicate-event", Execute(execution with { Rider = adapted with {
            Resolution = adapted.Resolution with { CommandId = "roll-checkpoint" } } }).Status);
        authority.DefenseHistory = null;
        Assert.Equal("unauthorized", Execute(execution).Status);
        var lostHistory = Roll(DefenseRequest(failed));
        Assert.Equal("ready-for-owner-commit", lostHistory.Status);
        authority.DefenseHistory = lostHistory;
        var unsuccessful = engine.PlanDisarmingStrikeExecution(actor, target, lostHistory.Events!, trained, item,
            grapples, roots, 4, 7, execution with { Rider = failed with { Defense = lostHistory.Defense!,
                Resolution = checkpoint with { ExpectedRevision = lostHistory.Events!.Revision } }, Loss = null }, authority);
        authority.DefenseHistory = history;
        Assert.Equal("ready-for-owner-commit", unsuccessful.Status);
        Assert.False(unsuccessful.Rider!.Contest!.Succeeded);
        Assert.Null(unsuccessful.Loss);
        Assert.Contains(new NativeCombatExecutionRevision("holding", "held-item", 7, 7), unsuccessful.Envelope!.Revisions);
        Assert.Equal("invalid-input", Execute(execution with { Loss = null }).Status);
        Assert.Equal("invalid-input", Execute(execution with { Loss = loss with { BreakEventId = null } }).Status);
        Assert.Equal("invalid-input", Execute(execution with { Loss = loss with { After = loss.After with { HoldingId = "wrong" } } }).Status);
        Assert.Equal("duplicate-event", Execute(execution with { Loss = loss with { ConditionEventId = "damage" } }).Status);
        Assert.Equal("stale-revision", Execute(execution, 8).Status);
        Assert.Equal("stale-revision", Execute(execution with { ExpectedConditionRevision = 1 }).Status);
        authority.ReceiveCondition = false;
        var conditionDenied = Execute(execution);
        Assert.Equal("unauthorized", conditionDenied.Status);
        Assert.Null(conditionDenied.Rider);
        Assert.Null(conditionDenied.Loss);
        authority.ReceiveCondition = true;
        authority.Receive = false;
        var refused = Execute(execution);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        Assert.Null(refused.Rider);
        Assert.Null(refused.Loss);
        Assert.Equal(2, grapples.Holds.Count);
        Assert.Equal(2, roots.Roots.Count);
        var denied = engine.PlanDisarmingStrike(actor, e, trained, item, request, new DisarmingStrikeAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Use);
        Assert.Null(denied.Possession);
        Assert.Null(denied.Events);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void WrapOccupiesActualWeaponAndHandsAndUsesOrdinaryHoldLifecycle(string policy, bool extended)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("weapon", 3,
            new NativeCraftingReference("item.flexible-test", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.flexible-test", 0, 10, 1, NaturalReachFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        const string trait = "trait.equipment.wrap";
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), pay).State!;
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", extended ? 10 : 5)], [], LongTetherStepIndex: extended ? 0 : null);
        var e = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, e, trained, item, source,
            new(trait, ctx, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["child"], AttackSequenceId: "sequence"), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        e = NativeCombatEventResolution.Plan(paid.Events!, new("open", paid.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait,
                NativeCombatEventKind.Activity, "contact", ParentId: "declaration",
                Timing: NativeCombatEventPhase.During)), pay).State!;
        var authority = new TechniqueContestAuthority();
        NativeEquipmentPrecisionEvidence? precision = null;
        IReadOnlyList<NativeEquipmentMasteryUse> uses = [paid.Technique!.Use!];
        var selectedSource = paid.Technique.Source! with { DistanceFeet = extended ? 10 : 5 };
        if (extended)
        {
            Assert.True(paid.Children![0].Step.LongTetherSelected);
            var opened = NativeCombatEventResolution.Plan(e, new("open-tether", e.Revision, "encounter",
                NativeCombatEventOperation.Open, "tether",
                new("tether", "actor", "trait.equipment.long-tether", NativeCombatEventKind.TriggeredEffect,
                    "tether-open", NativeCombatTriggerKind.Event, "child", NativeCombatEventPhase.Before, "contact")), authority);
            Assert.Equal("resolved", opened.Status);
            e = opened.State!;
            var declaration = new NativeEquipmentPrecisionCommitmentRequest("trait.equipment.long-tether",
                new("actor", "turn", Guid.NewGuid(), "tether", null, "target",
                    NativeEquipmentMasteryPhase.BeforeManeuverEligibility, true, uses),
                selectedSource, actor.Revision, new("tether-resolve", e.Revision, "encounter",
                    NativeCombatEventOperation.Resolve, "tether", EvidenceId: "tether-paid",
                    Outcome: NativeCombatEventOutcome.Completed), [], [], paid, paid.Children[0]);
            Assert.Equal("invalid-input", engine.PlanPrecisionCommitment(actor, e, trained, item,
                declaration with { TechniqueChild = null }, authority).Status);
            var grant = engine.PlanPrecisionCommitment(actor, e, trained, item, declaration, authority);
            Assert.Equal("resolved", grant.Status);
            e = NativeCombatEventResolution.Plan(grant.Events!, new("tether-close", grant.Events!.Revision, "encounter",
                NativeCombatEventOperation.Close, "tether", EvidenceId: "tether-closed"), authority).State!;
            e = NativeCombatEventResolution.Plan(e, new("resume-child", e.Revision, "encounter",
                NativeCombatEventOperation.Reevaluate, "child", EvidenceId: "child-current",
                Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
            uses = [paid.Technique.Use!, grant.Grant!.Use];
            precision = new(uses, [grant.Grant]);
            var eligibility = engine.ApplyPrecision(actor, e, trained, item,
                new("child", "target", true, selectedSource, actor.Revision, e.Revision, uses, precision.Grants), authority);
            Assert.Equal("resolved", eligibility.Status);
            Assert.Equal(10m, eligibility.EffectiveReach);
            Assert.Equal(5m, eligibility.BaseProfile!.ReachFeet);
        }
        var g = new NativeGrappleState("encounter", 0, []);
        var s = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var checkpoint = new NativeCombatEventCommand("complete", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "child", EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed);
        var contest = new NativePhysicalContestRequest("encounter", "contest", trait,
            NativePhysicalContestKind.Grapple, new("actor", "size.medium", 18, 0, 0, 0, BaseAttackBonus: 0),
            new("target", "size.medium", 8, 0, 0, 0, BaseAttackBonus: 0));
        var binding = new NativeGrappleWeaponBinding(item.HoldingId, item.Revision, paid.Children![0].Step.ProfileId,
            trait, ["hand"]);
        var request = new NativeEquipmentTechniqueContestRequest(paid, paid.Children[0], [],
            uses, actor.Revision, selectedSource,
            checkpoint, "size.medium", "size.medium", new("touch", true), contest, 0, 0,
            ConditionEventId: "grappled", WeaponHold: binding, Precision: precision);
        NativeEquipmentTechniqueContestPlan Plan(NativeEquipmentTechniqueContestRequest r, NativeGrappleState holds) =>
            engine.PlanTechniqueContest(actor, e, trained, item, holds, s, [], r, authority);
        if (extended)
        {
            Assert.Equal("invalid-input", Plan(request with { Precision = null }, g).Status);
            Assert.Equal("out-of-range", Plan(request with { Source = selectedSource with { DistanceFeet = 11 } }, g).Status);
        }
        var result = Plan(request, g);
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Succeeded);
        var hold = Assert.Single(result.Grapples!.Holds);
        Assert.Equal("child", hold.Id);
        Assert.Null(hold.LimbId);
        Assert.Equal(binding, hold.Weapon);
        Assert.False(hold.Pinned);
        Assert.Contains(new NativeConditionOccurrence("target", "condition.grappled", "child"),
            result.Conditions!.Snapshot!.Roots);
        Assert.Equal(1, result.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal("unavailable", Plan(request, g with { Holds = [new("ordinary", "actor", "other", "hand")] }).Status);
        Assert.Equal("unavailable", Plan(request, g with { Holds =
            [new("other", "actor", "other", null, Weapon: binding with { HandIds = ["other-hand"] })] }).Status);
        Assert.Equal("invalid-input", Plan(request with { WeaponHold = binding with { HandIds = ["hand", "other"] } }, g).Status);
        Assert.Equal("invalid-input", Plan(request with { WeaponHold = binding with { HoldingRevision = 4 } }, g).Status);
        Assert.Equal("invalid-input", Plan(request with
            { Contest = contest with { Initiator = contest.Initiator with { BaseAttackBonus = null } } }, g).Status);
        var tied = Plan(request with
            { Contest = contest with { Initiator = contest.Initiator with { NaturalFace = 8 } },
                ConditionEventId = null }, g);
        Assert.Equal("resolved", tied.Status);
        Assert.False(tied.Succeeded);
        Assert.Empty(tied.Grapples!.Holds);
        Assert.Equal(1, tied.Activity!.AttackSequences[0].Remaining);
        var missed = Plan(request with { Contact = new("touch", false), Contest = null, ConditionEventId = null }, g);
        Assert.Equal("resolved", missed.Status);
        Assert.False(missed.Succeeded);
        Assert.Empty(missed.Grapples!.Holds);
        Assert.Equal(1, missed.Activity!.AttackSequences[0].Remaining);
        var denied = engine.PlanTechniqueContest(actor, e, trained, item, g, s, [], request,
            new TechniqueContestAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.ConsumedChild);
        var live = result.Grapples!;
        var a = result.Activity!;
        var ordinary = NativeGrappleResolution.Plan(live, a,
            new("ordinary", live.Revision, a.Revision, "actor", "another", "grapple",
                NativeGrappleOperation.Initiate, "new-hold", LimbId: "hand", AttackSequenceId: "sequence",
                Contact: new("contact", false)), authority);
        Assert.Equal("unavailable", ordinary.Status);
        var ended = NativeGrappleResolution.Plan(live, a,
            new("break", live.Revision, a.Revision, "actor", "target", trait,
                NativeGrappleOperation.Break, hold.Id, BreakCause: NativeGrappleBreakCause.ExplicitEffect), authority);
        Assert.Equal("resolved", ended.Status);
        Assert.Empty(ended.State!.Holds);
        Assert.Equal(a, ended.ActivityState);
        Assert.Equal(new NativeGrappleConditionChange("target", "condition.grappled", "child", false),
            Assert.Single(ended.Conditions!));
        VerifyTechniqueContestExecution(f.Catalog, engine, actor, e, trained, item, g, s, request, true);
        VerifyTechniqueContestExecution(f.Catalog, engine, actor, e, trained, item, g, s,
            request with { Contact = new("touch", false), Contest = null, ConditionEventId = null }, false);
        VerifyTechniqueContestExecution(f.Catalog, engine, actor, e, trained, item, g, s,
            request with { Contest = contest with { Initiator = contest.Initiator with { NaturalFace = 8 } },
                ConditionEventId = null }, false);
    }

    private static void VerifyTechniqueContestExecution(NativeCatalogSnapshot catalog, NativeEquipmentQualifications engine,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeEquipmentQualificationProjection training,
        NativeVerifiedEquipmentItem item, NativeGrappleState holds, NativeConditionOccurrenceSnapshot conditions,
        NativeEquipmentTechniqueContestRequest request, bool success)
    {
        var child = request.Child;
        var target = NativeCombatActivityResolution.Initialize("encounter", child.Step.TargetId, actor.Budget.PolicyId).State!;
        var mapping = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint, "encounter", "roster", 4,
            new(actor.ActorId, "combatant-model.standard", request.ActorSizeId),
            new(target.ActorId, "combatant-model.complex", request.TargetSizeId),
            new(target.ActorId, target.ActorId, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                "target-health", 2));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", child.ChildEventId, actor.ActorId, target.ActorId,
            child.TraitId, catalog.RulesetId, catalog.Fingerprint, "melee", request.ActorSizeId, request.TargetSizeId,
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), request.Contact.Hit ? 15 : 2, null,
            NativeDefenseProfile.Touch, new Dictionary<string, int>());
        var contactRequest = new NativeCombatTimedRollRequest("a-effects", 3, request.Contact.EventId,
            new("encounter", request.Contact.EventId, actor.ActorId, NativeEquipmentTimedUseKind.Attack,
                [], AttackTargetId: target.ActorId, HoldingId: item.HoldingId),
            new("contact-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                child.ChildEventId, EvidenceId: request.Contact.EventId), actor.Revision, Attack: attack);
        NativeEquipmentTechniquePrecisionRollPlan? scoped = null;
        if (request.Precision is { } precision)
        {
            var precisionAuthority = new TechniqueAttackAuthority();
            var preRoll = new NativeEquipmentTechniquePrecisionRollRequest(mapping, target.Revision, request.Commitment,
                child, request.SettledChildEventIds, new(training, item, request.Source, precision,
                    new("encounter", child.ChildEventId, actor.ActorId, holds.Revision, [item.HoldingId], ["hand"])), contactRequest);
            precisionAuthority.ReceivePrecision = false;
            Assert.Equal("owner-transaction-unavailable", engine.PlanTechniquePrecisionRoll(actor, target, events, holds,
                4, 3, preRoll, precisionAuthority).Status);
            precisionAuthority.ReceivePrecision = true;
            scoped = engine.PlanTechniquePrecisionRoll(actor, target, events, holds, 4, 3, preRoll, precisionAuthority);
            Assert.Equal("ready-for-owner-commit", scoped.Status);
            Assert.Equal(child, scoped.Child);
        }
        var contact = scoped?.Roll ?? NativeCombatTimedRoll.Plan(catalog, actor, events, 3, contactRequest, new TimedRollAuthority());
        Assert.Equal("ready-for-owner-commit", contact.Status);
        Assert.Equal(request.Contact.Hit, contact.Attack!.Attack!.Hit);
        var current = contact.Events!;
        NativeCombatTimedContestPlan? opposed = null;
        string roll = request.Contact.EventId;
        if (request.Contest is { } c)
        {
            var aScope = new NativeCombatTimedActivityScope(catalog.RulesetId, catalog.Fingerprint, "a-effects", 3, []);
            var bScope = new NativeCombatTimedActivityScope(catalog.RulesetId, catalog.Fingerprint, "b-effects", 4, []);
            roll = "contest-roll";
            opposed = NativeCombatTimedContest.Plan(catalog, actor, target, current, 3, 4,
                new(c, aScope, bScope, new(actor.ActorId, "strength", c.Initiator.NaturalFace, null, []),
                    new(target.ActorId, "strength", c.Opponent.NaturalFace, null, []), actor.Revision, target.Revision,
                    roll, new("contest-checkpoint", current.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        child.ChildEventId, EvidenceId: roll)), new TimedContestAuthority());
            Assert.Equal("ready-for-owner-commit", opposed.Status);
            current = opposed.Events!;
        }
        var cp = request.Resolution with { ExpectedRevision = current.Revision };
        var adapted = request with { Resolution = cp,
            Displacement = request.Displacement is { } d ? d with { Resolution = cp } : null };
        var displacement = adapted.Displacement is not null;
        var execution = new NativeEquipmentTechniqueContestExecutionRequest(mapping, target.Revision, roll, adapted,
            displacement ? "positions" : null, displacement ? 5L : null, scoped);
        var authority = new TechniqueContestAuthority { ChildHistory = new(contact, opposed) };
        NativeEquipmentTechniqueContestExecutionPlan Execute(NativeEquipmentTechniqueContestExecutionRequest r) =>
            engine.PlanTechniqueContestExecution(actor, target, current, training, item, holds, conditions,
                [actor, target], 4, displacement ? 5L : null, r, authority);
        if (scoped is not null)
            Assert.Equal("invalid-input", Execute(execution with { PrecisionRoll = null }).Status);
        var accepted = Execute(execution);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(success, accepted.Settlement!.Succeeded);
        Assert.Equal(child, accepted.Settlement.ConsumedChild);
        Assert.Equal(actor.Budget, accepted.Settlement.Activity!.Budget);
        Assert.Equal(actor.AttackSequences.Select(x => x.Remaining),
            accepted.Settlement.Activity.AttackSequences.Select(x => x.Remaining));
        Assert.DoesNotContain(request.Contact.EventId, accepted.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("contest", accepted.Envelope.NewReceiptIds);
        Assert.DoesNotContain("contest-roll", accepted.Envelope.NewReceiptIds);
        Assert.Equal("invalid-timing", Execute(execution with { HistoricalRollReceiptId = "wrong" }).Status);
        Assert.Equal("invalid-input", Execute(execution with { Child = adapted with {
            Contact = adapted.Contact with { Hit = !adapted.Contact.Hit } } }).Status);
        authority.ChildHistory = null;
        Assert.Equal("unauthorized", Execute(execution).Status);
        authority.ChildHistory = new(contact, opposed);
        authority.Receive = false;
        var refused = Execute(execution);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        Assert.Null(refused.Settlement);
        if (child.TraitId == "trait.equipment.wrap")
        {
            VerifyCompletedTechnique(catalog, engine, accepted.Settlement!.Activity!, request.Commitment,
                accepted.Settlement.Events!, contest: accepted.Settlement);
            if (success)
            {
                // Actual committed timed Wrap result is the sole source of
                // the binding and root. An involuntary custody transition
                // is an owner-verified input, not a new Disarm rule.
                var live = accepted.Settlement.Grapples!;
                var roots = accepted.Settlement.Conditions!.Snapshot!;
                var holder = accepted.Settlement.Activity!;
                var binding = Assert.Single(live.Holds).Weapon!;
                authority.Receive = true;
                var use = new NativeGrappleEquipmentUse("encounter", "reuse", holder.ActorId, live.Revision,
                    [binding.HoldingId], binding.HandIds);
                Assert.Equal("unavailable", NativeGrappleEquipmentSettlement.CheckUse(live, use, authority).Status);
                var loss = new NativeGrappleEquipmentLossRequest("encounter", "actual-drop", "disarm-source",
                    live.Revision, roots.Revision,
                    new(binding.HoldingId, binding.HoldingRevision, holder.ActorId, binding.HandIds),
                    new(binding.HoldingId, binding.HoldingRevision + 1, null, []),
                    "drop-break", "drop-condition");
                NativeGrappleEquipmentLossPlan Lose(NativeGrappleEquipmentLossRequest r) =>
                    NativeGrappleEquipmentSettlement.PlanLoss(catalog, live, roots, holder, r, authority);
                Assert.Equal("stale-revision", Lose(loss with { ExpectedGrappleRevision = live.Revision - 1 }).Status);
                Assert.Equal("invalid-input", Lose(loss with { After = loss.After with {
                    HolderId = holder.ActorId, HandIds = binding.HandIds } }).Status);
                authority.Receive = false;
                var refusedLoss = Lose(loss);
                Assert.Equal("unauthorized", refusedLoss.Status);
                Assert.Null(refusedLoss.Grapples);
                Assert.Null(refusedLoss.Conditions);
                authority.Receive = true;
                var lost = Lose(loss);
                Assert.Equal("resolved", lost.Status);
                Assert.Equal("drop-break", lost.BreakReceiptId);
                Assert.Empty(lost.Grapples!.Holds);
                Assert.Empty(lost.Conditions!.Snapshot!.Roots);
                Assert.Equal("stale-revision", NativeGrappleEquipmentSettlement.CheckUse(lost.Grapples, use, authority).Status);
                Assert.Equal("resolved", NativeGrappleEquipmentSettlement.CheckUse(lost.Grapples,
                    use with { ExpectedGrappleRevision = lost.Grapples.Revision }, authority).Status);
                Assert.Equal(actor.Budget, holder.Budget);
                Assert.Equal(actor.AttackSequences.Select(x => x.Remaining), holder.AttackSequences.Select(x => x.Remaining));
                Assert.Equal("stale-revision", NativeGrappleEquipmentSettlement.PlanLoss(catalog,
                    lost.Grapples, lost.Conditions.Snapshot!, holder, loss, authority).Status);
            }
        }
    }

    private sealed class SkewerAuthority(bool allowCondition = true) : INativeEquipmentSkewerAuthority
    {
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allowCondition;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeEquipmentQualificationProjection p, NativeVerifiedEquipmentItem i, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, NativeEquipmentSkewerRequest r) => true;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void SkewerReceivesCommittedPiercingChildAndEstablishesExactWeaponHoldWithoutSecondAttack(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("weapon", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1, DamageType: "piercing", NaturalReachFeet: 5);
        var pay = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        const string trait = "trait.equipment.skewer";
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), pay).State!;
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 5)], []);
        var e = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, e, trained, item, source,
            new(trait, ctx, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["child"], AttackSequenceId: "sequence"), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        e = NativeCombatEventResolution.Plan(paid.Events!, new("open", paid.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait,
                NativeCombatEventKind.Activity, "contact", ParentId: "declaration",
                Timing: NativeCombatEventPhase.During)), pay).State!;
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "child", "actor", "target", trait,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", trait, "target", health.OwnerId,
            health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 7,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit);
        var child = paid.Children![0];
        var actualSource = paid.Technique!.Source! with { DistanceFeet = 5 };
        var settled = engine.PlanTechniqueAttack(actor, e, trained, item, health, magic,
            new(paid, child, [], [paid.Technique.Use!], actor.Revision, actualSource, attack,
                new("settle-child", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                    EvidenceId: "hit", Outcome: NativeCombatEventOutcome.Completed),
                new(damage, magic.ScopeId, magic.Revision, [])), new TechniqueAttackAuthority());
        Assert.Equal("resolved", settled.Status);
        actor = settled.Activity!;
        Assert.Equal(13, settled.Damage!.Health!.CurrentHitPoints);
        e = NativeCombatEventResolution.Plan(settled.Events!, new("open-outcome", settled.Events!.Revision,
            "encounter", NativeCombatEventOperation.Open, "outcome", new("outcome", "actor", trait,
                NativeCombatEventKind.TriggeredEffect, "outcome-evidence", NativeCombatTriggerKind.Event,
                "child", NativeCombatEventPhase.After, "damage")), pay).State!;
        var g = new NativeGrappleState("encounter", 0, []);
        var s = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []);
        var context = new NativeEquipmentTechniqueOutcomeContext("actor", "turn", Guid.NewGuid(), "outcome",
            "child", "target", 0, true, true, true, false, [paid.Technique.Use!]);
        var contest = new NativePhysicalContestRequest("encounter", "contest", trait, NativePhysicalContestKind.Grapple,
            new("actor", "size.medium", 18, 0, 0, 0, BaseAttackBonus: 0),
            new("target", "size.medium", 8, 0, 0, 0, BaseAttackBonus: 0));
        var binding = new NativeGrappleWeaponBinding(item.HoldingId, item.Revision, child.Step.ProfileId, trait, ["hand"]);
        var request = new NativeEquipmentSkewerRequest(paid, child, settled, damage, context, actualSource,
            actor.Revision, 0, 0, new("complete-outcome", e.Revision, "encounter",
                NativeCombatEventOperation.Resolve, "outcome", EvidenceId: "hold", Outcome: NativeCombatEventOutcome.Completed),
            contest, binding, ConditionEventId: "condition");
        var authority = new SkewerAuthority();
        NativeEquipmentSkewerPlan Plan(NativeEquipmentSkewerRequest r, NativeGrappleState holds) =>
            engine.PlanSkewer(actor, e, trained, item, holds, s, r, authority);
        var result = Plan(request, g);
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Contest!.Succeeded);
        Assert.Equal(paid.Technique.Use!.OperationId, result.Use!.ParentActivationOperationId);
        var hold = Assert.Single(result.Grapples!.Holds);
        Assert.Equal(binding, hold.Weapon);
        Assert.Equal("outcome", hold.Id);
        Assert.Contains(new NativeConditionOccurrence("target", "condition.grappled", "outcome"),
            result.Conditions!.Snapshot!.Roots);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        Assert.Equal(13, settled.Damage.Health.CurrentHitPoints);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        var lost = Plan(request with { Contest = contest with
            { Initiator = contest.Initiator with { NaturalFace = 8 } }, ConditionEventId = null }, g);
        Assert.Equal("resolved", lost.Status);
        Assert.False(lost.Contest!.Succeeded);
        Assert.NotNull(lost.Use);
        Assert.Empty(lost.Grapples!.Holds);
        Assert.Null(lost.Conditions);
        Assert.Equal("mastery-operation-replayed", Plan(request with { Context = context with
            { CommittedUses = [paid.Technique.Use!, result.Use!] } }, g).Status);
        Assert.Equal("invalid-input", Plan(request with { Context = context with { DamagingHit = false } }, g).Status);
        Assert.Equal("invalid-input", Plan(request with { Source = actualSource with { DamageType = "slashing" } }, g).Status);
        Assert.Equal("invalid-input", Plan(request with { OriginatingDamage = damage with { TargetId = "other" } }, g).Status);
        Assert.Equal("unavailable", Plan(request, g with { Holds = [new("existing", "actor", "other", "hand")] }).Status);
        var denied = engine.PlanSkewer(actor, e, trained, item, g, s, request, new SkewerAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Use);
        Assert.Null(denied.Events);

        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, settled.Damage.Health.Revision));
        var aScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "a-effects", 3, []);
        var bScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "b-effects", 4, []);
        foreach (bool success in new[] { true, false })
        {
            var c = success ? contest : contest with { Initiator = contest.Initiator with { NaturalFace = 8 } };
            var history = NativeCombatTimedContest.Plan(f.Catalog, actor, target, e, 3, 4,
                new(c, aScope, bScope, new("actor", "strength", c.Initiator.NaturalFace, null, []),
                    new("target", "strength", c.Opponent.NaturalFace, null, []), actor.Revision, target.Revision,
                    "roll", new("roll-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "outcome", EvidenceId: "roll")), new TimedContestAuthority());
            Assert.Equal("ready-for-owner-commit", history.Status);
            var current = history.Events!;
            var followAuthority = new TechniqueContestAuthority { History = history };
            var skewer = request with { Contest = c, ConditionEventId = success ? "condition" : null,
                Resolution = request.Resolution with { ExpectedRevision = current.Revision } };
            var execution = new NativeEquipmentFollowUpExecutionRequest(mapping, target.Revision, "roll", Skewer: skewer);
            NativeEquipmentFollowUpExecutionPlan Execute(NativeEquipmentFollowUpExecutionRequest r) =>
                engine.PlanFollowUpExecution(actor, target, current, trained, item, g, s, [actor, target],
                    4, null, r, followAuthority);
            var accepted = Execute(execution);
            Assert.Equal("ready-for-owner-commit", accepted.Status);
            Assert.Equal(success, accepted.Skewer!.Contest!.Succeeded);
            Assert.Equal(success ? 1 : 0, accepted.Skewer.Grapples!.Holds.Count);
            Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
                accepted.Envelope!.Revisions);
            Assert.DoesNotContain("roll", accepted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("damage", accepted.Envelope.NewReceiptIds);
            Assert.Equal("invalid-input", Execute(execution with { Skewer = skewer with {
                Contest = c with { Initiator = c.Initiator with { NaturalFace = 19 } } } }).Status);
            Assert.Equal("duplicate-event", Execute(execution with { Skewer = skewer with {
                Resolution = skewer.Resolution with { CommandId = "roll-checkpoint" } } }).Status);
            followAuthority.Receive = false;
            var refused = Execute(execution);
            Assert.Equal("owner-transaction-unavailable", refused.Status);
            Assert.Null(refused.Skewer);
            Assert.Null(refused.Envelope);
            VerifyCompletedTechnique(f.Catalog, engine, actor, paid, accepted.Skewer.Events!, attack: settled, follow: accepted);
        }
    }

    private sealed class GrappleEquipmentAuthority(bool allow = true, bool allowCondition = true) : INativeGrappleEquipmentAuthority
    {
        public bool Authorizes(NativeGrappleState s, NativeGrappleEquipmentUse r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState s, NativeConditionOccurrenceSnapshot conditions,
            NativeCombatActivityState a, NativeGrappleEquipmentLossRequest r) => allow;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand r) => false;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allowCondition;
    }

    [Fact]
    public void WeaponHoldBlocksUnrelatedUseOfExactWeaponAndHandsButNotOtherEquipment()
    {
        var weapon = new NativeGrappleWeaponBinding("weapon", 3, "melee", "trait.equipment.wrap", ["left", "right"]);
        var g = new NativeGrappleState("encounter", 4, [new("hold", "actor", "target", null, Weapon: weapon),
            new("ordinary", "actor", "other", "tail"), new("independent", "other", "target", "left")]);
        var r = new NativeGrappleEquipmentUse("encounter", "attack", "actor", 4, ["weapon"], []);
        var authority = new GrappleEquipmentAuthority();
        var blocked = NativeGrappleEquipmentSettlement.CheckUse(g, r, authority);
        Assert.Equal("unavailable", blocked.Status);
        Assert.Equal("hold", Assert.Single(blocked.BlockingHoldIds!));
        Assert.Equal("unavailable", NativeGrappleEquipmentSettlement.CheckUse(g,
            r with { HoldingIds = ["other-weapon"], LimbIds = ["right"] }, authority).Status);
        Assert.Equal("unavailable", NativeGrappleEquipmentSettlement.CheckUse(g,
            r with { HoldingIds = [], LimbIds = ["tail"] }, authority).Status);
        Assert.Equal("resolved", NativeGrappleEquipmentSettlement.CheckUse(g,
            r with { HoldingIds = ["other-weapon"], LimbIds = ["foot"] }, authority).Status);
        Assert.Equal("resolved", NativeGrappleEquipmentSettlement.CheckUse(g,
            r with { ActorId = "target", HoldingIds = [], LimbIds = ["left"] }, authority).Status);
        Assert.Equal("stale-revision", NativeGrappleEquipmentSettlement.CheckUse(g,
            r with { ExpectedGrappleRevision = 3 }, authority).Status);
        Assert.Equal("unauthorized", NativeGrappleEquipmentSettlement.CheckUse(g, r,
            new GrappleEquipmentAuthority(false)).Status);
    }

    [Theory]
    [InlineData("drop")]
    [InlineData("transfer")]
    [InlineData("grip-loss")]
    public void InvoluntaryEquipmentLossBreaksOnlyTheExactWeaponHoldWithoutActivity(string kind)
    {
        using var f = new Fixture();
        var weapon = new NativeGrappleWeaponBinding("weapon", 3, "melee", "trait.equipment.skewer", ["left", "right"]);
        var g = new NativeGrappleState("encounter", 4, [new("hold", "actor", "target", null, Weapon: weapon),
            new("ordinary", "actor", "other", "tail"), new("independent", "other", "target", "left")]);
        var s = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint,
            2, [new("target", "condition.grappled", "hold"), new("other", "condition.grappled", "ordinary"),
                new("target", "condition.grappled", "independent")]);
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        var before = new NativeGrappleEquipmentGrip("weapon", 5, "actor", ["left", "right"]);
        var after = before with { Revision = 6, HolderId = kind == "drop" ? null : kind == "transfer" ? "other" : "actor",
            HandIds = kind == "drop" ? [] : ["left"] };
        var request = new NativeGrappleEquipmentLossRequest("encounter", "equipment-event", "source", 4, 2,
            before, after, "break", "condition");
        var authority = new GrappleEquipmentAuthority();
        NativeGrappleEquipmentLossPlan Plan(NativeGrappleEquipmentLossRequest r) =>
            NativeGrappleEquipmentSettlement.PlanLoss(f.Catalog, g, s, actor, r, authority);
        var result = Plan(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal("break", result.BreakReceiptId);
        Assert.Equal(5, result.Grapples!.Revision);
        Assert.Equal(new[] { "ordinary", "independent" }, result.Grapples.Holds.Select(x => x.Id));
        Assert.Equal(2, result.Conditions!.Snapshot!.Roots.Count);
        Assert.Contains(new NativeConditionOccurrence("target", "condition.grappled", "independent"),
            result.Conditions.Snapshot.Roots);
        Assert.DoesNotContain(new NativeConditionOccurrence("target", "condition.grappled", "hold"),
            result.Conditions.Snapshot.Roots);
        // An unrelated revision change preserves the required grip and hold.
        var retained = Plan(request with { After = before with { Revision = 6 }, BreakEventId = null, ConditionEventId = null });
        Assert.Equal("resolved", retained.Status);
        Assert.Equal(g, retained.Grapples);
        Assert.Null(retained.Conditions);
        Assert.Equal("invalid-input", Plan(request with { BreakEventId = null }).Status);
        Assert.Equal("invalid-input", Plan(request with { ConditionEventId = "break" }).Status);
        Assert.Equal("invalid-input", Plan(request with { Before = before with { HandIds = ["left"] } }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedGrappleRevision = 3 }).Status);
        var denied = NativeGrappleEquipmentSettlement.PlanLoss(f.Catalog, g, s, actor, request,
            new GrappleEquipmentAuthority(allowCondition: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.BreakReceiptId);
        Assert.Equal(3, g.Holds.Count);
        Assert.Equal(3, s.Roots.Count);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void EntanglingEscapeSpendsActionAndReleasesOnlyExactBinding(string policy, bool escapeArtist)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "target",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("escape", "target", "trait.equipment.entangling", NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.Before)]);
        var binding = new NativeEntanglingBinding("encounter", "throw", "wielder", "target", "net", Guid.NewGuid(), 14);
        var root = new NativeConditionOccurrence("target", "condition.entangled", "throw");
        var other = root with { SourceOccurrenceId = "other-net" };
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 4, [root, other]);
        var request = new NativeEntanglingEscapeRequest(binding, conditions.Revision, 7,
            new("escape", actor.Revision, "encounter", "target", "turn", "trait.equipment.entangling",
                NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction),
            new("resolve", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "escape",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed),
            new("check", "target", escapeArtist ? NativeEntanglingEscapeMethod.EscapeArtist : NativeEntanglingEscapeMethod.Strength, 13));
        NativeEntanglingEscapePlan Settle(NativeEntanglingEscapeRequest r) =>
            engine.PlanEntanglingEscape(actor, events, conditions, r, authority);
        Assert.Equal("stale-revision", Settle(request with { ExpectedConditionRevision = 3 }).Status);
        Assert.Equal("ineligible", Settle(request with { Binding = binding with { AttackEventId = "absent" } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Check = request.Check with { ActorId = "wielder" } }).Status);
        Assert.Equal("invalid-input", Settle(request with { ConditionEventId = "remove" }).Status);
        var denied = engine.PlanEntanglingEscape(actor, events, conditions, request, new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Activity);
        var fail = Settle(request);
        Assert.Equal("resolved", fail.Status);
        Assert.False(fail.Succeeded);
        Assert.False(fail.Activity!.PrimaryActionAvailable);
        Assert.Null(fail.Conditions);
        Assert.Null(fail.Recovery);
        Assert.True(actor.PrimaryActionAvailable);
        var success = request with { Check = request.Check with { Total = 14 }, ConditionEventId = "remove" };
        Assert.Equal("invalid-input", Settle(success with { ConditionEventId = null }).Status);
        var won = Settle(success);
        Assert.Equal("resolved", won.Status);
        Assert.True(won.Succeeded);
        Assert.False(won.Activity!.PrimaryActionAvailable);
        Assert.Equal(other, Assert.Single(won.Conditions!.Snapshot!.Roots));
        Assert.Equal(binding.ReleasedOccurrenceId, won.Recovery!.ReleasedOccurrenceId);
        Assert.Equal(binding.ReleaseOperationId, won.Recovery.ReleaseOperationId);
        Assert.Equal(7, won.Recovery.ExpectedEquipmentRevision);
        Assert.Equal(NativeCombatEventPhase.After, won.Events!.Stack[^1].Phase);
        Assert.Equal(2, conditions.Roots.Count);
        events = won.Events;
        Assert.Equal("invalid-timing", Settle(success with {
            Resolution = success.Resolution with { ExpectedRevision = events.Revision } }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void EntanglingControlBindsExactReleasedWeaponAndIndependentCondition(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("net", 3,
            new NativeCraftingReference("item.net", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.net", 0, 10, 1,
            ProfileId: "entangle", DistanceFeet: 5);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("throw", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var request = new NativeThrownReleaseRequest("target", source,
            new("throw", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "throw", EvidenceId: "released"),
            new("encounter", "throw", "actor", holds.Revision, ["net"], ["left"]),
            new(Guid.NewGuid(), "net", item.Revision, "physical-net"), new("size.large", true));
        NativeProjectileReleasePlan Begin(NativeThrownReleaseRequest r) =>
            engine.PlanThrownRelease(actor, events, training, item, holds, r, authority);
        Assert.Equal("ineligible", Begin(request with { Entangling = new("size.huge", true) }).Status);
        Assert.Equal("ineligible", Begin(request with { Entangling = new("size.medium", false) }).Status);
        Assert.Equal("adjudication-required", Begin(request with { Entangling = null }).Status);
        var released = Begin(request);
        Assert.Equal("resolved", released.Status);
        actor = released.Activity!;
        events = released.Events!;
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        Assert.Null(released.Receipt!.DamageType);
        Assert.Null(released.Receipt.Ammunition);
        var other = new NativeConditionOccurrence("target", "condition.entangled", "other-source");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", f.Catalog.RulesetId,
            f.Catalog.Fingerprint, 1, [other]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "throw", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.large",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 2, null, NativeDefenseProfile.Touch,
            new Dictionary<string, int>());
        var outcome = new NativeEntanglingOutcomeRequest(released.Receipt, actor.Revision, conditions.Revision, attack,
            new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "throw",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed));
        NativeEntanglingOutcomePlan Settle(NativeEntanglingOutcomeRequest r) =>
            engine.PlanEntanglingOutcome(actor, events, conditions, r, authority);
        var miss = Settle(outcome);
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Attack!.Attack!.Hit);
        Assert.Null(miss.Binding);
        Assert.Null(miss.Conditions);
        Assert.Equal(request.Weapon.OperationId, miss.ConsumedReleaseOperationId);
        var hit = outcome with { Attack = attack with { FirstDie = 15 }, ConditionEventId = "condition-event" };
        Assert.Equal("invalid-input", Settle(hit with { ConditionEventId = null }).Status);
        Assert.Equal("invalid-input", Settle(hit with { Attack = hit.Attack with { DefenseProfile = NativeDefenseProfile.Normal } }).Status);
        Assert.Equal("stale-revision", Settle(hit with { ExpectedConditionRevision = 0 }).Status);
        var settled = Settle(hit);
        Assert.Equal("resolved", settled.Status);
        Assert.Equal(12, settled.Binding!.EscapeDc);
        Assert.Equal("physical-net", settled.Binding.ReleasedOccurrenceId);
        Assert.Contains(other, settled.Conditions!.Snapshot!.Roots);
        Assert.Contains(new NativeConditionOccurrence("target", "condition.entangled", "throw"), settled.Conditions.Snapshot.Roots);
        Assert.Equal(2, settled.Conditions.Snapshot.Roots.Count);
        Assert.Equal(request.Weapon.OperationId, settled.ConsumedReleaseOperationId);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        events = settled.Events!;
        Assert.Equal("invalid-timing", Settle(hit with { Resolution = hit.Resolution with {
            ExpectedRevision = events.Revision } }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void ThrownFlurryRetainsPaidChildrenAndRequiresActualSuccessorCustody(string policy, bool canonical)
    {
        using var f = new Fixture(thrownFlurry: true);
        var catalog = f.Catalog;
        if (canonical)
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "data", "rulesets",
                "first-party-001", "native", "equipment-qualifications.json")))
                directory = directory.Parent;
            Assert.NotNull(directory);
            catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                Path.Combine(directory!.FullName, "data", "rulesets"), "first-party-001"));
        }
        var engine = new NativeEquipmentQualifications(catalog);
        // Actual canonical item, type, Light handling and mastery threshold.
        // The character's earned training remains a trusted owner fixture,
        // not a new authored class grant or advancement decision.
        var type = canonical ? "equipment.weapon.dagger" : "equipment.weapon.harpoon";
        var trained = canonical
            ? new NativeEquipmentQualificationProjection(1, catalog.RulesetId, catalog.Fingerprint, "resolved",
                [new(type, "weapon", [new("fixture.training", "earned-training", "training", 4)])], [], [])
            : engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        if (canonical) Assert.Equal(4, engine.Covers(trained, type).TrainingLevel);
        var item = new NativeVerifiedEquipmentItem("holding", 3,
            new NativeCraftingReference(canonical ? "baseitem.dagger" : "item.harpoon", catalog.RulesetId, catalog.Fingerprint),
            -1, canonical ? 1m : 5m, true);
        var source = new NativeStandardEquipmentAttackRequest(type, 0, 16, 1,
            ProfileId: "thrown", DistanceFeet: 10);
        var authority = new TechniqueAttackAuthority();
        var payAuthority = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), authority).State!;
        const string trait = "trait.equipment.flurry";
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, trained, item, source,
            new(trait, new("actor", "turn", Guid.NewGuid(), "declaration", true,
                [new("target", 10), new("target", 10), new("target", 10)], []),
                actor.Revision, new("pay", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "declaration", EvidenceId: "paid"), ["first", "second", "third"], "sequence",
                BonusPaymentEventId: "bonus"), payAuthority);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = paid.Events!;
        Assert.Equal(2, actor.AttackSequences[0].Remaining);
        Assert.False(actor.Budget.BonusActionAvailable);
        var budget = actor.Budget;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var history = new List<NativeThrownFlurryContinuity>();
        var prefix = new List<NativeEquipmentCompletedChild>();
        NativeCombatEventPlan Advance(NativeCombatEventCommand c)
        {
            var result = NativeCombatEventResolution.Plan(events, c, authority);
            Assert.Equal("resolved", result.Status);
            events = result.State!;
            return result;
        }
        for (int i = 0; i < 3; i++)
        {
            var child = paid.Children![i];
            var id = child.ChildEventId;
            Advance(new("open-" + id, events.Revision, "encounter", NativeCombatEventOperation.Open, id,
                new(id, "actor", trait, NativeCombatEventKind.Activity, "opening-" + id,
                    ParentId: "declaration", Timing: NativeCombatEventPhase.During)));
            var request = new NativeThrownReleaseRequest("target", paid.Technique!.Source! with { DistanceFeet = 10 },
                new(id, actor.Revision, "encounter", "actor", "turn", trait, NativeCombatActivityKind.IndividualAttack),
                new("release-" + id, events.Revision, "encounter", NativeCombatEventOperation.Provisional, id, EvidenceId: "fired-" + id),
                new("encounter", id, "actor", holds.Revision, [item.HoldingId], ["hand"]),
                new(Guid.NewGuid(), item.HoldingId, item.Revision, "physical-" + id),
                Technique: new(paid, child, prefix.Select(p => p.Child.ChildEventId).ToArray(), [paid.Technique.Use!],
                    Prefix: new(prefix.ToArray())),
                FlurryHistory: history.ToArray());
            NativeProjectileReleasePlan Release(NativeThrownReleaseRequest r, NativeVerifiedEquipmentItem? holding = null) =>
                engine.PlanThrownRelease(actor, events, trained, holding ?? item, holds, r, authority);
            if (i != 0)
            {
                Assert.Equal("invalid-input", Release(request with { FlurryHistory = null }).Status);
                Assert.Equal("invalid-input", Release(request with { Weapon = request.Weapon with {
                    OperationId = history[0].Release.ThrownWeapon!.OperationId } }).Status);
                Assert.Equal("invalid-input", Release(request with { FlurryHistory = history.Take(i - 1).ToArray() }).Status);
                Assert.Equal("invalid-input", Release(request with { Weapon = request.Weapon with {
                    ExpectedHoldingRevision = history[^1].Release.ThrownWeapon!.ExpectedHoldingRevision } },
                    item with { Revision = history[^1].Release.ThrownWeapon!.ExpectedHoldingRevision }).Status);
            }
            authority.ReceiveFlurryContinuity = false;
            var refused = Release(request);
            Assert.Equal("unauthorized", refused.Status);
            Assert.Null(refused.Receipt);
            Assert.Null(refused.Activity);
            authority.ReceiveFlurryContinuity = true;
            var released = Release(request);
            Assert.Equal("resolved", released.Status);
            Assert.Equal(request.Weapon, released.Receipt!.ThrownWeapon);
            Assert.Null(released.Receipt.Ammunition);
            Assert.Equal(2, released.Activity!.AttackSequences[0].Remaining);
            Assert.Equal(budget, released.Activity.Budget);
            actor = released.Activity;
            events = released.Events!;
            if (i == 0)
            {
                // Branch after an actual physical release, before a hit/miss
                // exists. Each terminal disposition retains that same release,
                // no second debit, and two explicitly unused opportunities.
                foreach (var outcome in new[] { NativeCombatEventOutcome.Cancelled, NativeCombatEventOutcome.Failed,
                    NativeCombatEventOutcome.Delayed })
                {
                    var terminal = NativeCombatEventResolution.Plan(events,
                        new("stop-child", events.Revision, "encounter", NativeCombatEventOperation.Resolve, id,
                            EvidenceId: "child-terminal", Outcome: outcome), authority);
                    Assert.Equal("resolved", terminal.Status);
                    var closure = NativeCombatEventResolution.Plan(terminal.State!,
                        new("close-interrupted", terminal.State!.Revision, "encounter", NativeCombatEventOperation.Close, id,
                            EvidenceId: "closed-interrupted"), authority);
                    Assert.Equal("resolved", closure.Status);
                    var disposition = outcome switch {
                        NativeCombatEventOutcome.Cancelled => NativeCombatConstituentDisposition.Cancelled,
                        NativeCombatEventOutcome.Failed => NativeCombatConstituentDisposition.Failed,
                        _ => NativeCombatConstituentDisposition.Delayed
                    };
                    var dispositions = new NativeCombatConstituentHistory[] {
                        new([id], disposition, "child-terminal", released.Receipt.ReleaseEvidenceId,
                            closure.ClosedEvent, "closed-interrupted"),
                        new(["second"], NativeCombatConstituentDisposition.Unused, "unused-second"),
                        new(["third"], NativeCombatConstituentDisposition.Unused, "unused-third")
                    };
                    var interrupted = new NativeEquipmentInterruptedChild(child, terminal.State!, closure.State!,
                        "close-interrupted", "closed-interrupted", [], released);
                    var complete = new NativeEquipmentTechniqueCompletionRequest(catalog.RulesetId, catalog.Fingerprint,
                        actor.Revision, paid, [], new("parent-terminal", closure.State!.Revision,
                            "encounter", NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "parent-result",
                            Reevaluation: outcome switch {
                                NativeCombatEventOutcome.Cancelled => NativeCombatReevaluation.Cancel,
                                NativeCombatEventOutcome.Failed => NativeCombatReevaluation.Fail,
                                _ => NativeCombatReevaluation.Delay
                            }), dispositions, [interrupted]);
                    NativeEquipmentTechniqueCompletionPlan Settle(NativeEquipmentTechniqueCompletionRequest r) =>
                        engine.PlanTechniqueCompletion(actor, closure.State!, r, authority);
                    Assert.Equal("incomplete-procedure", Settle(complete with { InterruptedChildren = null }).Status);
                    Assert.Equal("incomplete-procedure", Settle(complete with {
                        InterruptedChildren = [interrupted with { ProjectileRelease = null }] }).Status);
                    Assert.Equal("invalid-input", Settle(complete with { InterruptedChildren = [interrupted with {
                        TerminalEvents = released.Events! }] }).Status);
                    Assert.Equal("duplicate-event", Settle(complete with { Checkpoint = complete.Checkpoint with {
                        EvidenceId = request.Weapon.OperationId.ToString("D") } }).Status);
                    Assert.Equal("invalid-input", Settle(complete with { InterruptedChildren = [interrupted with {
                        ProjectileRelease = released with { Receipt = released.Receipt with { TargetId = "other" } } }] }).Status);
                    authority.ReceiveTechniqueCompletion = false;
                    var late = Settle(complete);
                    Assert.Equal("owner-transaction-unavailable", late.Status);
                    Assert.Null(late.Envelope);
                    Assert.Null(late.Events);
                    authority.ReceiveTechniqueCompletion = true;
                    var received = Settle(complete);
                    Assert.True(received.Status == "ready-for-owner-commit", received.Status + ": " + received.Reason);
                    Assert.Equal(outcome, received.Events!.Stack[^1].Outcome);
                    Assert.Equal(new[] { "parent-terminal", "parent-result" }, received.Envelope!.NewReceiptIds);
                    var closedParent = engine.PlanTechniqueCompletion(actor, received.Events, complete with {
                        Checkpoint = new("close-parent", received.Events.Revision, "encounter",
                            NativeCombatEventOperation.Close, "declaration", EvidenceId: "closed-parent")
                    }, authority);
                    Assert.Equal("ready-for-owner-commit", closedParent.Status);
                    Assert.Empty(closedParent.Events!.Stack);
                    Assert.Equal(2, actor.AttackSequences[0].Remaining);
                    Assert.Equal(budget, actor.Budget);
                    Assert.Equal(20, health.CurrentHitPoints);
                }
            }
            bool hit = i != 0;
            var attack = new NativeVerifiedCombatAttackRequest("encounter", id, "actor", "target", trait,
                catalog.RulesetId, catalog.Fingerprint, "ranged", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                    NativeCombatWeaponQualification.Proficient), hit ? 15 : 2, null, NativeDefenseProfile.Normal,
                new Dictionary<string, int>());
            var damage = hit ? new NativeCombatHealthSettlementRequest(
                new("encounter", "damage-" + id, trait, "target", health.OwnerId, health.Revision,
                    catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, 5,
                    Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
                magic.ScopeId, magic.Revision, []) : null;
            var receive = new NativeProjectileHitRequest(released.Receipt, actor.Revision, attack,
                new("finish-" + id, events.Revision, "encounter", NativeCombatEventOperation.Resolve, id,
                    EvidenceId: "result-" + id, Outcome: NativeCombatEventOutcome.Completed),
                damage, hit ? new(5, 0) : null);
            if (hit)
                Assert.Equal("invalid-input", engine.PlanProjectileHit(actor, events, health, magic,
                    receive with { AbilityDamage = new(2, 3) }, authority).Status);
            var result = engine.PlanProjectileHit(actor, events, health, magic, receive, authority);
            Assert.Equal("resolved", result.Status);
            Assert.Equal(hit, result.Attack!.Attack!.Hit);
            Assert.Equal(request.Weapon.OperationId, result.ConsumedReleaseOperationId);
            if (hit) Assert.Equal(15, result.Damage!.Health!.CurrentHitPoints);
            else Assert.Null(result.Damage);
            if (i == 2)
            {
                VerifyCompletedTechnique(catalog, engine, actor, paid, result.Events!, projectile: result, prefix: prefix);
                break;
            }
            events = result.Events!;
            var closed = Advance(new("close-" + id, events.Revision, "encounter", NativeCombatEventOperation.Close,
                id, EvidenceId: "closed-" + id));
            var completed = new NativeEquipmentCompletedChild(child, closed.ClosedEvent!, "close-" + id,
                "closed-" + id, Projectile: result);
            prefix.Add(completed);
            // Test fixture stands in for the actual owner-authorized physical
            // transition; this does not establish an automatic recovery action.
            item = item with { Revision = item.Revision + 2 };
            history.Add(new(released.Receipt, completed, "custody-" + id, item.Revision));
            Advance(new("resume-" + id, events.Revision, "encounter", NativeCombatEventOperation.Reevaluate,
                "declaration", EvidenceId: "current-" + id, Reevaluation: NativeCombatReevaluation.Continue));
        }
        Assert.Equal(2, actor.AttackSequences[0].Remaining);
        Assert.Equal(budget, actor.Budget);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void OrdinaryThrownReleaseReceivesHitOrMissWithoutSecondExpenditure(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("harpoon", 3,
            new NativeCraftingReference("item.harpoon", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 5m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.harpoon", 0, 10, 1,
            ProfileId: "thrown", DistanceFeet: 20);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("throw", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var release = new NativeThrownReleaseRequest("target", source,
            new("throw", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "throw", EvidenceId: "released"),
            new("encounter", "throw", "actor", holds.Revision, ["harpoon"], ["left"]),
            new(Guid.NewGuid(), "harpoon", item.Revision, "physical-harpoon"));
        NativeProjectileReleasePlan Begin(NativeThrownReleaseRequest r) =>
            engine.PlanThrownRelease(actor, events, training, item, holds, r, authority);
        Assert.Equal("stale-revision", Begin(release with { Weapon = release.Weapon with { ExpectedHoldingRevision = 2 } }).Status);
        Assert.Equal("out-of-range", Begin(release with { Source = source with { DistanceFeet = 61 } }).Status);
        var distant = Begin(release with { Source = source with { DistanceFeet = 21 } });
        Assert.Equal("resolved", distant.Status);
        Assert.True(distant.Receipt!.LongRange);
        Assert.Equal(release.Weapon, distant.Receipt.ThrownWeapon);
        Assert.Equal(0, distant.Activity!.AttackSequences[0].Remaining);
        var distantHealth = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var distantMagic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var distantTarget = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var distantMapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                distantHealth.OwnerId, distantHealth.Revision));
        var distantAttack = new NativeVerifiedCombatAttackRequest("encounter", "throw", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, 2, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var distantRoll = engine.PlanReleasedRangedRoll(distant.Activity, distantTarget, distant.Events!, 4, 4,
            new(distant.Receipt, distantMapping, distantTarget.Revision,
                new("effects", 4, "distance-roll", new("encounter", "distance-roll", "actor", NativeEquipmentTimedUseKind.Attack,
                    [], AttackTargetId: "target", HoldingId: item.HoldingId),
                    new("distance-checkpoint", distant.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                        "throw", EvidenceId: "distance-roll"), distant.Activity.Revision, Attack: distantAttack)), authority);
        Assert.Equal("ready-for-owner-commit", distantRoll.Status);
        Assert.Equal(NativeRollMode.Disadvantage, distantRoll.Roll!.Attack!.Attack!.RollMode);
        Assert.False(distantRoll.Roll.Attack.Attack.Hit);
        authority.ReleasedPrecisionHistory = distantRoll;
        var distantOutcome = new NativeProjectileHitRequest(distant.Receipt, distant.Activity.Revision,
            distantRoll.Roll.CommittedAttack!, new("distance-finish", distantRoll.Roll.Events!.Revision, "encounter",
                NativeCombatEventOperation.Resolve, "throw", EvidenceId: "distance-result",
                Outcome: NativeCombatEventOutcome.Completed), HistoricalRangedRollReceiptId: "distance-roll");
        var distantReceived = engine.PlanProjectileHit(distant.Activity, distantRoll.Roll.Events, distantHealth, distantMagic,
            distantOutcome, authority);
        Assert.Equal("resolved", distantReceived.Status);
        Assert.Equal(release.Weapon.OperationId, distantReceived.ConsumedReleaseOperationId);
        Assert.Null(distantReceived.Damage);
        authority.ReleasedPrecisionHistory = null;
        var denied = engine.PlanThrownRelease(actor, events, training, item, holds, release, new TechniqueAttackAuthority(false));
        Assert.Null(denied.Receipt);
        Assert.Null(denied.Activity);
        var launched = Begin(release);
        Assert.Equal("resolved", launched.Status);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        Assert.Equal(0, launched.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(release.Weapon, launched.Receipt!.ThrownWeapon);
        Assert.Null(launched.Receipt.Ammunition);
        Assert.Null(launched.Receipt.SharedDelivery);
        actor = launched.Activity;
        events = launched.Events!;
        Assert.Equal("invalid-timing", Begin(release with {
            Commitment = release.Commitment with { ExpectedRevision = actor.Revision },
            Checkpoint = release.Checkpoint with { ExpectedRevision = events.Revision } }).Status);
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "throw", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 2, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var request = new NativeProjectileHitRequest(launched.Receipt, actor.Revision, attack,
            new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "throw",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed));
        NativeProjectileHitPlan Settle(NativeProjectileHitRequest r) =>
            engine.PlanProjectileHit(actor, events, health, magic, r, authority);
        Assert.Equal("invalid-input", Settle(request with { Release = request.Release with { ThrownWeapon = null } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Release = request.Release with {
            SharedDelivery = new("prior", Guid.NewGuid(), Guid.NewGuid()) } }).Status);
        var miss = Settle(request);
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Attack!.Attack!.Hit);
        Assert.Null(miss.Damage);
        Assert.Equal(release.Weapon.OperationId, miss.ConsumedReleaseOperationId);
        var hit = attack with { FirstDie = 15 };
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "target", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 6,
                Attack: hit, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var result = Settle(request with { Attack = hit, Damage = damage });
        Assert.Equal("resolved", result.Status);
        Assert.Equal(14, result.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(release.Weapon.OperationId, result.ConsumedReleaseOperationId);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
        events = result.Events!;
        Assert.Equal("invalid-timing", Settle(request with { Resolution = request.Resolution with {
            ExpectedRevision = events.Revision } }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void ReleasedDeadeyeUsesActualProjectileOrThrownReceiptWithoutRepeatingRelease(string policy, bool thrown)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = thrown ? new NativeVerifiedEquipmentItem("harpoon", 3, Ref("item.harpoon"), 0, 5m, true) :
            new NativeVerifiedEquipmentItem("crossbow", 3, Ref("item.crossbow"), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest(thrown ? "equipment.weapon.harpoon" : "equipment.weapon.crossbow",
            0, 10, 1, ProfileId: thrown ? "thrown" : "projectile", DistanceFeet: 20);
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        const string trait = "trait.equipment.deadeye";
        var events = new NativeCombatEventState("encounter", 2, [
            new(new("shot", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before),
            new(new("declare", "actor", trait, NativeCombatEventKind.TriggeredEffect, "declaration-evidence",
                NativeCombatTriggerKind.Event, "shot", NativeCombatEventPhase.Before, "opening"), NativeCombatEventPhase.Before)]);
        var ctx = new NativeEquipmentMasteryContext("actor", "turn", Guid.NewGuid(), "declare", "shot", "target",
            NativeEquipmentMasteryPhase.BeforeAttackRoll, true, [], ExistingCriticalThreshold: 20);
        var declaration = engine.PlanPrecisionCommitment(actor, events, trained, item,
            new(trait, ctx, source, actor.Revision, new("declare-commit", events.Revision, "encounter",
                NativeCombatEventOperation.Resolve, "declare", EvidenceId: "declared",
                Outcome: NativeCombatEventOutcome.Completed), []), authority);
        Assert.Equal("resolved", declaration.Status);
        var closed = NativeCombatEventResolution.Plan(declaration.Events!, new("close", declaration.Events!.Revision,
            "encounter", NativeCombatEventOperation.Close, "declare", EvidenceId: "closed"), authority).State!;
        events = NativeCombatEventResolution.Plan(closed, new("resume", closed.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "shot", EvidenceId: "current",
            Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
        var precision = new NativeEquipmentPrecisionEvidence([declaration.Grant!.Use], [declaration.Grant]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var occupation = new NativeGrappleEquipmentUse("encounter", "shot", "actor", holds.Revision, [item.HoldingId], ["left"]);
        var pay = new NativeCombatActivityCommand("shot", actor.Revision, "encounter", "actor", "turn", "weapon",
            NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence");
        var checkpoint = new NativeCombatEventCommand("release", events.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "shot", EvidenceId: "released");
        var operation = Guid.NewGuid();
        var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", operation,
            new(item.HoldingId, item.Revision, item.Definition, Ref("item.arrow"), 1, true), AttackEventId: "shot");
        NativeProjectileReleasePlan Release(NativeEquipmentPrecisionEvidence evidence) => thrown
            ? engine.PlanThrownRelease(actor, events, trained, item, holds,
                new("target", source, pay, checkpoint, occupation,
                    new(operation, item.HoldingId, item.Revision, "physical"), Precision: evidence), authority)
            : engine.PlanProjectileRelease(actor, events, trained, item, holds,
                new("target", source, ammo, pay, checkpoint, occupation, Precision: evidence), authority);
        Assert.Equal("invalid-input", Release(precision with { Grants = [declaration.Grant with { TargetId = "wrong" }] }).Status);
        var paid = Release(precision);
        Assert.Equal("resolved", paid.Status);
        Assert.Equal(declaration.Grant, paid.Receipt!.Precision);
        Assert.Equal(0, paid.Activity!.AttackSequences[0].Remaining);
        actor = paid.Activity;
        events = paid.Events!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "shot", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var roll = new NativeCombatTimedRollRequest("effects", 4, "roll",
            new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target", HoldingId: item.HoldingId),
            new("roll-commit", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "shot", EvidenceId: "roll"),
            actor.Revision, Attack: attack);
        var request = new NativeReleasedPrecisionRollRequest(paid.Receipt, mapping, target.Revision, roll);
        NativeReleasedPrecisionRollPlan Roll(NativeReleasedPrecisionRollRequest r) =>
            engine.PlanReleasedPrecisionRoll(actor, target, events, 4, 4, r, authority);
        var critical = Roll(request with { Roll = roll with { Attack = attack with { FirstDie = 19 } } });
        Assert.Equal("ready-for-owner-commit", critical.Status);
        Assert.Equal("critical-resolution-required", critical.Roll!.Attack!.Status);
        var better = Roll(request with { Roll = roll with { Attack = attack with { CriticalThreatMinimum = 18 } } });
        Assert.Equal(18, better.Roll!.CommittedAttack!.CriticalThreatMinimum);
        Assert.Equal("duplicate-event", Roll(request with { Roll = roll with {
            Checkpoint = roll.Checkpoint with { CommandId = "declare" } } }).Status);
        authority.ReceivePrecision = false;
        Assert.Equal("owner-transaction-unavailable", Roll(request).Status);
        authority.ReceivePrecision = true;
        var actual = Roll(request);
        Assert.Equal("ready-for-owner-commit", actual.Status);
        Assert.DoesNotContain(actual.Envelope!.Revisions, x => x.Domain == "equipment-holding" || x.Domain == "holding");
        Assert.Equal(19, actual.Roll!.CommittedAttack!.CriticalThreatMinimum);
        var hit = actual.Roll.CommittedAttack;
        events = actual.Roll.Events!;
        var damage = new NativeCombatHealthSettlementRequest(new("encounter", "damage", "weapon", "target",
            health.OwnerId, health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint,
            NativeDamageOriginKind.Attack, 5, Attack: hit, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var outcome = new NativeProjectileHitRequest(paid.Receipt, actor.Revision, hit,
            new("finish", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "shot",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed), damage, HistoricalPrecisionRollReceiptId: "roll");
        NativeProjectileHitPlan Finish(NativeProjectileHitRequest r) =>
            engine.PlanProjectileHit(actor, events, health, magic, r, authority);
        Assert.Equal("unauthorized", Finish(outcome).Status);
        authority.ReleasedPrecisionHistory = actual;
        Assert.Equal("invalid-input", Finish(outcome with { Attack = hit with { CriticalThreatMinimum = 20 } }).Status);
        Assert.Equal("invalid-timing", Finish(outcome with { HistoricalPrecisionRollReceiptId = "released" }).Status);
        var received = Finish(outcome);
        Assert.Equal("resolved", received.Status);
        Assert.Equal(operation, received.ConsumedReleaseOperationId);
        Assert.Equal(15, received.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(0, actor.AttackSequences[0].Remaining);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, true, false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, true, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, false, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, false, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, false, false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, false, false)]
    public void ReleasedCrossbowConsumesCloseQuartersOnlyForExactQualifiedAttack(
        string policy, bool trained, bool longRange, bool unrelatedDisadvantage)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = trained
            ? engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")))
            : engine.Resolve(f.Request());
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("crossbow", 3, Ref("item.crossbow"), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow",
            0, 10, 1, DistanceFeet: longRange ? 40 : 20);
        var ammunition = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, Ref("item.arrow"), 1, true), AttackEventId: "shot");
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("shot", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var release = new NativeProjectileReleaseRequest("target", source, ammunition,
            new("shot", actor.Revision, "encounter", "actor", "turn", "weapon",
                NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "shot", EvidenceId: "fired"),
            new("encounter", "shot", "actor", grapples.Revision, [item.HoldingId], ["left"]));
        var paid = engine.PlanProjectileRelease(actor, events, projection, item, grapples, release, authority);
        Assert.Equal("resolved", paid.Status);
        Assert.Equal(trained, paid.Receipt!.CloseQuartersCombatQualified);
        Assert.Equal(trained ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Nonproficient,
            paid.Receipt.Qualification);
        Assert.Equal(longRange, paid.Receipt.LongRange);
        Assert.Equal(1, paid.Receipt.Ammunition!.ProjectilesExpended);
        Assert.Equal(0, paid.Activity!.AttackSequences[0].Remaining);
        Assert.Equal("out-of-range", engine.PlanProjectileRelease(actor, events, projection, item, grapples,
            release with { Source = source with { DistanceFeet = 121 } }, authority).Status);
        var disadvantage = !trained || longRange || unrelatedDisadvantage;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "shot", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                trained ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Nonproficient),
            15, disadvantage ? 2 : null, NativeDefenseProfile.Normal, new Dictionary<string, int>(),
            PositionFacts: new(RangedPenalties: new(HostileMeleeThreat: true)),
            DisadvantageGranted: unrelatedDisadvantage);
        var adjusted = NativeEquipmentQualifications.ComposeReleasedRangedPenalties(paid.Receipt, attack)!;
        Assert.NotNull(adjusted);
        Assert.Equal(trained, adjusted.PositionFacts!.RangedPenalties!.SuppressCloseRangePenalty);
        Assert.Equal(longRange, adjusted.PositionFacts.RangedPenalties.LongRange);
        Assert.Equal(unrelatedDisadvantage, adjusted.DisadvantageGranted);
        Assert.Null(NativeEquipmentQualifications.ComposeReleasedRangedPenalties(paid.Receipt,
            attack with { DefenderId = "other" }));
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        var rollRequest = new NativeReleasedPrecisionRollRequest(paid.Receipt, mapping, target.Revision,
            new("effects", 4, "roll", new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack,
                [], AttackTargetId: "target", HoldingId: item.HoldingId),
                new("roll-checkpoint", paid.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "shot", EvidenceId: "roll"), paid.Activity.Revision, Attack: attack));
        var incorrect = attack with { Training = attack.Training with { WeaponQualification = trained
            ? NativeCombatWeaponQualification.Nonproficient : NativeCombatWeaponQualification.Proficient } };
        Assert.Equal("qualification-required", engine.PlanReleasedRangedRoll(paid.Activity, target, paid.Events!, 4, 4,
            rollRequest with { Roll = rollRequest.Roll with { Attack = incorrect } }, authority).Status);
        authority.ReceivePrecision = false;
        Assert.Equal("owner-transaction-unavailable", engine.PlanReleasedRangedRoll(paid.Activity, target,
            paid.Events!, 4, 4, rollRequest, authority).Status);
        authority.ReceivePrecision = true;
        var actual = engine.PlanReleasedRangedRoll(paid.Activity, target, paid.Events!, 4, 4, rollRequest, authority);
        Assert.Equal("ready-for-owner-commit", actual.Status);
        var roll = actual.Roll!;
        Assert.Equal(disadvantage ? NativeRollMode.Disadvantage : NativeRollMode.Normal, roll.Attack!.Attack!.RollMode);
        Assert.Equal(20, roll.CommittedAttack!.CriticalThreatMinimum);
        Assert.Equal(adjusted.PositionFacts, roll.CommittedAttack.PositionFacts);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var hit = roll.CommittedAttack!;
        NativeCombatHealthSettlementRequest? damage = disadvantage ? null :
            new(new("encounter", "damage", "weapon", "target", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 6,
                Attack: hit, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), magic.ScopeId, magic.Revision, []);
        var outcome = new NativeProjectileHitRequest(paid.Receipt, paid.Activity.Revision, hit,
            new("finish", roll.Events!.Revision, "encounter", NativeCombatEventOperation.Resolve, "shot",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed), damage, HistoricalRangedRollReceiptId: "roll");
        Assert.Equal("unauthorized", engine.PlanProjectileHit(paid.Activity, roll.Events, health, magic, outcome, authority).Status);
        authority.ReleasedPrecisionHistory = actual;
        Assert.Equal("qualification-required", engine.PlanProjectileHit(paid.Activity, roll.Events, health, magic,
            outcome with { Attack = hit with { Training = incorrect.Training } }, authority).Status);
        Assert.Equal("invalid-timing", engine.PlanProjectileHit(paid.Activity, roll.Events, health, magic,
            outcome with { HistoricalRangedRollReceiptId = "wrong" }, authority).Status);
        if (trained || longRange)
            Assert.Equal("invalid-timing", engine.PlanProjectileHit(paid.Activity, roll.Events, health, magic,
                outcome with { HistoricalRangedRollReceiptId = null }, authority).Status);
        if (trained)
            Assert.Equal("invalid-input", engine.PlanProjectileHit(paid.Activity, roll.Events, health, magic,
                outcome with { Attack = attack }, authority).Status);
        var received = engine.PlanProjectileHit(paid.Activity, roll.Events, health, magic, outcome, authority);
        Assert.Equal("resolved", received.Status);
        Assert.Equal(ammunition.OperationId, received.ConsumedReleaseOperationId);
        Assert.Equal(!disadvantage, received.Attack!.Attack!.Hit);
        Assert.Equal(0, paid.Activity.AttackSequences[0].Remaining);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryProjectileReleasePaysOnceBeforeHitOrMissAndPreservesExactAmmunitionReceipt(bool loaded)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = loaded ? new NativeVerifiedEquipmentItem("crossbow", 3, Ref("item.crossbow"), -1, 3m, true) :
            new NativeVerifiedEquipmentItem("bow", 2, Ref("item.bow"), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest(loaded ? "equipment.weapon.crossbow" : "equipment.weapon.bow",
            0, 10, loaded ? 1 : 2, DistanceFeet: 20);
        var ammunition = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, loaded ? Ref("item.arrow") : null,
                loaded ? 1 : 0, loaded),
            loaded ? null : new("supply", 1, Ref("item.arrow"), 3, true), AttackEventId: "shot");
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("shot", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var pay = new NativeCombatActivityCommand("shot", actor.Revision, "encounter", "actor", "turn",
            "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence");
        var release = new NativeProjectileReleaseRequest("target", source, ammunition, pay,
            new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "shot", EvidenceId: "fired"),
            new("encounter", "shot", "actor", 0, loaded ? [item.HoldingId] : [item.HoldingId, "supply"],
                loaded ? ["left"] : ["left", "right"]));
        var launched = engine.PlanProjectileRelease(actor, events, training, item, grapples, release, authority);
        Assert.Equal("resolved", launched.Status);
        Assert.Equal(0, launched.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        Assert.Equal(1, launched.Receipt!.Ammunition.ProjectilesExpended);
        Assert.Equal(loaded ? 0L : 1L, launched.Receipt.Ammunition.SupplyConsumed);
        Assert.Equal(0, launched.Receipt.Ammunition.After!.LoadedQuantity);
        Assert.Equal(NativeCombatEventPhase.During, launched.Events!.Stack[^1].Phase);
        Assert.Equal("invalid-ammunition-context", engine.PlanProjectileRelease(actor, events, training, item, grapples,
            release with { Ammunition = ammunition with { OperationAlreadyCommitted = true } }, authority).Status);
        var occupied = grapples with { Holds = [new("hold", "actor", "other", "left")] };
        var blocked = engine.PlanProjectileRelease(actor, events, training, item, occupied, release, authority);
        Assert.Equal("unavailable", blocked.Status);
        Assert.Null(blocked.Receipt);
        Assert.Null(blocked.Activity);
        Assert.Equal("invalid-timing", engine.PlanProjectileRelease(launched.Activity, launched.Events, training, item,
            grapples, release with { Commitment = pay with { ExpectedRevision = launched.Activity.Revision },
                Checkpoint = release.Checkpoint with { ExpectedRevision = launched.Events.Revision } }, authority).Status);
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "shot", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                0, 0, NativeCombatWeaponQualification.Proficient), 2, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var request = new NativeProjectileHitRequest(launched.Receipt, launched.Activity.Revision, attack,
            new("complete", launched.Events.Revision, "encounter", NativeCombatEventOperation.Resolve, "shot",
                EvidenceId: "outcome", Outcome: NativeCombatEventOutcome.Completed));
        NativeProjectileHitPlan Plan(NativeProjectileHitRequest r) =>
            engine.PlanProjectileHit(launched.Activity, launched.Events, health, magic, r, authority);
        var miss = Plan(request);
        Assert.Equal("resolved", miss.Status);
        Assert.False(miss.Attack!.Attack!.Hit);
        Assert.Null(miss.Damage);
        Assert.Equal(ammunition.OperationId, miss.ConsumedReleaseOperationId);
        var hit = attack with { FirstDie = 15 };
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "target", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 6,
                Attack: hit, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var resolved = Plan(request with { Attack = hit, Damage = damage });
        Assert.Equal("resolved", resolved.Status);
        Assert.Equal(14, resolved.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(ammunition.OperationId, resolved.ConsumedReleaseOperationId);
        Assert.Equal(0, launched.Activity.AttackSequences[0].Remaining);
        Assert.Equal(NativeCombatEventPhase.After, resolved.Events!.Stack[^1].Phase);
        Assert.Equal("damage-required", Plan(request with { Attack = hit }).Status);
        Assert.Equal("invalid-input", Plan(request with { Attack = hit with { DefenderId = "other" }, Damage = damage }).Status);
        Assert.Equal("invalid-timing", engine.PlanProjectileHit(launched.Activity, resolved.Events, health, magic,
            request with { Resolution = request.Resolution with { ExpectedRevision = resolved.Events.Revision } }, authority).Status);
        var denied = engine.PlanProjectileHit(launched.Activity, launched.Events, health, magic, request,
            new TechniqueAttackAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.ConsumedReleaseOperationId);
        Assert.Null(denied.Events);

        var roll = NativeCombatTimedRoll.Plan(f.Catalog, launched.Activity, launched.Events, 4,
            new("effects", 4, "roll", new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack,
                [], AttackTargetId: "target", HoldingId: item.HoldingId),
                new("roll-checkpoint", launched.Events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "shot", EvidenceId: "roll"), launched.Activity.Revision, Attack: hit), new TimedRollAuthority());
        Assert.Equal("ready-for-owner-commit", roll.Status);
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", actor.Budget.PolicyId).State!;
        var context = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.complex", "size.medium"), new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        var current = new NativeCombatHealthExecutionState(health, magic,
            new("encounter", f.Catalog.RulesetId, f.Catalog.Fingerprint, 0, []), grapples, roll.Events!, [launched.Activity, target]);
        var composed = new NativeEquipmentHitExecutionRequest(context, 4, "roll", Projectile: request with {
            Attack = roll.CommittedAttack!, Resolution = request.Resolution with { ExpectedRevision = roll.Events!.Revision },
            Damage = damage with { Damage = damage.Damage with { Attack = roll.CommittedAttack } } });
        var received = engine.PlanHitExecution(current, 4, composed, authority);
        Assert.Equal("ready-for-owner-commit", received.Status);
        Assert.Equal(14, received.Health!.Health!.CurrentHitPoints);
        Assert.Equal(ammunition.OperationId, received.ConsumedReleaseOperationId);
        Assert.Null(received.ConsumedMeleeCommitmentId);
        Assert.DoesNotContain("release", received.Health.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("roll", received.Health.Envelope.NewReceiptIds);
        Assert.Equal(0, launched.Activity.AttackSequences[0].Remaining);
        Assert.Equal(1, launched.Receipt.Ammunition.ProjectilesExpended);
        authority.AllowHitReceive = false;
        var rejected = engine.PlanHitExecution(current, 4, composed, authority);
        Assert.Equal("owner-transaction-unavailable", rejected.Status);
        Assert.Null(rejected.Health);
        Assert.Null(rejected.ConsumedReleaseOperationId);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void ReloadCommitsAuthoredPaymentAndExactSupplyTransfer(string policy, bool rapid)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("loader", 3, Ref("item.action-loader"), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.action-loader", 0, 10, 2);
        var context = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0),
            new("supply", 1, Ref("item.arrow"), 3, true));
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("reload", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var request = new NativeEquipmentReloadRequest(source, context, actor.Revision,
            new("complete", 1, "encounter", NativeCombatEventOperation.Resolve, "reload",
                EvidenceId: "loaded", Outcome: NativeCombatEventOutcome.Completed),
            new("encounter", "reload", "actor", 0, ["loader", "supply"], ["left", "right"]), UseRapidReload: rapid);
        var loaded = engine.PlanReload(actor, events, training, item, holds, request, authority);
        Assert.Equal("resolved", loaded.Status);
        Assert.Equal(rapid, loaded.Activity!.PrimaryActionAvailable);
        Assert.Equal(!rapid, loaded.Activity.ObjectInteractionAvailable);
        Assert.Equal(actor.Budget, loaded.Activity.Budget);
        Assert.Equal(2L, loaded.Ammunition!.SupplyConsumed);
        Assert.Equal(2, loaded.Ammunition.After!.LoadedQuantity);
        Assert.Equal(0, loaded.Ammunition.ProjectilesExpended);
        Assert.Equal(NativeCombatEventPhase.After, loaded.Events!.Stack[^1].Phase);
        Assert.Equal(0, context.Loaded.LoadedQuantity);
        var spent = actor with { PrimaryActionAvailable = false, ObjectInteractionAvailable = false };
        var denied = engine.PlanReload(spent, events, training, item, holds, request, authority);
        Assert.Equal("unavailable", denied.Status);
        Assert.Null(denied.Ammunition);
        Assert.Null(denied.Activity);
        Assert.Equal("unavailable", engine.PlanReload(actor, events, training, item,
            holds with { Holds = [new("hold", "actor", "other", "right")] }, request, authority).Status);
        Assert.Equal("invalid-ammunition-context", engine.PlanReload(actor, events, training, item, holds,
            request with { Ammunition = context with { OperationAlreadyCommitted = true } }, authority).Status);
        Assert.Equal("invalid-timing", engine.PlanReload(loaded.Activity, loaded.Events, training, item, holds,
            request with { ExpectedActivityRevision = loaded.Activity.Revision,
                Resolution = request.Resolution with { ExpectedRevision = loaded.Events.Revision } }, authority).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void SpeedLoaderCommitsReloadWithinOneProjectileReleaseWithoutAnotherPayment(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("crossbow", 3, Ref("item.crossbow"), -1, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow", 0, 10, 2, DistanceFeet: 20);
        var context = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0),
            new("supply", 1, Ref("item.arrow"), 3, true), CommittedMasteryUses: [], AttackEventId: "shot");
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), authority).State!;
        var events = new NativeCombatEventState("encounter", 1, [new(
            new("shot", "actor", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var request = new NativeProjectileReleaseRequest("target", source, context,
            new("shot", actor.Revision, "encounter", "actor", "turn", "weapon", NativeCombatActivityKind.IndividualAttack,
                NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            new("release", 1, "encounter", NativeCombatEventOperation.Provisional, "shot", EvidenceId: "fired"),
            new("encounter", "shot", "actor", 0, ["crossbow", "supply"], ["left", "right"]), UseSpeedLoader: true);
        var fired = engine.PlanProjectileRelease(actor, events, training, item, holds, request, authority);
        Assert.Equal("resolved", fired.Status);
        Assert.Equal(1, fired.Activity!.AttackSequences[0].Remaining);
        Assert.True(fired.Activity.ObjectInteractionAvailable);
        Assert.Equal(actor.Budget, fired.Activity.Budget);
        Assert.Equal(1L, fired.Receipt!.Ammunition.SupplyConsumed);
        Assert.Equal(1, fired.Receipt.Ammunition.ProjectilesExpended);
        Assert.Equal(0, fired.Receipt.Ammunition.After!.LoadedQuantity);
        var use = fired.Receipt.Ammunition.MasteryUse!;
        Assert.Equal("trait.equipment.speed-loader", use.TraitId);
        Assert.Equal("shot", use.OriginatingAttackId);
        Assert.Equal("ammunition-not-loaded", engine.PlanProjectileRelease(actor, events, training, item, holds,
            request with { UseSpeedLoader = false }, authority).Status);
        Assert.Equal("mastery-refresh-use-exhausted", engine.PlanProjectileRelease(actor, events, training, item, holds,
            request with { Ammunition = context with { OperationId = Guid.NewGuid(),
                CommittedMasteryUses = [use] } }, authority).Status);
        Assert.Equal("insufficient-reload-hands", engine.PlanProjectileRelease(actor, events, training, item, holds,
            request with { Source = source with { HandsUsed = 1 } }, authority).Status);
        var oneHanded = engine.PlanProjectileRelease(actor, events, training, item, holds,
            request with { Source = source with { HandsUsed = 1 }, UseSteadyLoader = true,
                Occupation = request.Occupation with { LimbIds = ["left"] } }, authority);
        Assert.Equal("resolved", oneHanded.Status);
        Assert.True(oneHanded.Receipt!.Ammunition.SteadyLoaderApplied);
        Assert.Equal(1L, oneHanded.Receipt.Ammunition.SupplyConsumed);
        Assert.Equal(1, oneHanded.Activity!.AttackSequences[0].Remaining);
        Assert.True(oneHanded.Activity.ObjectInteractionAvailable);
        Assert.Equal(actor.Budget, oneHanded.Activity.Budget);
    }

    [Theory]
    [InlineData(false, NativeActionBudgetExperiment.Independent)]
    [InlineData(false, NativeActionBudgetExperiment.SharedEndTurn)]
    [InlineData(true, NativeActionBudgetExperiment.Independent)]
    [InlineData(true, NativeActionBudgetExperiment.SharedEndTurn)]
    public void ProjectileTechniquesSettleOrderedTargetsWithIndependentOrSharedPhysicalExpenditure(bool piercing, string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("bow", 3, Ref("item.bow"), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        var authority = new TechniqueAttackAuthority();
        var pay = new TechniqueCommitmentAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        if (piercing)
            actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
                "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
                AttackCapacityGrants: [new("extra", 2)]), pay).State!;
        var trait = piercing ? "trait.equipment.piercing-shot" : "trait.equipment.hail-of-ammunition";
        var ctx = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("a", 40), new("b", 60)], [], AlignedDeliveryVerified: piercing);
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, training, item, source,
            new(trait, ctx, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["first", "second"], AttackSequenceId: piercing ? "sequence" : null), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = paid.Events!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var declared = paid.Technique!.Source!;
        var uses = new[] { paid.Technique.Use! };
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        NativeCombatEventState Advance(NativeCombatEventState e, NativeCombatEventCommand c)
        {
            var result = NativeCombatEventResolution.Plan(e, c, authority);
            Assert.Equal("resolved", result.Status);
            return result.State!;
        }
        NativeCombatEventState Open(NativeCombatEventState e, string id) =>
            Advance(e, new("open-" + id, e.Revision, "encounter", NativeCombatEventOperation.Open, id,
                new(id, "actor", trait, NativeCombatEventKind.Activity, "opening-" + id,
                    ParentId: "declaration", Timing: NativeCombatEventPhase.During)));
        NativeCombatEventCommand Release(string id) => new("release-" + id, events.Revision,
            "encounter", NativeCombatEventOperation.Provisional, id, EvidenceId: "fired-" + id);
        NativeProjectileReleaseRequest Request(NativeEquipmentTechniqueChild child, string[] prefix, long count, long supplyRevision, decimal distance)
        {
            var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
                new(item.HoldingId, item.Revision, item.Definition, null, 0),
                new("supply", supplyRevision, Ref("item.arrow"), count, true), AttackEventId: child.ChildEventId);
            return new(child.Step.TargetId, declared with { DistanceFeet = distance }, ammo,
                new(child.ChildEventId, actor.Revision, "encounter", "actor", "turn", trait,
                    NativeCombatActivityKind.IndividualAttack), Release(child.ChildEventId),
                new("encounter", child.ChildEventId, "actor", 0, ["bow", "supply"], ["left", "right"]),
                Technique: new(paid, child, prefix, uses));
        }
        NativeVerifiedCombatAttackRequest Attack(NativeEquipmentTechniqueChild child, int die) =>
            new("encounter", child.ChildEventId, "actor", child.Step.TargetId, trait,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                    3, 0, NativeCombatWeaponQualification.Proficient), die, null, NativeDefenseProfile.Normal,
                new Dictionary<string, int>());
        NativeCombatEventCommand Complete(string id) => new("complete-" + id, events.Revision,
            "encounter", NativeCombatEventOperation.Resolve, id, EvidenceId: "result-" + id,
            Outcome: NativeCombatEventOutcome.Completed);
        var first = paid.Children![0];
        events = Open(events, "first");
        var one = engine.PlanProjectileRelease(actor, events, training, item, holds,
            Request(first, [], 3, 1, 40), authority);
        Assert.Equal("resolved", one.Status);
        Assert.Equal(1L, one.Receipt!.Ammunition!.SupplyConsumed);
        actor = one.Activity!;
        events = one.Events!;
        var missed = engine.PlanProjectileHit(actor, events, health, magic,
            new(one.Receipt, actor.Revision, Attack(first, 2), Complete("first")), authority);
        Assert.Equal("resolved", missed.Status);
        Assert.False(missed.Attack!.Attack!.Hit);
        Assert.Equal(first, missed.ConsumedChild);
        var firstClosure = NativeCombatEventResolution.Plan(missed.Events!, new("close-first", missed.Events!.Revision, "encounter",
            NativeCombatEventOperation.Close, "first", EvidenceId: "closed-first"), authority);
        Assert.Equal("resolved", firstClosure.Status);
        events = firstClosure.State!;
        events = Advance(events, new("reevaluate", events.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "current",
            Reevaluation: NativeCombatReevaluation.Continue));
        events = Open(events, "second");
        var second = paid.Children[1];
        item = item with { Revision = 4 }; // owner-verified same holding after expenditure
        var secondRequest = Request(second, ["first"], 2, 2, 60);
        secondRequest = secondRequest with { Technique = secondRequest.Technique! with {
            Prefix = new([new(first, firstClosure.ClosedEvent!, "close-first", "closed-first", Projectile: missed)])
        } };
        Assert.Equal("incomplete-procedure", engine.PlanProjectileRelease(actor, events, training, item, holds,
            secondRequest with { Technique = secondRequest.Technique! with { Prefix = null } }, authority).Status);
        NativeProjectileReleasePlan two;
        if (piercing)
        {
            Assert.Equal("adjudication-required", engine.PlanProjectileRelease(actor, events, training, item, holds,
                secondRequest, authority).Status);
            var follow = new NativeProjectileContinuationRequest(secondRequest.Technique!, one.Receipt, missed,
                60, Guid.NewGuid(), actor.Revision, Release("second"));
            Assert.Equal("invalid-input", engine.PlanProjectileContinuation(actor, events,
                follow with { ContinuationOperationId = one.Receipt.Ammunition.OperationId }, authority).Status);
            Assert.Equal("invalid-input", engine.PlanProjectileContinuation(actor, events,
                follow with { DistanceFeet = 121 }, authority).Status);
            Assert.Equal("unauthorized", engine.PlanProjectileContinuation(actor, events, follow,
                new TechniqueAttackAuthority(false)).Status);
            two = engine.PlanProjectileContinuation(actor, events, follow, authority);
            Assert.Equal("resolved", two.Status);
            Assert.Null(two.Receipt!.Ammunition);
            Assert.Equal(one.Receipt.Ammunition.OperationId, two.Receipt.SharedDelivery!.PhysicalOperationId);
            Assert.Equal(follow.ContinuationOperationId, two.Receipt.SharedDelivery.ContinuationOperationId);
        }
        else
        {
            Assert.Equal("invalid-child-order", engine.PlanProjectileRelease(actor, events, training, item, holds,
                secondRequest with { Technique = secondRequest.Technique! with { SettledChildEventIds = [] } }, authority).Status);
            Assert.Equal("unresolved-ammunition-supply", engine.PlanProjectileRelease(actor, events, training, item, holds,
                secondRequest with { Ammunition = secondRequest.Ammunition with
                    { Supply = secondRequest.Ammunition.Supply! with { AvailableQuantity = 0 } } }, authority).Status);
            two = engine.PlanProjectileRelease(actor, events, training, item, holds, secondRequest, authority);
            Assert.Equal("resolved", two.Status);
            Assert.Equal(1L, two.Receipt!.Ammunition!.SupplyConsumed);
            Assert.Equal(2L, two.Receipt.Ammunition.SupplyBefore!.AvailableQuantity);
            Assert.NotEqual(one.Receipt.Ammunition.OperationId, two.Receipt.Ammunition.OperationId);
        }
        actor = two.Activity!;
        events = two.Events!;
        var hit = Attack(second, 15);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage-second", trait, "b", health.OwnerId, health.Revision,
                f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 6,
                Attack: hit, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            magic.ScopeId, magic.Revision, []);
        var settlement = new NativeProjectileHitRequest(two.Receipt!, actor.Revision, hit, Complete("second"),
            damage, piercing ? new(6, 0) : null);
        if (piercing)
        {
            Assert.Equal("invalid-input", engine.PlanProjectileHit(actor, events, health, magic,
                settlement with { AbilityDamage = new(3, 3) }, authority).Status);
        }
        var terminal = engine.PlanProjectileHit(actor, events, health, magic, settlement, authority);
        Assert.Equal("resolved", terminal.Status);
        Assert.Equal(14, terminal.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(second, terminal.ConsumedChild);
        Assert.NotEqual(missed.ConsumedReleaseOperationId, terminal.ConsumedReleaseOperationId);
        Assert.False(actor.PrimaryActionAvailable);
        Assert.True(actor.ObjectInteractionAvailable);
        if (piercing) Assert.Equal(1, actor.AttackSequences[0].Remaining);
        else Assert.Empty(actor.AttackSequences);
        var secondClosure = NativeCombatEventResolution.Plan(terminal.Events!,
            new("close-second", terminal.Events!.Revision, "encounter",
                NativeCombatEventOperation.Close, "second", EvidenceId: "closed-second"), authority);
        Assert.Equal("resolved", secondClosure.Status);
        events = Advance(secondClosure.State!, new("reevaluate-second", secondClosure.State!.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "declaration", EvidenceId: "current-second",
            Reevaluation: NativeCombatReevaluation.Continue));
        NativeEquipmentCompletedChild[] history = [
            new(first, firstClosure.ClosedEvent!, "close-first", "closed-first", Projectile: missed),
            new(second, secondClosure.ClosedEvent!, "close-second", "closed-second", Projectile: terminal)];
        var request = new NativeEquipmentTechniqueCompletionRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            actor.Revision, paid, history,
            new("complete-parent", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "declaration", EvidenceId: "all-children-settled", Outcome: NativeCombatEventOutcome.Completed));
        NativeEquipmentTechniqueCompletionPlan Finish(NativeEquipmentTechniqueCompletionRequest r) =>
            engine.PlanTechniqueCompletion(actor, events, r, authority);
        Assert.Equal("incomplete-procedure", Finish(request with { Children = [history[0]] }).Status);
        Assert.Equal("invalid-child-order", Finish(request with { Children = [history[1], history[0]] }).Status);
        Assert.Equal("invalid-input", Finish(request with { Children = [
            history[0], history[1] with { Projectile = terminal with { ConsumedReleaseOperationId = null } }] }).Status);
        Assert.Equal("invalid-input", Finish(request with { Children = [
            history[0], history[1] with { Projectile = terminal with { ConsumedReleaseOperationId = Guid.Empty } }] }).Status);
        Assert.Equal("duplicate-event", Finish(request with { Children = [
            history[0], history[1] with { Projectile = terminal with {
                ConsumedReleaseOperationId = missed.ConsumedReleaseOperationId } }] }).Status);
        Assert.Equal("duplicate-event", Finish(request with { Checkpoint = request.Checkpoint with {
            EvidenceId = "closed-first" } }).Status);
        authority.ReceiveTechniqueCompletion = false;
        Assert.Equal("owner-transaction-unavailable", Finish(request).Status);
        authority.ReceiveTechniqueCompletion = true;
        var completed = Finish(request);
        Assert.Equal("ready-for-owner-commit", completed.Status);
        Assert.Equal(new[] { "complete-parent", "all-children-settled" }, completed.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            completed.Envelope.Revisions);
        events = completed.Events!;
        var closed = Finish(request with { Checkpoint = new("close-parent", events.Revision, "encounter",
            NativeCombatEventOperation.Close, "declaration", EvidenceId: "parent-closed") });
        Assert.Equal("ready-for-owner-commit", closed.Status);
        Assert.Equal(new[] { "close-parent", "parent-closed" }, closed.Envelope!.NewReceiptIds);
        Assert.Empty(closed.Events!.Stack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, 2, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, 15, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 15, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 20, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, 2, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 15, true)]
    public void ConcentratedProjectileReceivesOneReleaseAndOneUnescalatedDiceSet(string policy, int die, bool longRange)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("bow", 3, Ref("item.bow"), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        var pay = new TechniqueCommitmentAuthority();
        var authority = new TechniqueAttackAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), pay).State!;
        const string trait = "trait.equipment.concentrated-shot";
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", longRange ? 121 : 40)], [],
            OrdinaryAttackCommitment: new("sequence", ["ordinary-one", "ordinary-two"], true));
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, training, item, source,
            new(trait, context, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["child"], AttackSequenceId: "sequence"), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = paid.Events!;
        var child = Assert.Single(paid.Children!);
        events = NativeCombatEventResolution.Plan(events, new("open-child", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait, NativeCombatEventKind.Activity,
                "child-opening", ParentId: "declaration", Timing: NativeCombatEventPhase.During)), authority).State!;
        var holds = NativeGrappleResolution.Initialize("encounter");
        var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0),
            new("supply", 1, Ref("item.arrow"), 3, true), AttackEventId: "child");
        var release = new NativeProjectileReleaseRequest("target", paid.Technique!.Source! with { DistanceFeet = longRange ? 121 : 40 }, ammo,
            new("child", actor.Revision, "encounter", "actor", "turn", trait, NativeCombatActivityKind.IndividualAttack),
            new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "child", EvidenceId: "fired"),
            new("encounter", "child", "actor", 0, ["bow", "supply"], ["left", "right"]),
            Technique: new(paid, child, [], [paid.Technique.Use!]));
        var physical = engine.PlanProjectileRelease(actor, events, training, item, holds, release, authority);
        Assert.Equal("resolved", physical.Status);
        Assert.Equal(1L, physical.Receipt!.Ammunition!.SupplyConsumed);
        Assert.Equal(1, physical.Activity!.AttackSequences[0].Remaining);
        Assert.Equal(actor.Budget, physical.Activity.Budget);
        Assert.Equal("stale-revision", engine.PlanProjectileRelease(physical.Activity, physical.Events!, training,
            item, holds, release, authority).Status);
        actor = physical.Activity;
        events = physical.Events!;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "child", "actor", "target", trait,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), die, longRange ? 15 : null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var health = new NativeHealthState("owner", 5, 50, 40, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        Assert.Equal(longRange, physical.Receipt.LongRange);
        if (longRange)
        {
            var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
            var mapping = new NativeCombatTargetContext(f.Catalog.RulesetId, f.Catalog.Fingerprint, "encounter", "roster", 4,
                new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
                new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                    health.OwnerId, health.Revision));
            var roll = engine.PlanReleasedRangedRoll(actor, target, events, 4, 4,
                new(physical.Receipt, mapping, target.Revision,
                    new("effects", 4, "concentrated-roll", new("encounter", "concentrated-roll", "actor",
                        NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target", HoldingId: item.HoldingId),
                        new("roll-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                            "child", EvidenceId: "concentrated-roll"), actor.Revision, Attack: attack)), authority);
            Assert.Equal("ready-for-owner-commit", roll.Status);
            Assert.Equal(NativeRollMode.Disadvantage, roll.Roll!.Attack!.Attack!.RollMode);
            authority.ReleasedPrecisionHistory = roll;
            events = roll.Roll.Events!;
            attack = roll.Roll.CommittedAttack!;
        }
        var complete = new NativeCombatEventCommand("complete", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "child", EvidenceId: "result", Outcome: NativeCombatEventOutcome.Completed);
        int ability = attack.Training.AbilityModifier;
        int ordinary = die == 20 ? 12 : 5;
        var composition = new NativeConcentratedShotDamage(ordinary, ability, "piercing", [4],
            CriticalSupplementalDiceIndex: die == 20 ? 0 : null);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", trait, "target", health.OwnerId, health.Revision, f.Catalog.RulesetId,
                f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, ordinary + ability + 4,
                ApplicableDamageReduction: [2], Attack: attack, AttackDisposition: die == 20 ?
                    NativeDamageAttackDisposition.ResolvedCriticalHit : NativeDamageAttackDisposition.OrdinaryHit,
                CriticalEvidenceId: die == 20 ? "critical" : null), magic.ScopeId, magic.Revision, []);
        if (die == 20)
            damage = damage with { Damage = damage.Damage with {
                CriticalChain = new("encounter", "child", "actor", NativeCriticalRollScope.Attack,
                    false, false, 20, true, attack.CriticalThreatMinimum, [], "target"),
                TypedCritical = new(1, [new("piercing", [new(1, 8, [[4]])], ability, [new(8, [4])])]),
                DamageGroups = [new("piercing", [ordinary + ability + 4])]
            } };
        var request = new NativeProjectileHitRequest(physical.Receipt, actor.Revision, attack, complete,
            die == 2 ? null : damage, ConcentratedDamage: die == 2 ? null : composition,
            HistoricalRangedRollReceiptId: longRange ? "concentrated-roll" : null);
        NativeProjectileHitPlan Plan(NativeProjectileHitRequest r, TechniqueAttackAuthority? verifier = null) =>
            engine.PlanProjectileHit(actor, events, health, magic, r, verifier ?? authority);
        if (die == 2)
        {
            Assert.Equal("invalid-input", Plan(request with { ConcentratedDamage = composition }).Status);
            Assert.Equal("invalid-input", Plan(request with { Damage = damage }).Status);
        }
        else
        {
            Assert.Equal("invalid-input", Plan(request with { ConcentratedDamage = null }).Status);
            foreach (var invalid in new[] { composition with { SupplementalFaces = [4, 4] },
                composition with { SupplementalFaces = [9] }, composition with { SupplementalFaces = [0] },
                composition with { DamageType = "slashing" },
                composition with { AppliedAbilityModifier = ability + 1 } })
                Assert.Equal("invalid-input", Plan(request with { ConcentratedDamage = invalid }).Status);
            Assert.Equal("invalid-input", Plan(request with { Damage = damage with
                { Damage = damage.Damage with { IncomingDamage = damage.Damage.IncomingDamage + 4 } } }).Status);
            Assert.Equal("invalid-input", Plan(request with { AbilityDamage = new(ordinary, ability) }).Status);
            if (die == 20)
            {
                Assert.Equal("adjudication-required", Plan(request with {
                    ConcentratedDamage = composition with { CriticalSupplementalDiceIndex = null } }).Status);
                Assert.Equal("invalid-input", Plan(request with {
                    ConcentratedDamage = composition with { CriticalSupplementalDiceIndex = 1 } }).Status);
                Assert.Equal("invalid-input", Plan(request with { Damage = damage with { Damage = damage.Damage with {
                    TypedCritical = new(1, [new("piercing", [new(1, 8, [[8]])], ability, [])]) }
                } }).Status);
            }
        }
        Assert.Equal("unauthorized", Plan(request, new TechniqueAttackAuthority(false)).Status);
        var terminal = Plan(request);
        Assert.Equal("resolved", terminal.Status);
        Assert.Equal(die != 2, terminal.Attack!.Attack!.Hit);
        Assert.Equal(physical.Receipt.Ammunition.OperationId, terminal.ConsumedReleaseOperationId);
        Assert.Equal(child, terminal.ConsumedChild);
        if (die == 2) Assert.Null(terminal.Damage);
        else Assert.Equal(40 - (ordinary + ability + 4 - 2), terminal.Damage!.Health!.CurrentHitPoints);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        Assert.Equal(40, health.CurrentHitPoints);
        Assert.Equal("stale-revision", engine.PlanProjectileHit(actor, terminal.Events!, health, magic, request, authority).Status);
        VerifyCompletedTechnique(f.Catalog, engine, actor, paid, terminal.Events!, projectile: terminal);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, 2)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 15)]
    public void SuppressionReceivesOrdinaryHitOrMissAndConsumesOnlyAtExactDepartureAttackOrExpiry(string policy, int die)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        var item = new NativeVerifiedEquipmentItem("bow", 3, Ref("item.bow"), 0, 2m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2);
        var pay = new TechniqueCommitmentAuthority();
        var attackAuthority = new TechniqueAttackAuthority();
        var authority = new TimedAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), pay).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("sequence", actor.Revision, "encounter", "actor",
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 2)]), pay).State!;
        const string trait = "trait.equipment.suppressive-shot";
        var context = new NativeEquipmentTechniqueContext("actor", "turn", Guid.NewGuid(), "declaration",
            true, [new("target", 40)], [], OrdinaryAttackCommitment: new("sequence", ["ordinary-one"], true));
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("declaration", "actor", trait, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var paid = engine.PlanTechniqueCommitment(actor, events, training, item, source,
            new(trait, context, actor.Revision, new("commit", 1, "encounter", NativeCombatEventOperation.Provisional,
                "declaration", EvidenceId: "paid"), ["child"], AttackSequenceId: "sequence"), pay);
        Assert.Equal("resolved", paid.Status);
        actor = paid.Activity!;
        events = paid.Events!;
        var child = Assert.Single(paid.Children!);
        events = NativeCombatEventResolution.Plan(events, new("open-child", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "child", new("child", "actor", trait, NativeCombatEventKind.Activity,
                "child-opening", ParentId: "declaration", Timing: NativeCombatEventPhase.During)), authority).State!;
        var actualSource = paid.Technique!.Source! with { DistanceFeet = 40 };
        var ammo = new NativeEquipmentAmmunitionContext("actor", "turn", Guid.NewGuid(),
            new(item.HoldingId, item.Revision, item.Definition, null, 0),
            new("supply", 1, Ref("item.arrow"), 3, true), AttackEventId: "child");
        var release = engine.PlanProjectileRelease(actor, events, training, item, NativeGrappleResolution.Initialize("encounter"),
            new("target", actualSource, ammo, new("child", actor.Revision, "encounter", "actor", "turn", trait,
                NativeCombatActivityKind.IndividualAttack),
                new("release", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "child", EvidenceId: "fired"),
                new("encounter", "child", "actor", 0, ["bow", "supply"], ["left", "right"]),
                Technique: new(paid, child, [], [paid.Technique.Use!])), attackAuthority);
        Assert.Equal("resolved", release.Status);
        Assert.Equal(1L, release.Receipt!.Ammunition!.SupplyConsumed);
        actor = release.Activity!;
        events = release.Events!;
        var health = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        bool hit = die == 15;
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "child", "actor", "target", trait,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), die, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeCombatHealthSettlementRequest(new("encounter", "damage", trait, "target", health.OwnerId,
            health.Revision, f.Catalog.RulesetId, f.Catalog.Fingerprint, NativeDamageOriginKind.Attack, 7,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), magic.ScopeId, magic.Revision, []);
        var terminal = engine.PlanProjectileHit(actor, events, health, magic, new(release.Receipt, actor.Revision, attack,
            new("settle-child", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                EvidenceId: "terminal", Outcome: NativeCombatEventOutcome.Completed), hit ? damage : null), attackAuthority);
        Assert.Equal("resolved", terminal.Status);
        Assert.Equal(hit, terminal.Attack!.Attack!.Hit);
        if (hit) Assert.Equal(13, terminal.Damage!.Health!.CurrentHitPoints);
        else Assert.Null(terminal.Damage);
        events = NativeCombatEventResolution.Plan(terminal.Events!, new("open-outcome", terminal.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "outcome", new("outcome", "actor", trait, NativeCombatEventKind.TriggeredEffect,
                "outcome-evidence", NativeCombatTriggerKind.Event, "child", NativeCombatEventPhase.After, "terminal")), authority).State!;
        var deadline = new NativeEffectBoundary("actor", "next", NativeEffectBoundaryPhase.Start);
        var request = new NativeEquipmentSuppressionRequest(paid, child, new(release.Receipt, terminal),
            new("actor", "turn", Guid.NewGuid(), "outcome", "child", "target", 0, true, hit, hit, false,
                [paid.Technique.Use!], OrdinaryMissVerified: !hit, TargetAwareOfAttackVerified: true,
                VerifiedTargetFootprintId: "footprint"), actualSource, actor.Revision,
            new("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "outcome",
                EvidenceId: "done", Outcome: NativeCombatEventOutcome.Completed), "effect", 0, deadline);
        NativeEquipmentTimedMasteryPlan Settle(NativeEquipmentSuppressionRequest r, TimedAuthority? verifier = null) =>
            engine.PlanSuppression(actor, events, training, item, r, verifier ?? authority);
        Assert.Equal("mastery-technique-outcome-inapplicable", Settle(request with { Context = request.Context with {
            TargetAwareOfAttackVerified = false } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Context = request.Context with { Hit = !hit } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Projectile = request.Projectile with {
            Settlement = terminal with { ConsumedReleaseOperationId = Guid.NewGuid() } } }).Status);
        Assert.Equal("invalid-input", Settle(request with { Deadline = deadline with { OccurrenceId = "turn" } }).Status);
        Assert.Equal("unauthorized", Settle(request, new TimedAuthority(false)).Status);
        var result = Settle(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(actor, result.Activity);
        Assert.Equal(1, actor.AttackSequences[0].Remaining);
        var effect = result.Occurrence!;
        Assert.Equal("footprint", effect.ReleaseFootprintId);
        Assert.Equal("mastery-operation-replayed", Settle(request with { Context = request.Context with {
            CommittedUses = [paid.Technique.Use!, effect.Use] } }).Status);
        NativeEquipmentTimedObservation Observe(NativeEquipmentTimedOccurrence o, NativeEffectCriterionState state) =>
            new(o, new("encounter", "use", 6, [new("mastery-deadline", state, "boundary", deadline)]));
        var duplicateUse = effect.Use with { OperationId = Guid.NewGuid(), EventId = "second-outcome" };
        var duplicate = effect with { Use = duplicateUse, ReleaseFootprintId = "other-footprint",
            Timing = effect.Timing with { Id = "duplicate", SourceOccurrenceId = duplicateUse.EventId,
                ActivationEventId = duplicateUse.EventId } };
        var use = new NativeEquipmentTimedUseRequest("encounter", "use", "target", NativeEquipmentTimedUseKind.Attack,
            [Observe(effect, NativeEffectCriterionState.Unsatisfied), Observe(duplicate, NativeEffectCriterionState.Unsatisfied)],
            AttackTargetId: "other");
        var applied = NativeEquipmentTimedUse.Plan(use, authority);
        Assert.True(applied.Disadvantage);
        Assert.Equal(new[] { "effect", "duplicate" }, applied.ConsumedOccurrenceIds);
        var guard = use with { Kind = NativeEquipmentTimedUseKind.VoluntaryMovement, AttackTargetId = null };
        Assert.Empty(NativeEquipmentTimedUse.Plan(guard, authority).ConsumedOccurrenceIds!);
        var moved = guard with { Kind = NativeEquipmentTimedUseKind.MovementDeparture,
            Departure = new(NativeCombatMovementCause.OwnMovementOrAction, "moved", ["footprint"]) };
        Assert.Equal("effect", Assert.Single(NativeEquipmentTimedUse.Plan(moved, authority).ConsumedOccurrenceIds!));
        Assert.Equal(2, NativeEquipmentTimedUse.Plan(moved with { Departure = moved.Departure! with {
            VacatedFootprintIds = ["footprint", "other-footprint"] } }, authority).ConsumedOccurrenceIds!.Count);
        foreach (var cause in new[] { NativeCombatMovementCause.CompelledUsingOwnMovementOrAction,
            NativeCombatMovementCause.ForcedDisplacement, NativeCombatMovementCause.Teleportation })
            Assert.Empty(NativeEquipmentTimedUse.Plan(moved with { Departure = moved.Departure! with {
                Cause = cause } }, authority).ConsumedOccurrenceIds!);
        Assert.Empty(NativeEquipmentTimedUse.Plan(moved with { Departure = moved.Departure! with {
            VacatedFootprintIds = [] } }, authority).ConsumedOccurrenceIds!);
        Assert.Equal("unauthorized", NativeEquipmentTimedUse.Plan(moved, new TimedAuthority(false)).Status);
        var expired = NativeEquipmentTimedUse.Plan(use with { Effects = [
            Observe(effect, NativeEffectCriterionState.Satisfied)] }, authority);
        Assert.False(expired.Disadvantage);
        Assert.Equal("effect", Assert.Single(expired.ExpiredOccurrenceIds!));
        Assert.Empty(expired.ConsumedOccurrenceIds!);
        VerifyCompletedTechnique(f.Catalog, engine, actor, paid, result.Events!, projectile: terminal, timed: result);
    }

    private class TimedRollAuthority(bool receive = true, bool allowEvent = true,
        bool allowEffects = true, bool allowRoll = true) : INativeCombatTimedRollAuthority
    {
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allowEffects;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allowEffects;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => allowRoll;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => allowRoll;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => receive;
    }

    private sealed class ActiveTraitRollOwner(
        Func<NativeActiveTraitRollScope, NativeActiveTraitRollEvidence?> load,
        bool receive = true) : TimedRollAuthority(receive), INativeActiveTraitRollAuthority
    {
        public NativeActiveTraitRollEvidence? LoadActiveTraitRoll(NativeActiveTraitRollScope scope) => load(scope);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TimedRollCommitsIndependentGrantsAndExactConsumptionAtActualAttack(string policy)
    {
        using var f = new Fixture();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var events = new NativeCombatEventState("encounter", 5,
            [new(new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "released")]);
        var deadline = new NativeEffectBoundary("other", "next", NativeEffectBoundaryPhase.Start);
        var sapUse = new NativeEquipmentMasteryUse(Guid.NewGuid(), "other", "turn", "trait.equipment.sap",
            "sap-event", "sword", 3, "origin", true, true);
        var sap = new NativeEquipmentTimedOccurrence(sapUse, NativeEquipmentMasteryEffect.NextAttackDisadvantage,
            "actor", null, null, new("sap", "encounter", sapUse.TraitId, sapUse.EventId, "actor", sapUse.EventId,
                0, [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]));
        var suppressionUse = sapUse with { OperationId = Guid.NewGuid(), TraitId = "trait.equipment.suppressive-shot",
            EventId = "suppress-event", OptionalAttackRider = false, OncePerRefresh = false,
            ParentActivationOperationId = Guid.NewGuid(), ConstituentStepIndex = 0 };
        var suppression = sap with { Use = suppressionUse,
            Effect = NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture,
            ReleaseFootprintId = "footprint", Timing = sap.Timing with { Id = "suppression",
                SourceId = suppressionUse.TraitId, SourceOccurrenceId = suppressionUse.EventId,
                ActivationEventId = suppressionUse.EventId } };
        NativeEquipmentTimedObservation Observe(NativeEquipmentTimedOccurrence o, NativeEffectCriterionState state) =>
            new(o, new("encounter", "roll", 6, [new("mastery-deadline", state, "boundary", deadline)]));
        var effects = new NativeEquipmentTimedUseRequest("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack,
            [Observe(sap, NativeEffectCriterionState.Unsatisfied), Observe(suppression, NativeEffectCriterionState.Unsatisfied)],
            AttackTargetId: "target", HoldingId: "bow");
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "actor", "target", "weapon",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>(), AdvantageGranted: true);
        var r = new NativeCombatTimedRollRequest("effect-owner", 4, "roll", effects,
            new("roll-checkpoint", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "attack", EvidenceId: "roll"), actor.Revision, Attack: attack);
        NativeCombatTimedRollPlan Plan(NativeCombatTimedRollRequest request, TimedRollAuthority? authority = null,
            long revision = 4) => NativeCombatTimedRoll.Plan(f.Catalog, actor, events, revision, request, authority ?? new());
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(NativeRollMode.Normal, result.Attack!.Attack!.RollMode);
        Assert.True(result.CommittedAttack!.AdvantageGranted);
        Assert.True(result.CommittedAttack.DisadvantageGranted);
        Assert.Equal(new[] { "sap", "suppression" }, result.Effects!.ConsumedOccurrenceIds);
        Assert.Equal("roll", result.Events!.Stack[^1].ProvisionalEvidenceId);
        Assert.Equal(new[] { "roll", "roll-checkpoint" }, result.Envelope!.NewReceiptIds);
        Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "effect-owner", 4, 5),
            result.Envelope.Revisions.Single(x => x.Domain == "timed-effects"));
        Assert.Equal(new NativeCombatExecutionRevision("activity", "actor", actor.Revision, actor.Revision),
            result.Envelope.Revisions.Single(x => x.Domain == "activity"));
        var disadvantaged = Plan(r with { Attack = attack with { AdvantageGranted = false, SecondDie = 6 } });
        Assert.Equal("ready-for-owner-commit", disadvantaged.Status);
        Assert.Equal(NativeRollMode.Disadvantage, disadvantaged.Attack!.Attack!.RollMode);
        Assert.Equal(6, disadvantaged.Attack.Attack.NaturalDie);
        var expired = Plan(r with { Attack = attack with { AdvantageGranted = false },
            Effects = effects with { Effects = [Observe(sap, NativeEffectCriterionState.Satisfied),
                Observe(suppression, NativeEffectCriterionState.Satisfied)] } });
        Assert.Equal("ready-for-owner-commit", expired.Status);
        Assert.Equal(2, expired.Effects!.ExpiredOccurrenceIds!.Count);
        Assert.Empty(expired.Effects.ConsumedOccurrenceIds!);
        Assert.False(expired.CommittedAttack!.DisadvantageGranted);
        void Rejected(string status, NativeCombatTimedRollPlan p)
        {
            Assert.Equal(status, p.Status);
            Assert.Null(p.Envelope);
            Assert.Null(p.Events);
            Assert.Null(p.Attack);
            Assert.Null(p.Effects);
        }
        // Actual non-equipment source, same existing effect owner, same
        // atomic roll receipt. A different source is not a synthetic weapon.
        var generic = new NativeActiveTraitRollObservation("trait.equipment.vex",
            new("other-vex", "encounter", "feature.fixture-vex", "feature-occurrence",
                "actor", "feature-activation", 0,
                [new("deadline", NativeEffectCriterionKind.FixedTime, Duration: 12)]),
            new("encounter", "roll", 6, []), RestrictedTargetId: "target");
        var combined = r with { Attack = attack with { AdvantageGranted = false } };
        ActiveTraitRollOwner Owner(params NativeActiveTraitRollObservation[] observations) =>
            new(scope => new(scope, observations));
        var shared = Plan(combined, Owner(generic));
        Assert.Equal("ready-for-owner-commit", shared.Status);
        Assert.Equal(NativeRollMode.Normal, shared.Attack!.Attack!.RollMode);
        Assert.Equal(new[] { "sap", "suppression", "other-vex" }, shared.Effects!.ConsumedOccurrenceIds);
        Assert.Equal(generic, Assert.Single(shared.Effects.ActiveTraitRollOccurrences!));
        Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "effect-owner", 4, 5),
            shared.Envelope!.Revisions.Single(v => v.Domain == "timed-effects"));
        var nonmatching = Plan(combined with { Attack = combined.Attack! with { SecondDie = 6 } },
            Owner(generic with { RestrictedTargetId = "other-target" }));
        Assert.Equal("ready-for-owner-commit", nonmatching.Status);
        Assert.Equal(NativeRollMode.Disadvantage, nonmatching.Attack!.Attack!.RollMode);
        Assert.DoesNotContain("other-vex", nonmatching.Effects!.ConsumedOccurrenceIds!);
        var ended = Plan(combined with { Attack = combined.Attack! with { SecondDie = 6 } },
            Owner(generic with { Timing = generic.Timing with { ElapsedWorldSeconds = 12 } }));
        Assert.Equal("ready-for-owner-commit", ended.Status);
        Assert.Equal("other-vex", Assert.Single(ended.Effects!.ExpiredOccurrenceIds!));
        Rejected("active-trait-roll-evidence-required", Plan(combined, new ActiveTraitRollOwner(_ => null)));
        Rejected("active-trait-roll-evidence-required", Plan(combined, Owner(generic, generic)));
        Rejected("active-trait-roll-evidence-required", Plan(combined,
            Owner(generic with { Occurrence = generic.Occurrence with { Id = "sap" } })));
        Rejected("active-trait-roll-evidence-required", Plan(combined,
            Owner(generic with { Occurrence = generic.Occurrence with { TargetId = "wrong" } })));
        Rejected("active-trait-roll-evidence-required", Plan(combined,
            new ActiveTraitRollOwner(scope => new(scope with { EffectRevision = 3 }, [generic]))));
        Rejected("owner-transaction-unavailable", Plan(combined,
            new ActiveTraitRollOwner(scope => new(scope, [generic]), receive: false)));
        var focused = generic with { TraitId = "trait.equipment.focused-strike",
            RestrictedTargetId = null, RestrictedSourceOccurrenceId = "actual-spell-source" };
        Rejected("active-trait-roll-evidence-required", Plan(combined, Owner(focused)));
        Assert.Equal(NativeRollMode.Normal, Plan(combined, new ActiveTraitRollOwner(scope =>
            new(scope, [focused], "actual-spell-source"))).Attack!.Attack!.RollMode);

        Rejected("stale-revision", Plan(r, revision: 5));
        Rejected("invalid-input", Plan(r with { Effects = effects with { AttackTargetId = "wrong" } }));
        Rejected("invalid-input", Plan(r with { Checkpoint = r.Checkpoint with { CommandId = "roll" } }));
        Rejected("owner-transaction-unavailable", Plan(r, new TimedRollAuthority(receive: false)));
        Rejected("unauthorized", Plan(r, new TimedRollAuthority(allowEvent: false)));
        Rejected("unauthorized", Plan(r, new TimedRollAuthority(allowEffects: false)));
        Rejected("unauthorized", Plan(r, new TimedRollAuthority(allowRoll: false)));
        Assert.Equal("released", events.Stack[^1].ProvisionalEvidenceId);
    }

    [Fact]
    public void TimedSaveDoesNotConsumeNextAttackEffectAndReceivesExactSave()
    {
        using var f = new Fixture();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("save", "actor", "spell", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var use = new NativeEquipmentMasteryUse(Guid.NewGuid(), "other", "turn", "trait.equipment.sap",
            "sap-event", "sword", 3, "origin", true, true);
        var deadline = new NativeEffectBoundary("other", "next", NativeEffectBoundaryPhase.Start);
        var o = new NativeEquipmentTimedOccurrence(use, NativeEquipmentMasteryEffect.NextAttackDisadvantage,
            "actor", null, null, new("sap", "encounter", use.TraitId, use.EventId, "actor", use.EventId,
                0, [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]));
        var effects = new NativeEquipmentTimedUseRequest("encounter", "roll", "actor",
            NativeEquipmentTimedUseKind.SavingThrow, [new(o, new("encounter", "roll", 1,
                [new("mastery-deadline", NativeEffectCriterionState.Unsatisfied, "boundary", deadline)]))],
            Ability: "dexterity");
        var save = new NativeVerifiedSavingThrowRequest("encounter", "save", "actor", "spell",
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "reflex", 10,
            new("dexterity", 2, 0, ExtendedSaveModifier: 1), 12, null, false, []);
        var r = new NativeCombatTimedRollRequest("effect-owner", 4, "roll", effects,
            new("checkpoint", 1, "encounter", NativeCombatEventOperation.Provisional, "save", EvidenceId: "roll"),
            actor.Revision, Save: save);
        var result = NativeCombatTimedRoll.Plan(f.Catalog, actor, events, 4, r, new TimedRollAuthority());
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.True(result.Save!.Succeeded);
        Assert.Equal(15, result.Save.Total);
        Assert.Empty(result.Effects!.ConsumedOccurrenceIds!);
        Assert.Empty(result.Effects.ExpiredOccurrenceIds!);
        Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "effect-owner", 4, 4),
            result.Envelope!.Revisions.Single(x => x.Domain == "timed-effects"));
        Assert.Equal("invalid-input", NativeCombatTimedRoll.Plan(f.Catalog, actor, events, 4,
            r with { Save = save with { FirstDie = null } }, new TimedRollAuthority()).Status);
    }

    private sealed class TimedActivityAuthority(bool receive = true, bool allowEvent = true,
        bool allowEffects = true, bool allowMovement = true) : INativeJumpExecutionAuthority, INativeMovementSpeedAuthority
    {
        public NativeMovementSpeedRequest? ExpectedSpeed { get; set; }
        public bool AuthorizesSpeed(NativeCatalogSnapshot c, NativeCombatActivityState a, long revision,
            NativeMovementSpeedRequest r) => allowMovement && ExpectedSpeed == r;
        public NativeJumpCheckHistory? JumpHistory { get; set; }
        public bool ReceiveJump { get; set; } = true;
        public bool Authorizes(NativeGrappleState s, NativeGrappleEquipmentUse r) => allowMovement;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => allowMovement;
        public bool Authorizes(NativePhysicalContestRequest r) => allowMovement;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allowMovement;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState s, NativeConditionOccurrenceSnapshot conditions,
            NativeCombatActivityState a, NativeGrappleEquipmentLossRequest r) => allowMovement;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeGrappleState g, long position, long effects, NativeJumpExecutionRequest r) => allowMovement;
        public NativeJumpCheckHistory? LoadCheck(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, NativeJumpExecutionRequest r) => JumpHistory;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeGrappleState g, long position, long effects, NativeJumpExecutionRequest r,
            NativeJumpExecutionPlan candidate) => receive && ReceiveJump;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allowEffects;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allowEffects;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand cp) => allowMovement;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, decimal speed) => allowMovement;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, NativeCombatTimedActivityPlan p) => receive;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r, NativeCombatTimedActivityPlan p) => receive;
    }

    private static NativeEquipmentTimedObservation TimedActivityEffect(string id, string trait,
        NativeEquipmentMasteryEffect effect, string recipient, string observation, bool expired = false,
        int? magnitude = null, string? footprint = null)
    {
        var boundary = new NativeEffectBoundary(trait == "pike-wall" ? recipient : "wielder",
            "next", trait == "pike-wall" ? NativeEffectBoundaryPhase.End : NativeEffectBoundaryPhase.Start);
        bool child = trait is "hamstring" or "reeling-blow" or "suppressive-shot";
        var use = new NativeEquipmentMasteryUse(Guid.NewGuid(), "wielder", "turn", "trait.equipment." + trait,
            "apply-" + id, "weapon", 3, "origin-" + id, !child && trait != "pike-wall", !child && trait != "pike-wall",
            ParentActivationOperationId: child ? Guid.NewGuid() : null, ConstituentStepIndex: child ? 0 : null);
        var timing = new NativeEffectTimingOccurrence(id, "encounter", use.TraitId, use.EventId,
            recipient, use.EventId, 0, [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: boundary)]);
        return new(new(use, effect, recipient, null, magnitude, timing, footprint),
            new("encounter", observation, 6, [new("mastery-deadline", expired ? NativeEffectCriterionState.Satisfied :
                NativeEffectCriterionState.Unsatisfied, "boundary", boundary)]));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void JumpUsesOrdinaryMovementAndHistoricalExceptionalCheckWithScopedPoleExtension(string policy)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var trained = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.training", "one")));
        var item = new NativeVerifiedEquipmentItem("pole", 3,
            new NativeCraftingReference("item.sword", f.Catalog.RulesetId, f.Catalog.Fingerprint), 0, 3m, true);
        var source = new NativeStandardEquipmentAttackRequest("equipment.weapon.sword", 0, 16, 1);
        var authority = new TimedActivityAuthority();
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter",
            "mover", "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var runEvents = new NativeCombatEventState("encounter", 1,
            [new(new("run", "mover", "movement", NativeCombatEventKind.Activity, "run-opening"), NativeCombatEventPhase.Before)]);
        var runScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effects", 4, []);
        var run = NativeCombatTimedActivity.PlanMovement(f.Catalog, mover, runEvents, 4,
            new(runScope, new("run", mover.Revision, "encounter", "mover", "turn", "movement",
                NativeCombatActivityKind.Move, MovementCost: 10, MovementLimit: 30),
                new("run-commit", runEvents.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "run", EvidenceId: "run-segment"), 30,
                new(NativeCombatMovementCause.OwnMovementOrAction, "run-segment", [])), authority);
        Assert.Equal("ready-for-owner-commit", run.Status);
        mover = run.Activity!;
        const string rule = "rule.jumping";
        var e = new NativeCombatEventState("encounter", 4,
            [new(new("jump", "mover", rule, NativeCombatEventKind.Activity, "jump-opening"), NativeCombatEventPhase.Before)]);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var movement = new NativeCombatTimedMovementRequest(runScope,
            new("jump", mover.Revision, "encounter", "mover", "turn", rule, NativeCombatActivityKind.Move,
                MovementCost: 16, MovementLimit: 30),
            new("commit", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "jump", EvidenceId: "jump-segment"),
            30, new(NativeCombatMovementCause.OwnMovementOrAction, "jump-segment", []));
        var geometry = new NativeJumpGeometry("positions", 5, true, true, new("run-segment", 10));
        var request = new NativeJumpExecutionRequest(NativeJumpKind.Long, 16, 16, geometry, movement, holds.Revision);
        NativeJumpExecutionPlan Plan(NativeJumpExecutionRequest r, NativeCombatEventState? current = null,
            NativeGrappleState? g = null, long pos = 5) =>
            engine.PlanJumpExecution(mover, current ?? e, g ?? holds, pos, 4, r, authority);
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(16m, result.AutomaticDistanceFeet);
        Assert.Equal(26m, result.Movement!.Activity!.MovementSpent);
        Assert.Equal(mover.Budget, result.Movement.Activity.Budget);
        Assert.Contains(new NativeCombatExecutionRevision("position", "positions", 5, 6), result.Envelope!.Revisions);
        Assert.DoesNotContain("run-segment", result.Envelope.NewReceiptIds);
        var committed = result.Movement!;
        var repeated = request with { Geometry = geometry with { ExpectedPositionRevision = 6 }, AttemptedFeet = 4,
            Movement = movement with { Movement = movement.Movement with {
                ExpectedRevision = committed.Activity!.Revision, MovementCost = 4 },
                Checkpoint = movement.Checkpoint with { ExpectedRevision = committed.Events!.Revision,
                    EvidenceId = "another-segment", CommandId = "another-commit" },
                Departure = movement.Departure with { EvidenceId = "another-segment" } } };
        Assert.Equal("invalid-timing", engine.PlanJumpExecution(committed.Activity!, committed.Events!, holds,
            6, 4, repeated, authority).Status);
        foreach (var (kind, feet, runUp, expected) in new (NativeJumpKind, decimal, NativeJumpRunUp?, decimal)[] {
            (NativeJumpKind.Long, 8m, null, 8m), (NativeJumpKind.High, 6m, geometry.RunUp, 6m),
            (NativeJumpKind.High, 3m, null, 3m) })
        {
            var jump = Plan(request with { Kind = kind, AttemptedFeet = feet, Geometry = geometry with { RunUp = runUp },
                Movement = movement with { Movement = movement.Movement with { MovementCost = feet } } });
            Assert.Equal("ready-for-owner-commit", jump.Status);
            Assert.Equal(expected, jump.AutomaticDistanceFeet);
            Assert.Equal(10m + feet, jump.Movement!.Activity!.MovementSpent);
        }
        Assert.Equal("stale-revision", Plan(request, pos: 6).Status);
        Assert.Equal("invalid-input", Plan(request with { Movement = movement with {
            Movement = movement.Movement with { MovementCost = 15 } } }).Status);
        Assert.Equal("adjudication-required", Plan(request with { Geometry = geometry with { StableLandingVerified = false } }).Status);
        var fallingRequest = request with { Geometry = geometry with {
            StableLandingVerified = false, ActualJumpFeet = 16, AdditionalConsequencesRequired = true,
            Consequence = new("verified-fall-procedure", "ledge-occurrence", "jump-segment") } };
        var handoff = Plan(fallingRequest);
        Assert.Equal("receiver-required", handoff.Status);
        Assert.Null(handoff.Envelope);
        Assert.Null(handoff.Movement);
        Assert.Equal("verified-fall-procedure", handoff.Consequence!.ProcedureId);
        Assert.Equal("ledge-occurrence", handoff.Consequence.SourceOccurrenceId);
        Assert.Equal("jump-segment", handoff.Consequence.PathEvidenceId);
        Assert.Equal(16m, handoff.Consequence.ActualJumpFeet);
        Assert.Equal(16m, handoff.Consequence.MovementCost);
        Assert.Equal(mover.Revision, handoff.Consequence.ExpectedActivityRevision);
        Assert.Equal("invalid-input", Plan(fallingRequest with { Geometry = fallingRequest.Geometry with {
            ActualJumpFeet = 17 } }).Status);
        Assert.Equal("invalid-input", Plan(fallingRequest with { Geometry = fallingRequest.Geometry with {
            Consequence = fallingRequest.Geometry.Consequence! with { PathEvidenceId = "other" } } }).Status);
        Assert.Equal("invalid-input", Plan(fallingRequest with { Geometry = fallingRequest.Geometry with {
            ActualJumpFeet = null } }).Status);

        Assert.Equal("check-required", Plan(request with { Geometry = geometry with { RunUp = null } }).Status);
        Assert.Equal(8m, NativeJumpResolution.Distance(NativeJumpKind.Long, 16, 9, 8).AutomaticDistanceFeet);
        Assert.Equal(18m, NativeJumpResolution.Distance(NativeJumpKind.Long, 16, 0, 9).ExceptionalCheckDc);
        Assert.Equal(6m, NativeJumpResolution.Distance(NativeJumpKind.High, 16, 10, 6).AutomaticDistanceFeet);
        Assert.Equal(28m, NativeJumpResolution.Distance(NativeJumpKind.High, 16, 10, 7).ExceptionalCheckDc);
        Assert.Equal(32m, NativeJumpResolution.Distance(NativeJumpKind.High, 16, 0, 4).ExceptionalCheckDc);
        Assert.Equal(2.5m, NativeJumpResolution.Distance(NativeJumpKind.High, 14, 0, 2).AutomaticDistanceFeet);
        Assert.Equal(14m, NativeJumpResolution.AchievableDistance(NativeJumpKind.Long, 10, 22, 12, 14));
        Assert.Equal(12m, NativeJumpResolution.AchievableDistance(NativeJumpKind.Long, 10, 22, 12, -1));
        Assert.Equal(22m, NativeJumpResolution.AchievableDistance(NativeJumpKind.Long, 10, 22, 12, 30));
        Assert.Equal(7.5m, NativeJumpResolution.AchievableDistance(NativeJumpKind.Long, 0, 12, 6, 15));
        Assert.Equal(3.5m, NativeJumpResolution.AchievableDistance(NativeJumpKind.High, 10, 6, 3, 14));
        Assert.Equal(1.875m, NativeJumpResolution.AchievableDistance(NativeJumpKind.High, 0, 4, 1.5m, 15));
        Assert.Equal(0m, NativeJumpResolution.Distance(NativeJumpKind.High, 1, 10, 1).AutomaticDistanceFeet);

        var pole = new NativeJumpPoleSource(trained, item, source,
            new("mover", "turn", Guid.NewGuid(), "jump", NativeEquipmentOperationalWindow.Jump, true, [],
                OrdinaryJumpPrerequisitesVerified: true),
            new("encounter", "jump", "mover", holds.Revision, ["pole"], ["hand"]));
        var extended = request with { AttemptedFeet = 20, Pole = pole, Movement = movement with {
            Movement = movement.Movement with { MovementCost = 20 } } };
        var vaulted = Plan(extended);
        Assert.Equal("ready-for-owner-commit", vaulted.Status);
        Assert.Equal(21m, vaulted.AutomaticDistanceFeet);
        Assert.Equal(30m, vaulted.Movement!.Activity!.MovementSpent);
        Assert.Contains(new NativeCombatExecutionRevision("equipment-holding", "pole", 3, 3), vaulted.Envelope!.Revisions);
        Assert.Equal("check-required", Plan(extended with { Pole = null }).Status);
        Assert.Equal("ineligible", Plan(extended with { Kind = NativeJumpKind.High }).Status);
        Assert.Equal("unavailable", Plan(extended, g: holds with { Holds = [
            new("occupied", "mover", "other", "hand")] }).Status);
        Assert.Equal("unavailable", Plan(extended with { Movement = extended.Movement with {
            Scope = runScope with { Effects = [] }, Movement = extended.Movement.Movement with { MovementCost = 21 } } }).Status);
        var wall = TimedActivityEffect("wall", "pike-wall", NativeEquipmentMasteryEffect.PreventVoluntaryMovement, "mover", "jump-segment");
        Assert.Equal("ineligible", Plan(extended with { Movement = extended.Movement with {
            Scope = runScope with { Effects = [wall] } } }).Status);

        var exceptional = extended with { Pole = null, AttemptedFeet = 18, Movement = movement with {
            Movement = movement.Movement with { MovementCost = 18 } } };
        foreach (bool success in new[] { true, false })
        {
            var check = new NativeCombatTimedAbilityCheckRequest(runScope,
                new("mover", "strength", success ? 15 : 8, null, []), rule, "check-roll", mover.Revision, 3,
                new("check-commit", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "jump", EvidenceId: "check-roll"),
                SkillId: "skill.jump");
            var actual = NativeCombatTimedAbilityCheck.Plan(f.Catalog, mover, e, 4, check, new TimedAbilityCheckAuthority());
            Assert.Equal("ready-for-owner-commit", actual.Status);
            authority.JumpHistory = new(check, actual);
            var current = actual.Events!;
            var adapted = exceptional with { HistoricalCheckReceiptId = "check-roll", Movement = exceptional.Movement with {
                Checkpoint = exceptional.Movement.Checkpoint with { ExpectedRevision = current.Revision } } };
            var received = Plan(adapted, current);
            Assert.Equal(success ? "ready-for-owner-commit" : "evidence-required", received.Status);
            Assert.Equal(18m, received.ExceptionalCheckDc);
            if (success)
            {
                Assert.Equal(28m, received.Movement!.Activity!.MovementSpent);
                Assert.DoesNotContain("check-roll", received.Envelope!.NewReceiptIds);
                Assert.DoesNotContain("check-commit", received.Envelope.NewReceiptIds);
                Assert.Equal("duplicate-event", Plan(adapted with { Movement = adapted.Movement with {
                    Checkpoint = adapted.Movement.Checkpoint with { CommandId = "check-commit" } } }, current).Status);
                authority.ReceiveJump = false;
                var refused = Plan(adapted, current);
                Assert.Equal("owner-transaction-unavailable", refused.Status);
                Assert.Null(refused.Envelope);
                authority.ReceiveJump = true;
            }
            else
            {
                Assert.Null(received.Envelope);
                Assert.Null(received.Movement);
                Assert.Equal(16m, received.AchievableDistanceFeet);
                var shorter = adapted with { Geometry = geometry with { ActualJumpFeet = 16 },
                    Movement = adapted.Movement with { Movement = adapted.Movement.Movement with { MovementCost = 16 } } };
                var landed = Plan(shorter, current);
                Assert.Equal("ready-for-owner-commit", landed.Status);
                Assert.Equal(16m, landed.AchievableDistanceFeet);
                Assert.Equal(26m, landed.Movement!.Activity!.MovementSpent);
                var falling = Plan(shorter with { Geometry = shorter.Geometry with { StableLandingVerified = false } }, current);
                Assert.Equal("adjudication-required", falling.Status);
                Assert.Equal(16m, falling.AchievableDistanceFeet);
                Assert.Null(falling.Envelope);
            }
            authority.JumpHistory = null;
            Assert.Equal("unauthorized", Plan(adapted, current).Status);
        }
        Assert.Equal(10m, mover.MovementSpent);
        Assert.Equal(NativeCombatEventPhase.Before, e.Stack[0].Phase);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TimedMovementCommitsEffectiveSpeedAndActualDepartureWithoutExtraCost(string policy)
    {
        using var f = new Fixture();
        var authority = new TimedActivityAuthority();
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter",
            "mover", "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("move", "mover", "movement", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var slow = TimedActivityEffect("slow", "slow", NativeEquipmentMasteryEffect.SpeedReduction, "mover", "segment",
            magnitude: 10);
        var suppression = TimedActivityEffect("suppression", "suppressive-shot",
            NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture, "mover", "segment", footprint: "original");
        var expired = TimedActivityEffect("expired", "sap", NativeEquipmentMasteryEffect.NextAttackDisadvantage,
            "mover", "segment", expired: true);
        var wall = TimedActivityEffect("wall", "pike-wall", NativeEquipmentMasteryEffect.PreventVoluntaryMovement,
            "mover", "segment");
        var half = TimedActivityEffect("half", "hamstring", NativeEquipmentMasteryEffect.HalfSpeed, "mover", "segment");
        var scope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effects", 4,
            [slow, suppression, expired]);
        var move = new NativeCombatActivityCommand("move", mover.Revision, "encounter", "mover", "turn",
            "movement", NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 20);
        var r = new NativeCombatTimedMovementRequest(scope, move, new("commit", e.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "move", EvidenceId: "segment"), 30,
            new(NativeCombatMovementCause.OwnMovementOrAction, "segment", ["original"]));
        NativeCombatTimedActivityPlan Plan(NativeCombatTimedMovementRequest request,
            TimedActivityAuthority? verifier = null, NativeCombatEventState? events = null, long rev = 4) =>
            NativeCombatTimedActivity.PlanMovement(f.Catalog, mover, events ?? e, rev, request, verifier ?? authority);
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(5m, result.Activity!.MovementSpent);
        Assert.Equal(20m, result.Effects!.Speed);
        Assert.Equal("suppression", Assert.Single(result.Effects.ConsumedOccurrenceIds!));
        Assert.Equal("expired", Assert.Single(result.Effects.ExpiredOccurrenceIds!));
        Assert.Equal(mover.Budget, result.Activity.Budget);
        Assert.Equal(new[] { "segment", "commit" }, result.Envelope!.NewReceiptIds);
        Assert.Equal("segment", result.Events!.Stack[^1].ProvisionalEvidenceId);
        Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "effects", 4, 5),
            result.Envelope.Revisions.Single(x => x.Domain == "timed-effects"));
        Assert.Empty(Plan(r with { Departure = r.Departure with { VacatedFootprintIds = [] } })
            .Effects!.ConsumedOccurrenceIds!);
        Assert.Empty(Plan(r with { Departure = r.Departure with { Cause =
            NativeCombatMovementCause.CompelledUsingOwnMovementOrAction } }).Effects!.ConsumedOccurrenceIds!);
        var hamstring = Plan(r with { Scope = scope with { Effects = [half, suppression] },
            Movement = move with { MovementLimit = 15 } });
        Assert.Equal("ready-for-owner-commit", hamstring.Status);
        Assert.Equal(15m, hamstring.Effects!.Speed);
        void Rejected(string status, NativeCombatTimedActivityPlan p)
        {
            Assert.Equal(status, p.Status);
            Assert.Null(p.Envelope);
            Assert.Null(p.Activity);
            Assert.Null(p.Events);
            Assert.Null(p.Effects);
        }
        Rejected("ineligible", Plan(r with { Scope = scope with { Effects = [slow, suppression, wall] } }));
        var combined = Plan(r with { Scope = scope with { Effects = [slow, half] },
            Movement = move with { MovementLimit = 10 } });
        Assert.Equal("ready-for-owner-commit", combined.Status);
        Assert.Equal(10m, combined.Effects!.Speed);
        Rejected("invalid-input", Plan(r with { Movement = move with { MovementLimit = 30 } }));
        Rejected("unavailable", Plan(r with { Movement = move with { MovementCost = 25 } }));
        Rejected("invalid-input", Plan(r with { Departure = r.Departure with { Cause = NativeCombatMovementCause.Teleportation } }));
        Rejected("invalid-input", Plan(r with { Departure = r.Departure with { Cause = NativeCombatMovementCause.ForcedDisplacement } }));
        Rejected("stale-revision", Plan(r, rev: 5));
        Rejected("reevaluation-required", Plan(r, events: e with { Stack = [e.Stack[0] with { NeedsReevaluation = true }] }));
        Rejected("owner-transaction-unavailable", Plan(r, new TimedActivityAuthority(receive: false)));
        Rejected("unauthorized", Plan(r, new TimedActivityAuthority(allowEvent: false)));
        Rejected("unauthorized", Plan(r, new TimedActivityAuthority(allowEffects: false)));
        Rejected("unauthorized", Plan(r, new TimedActivityAuthority(allowMovement: false)));
        Assert.Equal(0m, mover.MovementSpent);
        Assert.Equal(NativeCombatEventPhase.Before, e.Stack[0].Phase);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TimedMovementReactionRechecksReelingBlowBeforePayment(string policy)
    {
        using var f = new Fixture();
        var authority = new TimedActivityAuthority();
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter",
            "mover", "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var reactor = NativeCombatActivityResolution.Initialize("encounter", "reactor", policy).State!;
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("move", "mover", "movement", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var response = new NativeCombatMovementResponseRequest("encounter", "move", "reach-checkpoint", "reach-evidence",
            NativeCombatMovementResponseKind.OrdinaryOpportunityAttack, NativeCombatMovementCause.OwnMovementOrAction,
            true, false, true, true, false);
        var pay = new NativeCombatActivityCommand("reaction", reactor.Revision, "encounter", "reactor",
            reactor.TurnId, "opportunity", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var cp = new NativeCombatEventCommand("open-reaction", e.Revision, "encounter", NativeCombatEventOperation.Open,
            "reaction", new("reaction", "reactor", "opportunity", NativeCombatEventKind.Reaction, response.CheckpointId,
                NativeCombatTriggerKind.Event, "move", NativeCombatEventPhase.Before, response.EvidenceId, "resource"));
        var reeling = TimedActivityEffect("reeling", "reeling-blow", NativeEquipmentMasteryEffect.PreventReactions,
            "reactor", "reaction");
        var expired = TimedActivityEffect("reeling", "reeling-blow", NativeEquipmentMasteryEffect.PreventReactions,
            "reactor", "reaction", expired: true);
        var suppression = TimedActivityEffect("suppression", "suppressive-shot",
            NativeEquipmentMasteryEffect.NextAttackDisadvantageUntilVoluntaryDeparture, "reactor", "reaction", footprint: "original");
        var scope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effects", 4, [reeling, suppression]);
        var r = new NativeCombatTimedReactionRequest(scope, new(response, mover.Revision, pay, cp));
        NativeCombatTimedActivityPlan Plan(NativeCombatTimedReactionRequest request, TimedActivityAuthority? verifier = null) =>
            NativeCombatTimedActivity.PlanMovementReaction(f.Catalog, mover, reactor, e, 4, request, verifier ?? authority);
        var blocked = Plan(r);
        Assert.Equal("ineligible", blocked.Status);
        Assert.Null(blocked.Activity);
        Assert.Null(blocked.Events);
        Assert.Null(blocked.OrdinaryAttack);
        var allowed = r with { Scope = scope with { Effects = [expired, suppression] } };
        var result = Plan(allowed);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.False(result.Activity!.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Activity.Budget.BonusActionAvailable);
        Assert.Equal("reeling", Assert.Single(result.Effects!.ExpiredOccurrenceIds!));
        Assert.Empty(result.Effects.ConsumedOccurrenceIds!);
        Assert.Equal("reaction", result.OrdinaryAttack!.ReactionEventId);
        Assert.Equal(new NativeCombatExecutionRevision("activity", "mover", mover.Revision, mover.Revision),
            result.Envelope!.Revisions.Single(x => x.OwnerId == "mover"));
        var denied = Plan(allowed, new TimedActivityAuthority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Activity);
        Assert.Null(denied.OrdinaryAttack);
        Assert.Equal("unauthorized", Plan(allowed, new TimedActivityAuthority(allowEvent: false)).Status);
        Assert.Equal("stale-revision", Plan(allowed with { Scope = scope with { ExpectedEffectRevision = 3 } }).Status);
        Assert.True(reactor.Budget.ReactionAvailable);
        Assert.Equal(0m, mover.MovementSpent);
    }

    private class TimedContestAuthority(bool receive = true, bool allowEvent = true,
        bool allowContest = true) : INativeCombatTimedContestAuthority
    {
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => allowContest;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r,
            NativeCombatTimedContestPlan p) => receive;
    }

    private sealed class ActiveTraitContestOwner(
        Func<NativeActiveTraitRollScope, NativeActiveTraitRollEvidence?> load,
        bool receive = true) : TimedContestAuthority(receive), INativeActiveTraitRollAuthority
    {
        public NativeActiveTraitRollEvidence? LoadActiveTraitRoll(NativeActiveTraitRollScope scope) => load(scope);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void TimedPhysicalContestReceivesBothChecksAndDistinctEffectOwners(string policy, bool shared)
    {
        using var f = new Fixture();
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", policy).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "b", policy).State!;
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("maneuver", "a", "trip", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var concussionA = TimedActivityEffect("concussion-a", "concussive-blow",
            NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage, "a", "roll");
        var concussionB = TimedActivityEffect("concussion-b", "concussive-blow",
            NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage, "b", "roll");
        var sap = TimedActivityEffect("sap", "sap", NativeEquipmentMasteryEffect.NextAttackDisadvantage, "a", "roll");
        var expired = TimedActivityEffect("expired", "concussive-blow",
            NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage, "b", "roll", expired: true);
        var aScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "a-effects", 3,
            [concussionA, sap]);
        long bRevision = shared ? 3 : 4;
        var bScope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            shared ? "a-effects" : "b-effects", bRevision, [concussionB, expired]);
        var contest = new NativePhysicalContestRequest("encounter", "contest", "trip", NativePhysicalContestKind.Trip,
            new("a", "size.medium", 6, 3, 1, 0), new("b", "size.medium", 10, 1, 4, 0));
        var ac = new NativeCombatTimedCheck("a", "strength", 15, 6, []);
        var bc = new NativeCombatTimedCheck("b", "dexterity", 10, null, [], AdvantageGranted: true);
        var r = new NativeCombatTimedContestRequest(contest, aScope, bScope, ac, bc, a.Revision, b.Revision, "roll",
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "maneuver", EvidenceId: "roll"));
        NativeCombatTimedContestPlan Plan(NativeCombatTimedContestRequest request,
            TimedContestAuthority? authority = null, long ar = 3) =>
            NativeCombatTimedContest.Plan(f.Catalog, a, b, e, ar, bRevision, request, authority ?? new());
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(NativeRollMode.Disadvantage, result.Initiator!.Mode);
        Assert.Equal(NativeRollMode.Normal, result.Opponent!.Mode);
        Assert.Equal("concussion-a", Assert.Single(result.Initiator.Effects.ConsumedOccurrenceIds!));
        Assert.Equal("concussion-b", Assert.Single(result.Opponent.Effects.ConsumedOccurrenceIds!));
        Assert.Equal("expired", Assert.Single(result.Opponent.Effects.ExpiredOccurrenceIds!));
        Assert.Equal(9, result.Contest!.InitiatorTotal);
        Assert.Equal(14, result.Contest.OpponentTotal);
        Assert.False(result.Contest.Succeeded);
        Assert.Equal("roll", result.Events!.Stack[^1].ProvisionalEvidenceId);
        Assert.Equal(new[] { "contest", "roll", "checkpoint" }, result.Envelope!.NewReceiptIds);
        Assert.Equal(shared ? 1 : 2, result.Envelope.Revisions.Count(x => x.Domain == "timed-effects"));
        Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "a-effects", 3, 4),
            result.Envelope.Revisions.Single(x => x.OwnerId == "a-effects"));
        Assert.Equal(2, result.Envelope.Revisions.Count(x => x.Domain == "activity" &&
            x.ExpectedRevision == x.CandidateRevision));
        var tie = Plan(r with { Contest = contest with { Opponent = contest.Opponent with { NaturalFace = 5 } },
            OpponentCheck = bc with { FirstDie = 5 } });
        Assert.Equal("ready-for-owner-commit", tie.Status);
        Assert.Equal("resolved", tie.Contest!.Status);
        Assert.False(tie.Contest.Succeeded);
        Assert.Equal("concussion-b", Assert.Single(tie.Opponent!.Effects.ConsumedOccurrenceIds!));
        void Rejected(string status, NativeCombatTimedContestPlan p)
        {
            Assert.Equal(status, p.Status);
            Assert.Null(p.Envelope);
            Assert.Null(p.Events);
            Assert.Null(p.Contest);
            Assert.Null(p.Initiator);
            Assert.Null(p.Opponent);
        }
        Rejected("invalid-input", Plan(r with { OpponentCheck = bc with { Ability = "strength" } }));
        Rejected("invalid-input", Plan(r with { Contest = contest with {
            Initiator = contest.Initiator with { NaturalFace = 15 } } }));
        var emphasis = Plan(r with { InitiatorCheck = ac with { Emphasis = true } });
        Assert.Equal("ready-for-owner-commit", emphasis.Status);
        Assert.Equal(NativeRollMode.Disadvantage, emphasis.Initiator!.Mode);
        NativeActiveTraitRollEvidence Active(NativeActiveTraitRollScope scope, bool alias = false) =>
            new(scope, [new("trait.equipment.concussive-blow",
                new(alias ? "same-occurrence" : "other-" + scope.Roll.ActorId, "encounter",
                    "feature.fixture-concussion", "feature-occurrence", scope.Roll.ActorId,
                    "feature-activation", 0, [new("deadline", NativeEffectCriterionKind.FixedTime, Duration: 12)]),
                new("encounter", "roll", 6, []))]);
        var cross = Plan(r, new ActiveTraitContestOwner(scope => Active(scope)));
        Assert.Equal("ready-for-owner-commit", cross.Status);
        Assert.Equal(NativeRollMode.Disadvantage, cross.Initiator!.Mode);
        Assert.Equal(NativeRollMode.Normal, cross.Opponent!.Mode);
        Assert.Equal(new[] { "concussion-a", "other-a" }, cross.Initiator.Effects.ConsumedOccurrenceIds);
        Assert.Equal(new[] { "concussion-b", "other-b" }, cross.Opponent.Effects.ConsumedOccurrenceIds);
        Assert.Equal(shared ? 1 : 2, cross.Envelope!.Revisions.Count(v => v.Domain == "timed-effects"));
        if (shared)
            Rejected("invalid-input", Plan(r, new ActiveTraitContestOwner(scope => Active(scope, true))));
        Rejected("owner-transaction-unavailable", Plan(r,
            new ActiveTraitContestOwner(scope => Active(scope), receive: false)));

        Rejected("stale-revision", Plan(r, ar: 4));
        Rejected("unauthorized", Plan(r, new TimedContestAuthority(allowContest: false)));
        Rejected("unauthorized", Plan(r, new TimedContestAuthority(allowEvent: false)));
        Rejected("owner-transaction-unavailable", Plan(r, new TimedContestAuthority(receive: false)));
        Assert.Equal(NativeCombatEventPhase.Before, e.Stack[0].Phase);
    }

    private sealed class TimedAbilityCheckAuthority(bool receive = true, bool allowEvent = true,
        bool allowCheck = true) : INativeCombatTimedAbilityCheckAuthority
    {
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState? b,
            NativeCombatEventState e, long revision, NativeCombatTimedAbilityCheckRequest r) => allowCheck;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState? b,
            NativeCombatEventState e, long revision, NativeCombatTimedAbilityCheckRequest r,
            NativeCombatTimedAbilityCheckPlan p) => receive;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TimedStandaloneCheckAndTumbleRetainExactRollWithoutNewMovementOrTraining(string policy)
    {
        using var f = new Fixture();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var occupant = NativeCombatActivityResolution.Initialize("encounter", "occupant", policy).State!;
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("maneuver", "actor", "tumble", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var concussion = TimedActivityEffect("concussion", "concussive-blow",
            NativeEquipmentMasteryEffect.NextPhysicalCheckDisadvantage, "actor", "roll");
        var sap = TimedActivityEffect("sap", "sap", NativeEquipmentMasteryEffect.NextAttackDisadvantage, "actor", "roll");
        var scope = new NativeCombatTimedActivityScope(f.Catalog.RulesetId, f.Catalog.Fingerprint, "effects", 4, [concussion, sap]);
        var check = new NativeCombatTimedCheck("actor", "dexterity", 16, 5, []);
        var r = new NativeCombatTimedAbilityCheckRequest(scope, check, "tumble", "roll", actor.Revision, 6,
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "maneuver", EvidenceId: "roll"),
            SkillId: "skill.tumble", Tumble: new("occupant", occupant.Revision, 2));
        NativeCombatTimedAbilityCheckPlan Plan(NativeCombatTimedAbilityCheckRequest request,
            TimedAbilityCheckAuthority? verifier = null, NativeCombatActivityState? target = null, long revision = 4) =>
            NativeCombatTimedAbilityCheck.Plan(f.Catalog, actor, e, revision, request, verifier ?? new(),
                request.Tumble is null ? target : target ?? occupant);
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(11, result.Total);
        Assert.Equal(NativeRollMode.Disadvantage, result.Check!.Mode);
        Assert.Equal("concussion", Assert.Single(result.Check.Effects.ConsumedOccurrenceIds!));
        Assert.Equal(new NativeManeuverTumbleCheck("roll", 11, 2), result.Tumble);
        Assert.False(result.PassageCheck!.Succeeded);
        Assert.Equal("occupant", result.Envelope!.TargetId);
        Assert.Equal(new NativeCombatExecutionRevision("activity", "occupant", occupant.Revision, occupant.Revision),
            result.Envelope.Revisions.Single(x => x.OwnerId == "occupant"));
        Assert.Equal(new[] { "roll", "checkpoint" }, result.Envelope.NewReceiptIds);
        var won = Plan(r with { Check = check with { AdvantageGranted = true, SecondDie = null } });
        Assert.Equal("ready-for-owner-commit", won.Status);
        Assert.Equal(22, won.Total);
        Assert.True(won.PassageCheck!.Succeeded);
        Assert.Equal("concussion", Assert.Single(won.Check!.Effects.ConsumedOccurrenceIds!));
        var mental = Plan(r with { Tumble = null, SkillId = "skill.insight",
            Check = new("actor", "wisdom", 10, null, []) });
        Assert.Equal("ready-for-owner-commit", mental.Status);
        Assert.Equal(16, mental.Total);
        Assert.Empty(mental.Check!.Effects.ConsumedOccurrenceIds!);
        Assert.Null(mental.Tumble);
        Assert.Null(mental.PassageCheck);
        var plain = Plan(r with { Tumble = null, SkillId = null, Check = check with { Ability = "strength" } });
        Assert.Equal("ready-for-owner-commit", plain.Status);
        Assert.Equal("concussion", Assert.Single(plain.Check!.Effects.ConsumedOccurrenceIds!));
        void Rejected(string status, NativeCombatTimedAbilityCheckPlan p)
        {
            Assert.Equal(status, p.Status);
            Assert.Null(p.Envelope);
            Assert.Null(p.Events);
            Assert.Null(p.Check);
            Assert.Null(p.Total);
            Assert.Null(p.Tumble);
            Assert.Null(p.PassageCheck);
        }
        Rejected("invalid-input", Plan(r with { Check = check with { Ability = "strength" } }));
        Rejected("invalid-input", Plan(r with { SkillId = "skill.not-native" }));
        Rejected("invalid-input", Plan(r with { VerifiedModifier = int.MaxValue }));
        Rejected("invalid-input", Plan(r with { Tumble = r.Tumble! with { ActorId = "wrong" } }));
        Rejected("stale-revision", Plan(r with { Tumble = r.Tumble! with { ExpectedActivityRevision = 7 } }));
        Rejected("stale-revision", Plan(r, revision: 5));
        Rejected("unauthorized", Plan(r, new TimedAbilityCheckAuthority(allowCheck: false)));
        Rejected("unauthorized", Plan(r, new TimedAbilityCheckAuthority(allowEvent: false)));
        Rejected("owner-transaction-unavailable", Plan(r, new TimedAbilityCheckAuthority(receive: false)));
        Assert.Equal(0m, actor.MovementSpent);
        Assert.Equal(NativeCombatEventPhase.Before, e.Stack[0].Phase);
    }
}
