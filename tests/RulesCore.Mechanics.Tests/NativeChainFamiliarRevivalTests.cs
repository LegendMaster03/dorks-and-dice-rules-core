using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeChainFamiliarRevivalTests
{
    private sealed class Authority(bool soulAvailable) : INativeChainFamiliarRevivalAuthority
    {
        public bool AuthorizesRevival(NativeHealthState familiar, NativeChainFamiliarRevivalRequest request) =>
            soulAvailable;
    }

    [Fact]
    public void RestRevivesOnlyTheSameIndividualWithAvailableSoul()
    {
        var dead = new NativeHealthState("familiar", 3, 24, 0, null, true, false, [], DeathSaveFailures: 3);
        var request = new NativeChainFamiliarRevivalRequest("warlock", "bond", "familiar",
            NativeRecoveryEvent.LongRest, "long-rest-1", 3);
        var result = NativeChainFamiliarRevival.Plan(dead, request, new Authority(true));
        Assert.Equal("resolved", result.Status);
        Assert.Equal("familiar", result.State!.OwnerId);
        Assert.Equal(4, result.State.Revision);
        Assert.Equal(24, result.State.CurrentHitPoints);
        Assert.False(result.State.Dead);
        Assert.Equal(0, result.State.DeathSaveFailures);
        Assert.Equal(dead.HitDice, result.State.HitDice);
        Assert.Null(NativeChainFamiliarRevival.Plan(dead, request, new Authority(false)).State);
        Assert.Equal("invalid-input", NativeChainFamiliarRevival.Plan(dead,
            request with { Rest = NativeRecoveryEvent.ShortRest }, new Authority(true)).Status);
        Assert.Equal("invalid-input", NativeChainFamiliarRevival.Plan(dead,
            request with { FamiliarOccurrenceId = "replacement" }, new Authority(true)).Status);
        Assert.Equal("stale-revision", NativeChainFamiliarRevival.Plan(dead,
            request with { ExpectedFamiliarRevision = 2 }, new Authority(true)).Status);
    }
}
