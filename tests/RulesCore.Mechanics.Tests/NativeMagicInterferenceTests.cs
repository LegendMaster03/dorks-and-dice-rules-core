using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicInterferenceTests
{
    private sealed class Authority(bool allow = true) : INativeMagicInterferenceAuthority
    {
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicInterferenceEvidence e) => allow;
    }

    private static NativeMagicLifecycleSnapshot Snapshot(NativeMagicEffectPhase phase = NativeMagicEffectPhase.Active) =>
        new("rules", "fingerprint", "scope", 7, 1,
            [new("effect", "spell.fixture", "source", "grant", "creation", "caster", ["recipient"],
                2, 5, phase, 0, 10, [], null, null, [],
                phase == NativeMagicEffectPhase.Pending ? new("consume", "recipient", "payload") : null,
                phase == NativeMagicEffectPhase.Pending ? "carrier" : null)], [], []);

    private static NativeMagicInterferenceEvidence Evidence(NativeMagicInterferenceKind kind,
        NativeMagicInterferenceOutcome outcome, bool cast = false, NativeMagicEffectPhase phase = NativeMagicEffectPhase.Active) =>
        new("event", "evidence", "opponent", "resolved-fixture-policy", kind,
            new(cast ? "cast" : "effect",
                cast ? NativeMagicInterferenceTargetKind.InProgressCast : NativeMagicInterferenceTargetKind.EstablishedOccurrence,
                "source", "caster", 5, cast, cast ? null : phase), 3, outcome);

    [Fact]
    public void CounteringActualCastRoutesToBWithoutChoosingComparatorOrRefund()
    {
        var s = Snapshot();
        var e = Evidence(NativeMagicInterferenceKind.Counter, NativeMagicInterferenceOutcome.InterruptCast, true);
        var result = NativeMagicInterference.Plan(s, e, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.OccurrenceEvent);
        var interrupt = Assert.IsType<NativeMagicPendingCastInterference>(result.CastInterruption);
        Assert.Equal("cast", interrupt.CastId);
        Assert.Equal(5, interrupt.TargetEffectiveMagicalLevel);
        Assert.Equal(3, interrupt.OpposingEffectiveMagicalLevel);
        Assert.Equal("unsupported-policy", NativeMagicInterference.Plan(s,
            e with { Outcome = NativeMagicInterferenceOutcome.Unsupported }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeMagicInterference.Plan(s, e, new Authority(false)).Status);
        Assert.Equal("ineligible", NativeMagicInterference.Plan(s,
            e with { Target = e.Target with { ActualSpellCast = false } }, new Authority()).Status);
    }

    [Fact]
    public void EstablishedPayloadIsNotAValidCounterspellTarget()
    {
        var s = Snapshot(NativeMagicEffectPhase.Pending);
        var e = Evidence(NativeMagicInterferenceKind.Counter, NativeMagicInterferenceOutcome.InterruptCast,
            phase: NativeMagicEffectPhase.Pending);
        Assert.Equal("ineligible", NativeMagicInterference.Plan(s, e, new Authority()).Status);
    }

    [Fact]
    public void DispelUsesVerifiedEffectiveLevelNotPaidTier()
    {
        var s = Snapshot();
        var e = Evidence(NativeMagicInterferenceKind.Dispel, NativeMagicInterferenceOutcome.EndOccurrence);
        var result = NativeMagicInterference.Plan(s, e, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.CastInterruption);
        var command = Assert.IsType<NativeMagicLifecycleEvent>(result.OccurrenceEvent);
        Assert.Equal(7, command.ExpectedRevision);
        Assert.Equal(NativeMagicDisposition.Terminate, command.Disposition);
        Assert.Equal(3, command.OpposingEffectiveLevel);
        Assert.Equal("ineligible", NativeMagicInterference.Plan(s,
            e with { Target = e.Target with { EffectiveMagicalLevel = 2 } }, new Authority()).Status);
    }

    [Fact]
    public void FailedEstablishedInterferenceReturnsAnIdempotentNoEffectEvent()
    {
        var s = Snapshot();
        var e = Evidence(NativeMagicInterferenceKind.Dispel, NativeMagicInterferenceOutcome.NoEffect);
        var result = NativeMagicInterference.Plan(s, e, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeMagicLifecycleEventKind.InterferenceNoEffect, result.OccurrenceEvent!.Kind);
        Assert.Equal(NativeMagicDisposition.Preserve, result.OccurrenceEvent.Disposition);
    }

    [Fact]
    public void SuppressionCannotBeConvertedIntoTermination()
    {
        var s = Snapshot();
        var e = Evidence(NativeMagicInterferenceKind.Suppress, NativeMagicInterferenceOutcome.EndOccurrence);
        Assert.Equal("ineligible", NativeMagicInterference.Plan(s, e, new Authority()).Status);
        e = e with { Outcome = NativeMagicInterferenceOutcome.SuppressOccurrence, SuppressionId = "field",
            SuppressionExpiresAt = 4 };
        var result = NativeMagicInterference.Plan(s, e, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeMagicLifecycleEventKind.Suppress, result.OccurrenceEvent!.Kind);
        Assert.Equal("field", result.OccurrenceEvent.SuppressionId);
    }
}
