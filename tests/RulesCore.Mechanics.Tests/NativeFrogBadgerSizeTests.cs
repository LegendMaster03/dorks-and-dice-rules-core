using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeFrogBadgerSizeTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(dir.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    [Theory]
    [InlineData("frog", 3, "swim", "Swallow")]
    [InlineData("badger", 2, "burrow", "Keen Smell")]
    public void SelectedSizeAndAuthoredLevelAreIndependent(string species, int giantLevel, string locomotion, string trait)
    {
        var catalog = Catalog.Value;
        var projector = new NativeCreatureProjector(catalog);
        var id = "monster." + species;
        var preset = Assert.Single(projector.ListLevelPresets(id), x => x.Id == "giant-" + species);
        Assert.Equal(giantLevel, preset.TotalLevel);
        Assert.Equal("size.medium", preset.SizeId);
        Assert.Equal(1, projector.DefaultPreviewLevel(id));
        Assert.False(catalog.TryGetById("monster.giant-" + species, out _));
        Assert.True(catalog.TryGetById("monster.giant-toad", out _));
        int lastHp = 0;
        for (int level = 1; level <= 4; level++)
        {
            var tiny = projector.ProjectAtLevel(id, level);
            var resized = projector.ProjectAtLevel(id, level, sizeOverride: preset.SizeId);
            Assert.True(tiny.Status == "partial", string.Join("; ", tiny.Issues.Select(i => i.Detail)));
            Assert.True(resized.Status == "partial", string.Join("; ", resized.Issues.Select(i => i.Detail)));
            Assert.Equal("size.tiny", tiny.SizeId);
            Assert.Equal("size.medium", resized.SizeId);
            Assert.Equal("creature-type.beast", resized.CreatureTypeId);
            Assert.Null(resized.ChallengeRating);
            Assert.Null(resized.SourceCombat);
            Assert.Equal(level, resized.CreatureLevel);
            Assert.Equal(tiny.Values["ac.base"].Value - 2, resized.Values["ac.base"].Value);
            foreach (string key in new[] { "movement.walk", "movement." + locomotion, "hit-points.maximum" })
                Assert.Equal(tiny.Values[key], resized.Values[key]);
            int hp = Assert.IsType<int>(resized.Values["hit-points.maximum"].Value);
            Assert.True(hp > lastHp);
            lastHp = hp;
            var bite = Assert.Single(tiny.NaturalAttackProfiles!);
            Assert.Equal("bite", bite.ProfileId);
            var resizedBite = Assert.Single(resized.NaturalAttackProfiles!);
            Assert.Equal(bite.ReachFeet, resizedBite.ReachFeet);
            Assert.Equal(bite.DamageDice.ToArray(), resizedBite.DamageDice.ToArray());
            Assert.Contains(resized.ReferenceTraits!, x => x.Name == trait);
        }
    }

    [Fact]
    public void SwallowUsesCurrentSizeAndExactOccupiedJawNotGenericGrappleSize()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var hold = new NativeGrappleHold("bite-hold", "frog", "target", "jaw");
        foreach (int level in new[] { 1, 3 })
        {
            var medium = projector.ProjectAtLevel("monster.frog", level, sizeOverride: "size.medium");
            var tiny = projector.ProjectAtLevel("monster.frog", level, sizeOverride: "size.tiny");
            Assert.True(NativeSwallowEligibility.CanSwallow(hold, "frog", "target", medium.SizeId, "size.medium", false));
            Assert.True(NativeSwallowEligibility.CanSwallow(hold, "frog", "target", medium.SizeId, "size.small", false));
            Assert.False(NativeSwallowEligibility.CanSwallow(hold, "frog", "target", medium.SizeId, "size.large", false));
            Assert.False(NativeSwallowEligibility.CanSwallow(hold, "frog", "target", tiny.SizeId, "size.small", false));
        }
        bool Eligible(NativeGrappleHold? candidate, bool occupied = false) =>
            NativeSwallowEligibility.CanSwallow(candidate, "frog", "target", "size.medium", "size.small", occupied);
        Assert.False(Eligible(null));
        Assert.False(Eligible(hold with { HolderId = "other" }));
        Assert.False(Eligible(hold with { HeldId = "other" }));
        Assert.False(Eligible(hold with { LimbId = "hand", Pinned = true }));
        Assert.False(Eligible(hold with { Weapon = new("hook", 0, "hook", "trait.hook", ["hand"]) }));
        Assert.False(Eligible(hold, true));
        var text = Assert.Single(projector.ProjectAtLevel("monster.frog", 1).ReferenceTraits!, x => x.Name == "Swallow").Description;
        Assert.Contains("Do not recheck size", text);
        Assert.Contains("no acid damage", text);
        Assert.Contains("clear the frog’s occupied mouth", text);
    }
}
