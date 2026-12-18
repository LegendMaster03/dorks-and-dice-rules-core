using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeLegendaryActionTests
{
    private sealed class Owner(NativeEffectBoundary? open = null, int cost = 1) :
        INativeLegendaryActionAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;

        public bool AuthorizesLegendaryAction(NativeCombatActivityState state,
            NativeCombatActivityCommand command, NativeLegendaryActionSpend spend) =>
            command.SourceId == "tail-sweep" && spend.Window == open && spend.Cost == cost;
    }

    private sealed class OrdinaryOwner : INativeCombatActivityAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;
    }

    private static NativeCombatActivityState Initial(string policy, int? capacity = 3) =>
        Assert.IsType<NativeCombatActivityState>(
            NativeCombatActivityResolution.Initialize("encounter", "dragon", policy, capacity).State);
    private static NativeCombatActivityCommand Command(NativeCombatActivityState state,
        NativeCombatActivityKind kind, NativeCombatPayment payment = NativeCombatPayment.None) =>
        new("event-" + state.Revision, state.Revision, state.EncounterId, state.ActorId,
            state.TurnId, "tail-sweep", kind, payment);

    private static NativeCombatActivityCommand Legendary(NativeCombatActivityState state,
        NativeEffectBoundary window, int cost = 1) =>
        Command(state, NativeCombatActivityKind.LegendaryAction, NativeCombatPayment.LegendaryAction)
            with { LegendarySpend = new(cost, window) };

    private static NativeCombatActivityState Apply(NativeCombatActivityState state,
        NativeCombatActivityCommand command, INativeCombatActivityAuthority owner)
    {
        var plan = NativeCombatActivityResolution.Plan(state, command, owner);
        Assert.Equal("resolved", plan.Status);
        return Assert.IsType<NativeCombatActivityState>(plan.State);
    }

    private static void Reject(NativeCombatActivityState state, NativeCombatActivityCommand command,
        INativeCombatActivityAuthority owner, string expected)
    {
        var plan = NativeCombatActivityResolution.Plan(state, command, owner);
        Assert.Equal(expected, plan.Status);
        Assert.Null(plan.State);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void PoolSpendsOnlyOncePerForeignBoundaryAndRefreshesOnlyAtOwnStart(string policy)
    {
        var ordinary = new OrdinaryOwner();
        var a = new NativeEffectBoundary("opponent-a", "turn-a", NativeEffectBoundaryPhase.End);
        var b = new NativeEffectBoundary("opponent-b", "turn-b", NativeEffectBoundaryPhase.End);
        var c = new NativeEffectBoundary("opponent-c", "turn-c", NativeEffectBoundaryPhase.End);
        var s = Initial(policy);
        Assert.Equal(3, s.LegendaryActions!.Remaining);
        var originalCommand = Legendary(s, a, 2);
        var next = Apply(s, originalCommand, new Owner(a, 2));
        Assert.Equal(s.Budget, next.Budget);
        Assert.False(next.Budget.OnTurn);
        Assert.Null(next.TurnId);
        Assert.Equal(1, next.LegendaryActions!.Remaining);
        Reject(next, originalCommand, new Owner(a, 2), "stale-revision");
        Reject(next, Legendary(next, a), new Owner(a), "unavailable");
        Reject(next, Legendary(next, b, 2), new Owner(b, 2), "unavailable");

        next = Apply(next, Legendary(next, b), new Owner(b));
        Assert.Equal(0, next.LegendaryActions!.Remaining);
        Reject(next, Legendary(next, c), new Owner(c), "unavailable");
        next = Apply(next, Command(next, NativeCombatActivityKind.StartTurn) with { TurnId = "dragon-turn" }, ordinary);
        Assert.Equal(3, next.LegendaryActions!.Remaining);
        Reject(next, Legendary(next, c), new Owner(c), "invalid-timing");
        next = Apply(next, Command(next, NativeCombatActivityKind.EndTurn), ordinary);
        next = Apply(next, Legendary(next, c), new Owner(c));
        Assert.Equal(2, next.LegendaryActions!.Remaining);
        next = Apply(next, Command(next, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction), ordinary);
        Assert.Equal(2, next.LegendaryActions!.Remaining);
    }

    [Fact]
    public void OnlyExplicitOptionsAtVerifiedForeignEndBoundariesCanSpend()
    {
        const string policy = NativeActionBudgetExperiment.Independent;
        var end = new NativeEffectBoundary("opponent", "turn-opponent", NativeEffectBoundaryPhase.End);
        var s = Initial(policy);
        var c = Legendary(s, end);
        Reject(s, c, new OrdinaryOwner(), "unauthorized");
        Reject(s, c, new Owner(), "unauthorized");
        Reject(s, c, new Owner(end, 2), "unauthorized");
        Reject(s, c with { SourceId = "unauthored-option" }, new Owner(end), "unauthorized");
        Reject(s, c with { LegendarySpend = null }, new Owner(end), "invalid-input");
        Reject(s, Legendary(s, end with { ActorId = "dragon" }), new Owner(end), "invalid-input");
        Reject(s, Legendary(s, end with { Phase = NativeEffectBoundaryPhase.Start }), new Owner(end), "invalid-input");
        Reject(s, Legendary(s, end, 0), new Owner(end), "invalid-input");
        Reject(s, Command(s, NativeCombatActivityKind.LegendaryAction, NativeCombatPayment.Reaction), new Owner(end), "invalid-payment");
        Reject(s, Command(s, NativeCombatActivityKind.Reaction, NativeCombatPayment.LegendaryAction), new Owner(end), "invalid-payment");
        Reject(s, Command(s, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction)
            with { LegendarySpend = new(1, end) }, new Owner(end), "invalid-input");

        var ungranted = Initial(policy, null);
        Reject(ungranted, Legendary(ungranted, end), new Owner(end), "unavailable");
        Assert.Equal("invalid-input",
            NativeCombatActivityResolution.Initialize("encounter", "dragon", policy, 0).Status);
    }
}
