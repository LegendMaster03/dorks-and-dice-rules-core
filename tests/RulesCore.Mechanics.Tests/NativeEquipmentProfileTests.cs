using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEquipmentProfileTests
{
    [Theory]
    [InlineData(-4, 7, -5)]
    [InlineData(0, 7, -1)]
    [InlineData(0, 8, 0)]
    [InlineData(0, 17, 0)]
    [InlineData(0, 18, 1)]
    [InlineData(4, 18, 5)]
    public void CapacityUsesSignedOrdinalAndStrengthThresholds(int size, int strength, int capacity)
        => Assert.Equal(capacity, NativeEquipmentHandling.Capacity((sbyte)size, strength));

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
        Assert.Equal("invalid-equipment-handling",
            engine.AssessStandardHandling("equipment.weapon.sword", 5, 10, 1).Status);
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
        Assert.Equal(1, engine.ResolveStandardAttackProfile(projection,
            sword with { Strength = 18 }).Training!.Coverage.TrainingLevel);
        var crossbow = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow", 0, 10, 1);
        Assert.Equal(1, engine.ResolveStandardAttackProfile(projection, crossbow).Training!.Coverage.TrainingLevel);
        Assert.Equal(0, engine.ResolveStandardAttackProfile(projection,
            crossbow with { SizeIndex = -1, HandsUsed = 2 }).Training!.Coverage.TrainingLevel);
        Assert.Equal(1, engine.ResolveStandardAttackProfile(projection,
            sword with { EquipmentTypeId = "equipment.weapon.finesse", Ability = "dexterity" })
            .Training!.Coverage.TrainingLevel);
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
            new(item.HoldingId, item.Revision, item.Definition, null, 0), supply);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.bow", 0, 10, 2,
            DistanceFeet: 20);
        var shot = engine.StageAmmunition(training, item, request, context, NativeEquipmentAmmunitionOperation.Fire);
        Assert.Equal("staged", shot.Status);
        Assert.Equal(1L, shot.SupplyConsumed);
        Assert.Equal(1, shot.ProjectilesExpended);
        Assert.Equal(0, shot.After!.LoadedQuantity);
        Assert.True(shot.RequiresAttackCommitment);
        Assert.Null(shot.ReloadCost);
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
        // Simulate owner committing the load, then use its new revision.
        item = item with { Revision = 4 };
        context = context with { Loaded = load.After with { HoldingRevision = 4 },
            Supply = null, OperationId = Guid.NewGuid() };
        shot = engine.StageAmmunition(training, item, request, context, NativeEquipmentAmmunitionOperation.Fire);
        Assert.Equal("staged", shot.Status);
        Assert.Equal(0L, shot.SupplyConsumed);
        Assert.Equal(1, shot.ProjectilesExpended);
        Assert.Null(shot.After!.LoadedDefinition);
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
            new(item.HoldingId, item.Revision, item.Definition, null, 0), supply, SpeedLoaderUsed: false);
        var request = new NativeStandardEquipmentAttackRequest("equipment.weapon.crossbow", 0, 10, 2);
        var shot = engine.StageAmmunition(training, item, request, context,
            NativeEquipmentAmmunitionOperation.SpeedLoadAndFire);
        Assert.Equal("staged", shot.Status);
        Assert.Equal("integrated", shot.ReloadCost);
        Assert.Equal("trait.equipment.speed-loader", shot.ConsumedTraitId);
        Assert.Equal(1L, shot.SupplyConsumed);
        Assert.Equal(1, shot.ProjectilesExpended);
        Assert.Equal(0, shot.After!.LoadedQuantity);
        Assert.Equal("speed-loader-unavailable", engine.StageAmmunition(training, item, request,
            context with { SpeedLoaderUsed = true }, NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
        Assert.Equal("speed-loader-unavailable", engine.StageAmmunition(training, item, request,
            context with { SpeedLoaderUsed = null }, NativeEquipmentAmmunitionOperation.SpeedLoadAndFire).Status);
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

    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "equipment-profile-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public Fixture()
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(native, "equipment.json"), """
            {
              "equipmentGroups": [
                {"id":"equipment.group.weapon.all","name":"Weapons","kind":"equipment-group","equipmentCategory":"weapon","handlingPolicy":{"light":1,"normal":1,"heavy":2,"excessive":null}},
                {"id":"equipment.group.weapon.martial","name":"Martial","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                {"id":"equipment.group.weapon.martial-finesse-or-light","name":"Conditional Martial","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.martial"],"membershipCondition":"martial-finesse-or-relative-light"},
                {"id":"equipment.group.weapon.bow","name":"Bow","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"],"handlingPolicy":{"light":2,"normal":2,"heavy":2,"excessive":null}},
                {"id":"equipment.group.weapon.other","name":"Other","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"],"handlingPolicy":{"light":1,"normal":2,"heavy":2,"excessive":null}}
              ],
              "equipmentTypes":[
                {"id":"equipment.weapon.sword","name":"Sword","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial"],"bulk":0,"weight":3,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.versatile"},{"traitId":"trait.equipment.flex","requiredTrainingLevel":2}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":8},"damageTypes":["slashing","piercing"],"versatileDice":{"count":1,"sides":10}}]},
                {"id":"equipment.weapon.bow","name":"Bow","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.bow"],"bulk":0,"weight":2,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.distant-striker","requiredTrainingLevel":2}],"attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":80,"maximum":320}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"integrated","minimumHands":2}}},
                {"id":"equipment.weapon.sling","name":"Sling","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"bulk":-2,"weight":0.25,"weightUnit":"lb","attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":4},"damageTypes":["bludgeoning"],"rangeFeet":{"normal":30,"maximum":120}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"integrated","minimumHands":2}}},
                {"id":"equipment.weapon.crossbow","name":"Crossbow","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.other","equipment.group.weapon.martial"],"traitGrants":[{"traitId":"trait.equipment.speed-loader","requiredTrainingLevel":2}],"bulk":-1,"weight":3,"weightUnit":"lb","attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":30,"maximum":120}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"object-interaction","capacity":1,"quantity":1,"minimumHands":2}}},
                {"id":"equipment.weapon.action-loader","name":"Test Action Loader","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.other"],"traitGrants":[{"traitId":"trait.equipment.rapid-reload","requiredTrainingLevel":2},{"traitId":"trait.equipment.speed-loader","requiredTrainingLevel":2}],"bulk":0,"weight":3,"weightUnit":"lb","attackProfiles":[{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"],"rangeFeet":{"normal":30,"maximum":120}}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"action","capacity":2,"quantity":2,"minimumHands":2}}},
                {"id":"equipment.weapon.finesse","name":"Finesse","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial"],"bulk":0,"weight":2,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.finesse"}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","alternativeAbility":"dexterity","dice":{"count":1,"sides":8},"damageTypes":["piercing"]}]},
                {"id":"equipment.weapon.conflict","name":"Conflict","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.bow","equipment.group.weapon.other"],"bulk":0,"weight":1,"weightUnit":"lb"},
                {"id":"equipment.weapon.override","name":"Override","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.bow","equipment.group.weapon.other"],"bulk":0,"weight":1,"weightUnit":"lb","handlingPolicy":{"light":1,"normal":1,"heavy":2,"excessive":null}},
                {"id":"equipment.weapon.net","name":"Net","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"bulk":0,"weight":3,"weightUnit":"lb","traitGrants":[{"traitId":"trait.equipment.entangling"}],"attackProfiles":[{"id":"entangle","delivery":"thrown","governingAbility":"strength","defense":"touch","rangeFeet":{"normal":5,"maximum":15},"effectTraitId":"trait.equipment.entangling"}]},
                {"id":"equipment.weapon.mixed","name":"Mixed","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.all"],"bulk":0,"weight":4,"weightUnit":"lb","operationRequirements":[{"mode":"combined","minimumHands":2}],"attackProfiles":[{"id":"melee","delivery":"melee","governingAbility":"strength","dice":{"count":1,"sides":6},"damageTypes":["bludgeoning"]},{"id":"projectile","delivery":"projectile","governingAbility":"dexterity","dice":{"count":1,"sides":6},"damageTypes":["bludgeoning"],"rangeFeet":{"normal":30,"maximum":120},"minimumHands":2}],"ammunition":{"itemId":"item.arrow","perAttack":1,"replenishment":{"cost":"integrated","minimumHands":2}}}
              ]
            }
            """);
            File.WriteAllText(Path.Combine(native, "traits.json"), """
            [
              {"id":"trait.equipment.speed-loader","name":"Speed Loader","kind":"trait"},
              {"id":"trait.equipment.rapid-reload","name":"Rapid Reload","kind":"trait"},
              {"id":"trait.equipment.finesse","name":"Finesse","kind":"trait"},
              {"id":"feature.conditional","name":"Conditional Training","kind":"feature","equipmentTrainingGrants":{"fixed":[{"id":"scope","targetId":"equipment.group.weapon.martial-finesse-or-light","minimumLevel":1}]}},
              {"id":"trait.equipment.versatile","name":"Versatile","kind":"trait"},
              {"id":"trait.equipment.flex","name":"Flex","kind":"trait"},
              {"id":"trait.equipment.distant-striker","name":"Distant Striker","kind":"trait"},
              {"id":"trait.equipment.entangling","name":"Entangling","kind":"trait"},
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
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        public NativeEquipmentQualificationRequest Request(params NativeEquipmentQualificationSource[] sources)
            => new("first-party-001", Catalog.Fingerprint, sources);
        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
