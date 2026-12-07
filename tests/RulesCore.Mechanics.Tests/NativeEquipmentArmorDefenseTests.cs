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
    public void MissingFitOrUnverifiedCompositionNeverSuppliesArmorEffects()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(new(f.Catalog.RulesetId, f.Catalog.Fingerprint, []));
        foreach (var holding in new[]
        {
            f.Holding with { FitVerified = false },
            f.Holding with { EquippedAndPhysicalStateVerified = false },
            f.Holding with { WearerSizeIndex = 2 },
            f.Holding with { UnchangedOrdinaryStatisticsVerified = false },
            f.Holding with { ManufacturedSizeIndex = 1 },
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
                 {"id":"equipment.group.armor.medium","name":"Medium Armor","kind":"equipment-group","equipmentCategory":"armor"}],
                 "equipmentTypes":[
                 {"id":"equipment.armor.chain-mail","name":"Chain Mail","kind":"equipment-type","equipmentCategory":"armor",
                  "groupIds":["equipment.group.armor.medium"],
                  "armorStatistics":{"protectionContribution":6,"avoidanceContribution":-2,"armorCheckPenalty":-3,"speedAdjustmentFeet":-5}}]}
                """);
            File.WriteAllText(Path.Combine(native, "items.json"), """
                [{"id":"baseitem.chain-mail","name":"Chain Mail","kind":"item",
                  "inventoryCategory":"armor","equipmentTypeId":"equipment.armor.chain-mail",
                  "status":"ordinary-armor-reference","manufacturedCreatureSize":"medium","designedAnatomy":"humanoid"}]
                """);
            File.WriteAllText(Path.Combine(native, "features.json"), """
                [{"id":"feature.armor-training","name":"Armor Training","kind":"feature",
                  "equipmentTrainingGrants":{"fixed":[{"id":"medium-training","targetId":"equipment.group.armor.medium"}]}}]
                """);
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            Holding = new("armor-holding", 1,
                new("baseitem.chain-mail", Catalog.RulesetId, Catalog.Fingerprint),
                0, 0, true, true, true);
        }

        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
