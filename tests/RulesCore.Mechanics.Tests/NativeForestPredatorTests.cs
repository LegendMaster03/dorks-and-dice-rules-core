using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeForestPredatorTests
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
    [InlineData("black-bear", 3, 19, 30, 30, 30, 1, "Multiattack")]
    [InlineData("brown-bear", 3, 22, 40, 30, 0, 2, "Toppling Claw", "Multiattack")]
    [InlineData("polar-bear", 5, 42, 40, 0, 40, 1, "Multiattack")]
    [InlineData("panther", 3, 13, 50, 40, 0, 1, "Pounce", "Nimble Escape")]
    [InlineData("tiger", 4, 30, 40, 0, 0, 1, "Toppling Rend", "Nimble Escape")]
    [InlineData("saber-toothed-tiger", 7, 52, 40, 0, 0, 1, "Pounce", "Running Leap", "Nimble Escape", "Multiattack")]
    [InlineData("lion", 4, 22, 50, 0, 0, 1, "Pounce", "Running Leap", "Pack Tactics", "Roar", "Multiattack")]
    public void NativePredatorsKeepSpeciesSpecificMovementAttacksAndTactics(
        string name, int defaultLevel, int hitPoints, int walk, int climb, int swim,
        int attackProfiles, params string[] distinctiveTraits)
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var id = "monster." + name;
        Assert.Equal(defaultLevel, projector.DefaultPreviewLevel(id));
        int previousHitPoints = 0;
        for (int level = 1; level <= 8; level++)
        {
            var p = projector.ProjectAtLevel(id, level);
            Assert.True(p.Status == "partial", string.Join("; ", p.Issues.Select(i => i.Detail)));
            Assert.Equal("creature-type.beast", p.CreatureTypeId);
            Assert.Null(p.ChallengeRating);
            Assert.Null(p.SourceCombat);
            int Speed(string mode) => p.Values.GetValueOrDefault("movement." + mode)?.Value ?? 0;
            Assert.Equal(walk, Speed("walk"));
            Assert.Equal(climb, Speed("climb"));
            Assert.Equal(swim, Speed("swim"));
            int hp = Assert.IsType<int>(p.Values["hit-points.maximum"].Value);
            Assert.True(hp > previousHitPoints);
            previousHitPoints = hp;
            Assert.Equal(attackProfiles, p.NaturalAttackProfiles!.Count);
            Assert.Contains(p.ReferenceTraits!, t => t.Name == "Keen Smell");
            if (level != defaultLevel) continue;
            Assert.Equal(hitPoints, hp);
            Assert.Equal(distinctiveTraits.Append("Keen Smell").Order(), p.ReferenceTraits!.Select(t => t.Name).Order());
            Assert.All(p.ReferenceTraits!, t => Assert.DoesNotContain("{@", t.Description));
        }
        Assert.Equal("unsupported", projector.ProjectAtLevel(id, 9).Status);
    }

    [Fact]
    public void LionCanRoarWithinItsAuthoredSequenceWithoutChangingPantherOrTiger()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var lion = projector.ProjectAtLevel("monster.lion", 4);
        var panther = projector.ProjectAtLevel("monster.panther", 3);
        var tiger = projector.ProjectAtLevel("monster.tiger", 4);
        Assert.Contains("replace one", Assert.Single(lion.ReferenceTraits!, t => t.Name == "Multiattack").Description);
        Assert.Contains("DC 11 Will", Assert.Single(lion.ReferenceTraits!, t => t.Name == "Roar").Description);
        Assert.DoesNotContain(panther.ReferenceTraits!, t => t.Name is "Roar" or "Multiattack");
        Assert.DoesNotContain(tiger.ReferenceTraits!, t => t.Name is "Pounce" or "Roar" or "Multiattack");
        Assert.Contains("the predator’s current size or smaller",
            Assert.Single(tiger.ReferenceTraits!, t => t.Name == "Toppling Rend").Description);
    }
}
