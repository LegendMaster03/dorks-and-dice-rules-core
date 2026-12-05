using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGrappleResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeGrappleAuthority
    {
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => allowed;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allowed;
        public bool Authorizes(NativePhysicalContestRequest c) => allowed;
    }
    private static NativeCombatActivityState Activity(string actor, bool attack = true)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, actor,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        if (attack)
            a = NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, a.EncounterId, actor,
                a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
                AttackCapacityGrants: [new("extra", 6)]), new Authority()).State!;
        return a;
    }
    private static NativePhysicalContestRequest Contest(string actor, string target, bool win = true,
        bool skill = false, string actorSize = "size.medium", string targetSize = "size.medium") =>
        new("encounter", "contest", "grapple", skill ? NativePhysicalContestKind.EscapeArtist : NativePhysicalContestKind.Grapple,
            new(actor, actorSize, win ? 18 : 10, 0, 0, 0, skill ? null : 0, skill ? 0 : null),
            new(target, targetSize, 10, 0, 0, 0, 0));
    private static NativeGrappleCommand Command(NativeGrappleState s, NativeCombatActivityState a,
        NativeGrappleOperation op, string target, string hold = "hold", bool win = true)
    {
        bool start = op == NativeGrappleOperation.Initiate;
        bool skill = op is NativeGrappleOperation.EscapeArtist or NativeGrappleOperation.EscapePinArtist;
        bool check = start || skill || op is NativeGrappleOperation.Pin or NativeGrappleOperation.Throw or
            NativeGrappleOperation.EscapeForce or NativeGrappleOperation.EscapePinForce;
        return new("event-" + s.Revision, s.Revision, a.Revision, a.ActorId, target, "grapple", op, hold,
            LimbId: start ? "hand" : null, AttackSequenceId: check && !skill ? "sequence" : null,
            Contest: check ? Contest(a.ActorId, target, win, skill) : null,
            Contact: start ? new("touch", true) : null, ThrowDistance: op == NativeGrappleOperation.Throw ? 5 : null);
    }
    private static NativeGrapplePlan Apply(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c)
    {
        var r = NativeGrappleResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        return r;
    }

    [Fact]
    public void TouchMissAndContestTieSpendOneAttackWithoutEstablishingHold()
    {
        var s = NativeGrappleResolution.Initialize("encounter"); var a = Activity("a");
        var c = Command(s, a, NativeGrappleOperation.Initiate, "b");
        var miss = Apply(s, a, c with { Contact = new("touch", false), Contest = null });
        Assert.False(miss.Succeeded);
        Assert.Empty(miss.State!.Holds);
        Assert.Equal(5, miss.ActivityState!.AttackSequences[0].Remaining);
        var tie = Apply(s, a, c with { Contest = Contest("a", "b", false) });
        Assert.False(tie.Succeeded);
        Assert.Empty(tie.Conditions!);
        Assert.Equal(5, tie.ActivityState!.AttackSequences[0].Remaining);
    }

    [Fact]
    public void IndependentReciprocalHoldsOccupyOnlyTheirOwnLimbsAndReleaseExactSource()
    {
        var s = NativeGrappleResolution.Initialize("encounter"); var a = Activity("a"); var b = Activity("b");
        var r = Apply(s, a, Command(s, a, NativeGrappleOperation.Initiate, "b"));
        Assert.Equal(new NativeGrappleConditionChange("b", "condition.grappled", "hold", true), Assert.Single(r.Conditions!));
        s = r.State!; a = r.ActivityState!;
        var duplicate = NativeGrappleResolution.Plan(s, a, Command(s, a, NativeGrappleOperation.Initiate, "c", "other"), new Authority());
        Assert.Equal("unavailable", duplicate.Status);
        r = Apply(s, b, Command(s, b, NativeGrappleOperation.Initiate, "a", "reciprocal"));
        s = r.State!;
        Assert.Equal(2, s.Holds.Count);
        r = Apply(s, a, Command(s, a, NativeGrappleOperation.Release, "b"));
        Assert.Equal("reciprocal", Assert.Single(r.State!.Holds).Id);
        Assert.Equal(new NativeGrappleConditionChange("b", "condition.grappled", "hold", false), Assert.Single(r.Conditions!));
    }

    [Fact]
    public void PinAndEscapePinPreserveUnderlyingHoldAndOtherSources()
    {
        var s = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand"), new("other", "c", "b", "hand")]);
        var a = Activity("a"); var b = Activity("b", false);
        var r = Apply(s, a, Command(s, a, NativeGrappleOperation.Pin, "b"));
        Assert.True(r.State!.Holds[0].Pinned);
        Assert.Equal("condition.pinned", Assert.Single(r.Conditions!).ConditionId);
        s = r.State!;
        r = Apply(s, b, Command(s, b, NativeGrappleOperation.EscapePinArtist, "a"));
        Assert.False(r.State!.Holds[0].Pinned);
        Assert.Equal(2, r.State.Holds.Count);
        Assert.False(r.ActivityState!.PrimaryActionAvailable);
        Assert.Equal(new NativeGrappleConditionChange("b", "condition.pinned", "hold", false), Assert.Single(r.Conditions!));
    }

    [Fact]
    public void ForceEscapeAndThrowSettleOnlyTheSelectedHold()
    {
        var s = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand"), new("other", "c", "b", "hand")]);
        var a = Activity("a"); var b = Activity("b");
        var escaped = Apply(s, b, Command(s, b, NativeGrappleOperation.EscapeForce, "a"));
        Assert.Equal("other", Assert.Single(escaped.State!.Holds).Id);
        var r = Apply(s, a, Command(s, a, NativeGrappleOperation.Throw, "b"));
        Assert.Equal("other", Assert.Single(r.State!.Holds).Id);
        Assert.Equal(5m, r.Position!.Distance);
        Assert.False(r.Position.MoveTogether);
        Assert.Contains(r.Conditions!, x => x.ConditionId == "condition.prone" && x.Add);
        var failed = Apply(s, a, Command(s, a, NativeGrappleOperation.Throw, "b", win: false));
        Assert.False(failed.Succeeded);
        Assert.Equal(2, failed.State!.Holds.Count);
        Assert.Null(failed.Position);
    }

    [Fact]
    public void HeldMovementUsesSharedBudgetAndAutomaticBreakDoesNotSpendActivity()
    {
        var s = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand", true)]);
        var a = Activity("a");
        var move = Command(s, a, NativeGrappleOperation.MoveHeld, "b") with
            { Movement = new("size.medium", "size.small", 5, 5, 30) };
        var r = Apply(s, a, move);
        Assert.Equal(10m, r.ActivityState!.MovementSpent);
        Assert.True(r.Position!.MoveTogether);
        var multiple = s with { Holds = [s.Holds[0], new("other", "c", "b", "hand")] };
        Assert.Equal("adjudication-required", NativeGrappleResolution.Plan(multiple, a, move, new Authority()).Status);
        var broken = Apply(s, a, Command(s, a, NativeGrappleOperation.Break, "b") with
            { BreakCause = NativeGrappleBreakCause.BeyondReach });
        Assert.Empty(broken.State!.Holds);
        Assert.Equal(a, broken.ActivityState);
        Assert.Equal(2, broken.Conditions!.Count);
    }

    [Fact]
    public void InitiationSizeAndExactAuthorityAreRequired()
    {
        var s = NativeGrappleResolution.Initialize("encounter"); var a = Activity("a");
        var c = Command(s, a, NativeGrappleOperation.Initiate, "b");
        Assert.Equal("unauthorized", NativeGrappleResolution.Plan(s, a, c, new Authority(false)).Status);
        Assert.Equal("stale-revision", NativeGrappleResolution.Plan(s, a, c with { ExpectedRevision = 1 }, new Authority()).Status);
        Assert.Equal("ineligible", NativeGrappleResolution.Plan(s, a, c with
            { Contest = Contest("a", "b", actorSize: "size.medium", targetSize: "size.huge") }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeGrappleResolution.Plan(s, a, c with
            { Contest = Contest("a", "other") }, new Authority()).Status);
    }
}
