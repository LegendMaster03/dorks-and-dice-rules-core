using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicConcentrationTests
{
    private sealed class Authority(bool allow = true) : INativeMagicConcentrationAuthority
    {
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence e) => allow;
    }

    [Fact]
    public void FormulaIsExplicitAndFixtureAlternativesRemainDistinct()
    {
        var policy = new NativeMagicConcentrationDamagePolicy("fixture-uncapped", "constitution",
            "fixture-resolved-damage", 2, 10, null);
        Assert.Equal(10, NativeMagicConcentration.Quote(policy, 3).Dc);
        Assert.Equal(17, NativeMagicConcentration.Quote(policy, 35).Dc);
        Assert.Equal(40, NativeMagicConcentration.Quote(policy, 81).Dc);
        Assert.Equal(30, NativeMagicConcentration.Quote(policy with { MaximumDc = 30 }, 81).Dc);
        Assert.Equal("fortitude", NativeMagicConcentration.Quote(policy with { SavingThrowId = "fortitude" }, 15).SavingThrowId);
        Assert.Equal("unsupported-policy", NativeMagicConcentration.Quote(policy with { Divisor = 0 }, 10).Status);
        Assert.Equal("unsupported-policy", NativeMagicConcentration.Quote(policy, 0).Status);
    }

    [Fact]
    public void ActualSaveMustMatchExactCommitmentAndPolicy()
    {
        var policy = new NativeMagicConcentrationDamagePolicy("fixture-rule", "constitution",
            "fixture-damage", 2, 10, null);
        var s = new NativeMagicLifecycleSnapshot("rules", "fingerprint", "scope", 2, 1,
            [new("effect", "spell.fixture", "source", "grant", "create", "caster", ["recipient"],
                2, 2, NativeMagicEffectPhase.Active, 0, 10,
                [new("commitment", NativeMagicMaintenanceKind.Concentration, "maintainer", "fixture-maintenance")],
                null, null, [])], [], []);
        var e = new NativeMagicConcentrationDamageEvidence("event", "evidence", "effect", "commitment",
            "maintainer", "damage", 24, policy, "save", "constitution", 12, false);
        Assert.Equal("unauthorized", NativeMagicConcentration.Plan(s, e, new Authority(false)).Status);
        Assert.Equal("invalid-input", NativeMagicConcentration.Plan(s, e with { SaveDc = 10 }, new Authority()).Status);
        Assert.Equal("ineligible", NativeMagicConcentration.Plan(s, e with { MaintainerId = "caster" }, new Authority()).Status);
        var failure = NativeMagicConcentration.Plan(s, e, new Authority());
        Assert.Equal("resolved", failure.Status);
        Assert.Equal(NativeMagicDisposition.Terminate, failure.Event!.Disposition);
        var success = NativeMagicConcentration.Plan(s, e with { SaveSucceeded = true }, new Authority());
        Assert.Equal(NativeMagicDisposition.Preserve, success.Event!.Disposition);
    }
}
