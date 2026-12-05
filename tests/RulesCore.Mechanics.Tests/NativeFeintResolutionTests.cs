using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeFeintResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeFeintAuthority
    {
        public bool Authorizes(NativeFeintState s, NativeCombatActivityState a, NativeFeintCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
    }
    private static NativeCombatActivityState Activity()
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        return NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, a.EncounterId, a.ActorId,
            a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), new Authority()).State!;
    }
    private static NativeFeintCommand Attempt(NativeFeintState s, NativeCombatActivityState a) =>
        new("feint-" + s.Revision, s.Revision, a.Revision, "feint-source", "target", NativeFeintOperation.Attempt,
            new("deception", 15, "insight", 10, "sequence", 0,
                new("actor", "next-turn", NativeEffectBoundaryPhase.End)));
    private static NativeFeintPlan Plan(NativeFeintState s, NativeCombatActivityState a, NativeFeintCommand c) =>
        NativeFeintResolution.Plan(s, a, c, new Authority());
    private static NativeEffectTimingObservation Timing(NativeFeintOccurrence o, bool expired) =>
        new("encounter", "observation", 1,
            [new("feint-next-end", expired ? NativeEffectCriterionState.Satisfied : NativeEffectCriterionState.Unsatisfied,
                "boundary-evidence", o.Deadline)]);

    [Fact]
    public void SuccessAndFailureConsumeOneAttackButTieIsUnresolved()
    {
        var s = NativeFeintResolution.Initialize("encounter", "actor"); var a = Activity();
        var c = Attempt(s, a);
        var r = Plan(s, a, c);
        Assert.True(r.Succeeded);
        Assert.Single(r.State!.Occurrences);
        Assert.Equal(2, r.ActivityState!.AttackSequences[0].Remaining);
        r = Plan(s, a, c with { Attempt = c.Attempt! with { DeceptionTotal = 5 } });
        Assert.False(r.Succeeded);
        Assert.Empty(r.State!.Occurrences);
        Assert.Equal(2, r.ActivityState!.AttackSequences[0].Remaining);
        Assert.Equal("adjudication-required", Plan(s, a, c with { Attempt = c.Attempt! with { DeceptionTotal = 10 } }).Status);
        Assert.Equal("unauthorized", NativeFeintResolution.Plan(s, a, c, new Authority(false)).Status);
    }

    [Fact]
    public void RepeatedFeintIsUnresolvedAndExactFirstMeleeAttemptConsumesOccurrence()
    {
        var s = NativeFeintResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = Plan(s, a, Attempt(s, a)); s = r.State!; a = r.ActivityState!;
        Assert.Equal("adjudication-required", Plan(s, a, Attempt(s, a)).Status);
        var o = Assert.Single(s.Occurrences);
        var c = new NativeFeintCommand("consume", s.Revision, a.Revision, o.SourceId, o.TargetId,
            NativeFeintOperation.Consume, OccurrenceId: o.Id, Timing: Timing(o, false),
            AttackEventId: "melee-attack", AttackKind: "melee");
        Assert.Equal("invalid-input", Plan(s, a, c with { AttackKind = "ranged" }).Status);
        Assert.Equal("unavailable", Plan(s, a, c with { TargetId = "other" }).Status);
        r = Plan(s, a, c);
        Assert.Equal("resolved", r.Status);
        Assert.Empty(r.State!.Occurrences);
        Assert.Equal("melee-attack", r.AttackGrant!.AttackEventId);
        Assert.Equal(a, r.ActivityState);
        Assert.Equal("unavailable", Plan(r.State!, a, c with { ExpectedRevision = r.State!.Revision }).Status);
    }

    [Fact]
    public void ExactNextEndExpiresAndMissingEvidenceDoesNotAuthorizeAttack()
    {
        var s = NativeFeintResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = Plan(s, a, Attempt(s, a)); s = r.State!; a = r.ActivityState!;
        var o = Assert.Single(s.Occurrences);
        var expire = new NativeFeintCommand("expire", s.Revision, a.Revision, o.SourceId, o.TargetId,
            NativeFeintOperation.Expire, OccurrenceId: o.Id, Timing: Timing(o, true));
        Assert.Equal("not-expired", Plan(s, a, expire with { Timing = Timing(o, false) }).Status);
        Assert.Equal("evidence-required", Plan(s, a, expire with { Timing = Timing(o, false) with { Facts = [] } }).Status);
        r = Plan(s, a, expire);
        Assert.Empty(r.State!.Occurrences);
        Assert.Null(r.AttackGrant);
    }
}
