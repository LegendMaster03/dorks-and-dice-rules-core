using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEquipmentArmorDefenseTests
{
    [Theory]
    [InlineData(false, -3, true)]
    [InlineData(true, 0, false)]
    public void VerifiedOrdinaryArmorResolvesTrainingAndIndependentEffects(
        bool trained, int attackPenalty, bool disadvantage)
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            trained ? [new("feature.armor-training", "training")] : []));
        var result = engine.ResolveVerifiedOrdinaryArmor(projection, f.Holding);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(6, result.DefenseContributions!["armor"]);
        Assert.Equal(-2, result.DefenseContributions["armor-avoidance"]);
        Assert.Equal(-5, result.SpeedAdjustmentFeet);
        Assert.Equal(-3, result.ArmorCheckPenalty);
        Assert.Equal(attackPenalty, result.AttackRollAdjustment);
        Assert.Equal(disadvantage, result.AffectedSkillDisadvantage);
        Assert.Equal(8, result.AffectedSkillIds!.Count);
        Assert.Contains("skill.perform-dance", result.AffectedSkillIds);
        Assert.DoesNotContain("skill.hide", result.AffectedSkillIds);
        Assert.Equal(trained ? 1 : 0, result.Training!.Coverage.TrainingLevel);
    }

    [Fact]
    public void IncompatibleSizeOrUnverifiedEquipmentNeverSuppliesArmorEffects()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint, []));
        foreach (var holding in new[]
        {
            f.Holding with { EquippedAndPhysicalStateVerified = false },
            f.Holding with { WearerSizeIndex = 2 },
             f.Holding with { Definition = f.Holding.Definition with { Revision = "stale" } },
        })
        {
            var result = engine.ResolveVerifiedOrdinaryArmor(projection, holding);
            Assert.NotEqual("resolved", result.Status);
            Assert.Null(result.DefenseContributions);
            Assert.Null(result.AttackRollAdjustment);
        }
        Assert.Equal("resolved", engine.ResolveVerifiedOrdinaryArmor(projection,
            f.Holding with { WearerSizeIndex = 1 }).Status);
        var larger = engine.ResolveVerifiedOrdinaryArmor(projection,
            f.Holding with { ManufacturedSizeIndex = 3, WearerSizeIndex = 3 });
        Assert.Equal("resolved", larger.Status);
        Assert.Equal(6, larger.DefenseContributions!["armor"]);
    }

    [Fact]
    public void VerifiedCharacterProjectionAppliesArmorBeforeCompositeAndConditionCalculation()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint, []));
        var request = f.Character();
        var projector = new NativeCharacterProjector(f.Catalog);
        var baseline = projector.Project(request with { InventoryOccurrences = [] });
        var resolved = projector.ProjectWithVerifiedArmor(request, new("character", 1, training, f.Holding));
        Assert.Equal("resolved", resolved.Status);
        var values = resolved.Character!.Values;
        Assert.Equal(baseline.Values["ac.base"].Value, values["ac.base"].Value);
        Assert.Equal(baseline.Values["ac.normal"].Value + 4, values["ac.normal"].Value);
        Assert.Equal(baseline.Values["ac.flat-footed"].Value + 6, values["ac.flat-footed"].Value);
        Assert.Equal(baseline.Values["ac.touch"].Value - 2, values["ac.touch"].Value);
        Assert.Equal(baseline.Values["ac.touch-flat-footed"].Value - 2, values["ac.touch-flat-footed"].Value);
        Assert.Equal(25, values["movement.walk"].Value);
        Assert.Equal(baseline.Values["skill.move-silently.total"].Value - 3, values["skill.move-silently.total"].Value);
        Assert.Equal(baseline.Values["skill.hide.total"].Value, values["skill.hide.total"].Value);
        // Both children have baseline +3; only Move Silently receives ACP.
        // The composite is the mean of the resulting +3 and 0.
        Assert.Equal(1, values["skill.stealth.total"].Value);
        Assert.Equal("unresolved-armor-primary", projector.ProjectWithVerifiedArmor(
            request with { DefenseContributions = new Dictionary<string, int> { ["armor"] = 6 } },
            new("character", 1, training, f.Holding)).Status);
        Assert.Equal("unresolved-armor-inventory-binding", projector.ProjectWithVerifiedArmor(
            request, new("character", 1, training, null)).Status);
        var removed = projector.ProjectWithVerifiedArmor(request with { InventoryOccurrences = [] },
            new("character", 2, training, null));
        Assert.Equal(baseline.Values["ac.normal"].Value, removed.Character!.Values["ac.normal"].Value);
        Assert.Equal(30, removed.Character.Values["movement.walk"].Value);
        Assert.Equal(baseline.Values["skill.stealth.total"].Value, removed.Character.Values["skill.stealth.total"].Value);
        Assert.Equal("resolved", NativeArmorEffectReceiving.ResolveSkillRoll(f.Catalog, resolved.Effects,
            "skill.move-silently", "dexterity", [], null, false, false).Status);
        Assert.Equal(NativeRollMode.Disadvantage, NativeArmorEffectReceiving.ResolveSkillRoll(f.Catalog,
            resolved.Effects, "skill.move-silently", "dexterity", [], null, false, false).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeArmorEffectReceiving.ResolveSkillRoll(f.Catalog,
            resolved.Effects, "skill.move-silently", "dexterity", [], null, true, false).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeArmorEffectReceiving.ResolveSkillRoll(f.Catalog,
            resolved.Effects, "skill.hide", "dexterity", [], null, false, false).Mode);
        Assert.Equal("unresolved", NativeArmorEffectReceiving.ResolveSkillRoll(f.Catalog,
            resolved.Effects, "skill.stealth", "dexterity", [], null, false, false).Status);
        Assert.Equal(-3, NativeArmorEffectReceiving.AttackPenalty(resolved.Effects, NativeCombatAttackSourceKind.Weapon));
        Assert.Equal(-3, NativeArmorEffectReceiving.AttackPenalty(resolved.Effects, NativeCombatAttackSourceKind.Spell));
        Assert.Equal(0, NativeArmorEffectReceiving.AttackPenalty(resolved.Effects, NativeCombatAttackSourceKind.Unarmed));
        Assert.Equal(0, NativeArmorEffectReceiving.AttackPenalty(resolved.Effects, NativeCombatAttackSourceKind.Natural));
    }

    [Theory]
    [InlineData(NativeCombatAttackSourceKind.Weapon, -3)]
    [InlineData(NativeCombatAttackSourceKind.Spell, -3)]
    [InlineData(NativeCombatAttackSourceKind.Unarmed, 0)]
    [InlineData(NativeCombatAttackSourceKind.Natural, 0)]
    public void VerifiedCombatReceivesArmorBeforeAttackAndDefenseArithmetic(
        NativeCombatAttackSourceKind kind, int expectedPenalty)
    {
        using var f = new Fixture();
        var training = new NativeEquipmentQualifications(f.Catalog)
            .Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint, []));
        var request = new NativeVerifiedCombatAttackRequest("encounter", "attack-event",
            "attacker", "defender", "source", f.Catalog.RulesetId, f.Catalog.Fingerprint,
            "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [new("class", 36)], kind, 3, 1,
                kind == NativeCombatAttackSourceKind.Weapon
                    ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Unknown),
            12, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int> { ["dexterity"] = 3 });
        var emptyAttacker = new NativeVerifiedArmorState("attacker", 1, training, null);
        var emptyDefender = new NativeVerifiedArmorState("defender", 1, training, null);
        var authority = new AttackAuthority();
        var baseline = NativeVerifiedCombatAttack.ResolveWithVerifiedArmor(f.Catalog, request,
            authority, emptyAttacker, emptyDefender);
        Assert.Equal("resolved", baseline.Status);
        var armoredAttacker = emptyAttacker with { Holding = f.Holding };
        var armoredDefender = emptyDefender with { Holding = f.Holding with { HoldingId = "defender-armor" } };
        var result = NativeVerifiedCombatAttack.ResolveWithVerifiedArmor(f.Catalog, request,
            authority, armoredAttacker, armoredDefender);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(baseline.Attack!.AttackTotal + expectedPenalty, result.Attack!.AttackTotal);
        Assert.Equal(baseline.Attack.ArmorClass + 4, result.Attack.ArmorClass);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.ResolveWithVerifiedArmor(f.Catalog,
            request, authority, armoredDefender, armoredDefender).Status);
        Assert.Equal("unauthorized", NativeVerifiedCombatAttack.ResolveWithVerifiedArmor(f.Catalog,
            request, new AttackAuthority(false), armoredAttacker, armoredDefender).Status);
        Assert.Equal("unresolved-armor-effects", NativeVerifiedCombatAttack.ResolveWithVerifiedArmor(f.Catalog,
            request with { DefenderContributions = new Dictionary<string, int> { ["armor"] = 6 } },
            authority, armoredAttacker, armoredDefender).Status);
    }

    [Fact]
    public void ArmorHandlingRequiresCompleteWorkAndCommitsOneExactTransition()
    {
        using var f = new Fixture();
        var before = new NativeArmorHandlingState("character", 10,
            new("armor-holding", 2, f.Holding.Definition, 2, 2, false));
        var request = new NativeArmorHandlingRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            "character", 10, "armor-holding", 2, "don-event", NativeArmorHandlingOperation.Don, "helper");
        var authority = new HandlingAuthority();
        var duration = NativeArmorHandlingResolution.Describe(f.Catalog, before, request, authority);
        Assert.Equal(120m, duration.Duration!.WorldSeconds);
        Assert.Equal("incomplete", NativeArmorHandlingResolution.Complete(f.Catalog, before, request,
            new("don-event", 119), authority).Status);
        Assert.False(before.Holding.Equipped);
        var completed = NativeArmorHandlingResolution.Complete(f.Catalog, before, request,
            new("don-event", 120), authority);
        Assert.Equal("ready-for-owner-commit", completed.Status);
        var worn = completed.Next!;
        Assert.True(worn.Holding.Equipped);
        Assert.Equal(11, worn.Revision);
        Assert.Equal(3, worn.Holding.Revision);
        Assert.Equal("stale-revision", NativeArmorHandlingResolution.Complete(f.Catalog, worn, request,
            new("don-event", 120), authority).Status);
        var remove = request with { ExpectedCharacterRevision = 11, ExpectedHoldingRevision = 3,
            EventId = "remove-event", Operation = NativeArmorHandlingOperation.Remove };
        Assert.Equal("incomplete", NativeArmorHandlingResolution.Complete(f.Catalog, worn, remove,
            new("remove-event", 29), authority).Status);
        Assert.True(worn.Holding.Equipped);
        Assert.False(NativeArmorHandlingResolution.Complete(f.Catalog, worn, remove,
            new("remove-event", 30), authority).Next!.Holding.Equipped);
        Assert.Equal("ineligible", NativeArmorHandlingResolution.Describe(f.Catalog,
            before with { OtherEquippedArmorHoldingId = "other" }, request, authority).Status);
        Assert.Equal("ineligible", NativeArmorHandlingResolution.Describe(f.Catalog,
            before with { Holding = before.Holding with { WearerSizeIndex = 0 } }, request, authority).Status);
        Assert.Equal("unauthorized", NativeArmorHandlingResolution.Complete(f.Catalog, before, request,
            new("don-event", 120), new HandlingAuthority(completion: false)).Status);
        Assert.Equal("owner-transaction-unavailable", NativeArmorHandlingResolution.Complete(f.Catalog, before, request,
            new("don-event", 120), new HandlingAuthority(receive: false)).Status);
    }

    [Fact]
    public void CoatConsumesAnActionEvenWithAssistance()
    {
        using var f = new Fixture();
        var before = new NativeArmorHandlingState("character", 1,
            new("coat", 1, f.Holding.Definition with { DefinitionId = "baseitem.coat" },
                0, 0, false));
        var request = new NativeArmorHandlingRequest(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            "character", 1, "coat", 1, "coat-don", NativeArmorHandlingOperation.Don, "helper");
        var authority = new HandlingAuthority();
        Assert.Equal(new NativeArmorHandlingDuration(1, "action"),
            NativeArmorHandlingResolution.Describe(f.Catalog, before, request, authority).Duration);
        Assert.Equal("incomplete", NativeArmorHandlingResolution.Complete(f.Catalog, before, request,
            new("coat-don", 0), authority).Status);
        Assert.Equal("ready-for-owner-commit", NativeArmorHandlingResolution.Complete(f.Catalog, before, request,
            new("coat-don", 0, "paid-action"), authority).Status);
    }

    [Fact]
    public void DeclaredArmorPreviewComputesPhysicalEffectsWithoutInventingTraining()
    {
        using var f = new Fixture();
        var projector = new NativeCharacterProjector(f.Catalog);
        var input = f.Character();
        var result = projector.Project(input with
        {
            ArmorPreview = new("armor-holding", 0, 0)
        });
        Assert.Equal("training-unresolved", result.ArmorPreview!.Status);
        // A catalog-sized legacy suit has no saved override or fit flags.
        var derived = projector.Project(input with { ArmorPreview = new(WearerSizeIndex: 0) });
        Assert.Equal("training-unresolved", derived.ArmorPreview!.Status);
        Assert.Equal("armor-holding", derived.ArmorPreview.HoldingId);
        Assert.Equal(0, derived.Inventory!.Items.Single().ArmorManufacturedSizeIndex);
        foreach (var key in new[] { "ac.base", "ac.normal", "ac.touch", "ac.flat-footed", "ac.touch-flat-footed" })
            Assert.Equal(result.Values[key], derived.Values[key]);
        Assert.Null(result.ArmorPreview.Proficient);
        Assert.Null(result.ArmorPreview.AttackRollAdjustment);
        Assert.Equal(4, result.Values["ac.normal"].Value - projector.Project(input).Values["ac.normal"].Value);
        Assert.Equal(25, result.Values["movement.walk"].Value);
        Assert.Equal(1, result.Values["skill.stealth.total"].Value);
        var incompatible = projector.Project(input with { ArmorPreview = new("armor-holding", 0, 2) });
        Assert.Equal("unresolved", incompatible.ArmorPreview!.Status);
        Assert.Equal("unsupported", incompatible.Values["ac.normal"].Status);
        Assert.Equal("resolved", incompatible.Values["ac.base"].Status);
        Assert.Equal("unsupported", incompatible.Values["skill.stealth.total"].Status);
        Assert.Equal("resolved", incompatible.Values["skill.hide.total"].Status);
        var absent = projector.Project(input with { InventoryOccurrences = [], ArmorPreview = new() });
        Assert.Equal("no-armor", absent.ArmorPreview!.Status);
        Assert.Equal(30, absent.Values["movement.walk"].Value);
        Assert.Equal("unresolved", projector.Project(input with { ArmorPreview = new() }).ArmorPreview!.Status);
        Assert.Equal("unresolved", projector.Project(input with
        {
            ArmorPreview = new("armor-holding", 0, 0),
            DefenseContributions = new Dictionary<string, int> { ["armor"] = 6 }
        }).ArmorPreview!.Status);
    }

    [Fact]
    public void DeclaredShieldAndArmorComposeWithoutChangingTouchOrBaseAc()
    {
        using var f = new Fixture();
        var projector = new NativeCharacterProjector(f.Catalog);
        var input = f.Character() with { DefenseContributions = new Dictionary<string, int>() };
        var armorOnly = projector.Project(input with { ArmorPreview = new("armor-holding", 0, 0) });
        var withShield = input with {
            ArmorPreview = new("armor-holding", 0, 0),
            InventoryOccurrences = [..input.InventoryOccurrences!, new("shield-holding", "baseitem.heavy-shield", 1, true, true, false)],
            ShieldPreview = new("shield-holding", true)
        };
        var result = projector.Project(withShield);
        Assert.Equal("resolved", result.ShieldPreview!.Status);
        Assert.Equal(3, result.ShieldPreview.ShieldContribution);
        Assert.Equal(armorOnly.Values["ac.normal"].Value + 3, result.Values["ac.normal"].Value);
        Assert.Equal(armorOnly.Values["ac.flat-footed"].Value + 3, result.Values["ac.flat-footed"].Value);
        foreach (var key in new[] { "ac.base", "ac.touch", "ac.touch-flat-footed" })
            Assert.Equal(armorOnly.Values[key].Value, result.Values[key].Value);
        Assert.Equal(20, result.Values["movement.walk"].Value);
        var unresolved = projector.Project(withShield with { ShieldPreview = new() });
        Assert.Equal("unresolved", unresolved.ShieldPreview!.Status);
        Assert.Equal("unsupported", unresolved.Values["ac.normal"].Status);
        Assert.Equal("unsupported", unresolved.Values["movement.walk"].Status);
        Assert.Equal(armorOnly.Values["ac.touch"].Value, unresolved.Values["ac.touch"].Value);
        Assert.Equal("unresolved", projector.Project(withShield with {
            DefenseContributions = new Dictionary<string, int> { ["shield"] = 3 }
        }).ShieldPreview!.Status);
        Assert.Equal("unresolved", projector.Project(withShield with {
            InventoryOccurrences = [..withShield.InventoryOccurrences!, new("second-shield", "baseitem.heavy-shield", 1, true, true, false)]
        }).ShieldPreview!.Status);
    }

    [Fact]
    public void InventoryExposesReferenceHandlingWithoutEstablishingCompletion()
    {
        using var f = new Fixture();
        var inventory = NativeInventoryResolver.Project(f.Catalog, [
            new("mail", "baseitem.chain-mail", 1, true, false, false),
            new("coat", "baseitem.coat", 1, true, false, false),
            new("shield", "baseitem.heavy-shield", 1, true, false, false)]);
        var mail = inventory.Items[0].ArmorHandlingReference!;
        Assert.Equal(new NativeArmorHandlingDuration(4, "minute"), mail.Donning);
        Assert.Equal(120m, mail.AssistedDonning.WorldSeconds);
        Assert.Equal(30m, mail.AssistedRemoval.WorldSeconds);
        var coat = inventory.Items[1].ArmorHandlingReference!;
        Assert.Equal(new NativeArmorHandlingDuration(1, "action"), coat.Donning);
        Assert.Equal(coat.Donning, coat.AssistedDonning);
        Assert.Null(inventory.Items[2].ArmorHandlingReference);
    }

    [Fact]
    public void NonMediumArmorRetainsDefensesWithoutInventingActualMass()
    {
        using var f = new Fixture();
        var request = f.Character();
        var occurrence = request.InventoryOccurrences!.Single();
        var larger = request with
        {
            InventoryOccurrences = [occurrence with { ArmorManufacturedSizeIndex = 1 }],
            ArmorPreview = new("armor-holding", 1, 0)
        };
        var projection = new NativeCharacterProjector(f.Catalog).Project(larger);
        Assert.Equal(6, projection.ArmorPreview!.ProtectionContribution);
        Assert.Null(projection.Inventory!.CarriedWeightPounds);
        Assert.Null(projection.Inventory.Items.Single().UnitWeightPounds);
        Assert.Equal(40m, projection.Inventory.Items.Single().ArmorReferenceWeightPounds);
        Assert.Equal("unresolved", new NativeCharacterProjector(f.Catalog).Project(larger with
        {
            ArmorPreview = new("armor-holding", 0, 0)
        }).ArmorPreview!.Status);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint, []));
        var verified = new NativeCharacterProjector(f.Catalog).ProjectWithVerifiedArmor(larger,
            new("character", 1, training, f.Holding with { ManufacturedSizeIndex = 1 }));
        Assert.Equal("resolved", verified.Status);
        Assert.Equal(6, verified.Effects!.DefenseContributions!["armor"]);
    }

    [Fact]
    public void CompleteEquipmentCompositionRefreshesArmorTrainingConsequences()
    {
        using var f = new Fixture();
        var input = f.Character() with { ArmorPreview = new("armor-holding", 0, 0) };
        var character = new NativeCharacterProjector(f.Catalog).Project(input);
        Assert.Equal("training-unresolved", character.ArmorPreview!.Status);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var empty = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint, []));
        var complete = NativeInventoryResolver.WithVerifiedCharacterEquipmentCoverage(f.Catalog, character, empty);
        Assert.Equal("resolved", complete.ArmorPreview!.Status);
        Assert.False(complete.ArmorPreview.Proficient);
        Assert.Equal(-3, complete.ArmorPreview.AttackRollAdjustment);
        Assert.True(complete.ArmorPreview.AffectedSkillDisadvantage);
        Assert.DoesNotContain(complete.Issues, issue => issue.Code == "armor-training-unresolved");
        Assert.Equal(character.Values["ac.normal"], complete.Values["ac.normal"]);
        var trained = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint,
            [new("feature.armor-training", "training")]));
        var refreshed = NativeInventoryResolver.WithVerifiedCharacterEquipmentCoverage(f.Catalog, complete, trained);
        Assert.True(refreshed.ArmorPreview!.Proficient);
        Assert.Equal(0, refreshed.ArmorPreview.AttackRollAdjustment);
        Assert.False(refreshed.ArmorPreview.AffectedSkillDisadvantage);
    }

    private sealed class HandlingAuthority(bool completion = true, bool receive = true) : INativeArmorHandlingAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
            NativeArmorHandlingRequest request) => true;
        public bool AuthorizesCompletion(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
            NativeArmorHandlingRequest request, NativeArmorHandlingWork work) => completion;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
            NativeArmorHandlingRequest request, NativeArmorHandlingWork work, NativeArmorHandlingPlan candidate) => receive;
    }

    private sealed class AttackAuthority(bool allowed = true) : INativeCombatAttackAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => allowed;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(),
            "rules-core-armor-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public NativeVerifiedArmorHolding Holding { get; }

        public Fixture()
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(native, "equipment.json"), """
                {"equipmentGroups":[
                 {"id":"equipment.group.armor.medium","name":"Medium Armor","kind":"equipment-group","equipmentCategory":"armor"},
                 {"id":"equipment.group.shield.all","name":"Shields","kind":"equipment-group","equipmentCategory":"shield"}],
                 "equipmentTypes":[
                 {"id":"equipment.armor.chain-mail","name":"Chain Mail","kind":"equipment-type","equipmentCategory":"armor",
                  "groupIds":["equipment.group.armor.medium"],
                  "armorStatistics":{"protectionContribution":6,"avoidanceContribution":-2,"armorCheckPenalty":-3,"speedAdjustmentFeet":-5,
                    "donning":{"value":4,"unit":"minute"},"removal":{"value":1,"unit":"minute"}}},
                 {"id":"equipment.armor.coat","name":"Armored Coat","kind":"equipment-type","equipmentCategory":"armor",
                  "groupIds":["equipment.group.armor.medium"],
                  "armorStatistics":{"protectionContribution":3,"avoidanceContribution":0,"armorCheckPenalty":-1,"speedAdjustmentFeet":0,
                    "donning":{"value":1,"unit":"action"},"removal":{"value":1,"unit":"action"}}},
                 {"id":"equipment.shield.heavy-shield","name":"Heavy Shield","kind":"equipment-type","equipmentCategory":"shield",
                  "groupIds":["equipment.group.shield.all"],"shieldStatistics":{"acBonus":3,"speedAdjustmentFeet":-5}}]}
                """);
            File.WriteAllText(Path.Combine(native, "items.json"), """
                [{"id":"baseitem.chain-mail","name":"Chain Mail","kind":"item",
                  "inventoryCategory":"armor","equipmentTypeId":"equipment.armor.chain-mail",
                  "status":"ordinary-armor-reference","manufacturedCreatureSize":"medium","designedAnatomy":"humanoid",
                  "weight":40,"weightUnit":"lb","requiresAttunement":false},
                 {"id":"baseitem.coat","name":"Armored Coat","kind":"item",
                  "inventoryCategory":"armor","equipmentTypeId":"equipment.armor.coat","status":"ordinary-armor-reference","manufacturedCreatureSize":"medium",
                  "weight":20,"weightUnit":"lb","requiresAttunement":false},
                 {"id":"baseitem.heavy-shield","name":"Heavy Shield","kind":"item","inventoryCategory":"shield",
                  "equipmentTypeId":"equipment.shield.heavy-shield","status":"inventory-facts-only","weight":10,
                  "weightUnit":"lb","requiresAttunement":false}]
                """);
            File.WriteAllText(Path.Combine(native, "features.json"), """
                [{"id":"feature.armor-training","name":"Armor Training","kind":"feature",
                  "equipmentTrainingGrants":{"fixed":[{"id":"medium-training","targetId":"equipment.group.armor.medium"}]}}]
                """);
            File.WriteAllText(Path.Combine(native, "class.json"), """
                {"id":"class.demo","name":"Demo","kind":"class","definition":{
                  "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[]}]}}
                """);
            File.WriteAllText(Path.Combine(native, "skills.json"), """
                {"skills":[
                 {"id":"skill.hide","name":"Hide","kind":"skill","defaultAbility":"dexterity"},
                 {"id":"skill.move-silently","name":"Move Silently","kind":"skill","defaultAbility":"dexterity"},
                 {"id":"skill.stealth","name":"Stealth","kind":"skill","defaultAbility":"dexterity",
                  "childSkills":["skill.hide","skill.move-silently"],
                  "composition":{"operation":"arithmetic-mean","rounding":"truncate-toward-zero"}}
                ]}
                """);
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            Holding = new("armor-holding", 1,
                new("baseitem.chain-mail", Catalog.RulesetId, Catalog.Fingerprint),
                0, 0, true);
        }

        public NativeCharacterRequest Character() => new(Catalog.RulesetId, Catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 16, ["constitution"] = 12,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
            [new("class.demo", 1, "class-a")],
            Skills: new Dictionary<string, NativeSkillTraining> {
                ["skill.hide"] = new(), ["skill.move-silently"] = new(), ["skill.stealth"] = new() },
            DefenseContributions: new Dictionary<string, int> { ["shield"] = 2 },
            BaseWalkSpeed: 30,
            InventoryOccurrences: [new("armor-holding", "baseitem.chain-mail", 1, true, true, false)]);

        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
