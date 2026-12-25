namespace RulesCore.Mechanics;

/// <summary>Exact defeat evidence and the player's allocation. The owner must
/// prove eligibility once per defeat and commit both health candidates atomically.</summary>
public sealed record NativeChainDefeatRewardRequest(string DefeatId, string GrantId,
    int WarlockLevel, int CharismaModifier, int WarlockShare, int FamiliarShare,
    NativeTemporaryHitPointChoice? WarlockChoice = null, NativeTemporaryHitPointChoice? FamiliarChoice = null);

public interface INativeChainDefeatRewardAuthority : INativeHealthAuthority
{
    /// <summary>Verify the settled eligible defeat, grant identity, level and
    /// modifier, exact bonded recipients and current revisions, presence, and
    /// that neither reward has already been paid for this defeat.</summary>
    bool AuthorizesReward(NativeHealthState warlock, NativeHealthState familiar,
        NativeChainDefeatRewardRequest request);
}

public sealed record NativeChainDefeatRewardPlan(string Status, NativeHealthState? Warlock = null,
    NativeHealthState? Familiar = null, string? SuppressDarkOnesBlessingForDefeatId = null);

public static class NativeChainDefeatReward
{
    public static NativeChainDefeatRewardPlan Plan(NativeHealthState warlock, NativeHealthState familiar,
        NativeChainDefeatRewardRequest request, INativeChainDefeatRewardAuthority authority)
    {
        if (string.IsNullOrWhiteSpace(request.DefeatId) || string.IsNullOrWhiteSpace(request.GrantId) ||
            !NativeHealthResolution.Valid(warlock) || !NativeHealthResolution.Valid(familiar) ||
            warlock.OwnerId == familiar.OwnerId || request.WarlockLevel is < 5 or > 1000 ||
            request.WarlockShare < 0 || request.FamiliarShare < 0 ||
            (long)request.WarlockShare + request.FamiliarShare !=
                Math.Max(1L, (long)request.WarlockLevel + request.CharismaModifier))
            return new("invalid-input");
        if (!authority.AuthorizesReward(warlock, familiar, request)) return new("unauthorized");

        NativeHealthResult Allocate(NativeHealthState state, int amount,
            NativeTemporaryHitPointChoice? choice) => amount == 0
            ? new("resolved", state)
            : NativeHealthResolution.Apply(state, new(request.DefeatId, state.Revision,
                NativeHealthOperation.GrantTemporaryHitPoints, amount,
                TemporaryGrantId: request.GrantId, TemporaryChoice: choice), authority);

        var player = Allocate(warlock, request.WarlockShare, request.WarlockChoice);
        if (player.Status != "resolved" || player.State is null) return new(player.Status);
        var companion = Allocate(familiar, request.FamiliarShare, request.FamiliarChoice);
        if (companion.Status != "resolved" || companion.State is null) return new(companion.Status);
        return new("resolved", player.State, companion.State, request.DefeatId);
    }
}
