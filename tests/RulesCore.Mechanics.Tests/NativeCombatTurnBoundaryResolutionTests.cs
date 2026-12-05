using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatTurnBoundaryResolutionTests
{
    private sealed class Authority(bool allowBoundary = true, bool allowEffects = true,
        bool allowActivity = true) : INativeCombatTurnBoundaryAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d, NativeTurnBoundaryCommand c) => allowBoundary;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allowActivity;
        public bool Authorizes(NativeReadyState r, NativeCombatActivityState a, NativeReadyCommand c) => true;
        public bool Authorizes(NativeDelayState d, NativeCombatActivityState a, NativeDelayCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allowEffects;
    }
    private static NativeCombatActivityState Advance(NativeCombatActivityState a, string id,
        NativeCombatActivityKind kind, NativeCombatPayment payment = NativeCombatPayment.None, string? turn = null)
    {
        var result = NativeCombatActivityResolution.Plan(a,
            new(id, a.Revision, a.EncounterId, a.ActorId, turn ?? a.TurnId, "source", kind, payment), new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatActivityState>(result.State);
    }
    private static NativeTurnBoundaryCommand Command(NativeCombatActivityState a, NativeReadyState r,
        NativeDelayState d, NativeEffectBoundary b, string id, NativeDelayOperation? op = null,
        IReadOnlyList<NativeTurnBoundaryEffect>? effects = null) =>
        new(id, a.EncounterId, "initiative", b, 60, a.Revision, r.Revision, d.Revision, effects ?? [], op);
    private static NativeTurnBoundaryEffect Effect(string id, NativeEffectBoundary b) =>
        new(new(id, "encounter", "source", "source-" + id, "target", "activation-" + id, 1,
            [new("deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: b)]),
            [new("deadline", NativeEffectCriterionState.Satisfied, "boundary-evidence", b)]);
    private static NativeTurnBoundaryPlan Apply(NativeCombatActivityState a, NativeReadyState r,
        NativeDelayState d, NativeTurnBoundaryCommand c)
    {
        var result = NativeCombatTurnBoundaryResolution.Plan(a, r, d, c, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.NotNull(result.Activity);
        Assert.NotNull(result.Ready);
        Assert.NotNull(result.Delay);
        return result;
    }
    private static void Reject(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d,
        NativeTurnBoundaryCommand c, string status, Authority? authority = null)
    {
        var result = NativeCombatTurnBoundaryResolution.Plan(a, r, d, c, authority ?? new());
        Assert.Equal(status, result.Status);
        Assert.Null(result.Activity);
        Assert.Null(result.Ready);
        Assert.Null(result.Delay);
        Assert.Null(result.Effects);
        Assert.Null(result.MagicHandoff);
        Assert.Null(result.EffectReceiptId);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void OriginalDelayDeadlineExpiresReadyAndEffectsWithoutRefreshing(string policy, bool block)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = Advance(a, "previous-start", NativeCombatActivityKind.StartTurn, turn: "previous");
        var r = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var d = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var start = new NativeEffectBoundary("actor", "original", NativeEffectBoundaryPhase.Start);
        var p = new NativeReadyPreparation("prepare", "ready", "spell", NativeReadyActivityKind.Spell,
            "trigger", start, 10, new("cast", "held-spell", "concentration"));
        var prepared = NativeReadyResolution.Plan(r, a, new(p.Id, r.Revision, a.Revision,
            NativeReadyOperation.Prepare, p), new Authority());
        Assert.Equal("resolved", prepared.Status);
        r = prepared.State!;
        a = Advance(prepared.ActivityState!, "previous-end", NativeCombatActivityKind.EndTurn);
        a = Advance(a, "spent", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var declaration = new NativeDelayDeclaration(block ? NativeDelayInitiativeMode.Block : NativeDelayInitiativeMode.Standard,
            new("p1", "original", 2, 1, block ? "group" : null), new("p2", "destination", 2, 3, block ? "group" : null));
        var declared = NativeDelayResolution.Plan(d, a, new("delay", d.Revision, a.Revision,
            NativeDelayOperation.Declare, declaration), new Authority());
        Assert.Equal("resolved", declared.Status);
        d = declared.State!;
        var due = Effect("due", start);
        var other = start with { OccurrenceId = "future" };
        var retained = Effect("retained", other) with
            { Facts = [new("deadline", NativeEffectCriterionState.Unsatisfied, "not-due", other)] };
        var c = Command(a, r, d, start, "original-start", NativeDelayOperation.OriginalStart, [due, retained]);
        Reject(a, r, d, c with { DelayOperation = null }, "invalid-timing");
        Reject(a, r, d, c with { Effects = [due with { Facts = [] }] }, "evidence-required");
        var result = Apply(a, r, d, c);
        Assert.Equal(a, result.Activity);
        Assert.False(result.Activity!.Budget.ReactionAvailable);
        Assert.Null(result.Ready!.Preparation);
        Assert.Equal(NativeReadyMagicHandoffKind.EndHeldPayload, result.MagicHandoff!.Kind);
        Assert.Equal("held-spell", result.MagicHandoff.PendingOccurrenceId);
        Assert.Equal("terminate", result.Effects![0].Timing.Status);
        Assert.Equal("retain", result.Effects[1].Timing.Status);
        Assert.Equal(result.EffectReceiptId, result.Delay!.Occurrence!.OriginalStartReceipt);
        r = result.Ready!; d = result.Delay!;
        Reject(a, r, d, c, "stale-revision");
        Reject(a, r, d, Command(a, r, d, start, "repeat", NativeDelayOperation.OriginalStart), "invalid-timing");
        result = Apply(a, r, d, Command(a, r, d, start with { Phase = NativeEffectBoundaryPhase.End },
            "original-end", NativeDelayOperation.OriginalEnd));
        Assert.Equal(a, result.Activity);
        d = result.Delay!;
        var dest = start with { OccurrenceId = "destination" };
        result = Apply(a, r, d, Command(a, r, d, dest, "destination-start", NativeDelayOperation.DestinationStart));
        a = result.Activity!; d = result.Delay!;
        Assert.True(a.PrimaryActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, a.Budget.ReactionAvailable);
        result = Apply(a, r, d, Command(a, r, d, dest with { Phase = NativeEffectBoundaryPhase.End },
            "destination-end", NativeDelayOperation.DestinationEnd));
        Assert.True(result.Activity!.Budget.ReactionAvailable);
        Assert.True(result.Delay!.Occurrence!.DestinationEnded);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void OrdinaryBoundaryExpiresPostureAndRejectsIncompleteCandidates(string policy)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = Advance(a, "start", NativeCombatActivityKind.StartTurn, turn: "one");
        var r = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var d = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var b = new NativeEffectBoundary("actor", "two", NativeEffectBoundaryPhase.Start);
        var posture = NativeCombatActivityResolution.Plan(a, new("posture", a.Revision, a.EncounterId,
            a.ActorId, a.TurnId, "defense", NativeCombatActivityKind.TotalDefense,
            NativeCombatPayment.PrimaryAction, DefenseDeadline: b), new Authority());
        Assert.Equal("resolved", posture.Status);
        a = Advance(posture.State!, "end", NativeCombatActivityKind.EndTurn);
        a = Advance(a, "spent", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var effect = Effect("effect", b);
        var c = Command(a, r, d, b, "next", effects: [effect]);
        Reject(a, r, d, c, "unauthorized", new(allowBoundary: false));
        Reject(a, r, d, c, "unauthorized", new(allowEffects: false));
        Reject(a, r, d, c, "unauthorized", new(allowActivity: false));
        Reject(a, r, d, c with { Effects = [effect, effect] }, "invalid-input");
        Reject(a, r, d, c with { ExpectedReadyRevision = 1 }, "stale-revision");
        Assert.NotNull(a.DefensePosture);
        Assert.False(a.Budget.ReactionAvailable);
        var result = Apply(a, r, d, c);
        Assert.Null(result.Activity!.DefensePosture);
        Assert.Equal(a.Revision + 2, result.Activity.Revision);
        Assert.True(result.Activity.PrimaryActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Activity.Budget.ReactionAvailable);
        Assert.Equal("effect", Assert.Single(result.Effects!).Occurrence.Id);
    }
}
