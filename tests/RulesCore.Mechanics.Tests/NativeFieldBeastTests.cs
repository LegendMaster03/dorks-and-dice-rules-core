using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeFieldBeastTests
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
    [InlineData("cat", 1, 2, "climb", 40, "scratch", "slashing", "Jumper")]
    [InlineData("deer", 1, 4, "walk", 50, "ram", "bludgeoning", "Agile")]
    [InlineData("baboon", 1, 3, "climb", 30, "bite", "piercing", "Pack Tactics")]
    [InlineData("raven", 1, 2, "fly", 50, "beak", "piercing", "Mimicry")]
    [InlineData("vulture", 1, 5, "fly", 50, "beak", "piercing", "Keen Sight and Smell")]
    [InlineData("mule", 2, 11, "walk", 40, "hooves", "bludgeoning", "Beast of Burden")]
    [InlineData("pony", 2, 11, "walk", 40, "hooves", "bludgeoning", null)]
    [InlineData("riding-horse", 2, 13, "walk", 60, "hooves", "bludgeoning", null)]
    [InlineData("draft-horse", 2, 15, "walk", 40, "hooves", "bludgeoning", null)]
    [InlineData("camel", 2, 17, "walk", 50, "bite", "bludgeoning", null)]
    public void NativeFieldBeastKeepsItsDefaultAndCanAdvance(
        string name, int defaultLevel, int hp, string speed, int feet,
        string attack, string damageType, string? trait)
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var id = "monster." + name;
        Assert.Equal(defaultLevel, projector.DefaultPreviewLevel(id));
        int previousHitPoints = 0;
        for (int level = 1; level <= 4; level++)
        {
            var projected = projector.ProjectAtLevel(id, level);
            Assert.True(projected.Status == "partial", string.Join("; ", projected.Issues.Select(i => i.Detail)));
            Assert.Equal("creature-type.beast", projected.CreatureTypeId);
            Assert.Null(projected.ChallengeRating);
            Assert.Null(projected.SourceCombat);
            Assert.Equal(feet, projected.Values["movement." + speed].Value);
            int currentHitPoints = Assert.IsType<int>(projected.Values["hit-points.maximum"].Value);
            Assert.True(currentHitPoints > previousHitPoints);
            previousHitPoints = currentHitPoints;
            if (level == defaultLevel) Assert.Equal(hp, currentHitPoints);
            var natural = Assert.Single(projected.NaturalAttackProfiles!);
            Assert.Equal(attack, natural.ProfileId);
            Assert.Equal(damageType, Assert.Single(natural.DamageDice).DamageTypeId);
            if (trait is not null)
                Assert.Contains(projected.ReferenceTraits!, t => t.Name == trait && !t.Description.Contains("{@"));
        }
        Assert.Equal("unsupported", projector.ProjectAtLevel(id, 5).Status);
    }
}
