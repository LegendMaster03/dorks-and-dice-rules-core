using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardInspirationTests
{
    private sealed class Authority(bool allowed = true) : INativeBardInspirationAuthority
    {
        public bool AuthorizesGrant(NativeBardInspirationGrantContext context,
            NativeBardInspirationGrantCommand command) => allowed;
        public bool AuthorizesUse(NativeBardInspirationUseContext context,
            NativeBardInspirationUseCommand command) => allowed;
        public bool AuthorizesRecovery(NativeBardInspirationRecoveryContext context,
            NativeBardInspirationRecoveryCommand command) => allowed;
    }

    private static NativeCharacterProjection Projection(int level, int current, int maximum = 3)
    {
        var features = new List<string> { "class-feature.bard.bardic-inspiration-level-1" };
        if (level >= 5) features.Add("class-feature.bard.font-of-inspiration-level-5");
        if (level >= 18) features.Add("class-feature.bard.superior-inspiration-level-18");
        return new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric>(), features,
            [new(NativeBardInspiration.ResourceId, maximum, current,
                level >= 5 ? "short-or-long-rest" : "long-rest")], [], []);
    }

    private static NativeBardInspirationGrantContext Context(int level = 5, int current = 3) =>
        new("bard", "ally", level, Projection(level, current), null, 7, 100);
    private static NativeBardInspirationGrantCommand GrantCommand() =>
        new("grant-1", 7, 60, true, true, true);
    private static NativeBardInspirationUseCommand UseCommand() =>
        new("use-1", 8, "failed-roll", true, 10, 8);

    [Theory]
    [InlineData(1, 6)]
    [InlineData(5, 8)]
    [InlineData(10, 10)]
    [InlineData(15, 12)]
    public void GrantPaysOnceAndPinsDieSize(int level, int faces)
    {
        var grant = NativeBardInspiration.Grant(Context(level), GrantCommand(), new Authority());
        Assert.Equal("resolved", grant.Status);
        Assert.Equal(2, grant.ResourceCurrent);
        Assert.Equal(8L, grant.NextRevision);
        var die = Assert.IsType<NativeHeldBardicInspiration>(grant.HeldDie);
        Assert.Equal(faces, die.Faces);
        Assert.Equal(3700L, die.ExpiresAtSeconds);
        var use = NativeBardInspiration.Use(new("ally", die, 8, 3699),
            UseCommand() with { InspirationRoll = faces }, new Authority());
        Assert.Equal("resolved", use.Status);
        Assert.Null(use.ResourceCurrent);
        Assert.Null(use.HeldDie);
        Assert.Equal(10 + faces, use.AdjustedTotal);
        Assert.Equal(faces, use.AppliedBonus);
    }

    [Fact]
    public void GrantRejectsDuplicateAcrossSourcesAndPermitsExpiredReplacement()
    {
        var context = Context();
        var die = NativeBardInspiration.Grant(context, GrantCommand(), new Authority()).HeldDie!;
        var other = context with { BardId = "other-bard", ExistingDie = die, GameTimeSeconds = 3699 };
        Assert.Equal("already-inspired", NativeBardInspiration.Grant(other, GrantCommand(), new Authority()).Status);
        var replacement = NativeBardInspiration.Grant(other with { GameTimeSeconds = 3700 },
            GrantCommand() with { EventId = "grant-2" }, new Authority());
        Assert.Equal("resolved", replacement.Status);
        Assert.Equal("other-bard", replacement.HeldDie!.BardId);
    }

    [Fact]
    public void GrantAndUseFailWithoutEligibilityCurrentRevisionAndAuthority()
    {
        var c = Context();
        var g = GrantCommand();
        Assert.Equal("stale-revision", NativeBardInspiration.Grant(c, g with { ExpectedRevision = 6 }, new Authority()).Status);
        Assert.Equal("ineligible-recipient", NativeBardInspiration.Grant(c with { RecipientId = "bard" }, g, new Authority()).Status);
        Assert.Equal("ineligible-recipient", NativeBardInspiration.Grant(c, g with { DistanceFeet = 61 }, new Authority()).Status);
        Assert.Equal("ineligible-recipient", NativeBardInspiration.Grant(c, g with { PerceivesExpression = false }, new Authority()).Status);
        Assert.Equal("ineligible-recipient", NativeBardInspiration.Grant(c, g with { MinorActionAvailable = false }, new Authority()).Status);
        Assert.Equal("insufficient-resource", NativeBardInspiration.Grant(Context(current: 0), g, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardInspiration.Grant(c, g, new Authority(false)).Status);
        var die = NativeBardInspiration.Grant(c, g, new Authority()).HeldDie!;
        var u = new NativeBardInspirationUseContext("ally", die, 8, 200);
        var cmd = UseCommand();
        Assert.Equal("expired", NativeBardInspiration.Use(u with { GameTimeSeconds = 3700 }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-roll", NativeBardInspiration.Use(u, cmd with { EligibleFailedD20Test = false }, new Authority()).Status);
        Assert.Equal("invalid-roll", NativeBardInspiration.Use(u, cmd with { InspirationRoll = 9 }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardInspiration.Use(u, cmd, new Authority(false)).Status);
        Assert.Equal("stale-revision", NativeBardInspiration.Use(u with { Revision = 9 }, cmd, new Authority()).Status);
        Assert.Equal("no-held-die", NativeBardInspiration.Use(u with { HeldDie = null }, cmd, new Authority()).Status);
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 3)]
    public void RestUsesSharedRecoveryContract(int level, int expected)
    {
        var c = new NativeBardInspirationRecoveryContext("bard", level, Projection(level, 0), 7);
        Assert.Equal(expected, NativeBardInspiration.Recover(c,
            new("rest", 7, NativeRecoveryEvent.ShortRest), new Authority()).ResourceCurrent);
        Assert.Equal(3, NativeBardInspiration.Recover(c,
            new("rest", 7, NativeRecoveryEvent.LongRest), new Authority()).ResourceCurrent);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(0, 3, 2)]
    [InlineData(1, 3, 2)]
    [InlineData(3, 3, 3)]
    public void SuperiorInspirationRestoresOnlyToBoundedFloor(int current, int maximum, int expected)
    {
        var c = new NativeBardInspirationRecoveryContext("bard", 18, Projection(18, current, maximum), 7);
        var cmd = new NativeBardInspirationRecoveryCommand("initiative", 7, GenuineEncounterInitiative: true);
        Assert.Equal(expected, NativeBardInspiration.Recover(c, cmd, new Authority()).ResourceCurrent);
        Assert.Equal("unauthorized", NativeBardInspiration.Recover(c, cmd, new Authority(false)).Status);
        Assert.Equal("ineligible-recovery", NativeBardInspiration.Recover(
            c with { BardLevel = 17, Bard = Projection(17, current, maximum) }, cmd, new Authority()).Status);
        Assert.Equal("invalid-input", NativeBardInspiration.Recover(c,
            cmd with { Rest = NativeRecoveryEvent.LongRest }, new Authority()).Status);
    }
}
