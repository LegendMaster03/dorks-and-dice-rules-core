using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeChainDefeatRewardTests
{
    private sealed class Authority(bool valid = true) : INativeChainDefeatRewardAuthority
    {
        public bool AuthorizesReward(NativeHealthState warlock, NativeHealthState familiar,
            NativeChainDefeatRewardRequest request) => valid;
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => valid;
    }

    private static NativeHealthState Health(string id, NativeTemporaryHitPoints? temporary = null) =>
        new(id, 0, 10, 5, temporary, false, false, []);

    [Fact]
    public void SplitUsesNormalReplacementAndSuppressesSameDefeat()
    {
        var warlock = Health("warlock", new("prior", 10));
        var familiar = Health("familiar");
        var request = new NativeChainDefeatRewardRequest("defeat", "chain", 5, 3, 4, 4);
        var pending = NativeChainDefeatReward.Plan(warlock, familiar, request, new Authority());
        Assert.Equal("choice-required", pending.Status);
        Assert.Null(pending.Familiar);
        Assert.Null(pending.SuppressDarkOnesBlessingForDefeatId);
        var result = NativeChainDefeatReward.Plan(warlock, familiar,
            request with { WarlockChoice = NativeTemporaryHitPointChoice.KeepExisting }, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(10, result.Warlock!.TemporaryHitPoints!.Remaining);
        Assert.Equal(4, result.Familiar!.TemporaryHitPoints!.Remaining);
        Assert.Equal(5, result.Familiar.CurrentHitPoints);
        Assert.Equal("defeat", result.SuppressDarkOnesBlessingForDefeatId);
    }

    [Fact]
    public void MinimumOneDoesNotAllowOverAllocationOrUnverifiedDefeats()
    {
        var warlock = Health("warlock");
        var familiar = Health("familiar");
        var request = new NativeChainDefeatRewardRequest("defeat", "chain", 5, -5, 0, 1);
        var result = NativeChainDefeatReward.Plan(warlock, familiar, request, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(warlock, result.Warlock);
        Assert.Equal(1, result.Familiar!.TemporaryHitPoints!.Remaining);
        Assert.Equal("invalid-input", NativeChainDefeatReward.Plan(warlock, familiar,
            request with { FamiliarShare = 2 }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeChainDefeatReward.Plan(warlock, familiar,
            request with { WarlockLevel = 4 }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeChainDefeatReward.Plan(warlock, familiar,
            request, new Authority(false)).Status);
    }
}
