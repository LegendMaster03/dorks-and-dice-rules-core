using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatEventResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeCombatEventAuthority
    {
        public bool Authorizes(NativeCombatEventState state, NativeCombatEventCommand command) => allowed;
    }

    private static NativeCombatEventState Initial() =>
        Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Initialize("encounter").State);

    private static NativeCombatEventCommand Command(NativeCombatEventState s,
        NativeCombatEventOperation operation, string activityId) =>
        new("command-" + s.Revision, s.Revision, s.EncounterId, operation, activityId,
            EvidenceId: operation == NativeCombatEventOperation.Open ? null : "evidence-" + s.Revision);

    private static NativeCombatEventOpening Activity(string id = "attack") =>
        new(id, "attacker", "ordinary-attack", NativeCombatEventKind.Activity, "verified-activity");

    private static NativeCombatEventOpening Reaction(string id, string? parent,
        NativeCombatEventPhase? phase, NativeCombatTriggerKind trigger = NativeCombatTriggerKind.Event) =>
        new(id, "reactor-" + id, "verified-reaction", NativeCombatEventKind.Reaction,
            "verified-activity", trigger, parent, phase, "trigger-evidence", "resource-authorization");

    private static NativeCombatEventCommand OpenCommand(NativeCombatEventState s, NativeCombatEventOpening o) =>
        Command(s, NativeCombatEventOperation.Open, o.ActivityId) with { Opening = o };

    private static NativeCombatEventState Apply(NativeCombatEventState s, NativeCombatEventCommand c)
    {
        var result = NativeCombatEventResolution.Plan(s, c, new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatEventState>(result.State);
    }

    private static NativeCombatEventState Open(NativeCombatEventState s, NativeCombatEventOpening o) =>
        Apply(s, OpenCommand(s, o));

    private static NativeCombatEventState Resolve(NativeCombatEventState s, string id) =>
        Apply(s, Command(s, NativeCombatEventOperation.Resolve, id) with { Outcome = NativeCombatEventOutcome.Completed });

    private static NativeCombatEventState Close(NativeCombatEventState s, string id) =>
        Apply(s, Command(s, NativeCombatEventOperation.Close, id));

    private static void Reject(NativeCombatEventState s, NativeCombatEventCommand c, string status, bool authorized = true)
    {
        var result = NativeCombatEventResolution.Plan(s, c, new Authority(authorized));
        Assert.Equal(status, result.Status);
        Assert.Null(result.State);
        Assert.Null(result.ClosedEvent);
    }

    [Fact]
    public void NestedReactionsResolveInsideOutAndRequireReevaluation()
    {
        var s = Open(Initial(), Activity());
        s = Open(s, Reaction("r1", "attack", NativeCombatEventPhase.Before));
        s = Apply(s, Command(s, NativeCombatEventOperation.Provisional, "r1"));
        s = Open(s, Reaction("r2", "r1", NativeCombatEventPhase.During));
        Reject(s, Command(s, NativeCombatEventOperation.Resolve, "attack") with
            { Outcome = NativeCombatEventOutcome.Completed }, "invalid-timing");
        s = Close(Resolve(s, "r2"), "r2");
        Assert.True(s.Stack[^1].NeedsReevaluation);
        Reject(s, Command(s, NativeCombatEventOperation.Resolve, "r1") with
            { Outcome = NativeCombatEventOutcome.Completed }, "reevaluation-required");
        s = Apply(s, Command(s, NativeCombatEventOperation.Reevaluate, "r1") with
            { Reevaluation = NativeCombatReevaluation.Modify });
        Assert.Equal(NativeCombatEventPhase.During, s.Stack[^1].Phase);
        s = Close(Resolve(s, "r1"), "r1");
        Assert.True(s.Stack[^1].NeedsReevaluation);
        s = Apply(s, Command(s, NativeCombatEventOperation.Reevaluate, "attack") with
            { Reevaluation = NativeCombatReevaluation.Continue });
        s = Close(Resolve(s, "attack"), "attack");
        Assert.Empty(s.Stack);
    }

    [Theory]
    [InlineData(NativeCombatReevaluation.Delay, NativeCombatEventOutcome.Delayed)]
    [InlineData(NativeCombatReevaluation.Fail, NativeCombatEventOutcome.Failed)]
    [InlineData(NativeCombatReevaluation.Cancel, NativeCombatEventOutcome.Cancelled)]
    public void ReevaluationCanSettleWithoutAutomaticallyCompletingTheActivity(
        NativeCombatReevaluation reevaluation, NativeCombatEventOutcome outcome)
    {
        var s = Open(Initial(), Activity());
        s = Open(s, Reaction("r1", "attack", NativeCombatEventPhase.Before));
        s = Close(Resolve(s, "r1"), "r1");
        s = Apply(s, Command(s, NativeCombatEventOperation.Reevaluate, "attack") with { Reevaluation = reevaluation });
        Assert.Equal(outcome, s.Stack[^1].Outcome);
        var closed = NativeCombatEventResolution.Plan(s, Command(s, NativeCombatEventOperation.Close, "attack"), new Authority());
        Assert.Equal("resolved", closed.Status);
        Assert.Equal(outcome, closed.ClosedEvent!.Outcome);
        Assert.Empty(closed.State!.Stack);
    }

    [Fact]
    public void AfterResponsesNeverReopenCompletedEffects()
    {
        var s = Resolve(Open(Initial(), Activity()), "attack");
        var evidence = s.Stack[^1].ResolutionEvidenceId;
        s = Open(s, Reaction("r1", "attack", NativeCombatEventPhase.After));
        s = Close(Resolve(s, "r1"), "r1");
        Assert.False(s.Stack[^1].NeedsReevaluation);
        Assert.Equal(evidence, s.Stack[^1].ResolutionEvidenceId);
        Reject(s, Command(s, NativeCombatEventOperation.Provisional, "attack"), "invalid-timing");
        s = Open(s, Reaction("r2", "attack", NativeCombatEventPhase.After));
        s = Close(Resolve(s, "r2"), "r2");
        Assert.Empty(Close(s, "attack").Stack);
    }

    [Fact]
    public void TriggerTimingAndDiscretionaryPermissionsMustBeExplicit()
    {
        var s = Initial();
        Reject(s, OpenCommand(s, Reaction("r1", null, null)), "invalid-input");
        var choice = Reaction("r1", null, null, NativeCombatTriggerKind.Discretionary);
        Reject(s, OpenCommand(s, choice), "unauthorized", false);
        Reject(s, OpenCommand(s, choice with { ResourceAuthorizationId = null }), "invalid-input");
        s = Open(s, choice);
        Reject(s, OpenCommand(s, Reaction("r2", null, null, NativeCombatTriggerKind.Discretionary)), "invalid-timing");
        Reject(s, OpenCommand(s, Reaction("r2", "r1", NativeCombatEventPhase.After)), "invalid-timing");
        s = Close(Resolve(s, "r1"), "r1");
        Assert.Empty(s.Stack);
    }

    [Fact]
    public void TriggeredEffectsDoNotRequireOrClaimReactionResource()
    {
        var s = Open(Initial(), Activity());
        var effect = new NativeCombatEventOpening("effect", "target", "passive-source",
            NativeCombatEventKind.TriggeredEffect, "effect-evidence", NativeCombatTriggerKind.Event,
            "attack", NativeCombatEventPhase.Before, "actual-trigger");
        Reject(s, OpenCommand(s, effect with { ResourceAuthorizationId = "reaction" }), "invalid-input");
        s = Open(s, effect);
        s = Close(Resolve(s, "effect"), "effect");
        Assert.True(s.Stack[^1].NeedsReevaluation);
    }

    [Fact]
    public void ConstituentAttackInsideReactionHasItsOwnResponseWindows()
    {
        var s = Open(Initial(), Activity());
        s = Open(s, Reaction("opportunity", "attack", NativeCombatEventPhase.Before));
        var attack = Activity("opportunity-attack") with
            { ActorId = "reactor-opportunity", ParentId = "opportunity", Timing = NativeCombatEventPhase.During };
        Reject(s, OpenCommand(s, attack), "invalid-timing");
        s = Apply(s, Command(s, NativeCombatEventOperation.Provisional, "opportunity"));
        Reject(s, OpenCommand(s, attack), "unauthorized", false);
        s = Open(s, attack);
        s = Open(s, Reaction("defense", "opportunity-attack", NativeCombatEventPhase.Before));
        s = Close(Resolve(s, "defense"), "defense");
        s = Apply(s, Command(s, NativeCombatEventOperation.Reevaluate, "opportunity-attack") with
            { Reevaluation = NativeCombatReevaluation.Continue });
        s = Close(Resolve(s, "opportunity-attack"), "opportunity-attack");
        Assert.Equal("opportunity", s.Stack[^1].Opening.ActivityId);
        Assert.True(s.Stack[^1].NeedsReevaluation);
        s = Apply(s, Command(s, NativeCombatEventOperation.Reevaluate, "opportunity") with
            { Reevaluation = NativeCombatReevaluation.Continue });
        s = Close(Resolve(s, "opportunity"), "opportunity");
        Assert.True(s.Stack[^1].NeedsReevaluation);
    }

    [Fact]
    public void StaleWrongScopeAndUnverifiedResolutionDoNotMutateState()
    {
        var s = Open(Initial(), Activity());
        var c = Command(s, NativeCombatEventOperation.Resolve, "attack") with { Outcome = NativeCombatEventOutcome.Completed };
        Reject(s, c with { ExpectedRevision = 0 }, "stale-revision");
        Reject(s, c with { EncounterId = "other" }, "invalid-input");
        Reject(s, c, "unauthorized", false);
        Reject(s, Command(s, NativeCombatEventOperation.Close, "attack"), "invalid-timing");
        Reject(s, OpenCommand(s, Reaction("attack", "attack", NativeCombatEventPhase.Before)), "invalid-input");
        Assert.Equal(NativeCombatEventPhase.Before, Assert.Single(s.Stack).Phase);
    }
}
