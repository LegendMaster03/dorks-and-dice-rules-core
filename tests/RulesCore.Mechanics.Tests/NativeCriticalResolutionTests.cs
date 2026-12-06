using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCriticalResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeCriticalAuthority
    {
        public bool Authorizes(NativeCriticalChainRequest request) => allowed;
    }

    private static NativeCriticalChainRequest Request(int initial, int minimum = 20, params int[] followups) =>
        new("encounter", "attack-roll", "attacker", NativeCriticalRollScope.Attack,
            true, true, initial, true, minimum, followups, "defender");

    private static NativeCriticalChainResult Resolve(NativeCriticalChainRequest request) =>
        NativeCriticalResolution.Resolve(request, new Authority());

    [Theory]
    [InlineData(20, 20, 2, 1)]
    [InlineData(20, 20, 20, 2)]
    [InlineData(19, 19, 20, 2)]
    [InlineData(20, 19, 19, 2)]
    [InlineData(19, 19, 19, 2)]
    public void SuccessRetainsEarnedTierAndExpandedThreatCapsAtDouble(int first, int minimum, int next, int tier)
    {
        var request = Request(first, minimum, next);
        if (first == 20 && next == 20)
        {
            Assert.Equal("roll-required", Resolve(request).Status);
            request = Request(first, minimum, next, 1);
        }
        var result = Resolve(request);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(tier, result.Tier);
        Assert.Equal(NativeCriticalDirection.Success, result.Direction);
        Assert.Equal(NativeCriticalOutcome.BaseDiceDamage, result.Outcome);
    }

    [Theory]
    [InlineData(20, NativeCriticalOutcome.ReduceTargetToZero, "defender")]
    [InlineData(1, NativeCriticalOutcome.ReduceActorToZero, "attacker")]
    public void OnlyThreeConsecutiveExtremeNaturalFacesReachTriple(int face, NativeCriticalOutcome outcome, string owner)
    {
        var result = Resolve(Request(face, 20, face, face));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3, result.Tier);
        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(owner, result.ZeroHpOwnerId);
    }

    [Fact]
    public void ChainRequiresExplicitOptionAndActualQualification()
    {
        Assert.Equal("roll-required", Resolve(Request(20)).Status);
        Assert.Equal("roll-required", Resolve(Request(1, 20, 1)).Status);
        Assert.Equal(NativeCriticalOutcome.OrdinaryCritical, Resolve(Request(20) with { Enabled = false }).Outcome);
        Assert.Equal(NativeCriticalOutcome.OrdinaryCritical, Resolve(Request(20) with { ScopeEnabled = false }).Outcome);
        Assert.Equal("invalid-input", Resolve(Request(20, 20, 20) with { Enabled = false }).Status);
        Assert.Equal("not-critical", Resolve(Request(19, 19) with { InitialQualifies = false }).Status);
        Assert.Equal("unauthorized", NativeCriticalResolution.Resolve(Request(20), new Authority(false)).Status);
    }

    [Fact]
    public void FailureConsequencesRemainAdjudicatedAndNeverChangeDirection()
    {
        var single = Resolve(Request(1, 20, 20));
        Assert.Equal(1, single.Tier);
        Assert.Equal(NativeCriticalDirection.Failure, single.Direction);
        Assert.Equal(NativeCriticalOutcome.GmAdjudication, single.Outcome);
        var twice = Resolve(Request(1, 20, 1, 20));
        Assert.Equal(2, twice.Tier);
        Assert.Equal(NativeCriticalOutcome.GmAdjudication, twice.Outcome);
    }

    [Fact]
    public void ExtraDiceAfterTerminationAndUndefinedOutsideCombatTripleAreRejectedOrAdjudicated()
    {
        Assert.Equal("unexpected-die", Resolve(Request(19, 19, 20, 20)).Status);
        Assert.Equal("unexpected-die", Resolve(Request(20, 20, 2, 20)).Status);
        Assert.Equal("invalid-input", Resolve(Request(20, 20, 0)).Status);
        Assert.Equal("adjudication-required", Resolve(Request(20, 20, 20, 20) with
            { Scope = NativeCriticalRollScope.AbilityCheck, TargetId = null }).Status);
    }

    [Fact]
    public void BaseDiceArithmeticNeverAssumesSupplementalOrStaticBonusRules()
    {
        var single = NativeCriticalResolution.CalculateBaseDice(1, [new(1, 8, [[5]])]);
        Assert.Equal("resolved", single.Status);
        Assert.Equal(13, single.BaseDiceSubtotal);
        Assert.Equal(8, single.MaximizedBase);
        Assert.Equal(5, single.AdditionalDiceTotal);
        var twice = NativeCriticalResolution.CalculateBaseDice(2, [new(1, 8, [[5], [6]])]);
        Assert.Equal(19, twice.BaseDiceSubtotal);
        var multi = NativeCriticalResolution.CalculateBaseDice(2, [new(2, 6, [[1, 2], [3, 4]]), new(1, 4, [[2], [3]])]);
        Assert.Equal(31, multi.BaseDiceSubtotal);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateBaseDice(1, [new(1, 8, [[9]])]).Status);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateBaseDice(2, [new(1, 8, [[5]])]).Status);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateBaseDice(3, [new(1, 8, [[5], [6], [7]])]).Status);
    }
    [Theory]
    [InlineData(1, 35)]
    [InlineData(2, 44)]
    public void CriticalSubtotalIncludesEligibleAdditionalDiceButCountsStaticAndSupplementalOnce(int tier, int expected)
    {
        IReadOnlyList<NativeCriticalBaseDice> groups = tier == 1
            ? [new(1, 8, [[5]]), new(2, 6, [[2, 4]])]
            : [new(1, 8, [[5], [3]]), new(2, 6, [[2, 4], [2, 4]])];
        var result = NativeCriticalResolution.CalculateDamageSubtotal(tier, groups, 3, 1);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.Subtotal);
        Assert.Equal(3, result.StaticModifier);
        Assert.Equal(1, result.SupplementalDiceSubtotal);
    }

    [Fact]
    public void CriticalSubtotalPreservesFlatOnlyAndRejectsTripleOrInvalidSupplementalDamage()
    {
        Assert.Equal(4, NativeCriticalResolution.CalculateDamageSubtotal(1, [], 4, 0).Subtotal);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateDamageSubtotal(3, [], 4, 0).Status);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateDamageSubtotal(1, [], 4, -1).Status);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateDamageSubtotal(1, [], int.MaxValue, 1).Status);
        Assert.Equal("invalid-input", NativeCriticalResolution.CalculateDamageSubtotal(2, [new(1, 8, [[5]])], 0, 0).Status);
    }
}
