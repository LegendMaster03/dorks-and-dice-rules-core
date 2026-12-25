using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeChainActivityTests
{
    private sealed class Authority : INativeChainActivityAuthority, INativeChainReactionAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;
        public bool AuthorizesChainReaction(NativeCombatActivityState warlock, NativeCombatActivityState familiar,
            NativeChainReactionRequest request) => true;
        public bool AuthorizesChainActivity(NativeCombatActivityState warlock, NativeCombatActivityState familiar,
            NativeChainActivityRequest request) => request.SharedTurnId == warlock.TurnId && familiar.TurnId == "familiar-turn";
    }

    private static NativeCombatActivityState Start(string actorId, string turnId, string policy = NativeActionBudgetExperiment.Independent)
    {
        var s = NativeCombatActivityResolution.Initialize("encounter", actorId,
            policy).State!;
        return NativeCombatActivityResolution.Plan(s,
            Cost(s, NativeCombatActivityKind.StartTurn, NativeCombatPayment.None) with { TurnId = turnId }, new Authority()).State!;
    }

    private static NativeCombatActivityCommand Cost(NativeCombatActivityState s, NativeCombatActivityKind kind,
        NativeCombatPayment cost) => new($"{s.ActorId}-{s.Revision}", s.Revision, s.EncounterId,
            s.ActorId, s.TurnId, "chain-pact", kind, cost);

    private static NativeChainActivityRequest Request(NativeCombatActivityState warlock,
        NativeCombatActivityState familiar, bool combo) => new("bond", "warlock-turn", 5,
            combo ? NativeChainActivityKind.ComboAttack : NativeChainActivityKind.Command,
            Cost(warlock, combo ? NativeCombatActivityKind.Action : NativeCombatActivityKind.BonusActivity,
                combo ? NativeCombatPayment.PrimaryAction : NativeCombatPayment.BonusAction),
            Cost(familiar, NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction),
            combo ? "shared-target" : null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ComboAndCommandCompeteForSameFamiliarAction(bool comboFirst)
    {
        var authority = new Authority();
        var warlock = Start("warlock", "warlock-turn");
        var familiar = Start("familiar", "familiar-turn");
        var settled = NativeChainActivity.Plan(warlock, familiar, Request(warlock, familiar, comboFirst), authority);
        Assert.Equal("resolved", settled.Status);
        Assert.Equal(!comboFirst, settled.Warlock!.PrimaryActionAvailable);
        Assert.Equal(comboFirst, settled.Warlock.Budget.BonusActionAvailable);
        Assert.False(settled.Familiar!.PrimaryActionAvailable);
        var second = NativeChainActivity.Plan(settled.Warlock, settled.Familiar,
            Request(settled.Warlock, settled.Familiar, !comboFirst), authority);
        Assert.Equal("unavailable", second.Status);
        Assert.Null(second.Warlock);
        Assert.Null(second.Familiar);
    }

    [Fact]
    public void ComboNeedsDeepenedPactTargetAndVerifiedTiming()
    {
        var authority = new Authority();
        var warlock = Start("warlock", "warlock-turn");
        var familiar = Start("familiar", "familiar-turn");
        var combo = Request(warlock, familiar, true);
        Assert.Equal("invalid-payment", NativeChainActivity.Plan(warlock, familiar,
            combo with { WarlockLevel = 4 }, authority).Status);
        Assert.Equal("invalid-payment", NativeChainActivity.Plan(warlock, familiar,
            combo with { TargetId = null }, authority).Status);
        Assert.Equal("invalid-input", NativeChainActivity.Plan(warlock, familiar,
            combo with { SharedTurnId = "another-turn" }, authority).Status);
    }

    [Fact]
    public void CombinedEndTurnBudgetIsNotTheChainReactionPolicy()
    {
        var authority = new Authority();
        var warlock = Start("warlock", "warlock-turn", NativeActionBudgetExperiment.SharedEndTurn);
        var familiar = Start("familiar", "familiar-turn", NativeActionBudgetExperiment.SharedEndTurn);
        Assert.Equal("invalid-input", NativeChainActivity.Plan(warlock, familiar,
            Request(warlock, familiar, false), authority).Status);
    }

    [Fact]
    public void FamiliarReactionSpendsWarlockPoolAndOnlyWarlockStartRestoresIt()
    {
        var authority = new Authority();
        var warlock = Start("warlock", "warlock-turn");
        var familiar = Start("familiar", "familiar-turn");
        NativeChainReactionRequest Reaction(NativeCombatActivityState owner, string actor) =>
            new("bond", actor, familiar.Revision,
                Cost(owner, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction));
        var spent = NativeChainActivity.PlanReaction(warlock, familiar, Reaction(warlock, "familiar"), authority);
        Assert.False(spent.State!.Budget.ReactionAvailable);
        Assert.True(spent.State.Budget.BonusActionAvailable);
        var next = spent.State;
        Assert.Equal("unavailable", NativeChainActivity.PlanReaction(next, familiar, Reaction(next, "warlock"), authority).Status);
        var ended = NativeCombatActivityResolution.Plan(next,
            Cost(next, NativeCombatActivityKind.EndTurn, NativeCombatPayment.None), authority).State!;
        Assert.False(ended.Budget.ReactionAvailable);
        var refreshed = NativeCombatActivityResolution.Plan(ended,
            Cost(ended, NativeCombatActivityKind.StartTurn, NativeCombatPayment.None) with { TurnId = "warlock-next-turn" },
            authority).State!;
        Assert.Equal("resolved", NativeChainActivity.PlanReaction(refreshed, familiar,
            Reaction(refreshed, "warlock"), authority).Status);
    }
}
