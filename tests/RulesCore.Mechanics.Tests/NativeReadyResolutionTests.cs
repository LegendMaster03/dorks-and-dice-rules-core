using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeReadyResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeReadyAuthority
    {
        public bool Authorizes(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
    }

    private static NativeReadyState Ready() =>
        Assert.IsType<NativeReadyState>(NativeReadyResolution.Initialize("encounter", "actor").State);
    private static NativeCombatActivityState Activity(string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = Assert.IsType<NativeCombatActivityState>(
            NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State);
        return Boundary(a, true);
    }
    private static NativeCombatActivityState Boundary(NativeCombatActivityState a, bool start)
    {
        var r = NativeCombatActivityResolution.Plan(a, new("boundary-" + a.Revision, a.Revision,
            a.EncounterId, a.ActorId, start ? "turn-" + a.Revision : a.TurnId, "initiative",
            start ? NativeCombatActivityKind.StartTurn : NativeCombatActivityKind.EndTurn), new Authority());
        Assert.Equal("resolved", r.Status);
        return Assert.IsType<NativeCombatActivityState>(r.State);
    }
    private static NativeReadyPreparation Preparation(NativeReadyActivityKind kind = NativeReadyActivityKind.Action) =>
        new("prepare", "ready", "selected-activity", kind, "observable-trigger",
            new("actor", "original-next-start", NativeEffectBoundaryPhase.Start), 10m,
            kind == NativeReadyActivityKind.Spell ? new("cast", "pending-payload", "hold-concentration") : null);
    private static NativeReadyCommand Prepare(NativeReadyState s, NativeCombatActivityState a,
        NativeReadyPreparation p) => new(p.Id, s.Revision, a.Revision, NativeReadyOperation.Prepare, p);
    private static NativeReadyCommand Command(NativeReadyState s, NativeCombatActivityState a,
        NativeReadyOperation operation, NativeEffectCriterionState deadline = NativeEffectCriterionState.Unsatisfied,
        NativeEffectCriterionState concentration = NativeEffectCriterionState.Unsatisfied)
    {
        var id = "event-" + s.Revision;
        var facts = new List<NativeEffectCriterionFact>
        {
            new("ready-next-start", deadline, "boundary-evidence", s.Preparation!.Deadline)
        };
        if (s.Preparation.HeldSpell is not null)
            facts.Add(new("ready-concentration", concentration, "concentration-evidence"));
        return new(id, s.Revision, a.Revision, operation,
            Timing: new(s.EncounterId, id, 11m, facts),
            TriggerEventId: operation is NativeReadyOperation.Execute or NativeReadyOperation.Decline ? "trigger" : null);
    }
    private static NativeReadyPlan Apply(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c)
    {
        var r = NativeReadyResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.NotNull(r.State);
        Assert.NotNull(r.ActivityState);
        return r;
    }
    private static void Reject(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c,
        string status, bool allow = true)
    {
        var r = NativeReadyResolution.Plan(s, a, c, new Authority(allow));
        Assert.Equal(status, r.Status);
        Assert.Null(r.State);
        Assert.Null(r.ActivityState);
        Assert.Null(r.Execution);
        Assert.Null(r.MagicHandoff);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeReadyActivityKind.Action)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeReadyActivityKind.BonusActivity)]
    public void PrepareDeclineAndOffTurnReleaseHaveSeparateResourceCosts(string policy, NativeReadyActivityKind kind)
    {
        var s = Ready();
        var a = Activity(policy);
        var p = Apply(s, a, Prepare(s, a, Preparation(kind)));
        s = p.State!; a = p.ActivityState!;
        Assert.False(a.PrimaryActionAvailable);
        Assert.True(a.Budget.BonusActionAvailable);
        Assert.True(a.Budget.ReactionAvailable);
        Reject(s, a, Prepare(s, a, Preparation(kind)), "unavailable");
        a = Boundary(a, false);
        var declined = Apply(s, a, Command(s, a, NativeReadyOperation.Decline));
        s = declined.State!;
        Assert.NotNull(s.Preparation);
        Assert.Equal(a, declined.ActivityState);
        var release = Apply(s, a, Command(s, a, NativeReadyOperation.Execute));
        Assert.Null(release.State!.Preparation);
        Assert.False(release.ActivityState!.Budget.ReactionAvailable);
        Assert.Equal(kind, release.Execution!.Kind);
        Assert.Equal("selected-activity", release.Execution.ActivityId);
        Assert.Equal("trigger", release.Execution.TriggerEventId);
        Assert.Empty(release.ActivityState.AttackSequences);
    }

    [Fact]
    public void ExpirationUsesOriginalNextStartAndNeverRefundsPreparation()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation()));
        s = p.State!; a = p.ActivityState!;
        Reject(s, a, Command(s, a, NativeReadyOperation.Expire), "invalid-timing");
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute, NativeEffectCriterionState.Satisfied), "expired");
        var expired = Apply(s, a, Command(s, a, NativeReadyOperation.Expire, NativeEffectCriterionState.Satisfied));
        Assert.Null(expired.State!.Preparation);
        Assert.Equal(a, expired.ActivityState);
        Assert.False(expired.ActivityState!.PrimaryActionAvailable);
    }

    [Fact]
    public void PreparedMovementUsesApplicableSpeedNotAnotherOrdinaryMoveAllowance()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.Movement)));
        s = p.State!; a = Boundary(p.ActivityState!, false);
        var move = Command(s, a, NativeReadyOperation.Execute) with { MovementCost = 30, ApplicableSpeed = 30 };
        Reject(s, a, move with { MovementCost = 35 }, "ineligible");
        var release = Apply(s, a, move);
        Assert.Equal(30m, release.Execution!.MovementCost);
        Assert.Equal(0m, release.ActivityState!.MovementSpent);
        Assert.False(release.ActivityState.Budget.ReactionAvailable);
    }

    [Fact]
    public void HeldSpellRefersToExistingCastAndPayloadAndLossDoesNotSpendReaction()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.Spell)));
        Assert.Equal(NativeReadyMagicHandoffKind.EstablishHeldPayload, p.MagicHandoff!.Kind);
        Assert.Equal("cast", p.MagicHandoff.CastEventId);
        s = p.State!; a = p.ActivityState!;
        var release = Apply(s, a, Command(s, a, NativeReadyOperation.Execute));
        Assert.Equal(NativeReadyMagicHandoffKind.ReleaseHeldPayload, release.MagicHandoff!.Kind);
        Assert.Equal("pending-payload", release.MagicHandoff.PendingOccurrenceId);
        Assert.False(release.ActivityState!.Budget.ReactionAvailable);
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute,
            concentration: NativeEffectCriterionState.Satisfied), "expired");
        var lost = Apply(s, a, Command(s, a, NativeReadyOperation.Expire,
            concentration: NativeEffectCriterionState.Satisfied));
        Assert.Equal(NativeReadyMagicHandoffKind.EndHeldPayload, lost.MagicHandoff!.Kind);
        Assert.Equal(a, lost.ActivityState);
        Assert.Null(lost.State!.Preparation);
    }

    [Fact]
    public void UnavailableReactionUnverifiedTriggerAndUnknownDeadlineFailClosed()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation()));
        s = p.State!; a = p.ActivityState!;
        var c = Command(s, a, NativeReadyOperation.Execute);
        Reject(s, a, c, "unauthorized", false);
        Reject(s, a, c with { ExpectedActivityRevision = 0 }, "stale-revision");
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute, NativeEffectCriterionState.Unknown), "evidence-required");
        var used = NativeCombatActivityResolution.Plan(a, new("other-reaction", a.Revision, a.EncounterId,
            a.ActorId, a.TurnId, "other", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction), new Authority());
        a = Assert.IsType<NativeCombatActivityState>(used.State);
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute), "unavailable");
    }

    [Fact]
    public void FullTurnAndOffTurnPreparationAreNotOrdinaryReadyPermissions()
    {
        var s = Ready(); var a = Activity();
        Reject(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.FullTurnAction)), "unsupported-policy");
        a = Boundary(a, false);
        Reject(s, a, Prepare(s, a, Preparation()), "invalid-timing");
    }
}
