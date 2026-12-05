using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMountedResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeMountedAuthority
    {
        public bool Authorizes(NativeMountedState s, NativeCombatActivityState a, NativeMountedCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
    }
    private static NativeCombatActivityState Activity(string actor)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        return NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, actor,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
    }
    private static NativeMountedCommand Mount(NativeMountedState s, NativeCombatActivityState a, NativeMountType type,
        string mountSize = "size.huge") => new("mount-event", s.Revision, a.Revision, a.ActorId, "mount-source",
            NativeMountedOperation.Mount, "relation", "mount", type, new("size.medium", mountSize, 30, 30));
    private static NativeMountedPlan Apply(NativeMountedState s, NativeCombatActivityState a, NativeMountedCommand c)
    {
        var r = NativeMountedResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        return r;
    }

    [Theory]
    [InlineData(NativeMountType.Controlled)]
    [InlineData(NativeMountType.Independent)]
    [InlineData(NativeMountType.Unwilling)]
    public void MountAndDismountUseHalfSpeedAndPreserveType(NativeMountType type)
    {
        var s = NativeMountedResolution.Initialize("encounter"); var a = Activity("rider");
        var r = Apply(s, a, Mount(s, a, type));
        Assert.Equal(type, Assert.Single(r.State!.Relationships).Type);
        Assert.Equal(15m, r.ActivityState!.MovementSpent);
        s = r.State; a = r.ActivityState;
        var dismount = new NativeMountedCommand("dismount", s.Revision, a.Revision, a.ActorId, "mount-source",
            NativeMountedOperation.Dismount, "relation", Movement: new("size.medium", "size.huge", 30, 30));
        r = Apply(s, a, dismount);
        Assert.Empty(r.State!.Relationships);
        Assert.Equal(30m, r.ActivityState!.MovementSpent);
        Assert.False(Assert.Single(r.Removed!).FallProne);
    }

    [Fact]
    public void OrdinarySizeLimitsAndScopeExceptionsAreDistinct()
    {
        var s = NativeMountedResolution.Initialize("encounter"); var a = Activity("rider");
        Assert.Equal("resolved", NativeMountedResolution.Plan(s, a, Mount(s, a, NativeMountType.Controlled, "size.large"), new Authority()).Status);
        var unwilling = Mount(s, a, NativeMountType.Unwilling, "size.large");
        Assert.Equal("ineligible", NativeMountedResolution.Plan(s, a, unwilling, new Authority()).Status);
        Assert.Equal("resolved", NativeMountedResolution.Plan(s, a, unwilling with { VerifiedSizeException = true }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeMountedResolution.Plan(s, a, unwilling, new Authority(false)).Status);
        Assert.Equal("stale-revision", NativeMountedResolution.Plan(s, a, unwilling with { ExpectedRevision = 1 }, new Authority()).Status);
    }

    [Theory]
    [InlineData(true, false, 10)]
    [InlineData(true, true, 5)]
    [InlineData(false, false, 5)]
    public void TraversalUsesActualBodyLocationAndClimbException(bool conscious, bool climb, int cost)
    {
        var s = new NativeMountedState("encounter", 0, [new("relation", "rider", "mount", NativeMountType.Unwilling, "back")]);
        var a = Activity("rider");
        var r = Apply(s, a, new("traverse", 0, a.Revision, "rider", "mount-source",
            NativeMountedOperation.Traverse, "relation", Movement: new("size.medium", "size.huge", 30, 30, 5, conscious, climb),
            BodyLocationId: "shoulder"));
        Assert.Equal((decimal)cost, r.ActivityState!.MovementSpent);
        Assert.Equal("shoulder", Assert.Single(r.State!.Relationships).BodyLocationId);
    }

    [Fact]
    public void ShakeOffIncludesEveryUnwantedRiderAndLeavesCooperativeRiders()
    {
        var s = new NativeMountedState("encounter", 0,
            [new("one", "rider-a", "mount", NativeMountType.Unwilling),
             new("two", "rider-b", "mount", NativeMountType.Unwilling),
             new("three", "rider-c", "mount", NativeMountType.Independent)]);
        var a = Activity("mount");
        var c = new NativeMountedCommand("shake", 0, a.Revision, "mount", "shake-source",
            NativeMountedOperation.ShakeOff, MountProficiencyModifier: 4, MountStrengthModifier: 3,
            Saves: [new("one", "save-a", NativeShakeOffAbility.Strength, 14, false, false),
                new("two", "save-b", NativeShakeOffAbility.Dexterity, 15, true, true)]);
        var r = Apply(s, a, c);
        Assert.Equal(15, r.ShakeOffDc);
        Assert.Equal(2, r.State!.Relationships.Count);
        var removal = Assert.Single(r.Removed!);
        Assert.Equal("rider-a", removal.RiderId);
        Assert.True(removal.FallProne);
        Assert.True(removal.EvaluateFalling);
        Assert.False(r.ActivityState!.Budget.BonusActionAvailable);
        Assert.True(r.ActivityState.PrimaryActionAvailable);
        Assert.Equal("invalid-input", NativeMountedResolution.Plan(s, a, c with { Saves = [c.Saves![0]] }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeMountedResolution.Plan(s, a, c with
            { Saves = [c.Saves![0], c.Saves[1] with { BracingAdvantageGranted = false }] }, new Authority()).Status);
        var substituted = Apply(s, a, c with { UseActionInsteadOfBonus = true });
        Assert.True(substituted.ActivityState!.Budget.BonusActionAvailable);
        Assert.False(substituted.ActivityState.PrimaryActionAvailable);
    }

    [Fact]
    public void MountedCyclesAndDuplicateRiderAreRejected()
    {
        var s = new NativeMountedState("encounter", 0, [new("old", "mount", "rider", NativeMountType.Controlled)]);
        var a = Activity("rider");
        Assert.Equal("invalid-input", NativeMountedResolution.Plan(s, a, Mount(s, a, NativeMountType.Controlled), new Authority()).Status);
        s = s with { Relationships = [new("old", "rider", "another", NativeMountType.Independent)] };
        Assert.Equal("unavailable", NativeMountedResolution.Plan(s, a, Mount(s, a, NativeMountType.Controlled), new Authority()).Status);
    }
}
