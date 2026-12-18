using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeWolfProgressionTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var root = new DirectoryInfo(AppContext.BaseDirectory); root is not null; root = root.Parent)
            if (File.Exists(Path.Combine(root.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(root.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    [Fact]
    public void OneWolfProgressionProvidesBothPresetsAndNoLegacyCr()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        Assert.False(Catalog.Value.TryGetById("monster.dire-wolf", out _));
        Assert.Equal(2, projector.DefaultPreviewLevel("monster.wolf"));
        Assert.Equal((1, 8), projector.AuthoredLevelRange("monster.wolf"));
        Assert.Equal(new[] { 2, 5 }, projector.ListLevelPresets("monster.wolf").Select(p => p.TotalLevel).ToArray());
        int lastHealth = 0;
        for (int level = 1; level <= 8; level++)
        {
            var p = projector.ProjectAtLevel("monster.wolf", level);
            Assert.True(p.Status == "partial", string.Join("; ", p.Issues.Select(i => i.Code + ": " + i.Detail)));
            Assert.Equal(level, p.CreatureLevel);
            Assert.Equal(level, Assert.Single(p.HitDice).Maximum);
            Assert.Equal("creature-type.beast", Assert.Single(p.TypeMemberships!).TypeId);
            Assert.Null(p.ChallengeRating);
            Assert.Null(p.SourceCombat);
            Assert.Null(p.AdvancedComponents);
            Assert.Equal(level < 5 ? "size.medium" : "size.large", p.SizeId);
            Assert.Equal(level < 5 ? 40 : 50, p.Values["movement.walk"].Value);
            Assert.Equal(level < 5 ? 10 : 9, p.Values["ac.base"].Value);
            Assert.True(p.Values["hit-points.maximum"].Value > lastHealth);
            lastHealth = p.Values["hit-points.maximum"].Value!.Value;
            var bite = Assert.Single(p.NaturalAttackProfiles!);
            Assert.Equal("bite", bite.ProfileId);
            Assert.Equal(5m, bite.ReachFeet);
            var dice = Assert.Single(bite.DamageDice);
            Assert.Equal(level < 5 ? 1 : 2, dice.Count);
            Assert.Equal(6, dice.Faces);
            var knockdown = Assert.Single(p.AttackConditionRiders!);
            Assert.Equal("bite", knockdown.AttackProfileId);
            Assert.Equal(0, knockdown.MaximumTargetSizeDifference);
            Assert.Equal("condition.prone", knockdown.ConditionId);
            var pack = Assert.Single(p.ReferenceTraits!, t => t.Id == "trait.creature.pack-tactics");
            Assert.Equal("trait.creature.pack-tactics", pack.Id);
            Assert.Contains("separate combatant", pack.Description);
        }
        Assert.Equal("unsupported", projector.ProjectAtLevel("monster.wolf", 0).Status);
        Assert.Equal("unsupported", projector.ProjectAtLevel("monster.wolf", 9).Status);
        Assert.Equal("unavailable", projector.ProjectAtLevel("monster.dire-wolf", 5).Status);
    }

    [Fact]
    public void KnockdownTracksTheWolfsActualSizeAndUnknownSizesDoNotQualify()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var medium = projector.ProjectAtLevel("monster.wolf", 2);
        var large = projector.ProjectAtLevel("monster.wolf", 5);
        var bite = Assert.Single(medium.AttackConditionRiders!);
        Assert.True(bite.EligibleTargetSize(medium.SizeId!, "size.small"));
        Assert.True(bite.EligibleTargetSize(medium.SizeId!, "size.medium"));
        Assert.False(bite.EligibleTargetSize(medium.SizeId!, "size.large"));
        Assert.True(bite.EligibleTargetSize(large.SizeId!, "size.large"));
        Assert.False(bite.EligibleTargetSize(large.SizeId!, "size.huge"));
        Assert.Null(bite.EligibleTargetSize(large.SizeId!, "unknown"));
    }
}
