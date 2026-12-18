using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeChargingBeastTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(directory.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    [Theory]
    [InlineData("elk", 2, 11, 50, "ram", "1d6")]
    [InlineData("warhorse", 3, 19, 60, "hooves", "2d4")]
    public void NativeChargeKeepsItsAttackAndOwnDamageRider(string name, int defaultLevel,
        int hitPoints, int walk, string attack, string extraDice)
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var id = "monster." + name;
        Assert.Equal(defaultLevel, projector.DefaultPreviewLevel(id));
        int previousHitPoints = 0;
        for (int level = 1; level <= 4; level++)
        {
            var beast = projector.ProjectAtLevel(id, level);
            Assert.True(beast.Status == "partial", string.Join("; ", beast.Issues.Select(i => i.Detail)));
            Assert.Equal("creature-type.beast", beast.CreatureTypeId);
            Assert.Null(beast.ChallengeRating);
            Assert.Null(beast.SourceCombat);
            Assert.Equal("size.large", beast.SizeId);
            Assert.Equal(walk, beast.Values["movement.walk"].Value);
            int currentHitPoints = Assert.IsType<int>(beast.Values["hit-points.maximum"].Value);
            Assert.True(currentHitPoints > previousHitPoints);
            previousHitPoints = currentHitPoints;
            if (level == defaultLevel) Assert.Equal(hitPoints, currentHitPoints);
            var profile = Assert.Single(beast.NaturalAttackProfiles!);
            Assert.Equal(attack, profile.ProfileId);
            Assert.Equal("bludgeoning", Assert.Single(profile.DamageDice).DamageTypeId);
            var description = Assert.Single(beast.ReferenceTraits!, t => t.Name == "Toppling Charge").Description;
            Assert.Contains("at least 20 feet straight", description);
            Assert.Contains("its current size or smaller", description);
            Assert.Contains("extra " + extraDice, description);
            Assert.Contains("falls Prone", description);
        }
    }

    [Fact]
    public void GiantGoatPresetSetsBothIndependentChoicesWithoutChangingEntryIdentity()
    {
        var catalog = Catalog.Value;
        var projector = new NativeCreatureProjector(catalog);
        const string id = "monster.goat";
        Assert.False(catalog.TryGetById("monster.giant-goat", out _));
        Assert.True(catalog.TryGetById("monster.giant-elk", out _));
        var giant = Assert.Single(projector.ListLevelPresets(id), p => p.Id == "giant-goat");
        Assert.Equal("size.large", giant.SizeId);
        Assert.Equal(3, giant.TotalLevel);
        var large1 = projector.ProjectAtLevel(id, 1, sizeOverride: giant.SizeId);
        var medium3 = projector.ProjectAtLevel(id, giant.TotalLevel);
        var large3 = projector.ProjectAtLevel(id, giant.TotalLevel, sizeOverride: giant.SizeId);
        Assert.Equal("size.large", large1.SizeId);
        Assert.Equal("size.medium", medium3.SizeId);
        Assert.Equal(4, large1.Values["hit-points.maximum"].Value);
        Assert.Equal(19, large3.Values["hit-points.maximum"].Value);
        Assert.Equal(medium3.Values["hit-points.maximum"], large3.Values["hit-points.maximum"]);
        Assert.Equal(30, large3.Values["movement.climb"].Value);
        Assert.Contains(large1.ReferenceTraits!, t => t.Name == "Sure-Footed");
        var approach = Assert.Single(large1.ReferenceTraits!, t => t.Name == "Ram Run-Up").Description;
        Assert.Contains("instead of its ordinary damage", approach);
        Assert.DoesNotContain("its current size or smaller", approach);
        Assert.DoesNotContain(large1.ReferenceTraits!, t => t.Name == "Toppling Charge");
        Assert.DoesNotContain(medium3.ReferenceTraits!, t => t.Name == "Ram Run-Up");
        var toppling = Assert.Single(medium3.ReferenceTraits!, t => t.Name == "Toppling Charge").Description;
        Assert.Contains("at least 20 feet straight", toppling);
        Assert.Contains("its current size or smaller", toppling);
        Assert.Contains("extra 2d4", toppling);
        Assert.Contains("falls Prone", toppling);
        Assert.Equal(toppling, Assert.Single(large3.ReferenceTraits!, t => t.Name == "Toppling Charge").Description);
    }
}
