using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeRoutineBeastTests
{
    private static readonly DirectoryInfo Root = FindRoot();
    private static DirectoryInfo FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx"))) return dir;
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    }
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
        NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(Path.Combine(Root.FullName, "data", "rulesets"), "first-party-001")));

    public static IEnumerable<object[]> Creatures()
    {
        using var f = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root.FullName, "tests", "fixtures", "routine-beast-cutover.json")));
        foreach (var row in f.RootElement.GetProperty("converted").EnumerateArray())
            yield return [row.GetString()!, "creature-type.beast"];
        foreach (var plant in f.RootElement.GetProperty("convertedOtherTypes").EnumerateObject())
            yield return [plant.Name, plant.Value.GetString()!];
    }

    [Theory]
    [MemberData(nameof(Creatures))]
    public void AuthoredCreaturesProjectAtEveryLevelWithWorkingAttacksAndHealth(string id, string creatureType)
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        var range = p.AuthoredLevelRange(id);
        Assert.NotNull(range);
        var (min, max) = range!.Value;
        Assert.InRange(p.DefaultPreviewLevel(id)!.Value, min, max);
        int lastHp = 0;
        for (int level = min; level <= max; level++)
        {
            var x = p.ProjectAtLevel(id, level);
            Assert.True(x.Status == "partial", string.Join("; ", x.Issues.Select(i => i.Detail)));
            Assert.Equal(creatureType, x.CreatureTypeId);
            Assert.Null(x.SourceCombat);
            Assert.Null(x.ChallengeRating);
            if (id == "monster.seahorse" && level < 4)
                Assert.Empty(x.NaturalAttackProfiles ?? []);
            else
                Assert.NotEmpty(x.NaturalAttackProfiles!);
            Assert.True(x.Values["hit-points.maximum"].Value is int hp && hp > lastHp, $"{id} level {level}: invalid HP");
            lastHp = Assert.IsType<int>(x.Values["hit-points.maximum"].Value);
            Assert.NotNull(x.Values["ac.normal"].Value);
        }
    }

    [Theory]
    [InlineData("bat", "size.large", "fly")]
    [InlineData("lizard", "size.large", "climb")]
    [InlineData("weasel", "size.medium", "climb")]
    [InlineData("venomous-snake", "size.medium", "swim")]
    public void GiantPresetsDoNotMakeSizeSelectASecondIdentityOrImplyStatGrowth(string name, string giantSize, string mode)
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        string id = "monster." + name;
        Assert.False(Catalog.Value.TryGetById("monster.giant-" + name, out _));
        var giant = Assert.Single(p.ListLevelPresets(id), x => x.Id == "giant-" + name);
        Assert.Equal(giantSize, giant.SizeId);
        var ordinary = p.ProjectAtLevel(id, giant.TotalLevel);
        var resized = p.ProjectAtLevel(id, giant.TotalLevel, sizeOverride: giant.SizeId);
        Assert.Equal(giantSize, resized.SizeId);
        Assert.Equal(ordinary.Values["hit-points.maximum"], resized.Values["hit-points.maximum"]);
        Assert.Equal(ordinary.Values["movement." + mode], resized.Values["movement." + mode]);
        Assert.Equal(Assert.Single(ordinary.NaturalAttackProfiles!).ReachFeet, Assert.Single(resized.NaturalAttackProfiles!).ReachFeet);
    }

    [Fact]
    public void SimilarBeastsKeepTheDifferencesThatAffectTactics()
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        var snake = p.ProjectAtLevel("monster.venomous-snake", 2, sizeOverride: "size.tiny");
        var bite = Assert.Single(snake.NaturalAttackProfiles!);
        Assert.Equal(10, bite.ReachFeet);
        Assert.Equal(new[] { "piercing", "poison" }, bite.DamageDice.Select(g => g.DamageTypeId));
        var bat = p.ProjectAtLevel("monster.bat", 1);
        Assert.Contains(bat.ReferenceTraits!, t => t.Name == "Echolocation" && t.Description.Contains("Deafened"));
        var mastiff = p.ProjectAtLevel("monster.mastiff", 1);
        Assert.DoesNotContain(mastiff.ReferenceTraits!, t => t.Name == "Pack Tactics");
        Assert.Equal(0, Assert.Single(mastiff.AttackConditionRiders!).MaximumTargetSizeDifference);
        Assert.Contains(p.ProjectAtLevel("monster.jackal", 1).ReferenceTraits!, t => t.Name == "Pack Tactics");
        var bloodHawk = p.ProjectAtLevel("monster.blood-hawk", 2);
        Assert.Equal("beak", Assert.Single(bloodHawk.NaturalAttackProfiles!).ProfileId);
        Assert.Contains(bloodHawk.ReferenceTraits!, t => t.Name == "Hunting the Wounded");
        var reef = p.ProjectAtLevel("monster.reef-shark", 4);
        Assert.Contains(reef.ReferenceTraits!, t => t.Name == "Pack Tactics");
        Assert.DoesNotContain(reef.ReferenceTraits!, t => t.Name == "Blood Frenzy");
        Assert.Contains(p.ProjectAtLevel("monster.hunter-shark", 6).ReferenceTraits!, t => t.Name == "Blood Frenzy");
        Assert.Contains(p.ProjectAtLevel("monster.giant-shark", 8).ReferenceTraits!, t => t.Name == "Double Bite");
    }
    [Fact]
    public void BoarAndArachnidsPreserveTheirDistinctCombatProcedures()
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        Assert.False(Catalog.Value.TryGetById("monster.giant-boar", out _));
        Assert.True(Catalog.Value.TryGetById("monster.giant-crab", out _));
        var lower = p.ProjectAtLevel("monster.boar", 2, sizeOverride: "size.large");
        var higher = p.ProjectAtLevel("monster.boar", 5, sizeOverride: "size.medium");
        Assert.Contains("7 damage", Assert.Single(lower.ReferenceTraits!, t => t.Name == "Relentless").Description);
        Assert.Contains("10 damage", Assert.Single(higher.ReferenceTraits!, t => t.Name == "Relentless").Description);
        Assert.Contains("20 feet straight", Assert.Single(higher.ReferenceTraits!, t => t.Name == "Charging Gore").Description);
        Assert.Contains("2d6 Piercing", Assert.Single(higher.ReferenceTraits!, t => t.Name == "Charging Gore").Description);
        var spider = p.ProjectAtLevel("monster.giant-wolf-spider", 2);
        Assert.Equal(40, spider.Values["movement.climb"].Value);
        Assert.Contains(spider.ReferenceTraits!, t => t.Name == "Web Sense");
        Assert.Equal(2, Assert.Single(Assert.Single(spider.NaturalAttackProfiles!).DamageDice, d => d.DamageTypeId == "poison").Count);
        Assert.Equal("sting", Assert.Single(p.ProjectAtLevel("monster.scorpion", 1).NaturalAttackProfiles!).ProfileId);
        Assert.NotNull(p.AuthoredLevelRange("monster.giant-spider"));
        Assert.NotNull(p.AuthoredLevelRange("monster.giant-scorpion"));
    }

    [Fact]
    public void AwakenedPlantsShareDisguiseAndFireVulnerabilityNotAllDefenses()
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        var shrub = p.ProjectAtLevel("monster.awakened-shrub", 3);
        var tree = p.ProjectAtLevel("monster.awakened-tree", 7);
        foreach (var projection in new[] { shrub, tree })
        {
            Assert.Contains(projection.ReferenceTraits!, t => t.Name == "False Appearance");
            Assert.Contains(projection.DamageDefenses!, d => d.Kind == "vulnerability" && d.DamageTypeId == "fire" && d.Amount == 100);
            Assert.Contains(projection.DamageDefenses!, d => d.Kind == "resistance" && d.DamageTypeId == "piercing" && d.Amount == 50);
        }
        Assert.DoesNotContain(shrub.DamageDefenses!, d => d.DamageTypeId == "bludgeoning");
        Assert.Contains(tree.DamageDefenses!, d => d.Kind == "resistance" && d.DamageTypeId == "bludgeoning" && d.Amount == 50);
        Assert.Equal(10m, Assert.Single(tree.NaturalAttackProfiles!).ReachFeet);
    }

}
