using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativePhysicalContestsTests
{
    private sealed class Authority(bool allowed = true) : INativePhysicalContestAuthority
    {
        public bool Authorizes(NativePhysicalContestRequest request) => allowed;
    }

    private static NativePhysicalContestRequest Request(NativePhysicalContestKind kind,
        NativePhysicalContestParticipant a, NativePhysicalContestParticipant b) =>
        new("encounter", "contest", "source", kind, a, b);
    private static NativePhysicalContestParticipant Actor(string id, string size, int die = 10) =>
        new(id, size, die, 2, 4, 0);

    [Fact]
    public void GrappleUsesBabAndStrengthAndLargerOnlySizeModifier()
    {
        var a = Actor("a", "size.small") with { BaseAttackBonus = 5 };
        var b = Actor("b", "size.large") with { BaseAttackBonus = 1 };
        var r = NativePhysicalContests.Resolve(Request(NativePhysicalContestKind.Grapple, a, b), new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.Equal(17, r.InitiatorTotal);
        Assert.Equal(21, r.OpponentTotal);
        Assert.Equal(0, r.InitiatorSizeBonus);
        Assert.Equal(8, r.OpponentSizeBonus);
        Assert.False(r.Succeeded);
        var tie = NativePhysicalContests.Resolve(Request(NativePhysicalContestKind.Grapple, a with { BaseAttackBonus = 9 }, b), new Authority());
        Assert.False(tie.Succeeded);
    }

    [Fact]
    public void EscapeArtistIsDexteritySkillNotGrappleCheckAndHasNoSizeBonus()
    {
        var a = Actor("a", "size.huge") with { EscapeArtistTrainingModifier = 3 };
        var b = Actor("b", "size.medium") with { BaseAttackBonus = 4 };
        var r = NativePhysicalContests.Resolve(Request(NativePhysicalContestKind.EscapeArtist, a, b), new Authority());
        Assert.Equal(17, r.InitiatorTotal);
        Assert.Equal(16, r.OpponentTotal);
        Assert.Equal(0, r.InitiatorSizeBonus);
        Assert.True(r.Succeeded);
        var largerHolder = NativePhysicalContests.Resolve(Request(NativePhysicalContestKind.EscapeArtist,
            a with { SizeId = "size.small" }, b), new Authority());
        Assert.Equal(20, largerHolder.OpponentTotal);
    }

    [Fact]
    public void TripUsesDefendersHigherAbilityAndLeavesTiesUnresolved()
    {
        var a = Actor("a", "size.medium", 12);
        var b = Actor("b", "size.medium");
        var r = NativePhysicalContests.Resolve(Request(NativePhysicalContestKind.Trip, a, b), new Authority());
        Assert.Equal(14, r.InitiatorTotal);
        Assert.Equal(14, r.OpponentTotal);
        Assert.Equal("adjudication-required", r.Status);
        Assert.Null(r.Succeeded);
        Assert.True(NativePhysicalContests.Resolve(Request(NativePhysicalContestKind.Trip, a with { NaturalFace = 13 }, b), new Authority()).Succeeded);
    }

    [Theory]
    [InlineData(NativePhysicalContestKind.Shove)]
    [InlineData(NativePhysicalContestKind.BullRush)]
    [InlineData(NativePhysicalContestKind.Drag)]
    [InlineData(NativePhysicalContestKind.Reposition)]
    [InlineData(NativePhysicalContestKind.Overrun)]
    public void StrengthContestsPreserveStateOnTiesAndDoNotAddBab(NativePhysicalContestKind kind)
    {
        var a = Actor("a", "size.medium");
        var b = Actor("b", "size.medium");
        var r = Request(kind, a, b);
        Assert.False(NativePhysicalContests.Resolve(r, new Authority()).Succeeded);
        Assert.Equal("invalid-input", NativePhysicalContests.Resolve(r with
            { Initiator = a with { BaseAttackBonus = 5 } }, new Authority()).Status);
        Assert.True(NativePhysicalContests.Resolve(r with
            { Initiator = a with { NaturalFace = 11 } }, new Authority()).Succeeded);
        Assert.Equal("unauthorized", NativePhysicalContests.Resolve(r, new Authority(false)).Status);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(4, 5)]
    [InlineData(5, 10)]
    [InlineData(14, 15)]
    [InlineData(0, 0)]
    public void DisplacementDistanceUsesFullMarginSteps(int margin, int distance)
    {
        Assert.Equal((decimal)distance, NativePhysicalContests.DisplacementAllowance(NativePhysicalContestKind.BullRush, margin));
        Assert.Equal((decimal)distance, NativePhysicalContests.DisplacementAllowance(NativePhysicalContestKind.Drag, margin));
        Assert.Equal(margin > 0 ? 5m : 0m, NativePhysicalContests.DisplacementAllowance(NativePhysicalContestKind.Shove, margin));
        Assert.Null(NativePhysicalContests.DisplacementAllowance(NativePhysicalContestKind.Overrun, margin));
    }

    [Fact]
    public void TumbleAndGrappleMovementUseSeparateRules()
    {
        Assert.True(NativePhysicalContests.Tumble(13, 3).Succeeded);
        Assert.False(NativePhysicalContests.Tumble(12, 3).Succeeded);
        Assert.Equal(10m, NativePhysicalContests.GrappleMovementCost("size.medium", "size.small", 5));
        Assert.Equal(5m, NativePhysicalContests.GrappleMovementCost("size.medium", "size.tiny", 5));
    }
}
