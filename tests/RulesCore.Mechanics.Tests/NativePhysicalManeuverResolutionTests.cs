using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativePhysicalManeuverResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativePhysicalManeuverAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativePhysicalManeuverRequest r) => allowed;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allowed;
        public bool Authorizes(NativePhysicalContestRequest r) => allowed;
    }
    private static NativeCombatActivityState Activity(bool attack = false)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        return !attack ? a : NativeCombatActivityResolution.Plan(a,
            new("sequence", a.Revision, a.EncounterId, a.ActorId, a.TurnId, "attack",
                NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
                AttackCapacityGrants: [new("extra", 2)]), new Authority()).State!;
    }
    private static NativePhysicalContestRequest Contest(NativePhysicalContestKind kind, int roll = 18,
        string targetSize = "size.medium") => new("encounter", "contest", "maneuver", kind,
            new("actor", "size.medium", roll, 0, 0, 0),
            new("target", targetSize, 8, 0, 0, 0));
    private static NativePhysicalManeuverRequest Request(NativeCombatActivityState a,
        NativePhysicalManeuverKind kind, NativePhysicalContestRequest? contest = null) =>
        new("encounter", "maneuver-event", a.ActorId, "target", "maneuver", a.Revision,
            kind, "size.medium", "size.medium",
            AttackSequenceId: kind is NativePhysicalManeuverKind.Trip or NativePhysicalManeuverKind.Shove
                or NativePhysicalManeuverKind.Reposition ? "sequence" : null,
            Contact: kind == NativePhysicalManeuverKind.Trip ? new("touch", true) : null, Contest: contest);
    private static NativePhysicalManeuverPlan Apply(NativeCombatActivityState a, NativePhysicalManeuverRequest r)
    {
        var result = NativePhysicalManeuverResolution.Plan(a, r, new Authority());
        Assert.Equal("resolved", result.Status);
        return result;
    }
    private static void Reject(NativeCombatActivityState a, NativePhysicalManeuverRequest r, string status, bool allow = true)
    {
        var result = NativePhysicalManeuverResolution.Plan(a, r, new Authority(allow));
        Assert.Equal(status, result.Status);
        Assert.Null(result.ActivityState);
        Assert.Null(result.Displacement);
        Assert.Null(result.Condition);
    }

    [Fact]
    public void TripConsumesOneAttackOnHitOrMissAndOnlySuccessAppliesProne()
    {
        var a = Activity(true);
        var r = Request(a, NativePhysicalManeuverKind.Trip, Contest(NativePhysicalContestKind.Trip));
        var hit = Apply(a, r);
        Assert.True(hit.Succeeded);
        Assert.Equal("condition.prone", hit.Condition!.ConditionId);
        Assert.Equal(1, hit.ActivityState!.AttackSequences[0].Remaining);
        var miss = Apply(a, r with { Contact = new("touch", false), Contest = null });
        Assert.False(miss.Succeeded);
        Assert.Null(miss.Condition);
        Assert.Equal(1, miss.ActivityState!.AttackSequences[0].Remaining);
        Reject(a, r with { Contest = Contest(NativePhysicalContestKind.Trip, 8) }, "adjudication-required");
        Reject(a, r with { TargetSizeId = "size.huge", Contact = new("touch", false), Contest = null }, "ineligible");
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.Shove, NativePhysicalContestKind.Shove)]
    [InlineData(NativePhysicalManeuverKind.Reposition, NativePhysicalContestKind.Reposition)]
    public void AttackReplacementDisplacementUsesFixedAllowanceAndActualClearDistance(
        NativePhysicalManeuverKind kind, NativePhysicalContestKind check)
    {
        var a = Activity(true);
        var r = Request(a, kind, Contest(check)) with { Displacement = new(5, 3, true) };
        var result = Apply(a, r);
        Assert.Equal(5m, result.DisplacementAllowance);
        Assert.Equal(3m, result.Displacement!.Distance);
        Assert.True(result.Displacement.StoppedByObstruction);
        Assert.Equal(0m, result.ActivityState!.MovementSpent);
        Assert.Equal(1, result.ActivityState.AttackSequences[0].Remaining);
        Reject(a, r with { Displacement = new(10, 10, false) }, "invalid-input");
        var tied = Apply(a, r with { Contest = Contest(check, 8), Displacement = null });
        Assert.False(tied.Succeeded);
        Assert.Null(tied.Displacement);
    }

    [Theory]
    [InlineData(NativePhysicalManeuverKind.BullRush, NativePhysicalContestKind.BullRush)]
    [InlineData(NativePhysicalManeuverKind.Drag, NativePhysicalContestKind.Drag)]
    public void TogetherMovementPaysActionApproachAndActualFollow(
        NativePhysicalManeuverKind kind, NativePhysicalContestKind check)
    {
        var a = Activity();
        var r = Request(a, kind, Contest(check)) with
        {
            Approach = new("approach", 5, 5, 30), Displacement = new(15, 10, true),
            Follow = new("follow", 10, 20, 30)
        };
        var result = Apply(a, r);
        Assert.Equal(15m, result.DisplacementAllowance);
        Assert.Equal(10m, result.Displacement!.Distance);
        Assert.Equal(25m, result.ActivityState!.MovementSpent);
        Assert.False(result.ActivityState.PrimaryActionAvailable);
        Reject(a, r with { Follow = new("follow", 5, 5, 30) }, "invalid-input");
        Reject(a, r with { Follow = new("follow", 10, 30, 30) }, "unavailable");
        var fail = Apply(a, r with { Contest = Contest(check, 8), Follow = null, Displacement = null });
        Assert.False(fail.Succeeded);
        Assert.Equal(5m, fail.ActivityState!.MovementSpent);
        Assert.False(fail.ActivityState.PrimaryActionAvailable);
    }

    [Fact]
    public void OverrunAllowsLargeTargetAndFailedPassageStopsBeforeOccupiedSpace()
    {
        var a = Activity();
        var r = Request(a, NativePhysicalManeuverKind.Overrun, Contest(NativePhysicalContestKind.Overrun, 20, "size.huge"))
            with { TargetSizeId = "size.huge", Approach = new("approach", 5, 5, 30), Follow = new("pass", 10, 20, 30) };
        var result = Apply(a, r);
        Assert.True(result.PassageAuthorized);
        Assert.Equal(25m, result.ActivityState!.MovementSpent);
        Assert.False(result.ActivityState.PrimaryActionAvailable);
        var failed = Apply(a, r with { Contest = Contest(NativePhysicalContestKind.Overrun, 8, "size.huge"), Follow = null });
        Assert.True(failed.StopsBeforeOccupiedSpace);
        Assert.Equal(5m, failed.ActivityState!.MovementSpent);
    }

    [Fact]
    public void TumbleOnlyPaysMovementAndUsesReflexDc()
    {
        var a = Activity();
        var r = Request(a, NativePhysicalManeuverKind.Tumble) with
            { Tumble = new("skill", 13, 3), Follow = new("pass", 5, 10, 30) };
        var result = Apply(a, r);
        Assert.True(result.PassageAuthorized);
        Assert.True(result.ActivityState!.PrimaryActionAvailable);
        Assert.Equal(10m, result.ActivityState.MovementSpent);
        var fail = Apply(a, r with { Tumble = new("skill", 12, 3), Follow = null });
        Assert.True(fail.StopsBeforeOccupiedSpace);
        Assert.Equal(a, fail.ActivityState);
    }

    [Fact]
    public void ExactIdentityAuthorityAndProvisionalSizeAreEnforced()
    {
        var a = Activity(true);
        var r = Request(a, NativePhysicalManeuverKind.Reposition, Contest(NativePhysicalContestKind.Reposition)) with
            { Displacement = new(5, 5, false) };
        Reject(a, r, "unauthorized", false);
        Reject(a, r with { ExpectedActivityRevision = a.Revision + 1 }, "stale-revision");
        Reject(a, r with { TargetSizeId = "size.huge" }, "adjudication-required");
        Reject(a, r with { Contest = Contest(NativePhysicalContestKind.Shove) }, "invalid-input");
        Reject(a, r with { Follow = new(r.EventId, 5, 5, 30) }, "invalid-input");
    }
}
