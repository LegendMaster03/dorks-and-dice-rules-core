using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBraceResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeBraceAuthority
    {
        public bool Authorizes(NativeBraceState s, NativeCombatActivityState a, NativeBraceCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
    }
    private static NativeCombatActivityState Activity()
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        return NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
    }
    private static NativeBraceCommand Activate(NativeBraceState s, NativeCombatActivityState a,
        NativeBraceSupportKind kind = NativeBraceSupportKind.Creature) =>
        new("brace", s.Revision, a.Revision, "brace-source", NativeBraceOperation.Activate,
            new("support", kind, 30, 30, 0, new("actor", "next-turn", NativeEffectBoundaryPhase.Start),
                kind == NativeBraceSupportKind.Creature ? "size.medium" : null,
                kind == NativeBraceSupportKind.Creature ? "size.huge" : null));
    private static NativeEffectTimingObservation Evidence(NativeBraceState s, string? satisfied = null) =>
        new("encounter", "observe", 1,
            [new("brace-next-start", satisfied == "brace-next-start" ? NativeEffectCriterionState.Satisfied :
                NativeEffectCriterionState.Unsatisfied, "boundary", s.Occurrence!.Deadline),
             new("brace-left-support", satisfied == "brace-left-support" ? NativeEffectCriterionState.Satisfied :
                NativeEffectCriterionState.Unsatisfied, "position"),
             new("brace-incapacitated", satisfied == "brace-incapacitated" ? NativeEffectCriterionState.Satisfied :
                NativeEffectCriterionState.Unsatisfied, "condition")]);

    [Fact]
    public void BraceCostsHalfSpeedAndFirstAttackGrantIsConsumedIndependently()
    {
        var s = NativeBraceResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = NativeBraceResolution.Plan(s, a, Activate(s, a), new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.Equal(15m, r.ActivityState!.MovementSpent);
        Assert.True(r.Effects!.SpeedZero);
        Assert.True(r.Effects.InvoluntaryMovementAdvantage);
        Assert.Equal("support", r.Effects.FirstAttackAdvantageTargetId);
        s = r.State!; a = r.ActivityState;
        var consume = new NativeBraceCommand("consume", s.Revision, a.Revision, "brace-source",
            NativeBraceOperation.ConsumeFirstAttack, Observation: Evidence(s), AttackEventId: "attack", AttackTargetId: "support");
        Assert.Equal("unavailable", NativeBraceResolution.Plan(s, a, consume with { AttackTargetId = "other" }, new Authority()).Status);
        r = NativeBraceResolution.Plan(s, a, consume, new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.True(r.AttackAdvantageGranted);
        Assert.True(r.Effects!.SpeedZero);
        Assert.True(r.Effects.InvoluntaryMovementAdvantage);
        Assert.Null(r.Effects.FirstAttackAdvantageTargetId);
        Assert.Equal(a, r.ActivityState);
        Assert.Equal("unavailable", NativeBraceResolution.Plan(r.State!, a,
            consume with { ExpectedRevision = r.State!.Revision }, new Authority()).Status);
    }

    [Theory]
    [InlineData("brace-next-start")]
    [InlineData("brace-left-support")]
    [InlineData("brace-incapacitated")]
    public void EachExactTerminationCriterionEndsThePosture(string criterion)
    {
        var s = NativeBraceResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = NativeBraceResolution.Plan(s, a, Activate(s, a), new Authority());
        s = r.State!; a = r.ActivityState!;
        var end = new NativeBraceCommand("end", s.Revision, a.Revision, "brace-source",
            NativeBraceOperation.Observe, Observation: Evidence(s, criterion));
        r = NativeBraceResolution.Plan(s, a, end, new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.Null(r.State!.Occurrence);
        Assert.False(r.Effects!.SpeedZero);
        Assert.False(r.Effects.InvoluntaryMovementAdvantage);
        Assert.Equal(a, r.ActivityState);
    }

    [Fact]
    public void SurfaceSupportDoesNotGrantAttackAdvantageAndCreatureSizeIsScoped()
    {
        var s = NativeBraceResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = NativeBraceResolution.Plan(s, a, Activate(s, a, NativeBraceSupportKind.Surface), new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.Null(r.Effects!.FirstAttackAdvantageTargetId);
        var c = Activate(s, a);
        Assert.Equal("ineligible", NativeBraceResolution.Plan(s, a,
            c with { Activation = c.Activation! with { SupportSizeId = "size.large" } }, new Authority()).Status);
        Assert.Equal("resolved", NativeBraceResolution.Plan(s, a,
            c with { Activation = c.Activation! with { SupportSizeId = "size.large", VerifiedSizeException = true } }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBraceResolution.Plan(s, a, c, new Authority(false)).Status);
        Assert.Equal("invalid-input", NativeBraceResolution.Plan(s, a,
            c with { Activation = c.Activation! with { Deadline = new("actor", "turn", NativeEffectBoundaryPhase.Start) } }, new Authority()).Status);
    }

    [Fact]
    public void MissingOrIncorrectBoundaryEvidenceDoesNotGrantAnAttack()
    {
        var s = NativeBraceResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = NativeBraceResolution.Plan(s, a, Activate(s, a), new Authority());
        s = r.State!; a = r.ActivityState!;
        var c = new NativeBraceCommand("attack-grant", s.Revision, a.Revision, "brace-source",
            NativeBraceOperation.ConsumeFirstAttack, Observation: new("encounter", "observe", 1, []),
            AttackEventId: "attack", AttackTargetId: "support");
        Assert.Equal("evidence-required", NativeBraceResolution.Plan(s, a, c, new Authority()).Status);
        Assert.Equal("expired", NativeBraceResolution.Plan(s, a,
            c with { Observation = Evidence(s, "brace-next-start") }, new Authority()).Status);
        var wrong = Evidence(s);
        Assert.Equal("invalid-input", NativeBraceResolution.Plan(s, a, c with
            { Observation = wrong with { Facts = [wrong.Facts[0] with { Boundary = new("actor", "wrong", NativeEffectBoundaryPhase.Start) }] } },
            new Authority()).Status);
    }
}
