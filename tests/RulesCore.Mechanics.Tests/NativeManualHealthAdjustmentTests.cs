using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeManualHealthAdjustmentTests
{
    private sealed class Owner(bool authorized = true) : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => authorized;
    }

    private static NativeHealthState Warlock(int hp = 4) => new("warlock", 12, 7, hp, null, false, false, []);
    private static NativeHealthResult Damage(NativeHealthState before, int amount, bool critical = false) =>
        NativeManualHealthAdjustment.Plan(before, new("damage", before.Revision, NativeHealthOperation.ApplyDamage, amount),
            critical, new Owner());

    [Fact]
    public void WolfHitStopsAtZeroAndOnlyLaterHitsCountAsFailures()
    {
        var first = Damage(Warlock(), 7);
        Assert.Equal(0, first.State!.CurrentHitPoints);
        Assert.Equal(3, first.ExcessDamage);
        Assert.Equal(0, first.State.DeathSaveFailures);
        var second = Damage(first.State, 1);
        Assert.Equal(1, second.State!.DeathSaveFailures);
        var third = Damage(second.State, 1, critical: true);
        Assert.Equal(3, third.State!.DeathSaveFailures);
        Assert.True(third.State.Dead);
        Assert.Equal(15, third.State.Revision);
    }

    [Fact]
    public void TemporaryHitPointsAreConsumedBeforeCurrentHp()
    {
        var grant = new NativeTemporaryHitPoints("grant", 3);
        var first = Damage(Warlock() with { TemporaryHitPoints = grant }, 2);
        Assert.Equal(4, first.State!.CurrentHitPoints);
        Assert.Equal(grant with { Remaining = 1 }, first.State.TemporaryHitPoints);
        var second = Damage(first.State, 2);
        Assert.Equal(3, second.State!.CurrentHitPoints);
        Assert.Null(second.State.TemporaryHitPoints);
        var atZero = Damage(Warlock(0) with { TemporaryHitPoints = grant }, 2);
        Assert.Equal(1, atZero.State!.DeathSaveFailures);
        Assert.Equal(1, atZero.State.TemporaryHitPoints!.Remaining);
    }

    [Fact]
    public void HealingAtZeroClearsCountersAndMassiveDamageRequiresDisposition()
    {
        var before = Warlock(0) with { DeathSaveFailures = 1, DeathSaveSuccesses = 2 };
        var heal = NativeManualHealthAdjustment.Plan(before, new("heal", before.Revision, NativeHealthOperation.Heal, 2),
            false, new Owner());
        Assert.Equal(2, heal.State!.CurrentHitPoints);
        Assert.Equal(0, heal.State.DeathSaveSuccesses);
        Assert.Equal(0, heal.State.DeathSaveFailures);
        Assert.Equal("dead", NativeManualHealthAdjustment.Plan(before with { Dead = true, DeathSaveFailures = 3 },
            new("heal", before.Revision, NativeHealthOperation.Heal, 2), false, new Owner()).Status);
        Assert.Equal("adjudication-required", Damage(Warlock(), 11).Status);
        Assert.Null(Damage(Warlock(), 11).State);
        Assert.Equal("unauthorized", NativeManualHealthAdjustment.Plan(before,
            new("damage", before.Revision, NativeHealthOperation.ApplyDamage, 2), true, new Owner(false)).Status);
    }
}
