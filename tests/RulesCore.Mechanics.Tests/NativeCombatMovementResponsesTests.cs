using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatMovementResponsesTests
{
    private sealed class Authority(bool allowed = true) : INativeCombatMovementResponseAuthority, INativeCombatActivityAuthority
    {
        public bool Authorizes(NativeCombatActivityState mover, NativeCombatActivityState reactor,
            NativeCombatMovementResponseRequest request) => allowed;
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => allowed;
    }

    private static NativeCombatActivityState Initial(string actor, string policy = NativeActionBudgetExperiment.Independent) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Initialize("encounter", actor, policy).State);

    private static NativeCombatActivityState Apply(NativeCombatActivityState state, NativeCombatActivityKind kind,
        NativeCombatPayment payment = NativeCombatPayment.None, string? turn = null)
    {
        var c = new NativeCombatActivityCommand("event-" + state.Revision, state.Revision, state.EncounterId,
            state.ActorId, turn ?? state.TurnId, "verified-source", kind, payment);
        var result = NativeCombatActivityResolution.Plan(state, c, new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatActivityState>(result.State);
    }

    private static NativeCombatActivityState Start(NativeCombatActivityState s) =>
        Apply(s, NativeCombatActivityKind.StartTurn, turn: "turn-" + s.Revision);
    private static NativeCombatMovementResponseRequest Ordinary() =>
        new("encounter", "move", "checkpoint", "verified-facts",
            NativeCombatMovementResponseKind.OrdinaryOpportunityAttack, NativeCombatMovementCause.OwnMovementOrAction,
            true, false, true, true, false);
    private static NativeCombatMovementResponseRequest Authored() => Ordinary() with
    {
        Kind = NativeCombatMovementResponseKind.AuthoredMovementReaction,
        AuthoredGrantId = "exact-grant", AuthoredTriggerSatisfied = true,
        AuthoredTiming = NativeCombatEventPhase.During
    };
    private static NativeCombatMovementResponseResult Evaluate(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatMovementResponseRequest r, bool allowed = true) =>
        NativeCombatMovementResponses.Evaluate(mover, reactor, r, new Authority(allowed));

    [Theory]
    [InlineData(NativeCombatMovementCause.OwnMovementOrAction, true, false, "eligible")]
    [InlineData(NativeCombatMovementCause.CompelledUsingOwnMovementOrAction, true, false, "eligible")]
    [InlineData(NativeCombatMovementCause.ForcedDisplacement, true, false, "not-triggered")]
    [InlineData(NativeCombatMovementCause.Teleportation, true, false, "not-triggered")]
    [InlineData(NativeCombatMovementCause.OwnMovementOrAction, false, true, "not-triggered")]
    [InlineData(NativeCombatMovementCause.OwnMovementOrAction, true, true, "not-triggered")]
    public void OrdinaryTriggerUsesReachExitAndMovementCause(NativeCombatMovementCause cause,
        bool before, bool after, string status)
    {
        var result = Evaluate(Start(Initial("mover")), Initial("reactor"),
            Ordinary() with { Cause = cause, WithinReachBefore = before, WithinReachAfter = after });
        Assert.Equal(status, result.Status);
        if (status == "eligible")
        {
            Assert.Equal(NativeCombatEventPhase.Before, result.Timing);
            Assert.Equal(1, result.OrdinaryMeleeAttacks);
        }
        else Assert.Null(result.OrdinaryMeleeAttacks);
    }

    [Fact]
    public void ConditionsPerceptionAndSpecificAttackEligibilityRemainRequired()
    {
        var mover = Start(Initial("mover"));
        var reactor = Initial("reactor");
        Assert.Equal("ineligible", Evaluate(mover, reactor, Ordinary() with { OpportunityAttackProhibited = true }).Status);
        Assert.Equal("ineligible", Evaluate(mover, reactor, Ordinary() with { PerceivesMover = false }).Status);
        Assert.Equal("ineligible", Evaluate(mover, reactor, Ordinary() with { ResponseEligible = false }).Status);
        Assert.Equal("unauthorized", Evaluate(mover, reactor, Ordinary(), false).Status);
        Assert.True(reactor.Budget.ReactionAvailable);
        // Flat-Footed's opportunity prohibition does not itself bar all other Reactions.
        Assert.Equal("eligible", Evaluate(mover, reactor, Authored() with { OpportunityAttackProhibited = true }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void DisengageSpendsActionAndExpiresAtOwnTurnEnd(string policy)
    {
        var mover = Start(Initial("mover", policy));
        var reactor = Initial("reactor", policy);
        Assert.Equal("eligible", Evaluate(mover, reactor, Ordinary()).Status);
        mover = Apply(mover, NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction);
        Assert.True(mover.Disengaged);
        Assert.False(mover.PrimaryActionAvailable);
        Assert.True(mover.Budget.BonusActionAvailable);
        Assert.Equal("suppressed", Evaluate(mover, reactor, Ordinary()).Status);
        mover = Apply(mover, NativeCombatActivityKind.EndTurn);
        Assert.False(mover.Disengaged);
        Assert.Equal("eligible", Evaluate(mover, reactor, Ordinary()).Status);
    }

    [Fact]
    public void ExtendedProtectionIsPerReactorAndDoesNotGuessFutureReach()
    {
        var mover = Apply(Start(Initial("mover")), NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction);
        var a = Initial("reactor-a");
        var b = Initial("reactor-b");
        var request = Authored();
        Assert.Equal("adjudication-required", Evaluate(mover, a, request).Status);
        Assert.Equal("adjudication-required", Evaluate(mover, a, request with { WithinReachAtMoverTurnStart = true }).Status);
        var outside = request with { WithinReachAtMoverTurnStart = true, ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.OutsideReach };
        Assert.Equal("suppressed", Evaluate(mover, a, outside).Status);
        Assert.Equal("eligible", Evaluate(mover, b, outside with { WithinReachAtMoverTurnStart = false }).Status);
        Assert.Equal("eligible", Evaluate(mover, a, outside with { ReachAtMoverTurnEnd = NativeCombatReachEndEvidence.WithinReach }).Status);
        Assert.Equal("eligible", Evaluate(mover, a, outside with { SpecificDisengageException = true }).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ResourceAndFullTurnRestrictionsAreIndependentOfTriggers(string policy)
    {
        var mover = Start(Initial("mover", policy));
        var reactor = Initial("reactor", policy);
        var spent = Apply(reactor, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        Assert.Equal("unavailable", Evaluate(mover, spent, Ordinary()).Status);
        Assert.Equal("unavailable", Evaluate(mover, spent, Authored()).Status);
        Assert.Equal("eligible", Evaluate(mover, spent, Authored() with { AdditionalReactionGrantId = "verified-extra-reaction" }).Status);
        var restricted = Apply(Start(reactor), NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction);
        Assert.Equal("ineligible", Evaluate(mover, restricted, Ordinary()).Status);
        Assert.Equal("ineligible", Evaluate(mover, restricted, Authored()).Status);
    }

    [Fact]
    public void IndependentTriggerRequiresAnExactGrantAndHasNoAutomaticAttackCount()
    {
        var mover = Start(Initial("mover"));
        var reactor = Initial("reactor");
        var request = Authored() with { WithinReachAfter = true };
        var result = Evaluate(mover, reactor, request);
        Assert.Equal("eligible", result.Status);
        Assert.Equal(NativeCombatEventPhase.During, result.Timing);
        Assert.Null(result.OrdinaryMeleeAttacks);
        Assert.Equal("not-triggered", Evaluate(mover, reactor, request with { AuthoredTriggerSatisfied = false }).Status);
        Assert.Equal("invalid-input", Evaluate(mover, reactor, request with { AuthoredGrantId = null }).Status);
        Assert.Equal("invalid-input", Evaluate(mover, reactor, Ordinary() with { SpecificDisengageException = true }).Status);
    }
}
