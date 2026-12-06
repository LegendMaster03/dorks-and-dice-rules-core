using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEffectTimingTests
{
    private sealed class Authority(bool allowed = true) : INativeEffectTimingAuthority
    {
        public bool Authorizes(NativeEffectTimingOccurrence occurrence, NativeEffectTimingObservation observation) => allowed;
    }

    private static NativeEffectTimingOccurrence Effect(params NativeEffectTerminationCriterion[] criteria) =>
        new("effect", "world", "source", "source-occurrence", "target", "activation", 12.5m, criteria);
    private static NativeEffectTimingResult Evaluate(NativeEffectTimingOccurrence o, decimal seconds,
        params NativeEffectCriterionFact[] facts) =>
        NativeEffectTiming.Evaluate(o, new(o.ScopeId, "observation", seconds, facts), new Authority());

    [Theory]
    [InlineData(18, "retain")]
    [InlineData(19, "terminate")]
    public void RoundDurationMeasuresElapsedTimeFromActivationNotRoundCounter(int elapsed, string expected)
    {
        var o = Effect(new NativeEffectTerminationCriterion("round", NativeEffectCriterionKind.FixedRounds, 1));
        var result = Evaluate(o, elapsed);
        Assert.Equal(expected, result.Status);
        Assert.Equal(18.5m, Assert.Single(result.Criteria!).DeadlineSeconds);
        Assert.Equal("terminate", Evaluate(o, 18.5m).Status);
    }

    [Fact]
    public void FixedTimeAndFixedRoundsUseTheSameWorldClockAcrossEncounterChanges()
    {
        var o = Effect(new NativeEffectTerminationCriterion("seconds", NativeEffectCriterionKind.FixedTime, 12),
            new NativeEffectTerminationCriterion("rounds", NativeEffectCriterionKind.FixedRounds, 2));
        var r = Evaluate(o, 24.49m);
        Assert.Equal("retain", r.Status);
        Assert.All(r.Criteria!, c => Assert.Equal(24.5m, c.DeadlineSeconds));
        Assert.Equal("terminate", Evaluate(o, 24.5m).Status);
    }

    [Fact]
    public void TurnRelativeDeadlineRequiresExactBoundaryNotDestinationOrAnotherActor()
    {
        var bound = new NativeEffectBoundary("target", "original-next-turn", NativeEffectBoundaryPhase.Start);
        var o = Effect(new NativeEffectTerminationCriterion("next-start", NativeEffectCriterionKind.TurnBoundary, Boundary: bound));
        Assert.Equal("evidence-required", Evaluate(o, 24m).Status);
        var fact = new NativeEffectCriterionFact("next-start", NativeEffectCriterionState.Satisfied, "actual-boundary", bound);
        Assert.Equal("invalid-input", Evaluate(o, 24m, fact with { Boundary = bound with { OccurrenceId = "delay-destination" } }).Status);
        Assert.Equal("invalid-input", Evaluate(o, 24m, fact with { Boundary = bound with { ActorId = "ally" } }).Status);
        Assert.Equal("invalid-input", Evaluate(o, 24m, fact with { Boundary = bound with { Phase = NativeEffectBoundaryPhase.End } }).Status);
        Assert.Equal("retain", Evaluate(o, 24m, fact with { State = NativeEffectCriterionState.Unsatisfied }).Status);
        Assert.Equal("terminate", Evaluate(o, 24m, fact).Status);
    }

    [Fact]
    public void AnyTerminationCriterionCanEndEffectWhileAllRequiresEveryCriterion()
    {
        var o = Effect(new NativeEffectTerminationCriterion("time", NativeEffectCriterionKind.FixedTime, 10),
            new NativeEffectTerminationCriterion("maintenance", NativeEffectCriterionKind.MaintenanceFailure, RequirementId: "concentration"));
        var failed = new NativeEffectCriterionFact("maintenance", NativeEffectCriterionState.Satisfied, "verified-loss");
        Assert.Equal("terminate", Evaluate(o, 13m, failed).Status);
        Assert.Equal("terminate", Evaluate(o, 22.5m).Status);
        Assert.Equal("evidence-required", Evaluate(o, 13m).Status);
        o = o with { Combination = NativeEffectTerminationCombination.All };
        Assert.Equal("retain", Evaluate(o, 13m, failed).Status);
        Assert.Equal("evidence-required", Evaluate(o, 22.5m).Status);
        Assert.Equal("terminate", Evaluate(o, 22.5m, failed).Status);
        Assert.Equal("retain", Evaluate(o, 22.5m, failed with { State = NativeEffectCriterionState.Unsatisfied }).Status);
    }

    [Fact]
    public void IndefiniteDoesNotAutomaticallyExpireAndExplicitTerminationRequiresEvidence()
    {
        Assert.Equal("retain", Evaluate(Effect(), 100000m).Status);
        var o = Effect(new NativeEffectTerminationCriterion("removed", NativeEffectCriterionKind.ExplicitTermination, RequirementId: "authorized-removal"));
        Assert.Equal("evidence-required", Evaluate(o, 100000m).Status);
        Assert.Equal("terminate", Evaluate(o, 100000m,
            new NativeEffectCriterionFact("removed", NativeEffectCriterionState.Satisfied, "actual-removal")).Status);
    }

    [Fact]
    public void RejectsClockRewindMalformedCriteriaDuplicateOrFabricatedFactsAndUnauthorizedEvidence()
    {
        var o = Effect(new NativeEffectTerminationCriterion("fixed", NativeEffectCriterionKind.FixedTime, 10));
        Assert.Equal("invalid-input", Evaluate(o, 12m).Status);
        Assert.Equal("invalid-input", Evaluate(Effect(new NativeEffectTerminationCriterion("round", NativeEffectCriterionKind.FixedRounds, 0.5m)), 13m).Status);
        Assert.Equal("invalid-input", Evaluate(o, 13m,
            new NativeEffectCriterionFact("fixed", NativeEffectCriterionState.Satisfied, "not-clock")).Status);
        Assert.Equal("invalid-input", Evaluate(o, 13m,
            new NativeEffectCriterionFact("other", NativeEffectCriterionState.Satisfied, "unknown")).Status);
        Assert.Equal("invalid-input", Evaluate(Effect(o.Criteria[0], o.Criteria[0]), 13m).Status);
        Assert.Equal("unauthorized", NativeEffectTiming.Evaluate(o, new("world", "event", 30m, []), new Authority(false)).Status);
        Assert.Equal("invalid-input", NativeEffectTiming.Evaluate(o, new("other", "event", 30m, []), new Authority()).Status);
        Assert.Equal("invalid-input", Evaluate(Effect(new NativeEffectTerminationCriterion("overflow", NativeEffectCriterionKind.FixedRounds, decimal.MaxValue)), 13m).Status);
    }
}
