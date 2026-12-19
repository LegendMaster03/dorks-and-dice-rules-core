using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeOrdinaryAttackProjectionTests
{
    [Theory]
    [InlineData("class.bard")]
    [InlineData("class.warlock")]
    public void NativeClassAndCarriedWeaponExposeIndependentAccuracy(string classId)
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 16, ["dexterity"] = 14 },
            [new(classId, 1, "class-occurrence")],
            InventoryOccurrences: [new("weapon-one", "baseitem.club", 1, true, true, false)],
            ArmorPreview: new(), ConditionIds: ["condition.blinded", "condition.dazzled"]);
        var projection = new NativeCharacterProjector(catalog).Project(input);
        var action = Assert.Single(projection.ActionProjection!.Actions.Where(a => a.ActionKey == "weapon:weapon-one"));
        Assert.Equal("partial", action.State);
        Assert.NotNull(action.OrdinaryAccuracy);
        Assert.Equal("resolved", action.OrdinaryAccuracy!.Status);
        Assert.Equal("preview", action.OrdinaryAccuracy.Scope);
        Assert.Equal(3, Assert.Single(action.OrdinaryDamage!).Modifier);
        var attack = Assert.Single(action.OrdinaryAccuracy.Options!);
        Assert.Equal("strength", attack.GoverningAbility);
        Assert.Equal(0, attack.BaseAttackBonus);
        Assert.Equal(2, attack.ProficiencyModifier);
        Assert.Equal(3, attack.AbilityModifier);
        Assert.Equal(-1, attack.ConditionAdjustment);
        Assert.Equal(2, attack.Modifier);
        Assert.Equal("disadvantage", attack.RollMode);
    }

    [Fact]
    public void EncumbranceFlowsThroughRealCharacterMovementAndAttackProjection()
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 10,
                ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
            [new("class.warlock", 1, "class-occurrence")],
            BaseWalkSpeed: 30,
            InventoryOccurrences: [new("club", "baseitem.club", 1, true, true, false),
                new("load", "item.backpack", 22, true, false, false)],
            ArmorPreview: new(), Encumbrance: new(true, 0));
        var projector = new NativeCharacterProjector(catalog);
        var heavy = projector.Project(input);
        Assert.Equal("heavily-encumbered", heavy.Encumbrance!.Status);
        Assert.Equal(150m, heavy.Encumbrance.CarryCapacityPounds);
        Assert.Equal(10, heavy.Values["movement.walk"].Value);
        var attack = Assert.Single(heavy.ActionProjection!.Actions.Single(a =>
            a.ActionKey == "weapon:club").OrdinaryAccuracy!.Options!);
        Assert.Equal("disadvantage", attack.RollMode);
        var disabled = projector.Project(input with { Encumbrance = new(false, 0) });
        Assert.Equal("disabled", disabled.Encumbrance!.Status);
        Assert.Equal(30, disabled.Values["movement.walk"].Value);
        Assert.Equal("normal", Assert.Single(disabled.ActionProjection!.Actions.Single(a =>
            a.ActionKey == "weapon:club").OrdinaryAccuracy!.Options!).RollMode);
        var unknown = projector.Project(input with { Encumbrance = new(true) });
        Assert.Equal("unresolved", unknown.Encumbrance!.Status);
        Assert.Null(unknown.Values["movement.walk"].Value);
        Assert.Null(Assert.Single(unknown.ActionProjection!.Actions.Single(a =>
            a.ActionKey == "weapon:club").OrdinaryAccuracy!.Options!).RollMode);
        Assert.Equal(0, projector.Project(input with { BaseWalkSpeed = 15 }).Values["movement.walk"].Value);
        var spell = NativeOrdinaryAttackProjection.SpellBasis(catalog, heavy, []);
        Assert.Equal("normal", spell.Options.Single(o => o.GoverningAbility == "charisma").RollMode);
        Assert.Equal("disadvantage", spell.Options.Single(o => o.GoverningAbility == "strength").RollMode);
    }

    [Fact]
    public void UnknownWeaponTrainingAndUnknownArmorDoNotBecomeZero()
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 16 },
            [new("class.warlock", 1, "class-occurrence")],
            InventoryOccurrences: [new("weapon-one", "baseitem.longsword", 1, true, true, false)],
            ArmorPreview: new());
        var projector = new NativeCharacterProjector(catalog);
        var action = Assert.Single(projector.Project(input).ActionProjection!.Actions.Where(a => a.ActionKey == "weapon:weapon-one"));
        Assert.Equal("unresolved", action.OrdinaryAccuracy!.Status);
        Assert.Null(action.OrdinaryAccuracy.Options);
        var noArmorEvidence = input with
        {
            InventoryOccurrences = [new("weapon-one", "baseitem.club", 1, true, true, false)],
            ArmorPreview = null
        };
        action = Assert.Single(projector.Project(noArmorEvidence).ActionProjection!.Actions.Where(a => a.ActionKey == "weapon:weapon-one"));
        Assert.Equal("unresolved", action.OrdinaryAccuracy!.Status);
        Assert.Null(action.OrdinaryAccuracy.Options);
    }

    [Theory]
    [InlineData(NativeCombatWeaponQualification.Proficient, 0, 6)]
    [InlineData(NativeCombatWeaponQualification.Nonproficient, 0, 3)]
    [InlineData(NativeCombatWeaponQualification.Proficient, -2, 4)]
    [InlineData(NativeCombatWeaponQualification.Nonproficient, -2, 1)]
    public void SharedAccuracyUsesDistinctTrainingAndArmorContributions(NativeCombatWeaponQualification qualification,
        int armor, int expected)
    {
        var result = NativeCombatAttackModifiers.ResolveProjectedProgression(4, 3,
            NativeCombatAttackSourceKind.Weapon, qualification, 2, 0, armor);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.AttackBonus);
    }

    [Theory]
    [InlineData("spell.eldritch-blast", "attack", "ranged")]
    [InlineData("spell.chill-touch", "attack", "melee")]
    [InlineData("spell.acid-splash", "saving-throw", null)]
    public void NativeSpellReferenceDistinguishesAttackAndSave(string spellId, string status, string? delivery)
    {
        var profile = NativeOrdinarySpellAttackProfile.Read(Catalog(), spellId);
        Assert.Equal(status, profile.Status);
        Assert.Equal(delivery, profile.Delivery);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(-2, 3)]
    public void SpellBasisUsesSourceAbilityAndArmorWithoutWeaponNonproficiency(int armor, int expected)
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["charisma"] = 16, ["wisdom"] = 12 },
            [new("class.warlock", 3, "class-occurrence")],
            InventoryOccurrences: [], ArmorPreview: new());
        var character = new NativeCharacterProjector(catalog).Project(input) with
        {
            ArmorPreview = new("resolved", "suit", AttackRollAdjustment: armor)
        };
        var basis = NativeOrdinaryAttackProjection.SpellBasis(catalog, character, []);
        Assert.Equal("resolved", basis.Status);
        Assert.Equal(expected, basis.Options.Single(row => row.GoverningAbility == "charisma").Modifier);
        Assert.Equal(expected - 2, basis.Options.Single(row => row.GoverningAbility == "wisdom").Modifier);
        Assert.All(basis.Options, row => Assert.Equal(row.BaseAttackBonus, row.TrainingContribution));
        var unknown = NativeOrdinaryAttackProjection.SpellBasis(catalog,
            character with { ArmorPreview = new("training-unresolved", "suit") }, []);
        Assert.Equal("unresolved", unknown.Status);
        Assert.Empty(unknown.Options);
    }

    [Fact]
    public void OrdinaryEquipmentDoesNotTreatAttunedOrUnclassifiedItemsAsModeled()
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 16 },
            [new("class.warlock", 1, "class-occurrence")],
            InventoryOccurrences: [new("club", "baseitem.club", 1, true, true, false)],
            ArmorPreview: new());
        var projector = new NativeCharacterProjector(catalog);
        Assert.True(NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, input, projector.Project(input)));
        var worn = input with
        {
            InventoryOccurrences = [new("club", "baseitem.club", 1, true, true, false),
                new("mail", "baseitem.chain-mail", 1, true, true, false, ArmorManufacturedSizeIndex: 0)],
            ArmorPreview = new("mail", 0, 0)
        };
        var wornProjection = projector.Project(worn);
        Assert.True(NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, worn, wornProjection));
        Assert.False(NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, worn,
            wornProjection with { ArmorPreview = new("unresolved", "mail") }));
        var attuned = input with { InventoryOccurrences =
            [new("club", "baseitem.club", 1, true, true, false), new("other", null, 1, true, false, true)] };
        Assert.False(NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, attuned, projector.Project(attuned)));
        var equipped = attuned with { InventoryOccurrences =
            [new("club", "baseitem.club", 1, true, true, false), new("other", null, 1, true, true, false)] };
        Assert.False(NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, equipped, projector.Project(equipped)));
        var stowed = equipped with { InventoryOccurrences =
            [new("club", "baseitem.club", 1, true, true, false), new("other", null, 1, true, false, false)] };
        Assert.True(NativeOrdinaryAttackProjection.OrdinaryEquipmentComplete(catalog, stowed, projector.Project(stowed)));
    }

    [Fact]
    public void NativeFinesseAndThrownOptionsRetainTheirGoverningAbilityAndContextDependency()
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 16, ["dexterity"] = 12 },
            [new("class.warlock", 1, "class-occurrence")],
            InventoryOccurrences: [new("dagger", "baseitem.dagger", 1, true, true, false)],
            ArmorPreview: new(), ConditionIds: ["condition.frightened"]);
        var projection = new NativeCharacterProjector(catalog).Project(input);
        var accuracy = projection.ActionProjection!.Actions.Single(a => a.ActionKey == "weapon:dagger").OrdinaryAccuracy!;
        Assert.Equal("resolved", accuracy.Status);
        Assert.Equal(4, accuracy.Options!.Count);
        Assert.All(accuracy.Options, option =>
        {
            Assert.Equal(option.GoverningAbility == "strength" ? 3 : 1, option.Modifier);
            Assert.Null(option.RollMode);
            Assert.NotNull(option.RollModeReason);
        });
    }

    [Fact]
    public void VerifiedOrdinaryDamageKeepsFinesseChoicesAndIndependentBeamDice()
    {
        var catalog = Catalog();
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 16, ["dexterity"] = 8, ["charisma"] = 18 },
            [new("class.warlock", 1, "class-occurrence")],
            InventoryOccurrences: [new("dagger", "baseitem.dagger", 1, true, true, false)],
            ArmorPreview: new(), ConditionIds: ["condition.dazzled"]);
        var projection = new NativeCharacterProjector(catalog).Project(input);
        var projected = NativeOrdinaryAttackProjection.Attach(catalog, projection.ActionProjection!,
            projection.Inventory, projection.ArmorPreview, projection.Values, input.ConditionIds!, true);
        var dagger = projected.Actions.Single(action => action.ActionKey == "weapon:dagger");
        Assert.Equal("partial", dagger.State);
        Assert.Equal(4, dagger.OrdinaryDamage!.Count);
        Assert.All(dagger.OrdinaryDamage!, row =>
        {
            Assert.Contains(row.Delivery, new[] { "melee", "thrown" });
            Assert.Equal((1, 4, "piercing"), (row.Count, row.Sides, row.DamageType));
            Assert.Equal(row.GoverningAbility == "strength" ? 3 : -1, row.Modifier);
        });
        var blast = projected.Actions.Single(action => action.ActionKey == "feature:class-feature.warlock.eldritch-blast");
        Assert.Equal("partial", blast.State);
        Assert.Equal(new NativeOrdinaryActionDamage("beam", "spell", null, 1, 10, 0, "force"),
            Assert.Single(blast.OrdinaryDamage!));
    }

    private static NativeCatalogSnapshot Catalog()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "data", "rulesets",
            "first-party-001", "native", "equipment-qualifications.json")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(directory!.FullName, "data", "rulesets"), "first-party-001"));
    }
}
