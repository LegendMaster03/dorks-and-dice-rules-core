using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeDelayResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeDelayAuthority
    {
        public bool Authorizes(NativeDelayState s, NativeCombatActivityState a, NativeDelayCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
    }

    private static NativeDelayState State() => Assert.IsType<NativeDelayState>(
        NativeDelayResolution.Initialize("encounter", "actor").State);
    private static NativeCombatActivityState Activity(string policy = NativeActionBudgetExperiment.Independent) =>
        Assert.IsType<NativeCombatActivityState>(
            NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State);
    private static NativeDelayDeclaration Declaration(bool block = false, bool crossRound = false) =>
        new(block ? NativeDelayInitiativeMode.Block : NativeDelayInitiativeMode.Standard,
            new("original", "original-turn", 3, 2, block ? "group" : null),
            new("later", "destination-turn", crossRound ? 4 : 3, crossRound ? 0 : 4, block ? "group" : null));
    private static NativeDelayCommand Declare(NativeDelayState s, NativeCombatActivityState a, NativeDelayDeclaration d) =>
        new("delay", s.Revision, a.Revision, NativeDelayOperation.Declare, d);
    private static NativeDelayCommand Boundary(NativeDelayState s, NativeCombatActivityState a, NativeDelayOperation op)
    {
        var d = s.Occurrence!.Declaration;
        bool original = op is NativeDelayOperation.OriginalStart or NativeDelayOperation.OriginalEnd;
        bool start = op is NativeDelayOperation.OriginalStart or NativeDelayOperation.DestinationStart;
        return new("event-" + s.Revision, s.Revision, a.Revision, op,
            Boundary: new(s.ActorId, original ? d.Original.TurnId : d.Destination.TurnId,
                start ? NativeEffectBoundaryPhase.Start : NativeEffectBoundaryPhase.End),
            EffectReceiptId: original ? "receipt-" + s.Revision : null);
    }
    private static NativeDelayPlan Apply(NativeDelayState s, NativeCombatActivityState a, NativeDelayCommand c)
    {
        var r = NativeDelayResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.NotNull(r.State); Assert.NotNull(r.ActivityState);
        return r;
    }
    private static void Reject(NativeDelayState s, NativeCombatActivityState a, NativeDelayCommand c, string status, bool allow = true)
    {
        var r = NativeDelayResolution.Plan(s, a, c, new Authority(allow));
        Assert.Equal(status, r.Status);
        Assert.Null(r.State); Assert.Null(r.ActivityState); Assert.Null(r.Relocation);
    }
    private static NativeCombatActivityState SpendReaction(NativeCombatActivityState a)
    {
        var r = NativeCombatActivityResolution.Plan(a, new("reaction-" + a.Revision, a.Revision,
            a.EncounterId, a.ActorId, a.TurnId, "reaction-source", NativeCombatActivityKind.Reaction,
            NativeCombatPayment.Reaction), new Authority());
        Assert.Equal("resolved", r.Status);
        return Assert.IsType<NativeCombatActivityState>(r.State);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, true)]
    public void OriginalEffectsDoNotRefreshResourcesAndDestinationRefreshesExactlyOnce(
        string policy, bool block, bool crossRound)
    {
        var s = State(); var a = SpendReaction(Activity(policy));
        var r = Apply(s, a, Declare(s, a, Declaration(block, crossRound)));
        Assert.Equal(crossRound, r.Relocation!.ForfeitsOriginalRoundTurn);
        Assert.Equal("later", r.Relocation.Destination.PositionId);
        s = r.State!;
        Assert.Equal(a, r.ActivityState);
        Assert.False(a.Budget.ReactionAvailable);
        Reject(s, a, Boundary(s, a, NativeDelayOperation.DestinationStart), "effects-pending");
        Reject(s, a, Boundary(s, a, NativeDelayOperation.OriginalEnd), "invalid-timing");
        r = Apply(s, a, Boundary(s, a, NativeDelayOperation.OriginalStart)); s = r.State!;
        Assert.Equal(a, r.ActivityState);
        Reject(s, a, Boundary(s, a, NativeDelayOperation.OriginalStart), "invalid-timing");
        r = Apply(s, a, Boundary(s, a, NativeDelayOperation.OriginalEnd)); s = r.State!;
        Assert.Equal(a, r.ActivityState);
        r = Apply(s, a, Boundary(s, a, NativeDelayOperation.DestinationStart));
        s = r.State!; a = r.ActivityState!;
        Assert.True(a.PrimaryActionAvailable);
        Assert.True(a.Budget.OnTurn);
        Assert.Equal("destination-turn", a.TurnId);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, a.Budget.ReactionAvailable);
        Reject(s, a, Boundary(s, a, NativeDelayOperation.DestinationStart), "invalid-timing");
        r = Apply(s, a, Boundary(s, a, NativeDelayOperation.DestinationEnd));
        s = r.State!; a = r.ActivityState!;
        Assert.False(a.Budget.OnTurn);
        Assert.True(a.Budget.ReactionAvailable);
        Assert.True(s.Occurrence!.DestinationEnded);
        Reject(s, a, Boundary(s, a, NativeDelayOperation.DestinationEnd), "unavailable");
        Reject(s, a, Declare(s, a, Declaration(block, crossRound)), "invalid-timing");
    }

    [Fact]
    public void BlocksRequireDistinctSameGroupDestinationAndNoPendingMerge()
    {
        var s = State(); var a = Activity(); var d = Declaration(true);
        Reject(s, a, Declare(s, a, d with { Destination = d.Destination with { CombatGroupId = "allied-other-group" } }), "ineligible-destination");
        Reject(s, a, Declare(s, a, d with { DestinationMergesWithOriginal = true }), "ineligible-destination");
        Reject(s, a, Declare(s, a, d with { Destination = d.Destination with { PositionId = d.Original.PositionId } }), "ineligible-destination");
        Reject(s, a, Declare(s, a, d with { Destination = d.Destination with { Order = 1 } }), "ineligible-destination");
        Reject(s, a, Declare(s, a, d with { Destination = d.Destination with { Round = 5 } }), "ineligible-destination");
        var cyclic = Declaration(true, true) with { DestinationMergesWithOriginal = true };
        Reject(s, a, Declare(s, a, cyclic), "ineligible-destination");
    }

    [Fact]
    public void RejectsWrongBoundaryDuplicateReceiptAndUnverifiedDestination()
    {
        var s = State(); var a = Activity(); var d = Declaration();
        Reject(s, a, Declare(s, a, d), "unauthorized", false);
        Reject(s, a, Declare(s, a, d) with { ExpectedRevision = 1 }, "stale-revision");
        var r = Apply(s, a, Declare(s, a, d)); s = r.State!;
        var start = Boundary(s, a, NativeDelayOperation.OriginalStart);
        Reject(s, a, start with { Boundary = start.Boundary! with { OccurrenceId = "destination-turn" } }, "invalid-timing");
        Reject(s, a, start, "unauthorized", false);
        r = Apply(s, a, start); s = r.State!;
        var end = Boundary(s, a, NativeDelayOperation.OriginalEnd);
        Reject(s, a, end with { EffectReceiptId = start.EffectReceiptId }, "invalid-timing");
        r = Apply(s, a, end); s = r.State!;
        Reject(s, a, Boundary(s, a, NativeDelayOperation.DestinationStart), "unauthorized", false);
    }

    [Fact]
    public void CannotDeclareAfterOriginalResourceRefresh()
    {
        var s = State(); var a = Activity();
        var start = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId,
            a.ActorId, "original-turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority());
        a = Assert.IsType<NativeCombatActivityState>(start.State);
        Reject(s, a, Declare(s, a, Declaration()), "invalid-timing");
    }
}
