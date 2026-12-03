using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardCookingSpecializationsTests
{
    private sealed class Authority(bool allowed = true) : INativeCookingSpecializationAuthority
    {
        public bool AuthorizesTurn(NativeBardCulinarySource source, NativeSlowCookingTurn command) => allowed;
        public bool AuthorizesRecovery(NativeBardCulinarySource source, NativeOrdinaryCastingResources ordinary,
            NativePatisserieRecoveryCommand command) => allowed;
    }
    private static NativeBardCulinarySource Source(string specialization, string improvement, int level = 6) =>
        new("bard", level, new("resolved", new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric> { ["proficiency.bonus"] = new("resolved", 3) },
            ["class-feature.bard.bardic-inspiration-level-1", improvement],
            [new(NativeBardInspiration.ResourceId, 3, 2, "short-or-long-rest")], [], []),
            NativeBardCulinary.ExpressionId, [], [], SpecializationId: specialization));

    [Fact]
    public void SlowCookingGrantsOnlyEarnedAndAuthorizedTemporaryHealth()
    {
        var source = Source(NativeBardCookingSpecializations.SlowCookingId, NativeBardCookingSpecializations.SlowImprovement);
        var command = new NativeSlowCookingTurn("grant", 2, "turn", true);
        var plan = NativeBardCookingSpecializations.Endurance(source, command, new Authority());
        Assert.Equal(NativeHealthOperation.GrantTemporaryHitPoints, plan!.Operation);
        Assert.Equal(3, plan.Amount);
        Assert.Null(NativeBardCookingSpecializations.Endurance(source with { BardLevel = 5 }, command, new Authority()));
        Assert.Null(NativeBardCookingSpecializations.Endurance(source, command with { GenuineStartOfTurn = false }, new Authority()));
        Assert.Null(NativeBardCookingSpecializations.Endurance(source, command, new Authority(false)));
    }

    [Fact]
    public void FastFoodProvidesMinimumTwoNotAnAdditiveAttack()
    {
        var source = Source(NativeBardCookingSpecializations.FastFoodId, NativeBardCookingSpecializations.FastImprovement);
        Assert.Equal(2, NativeBardCookingSpecializations.WeaponAttackCount(source, 1, true));
        Assert.Equal(2, NativeBardCookingSpecializations.WeaponAttackCount(source, 2, true));
        Assert.Equal(3, NativeBardCookingSpecializations.WeaponAttackCount(source, 3, true));
        Assert.Equal(1, NativeBardCookingSpecializations.WeaponAttackCount(source, 1, false));
        Assert.Equal(1, NativeBardCookingSpecializations.WeaponAttackCount(source with { BardLevel = 3 }, 1, true));
    }

    [Fact]
    public void PatisserieUsesCanonicalOrdinaryPointCostsAndDoesNotResetTierHistory()
    {
        var source = Source(NativeBardCookingSpecializations.PatisserieId, NativeBardCookingSpecializations.PatisserieImprovement);
        var ordinary = NativeOrdinaryCastingResourceProjection.Project(3, NativeOrdinaryCastingProfile.SpellPoints,
            new Dictionary<string, int> { [NativeOrdinaryCastingResourceProjection.PointsId] = 2 }, 0);
        var command = new NativePatisserieRecoveryCommand("recovery", "short-rest", "long-rest", 2, 4, [2, 2]);
        var plan = NativeBardCookingSpecializations.Recover(source, ordinary, command, new Authority());
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(1, plan.InspirationCurrent);
        Assert.Equal(8, Assert.Single(plan.OrdinaryMutations!).Next);
        Assert.Equal("recovery-budget-exceeded", NativeBardCookingSpecializations.Recover(source, ordinary,
            command with { SlotTiers = [3] }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardCookingSpecializations.Recover(source, ordinary, command, new Authority(false)).Status);
        var slots = NativeOrdinaryCastingResourceProjection.Project(3, NativeOrdinaryCastingProfile.SpellSlots,
            new Dictionary<string, int> { ["resource.spell-slot.1"] = 1, ["resource.spell-slot.2"] = 0 });
        var slotPlan = NativeBardCookingSpecializations.Recover(source, slots, command, new Authority());
        Assert.Equal("resolved", slotPlan.Status);
        Assert.Equal(2, Assert.Single(slotPlan.OrdinaryMutations!).Next);
    }
}
