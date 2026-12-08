using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEncumbranceTests
{
    [Theory]
    [InlineData(0, "unencumbered", 0, false)]
    [InlineData(50, "unencumbered", 0, false)]
    [InlineData(51, "encumbered", 10, false)]
    [InlineData(100, "encumbered", 10, false)]
    [InlineData(101, "heavily-encumbered", 20, true)]
    [InlineData(150, "heavily-encumbered", 20, true)]
    [InlineData(151, "assistance-required", 0, false)]
    public void UsesStrictThresholds(int weight, string status, int speedReduction, bool disadvantage)
    {
        var capacity = NativeSpatialResolution.Load(10, 0, 0, NativeSpatialLoadActivity.Carry);
        var result = NativeEncumbrance.Evaluate(weight, capacity.CarryCapacity, true);
        Assert.Equal(status, result.Status);
        Assert.Equal(speedReduction, result.SpeedReductionFeet);
        Assert.Equal(disadvantage, result.HasDisadvantage("ability.strength"));
        Assert.Equal(disadvantage, result.HasDisadvantage("ability.dexterity"));
        Assert.Equal(disadvantage, result.HasDisadvantage("ability.constitution"));
        Assert.False(result.HasDisadvantage("ability.intelligence"));
        Assert.False(result.HasDisadvantage("ability.wisdom"));
        Assert.False(result.HasDisadvantage("ability.charisma"));
    }

    [Fact]
    public void CharacterProjectionInputsReuseTheSpatialCapacityAndExposeApplicableAbilities()
    {
        var enabled = NativeEncumbrance.Project(new(true, 1), 201, 10);
        Assert.Equal(300m, enabled.CarryCapacityPounds);
        Assert.Equal("heavily-encumbered", enabled.Status);
        Assert.Equal(new[] { "ability.strength", "ability.dexterity", "ability.constitution" },
            enabled.DisadvantagedAbilityIds);
        var disabled = NativeEncumbrance.Project(new(false, 1), 201, 10);
        Assert.Equal(300m, disabled.CarryCapacityPounds);
        Assert.Equal("disabled", disabled.Status);
        Assert.Empty(disabled.DisadvantagedAbilityIds);
        Assert.Equal("unresolved", NativeEncumbrance.Project(new(true), 1, 10).Status);
        Assert.Equal("unresolved", NativeEncumbrance.Project(new(true, 0), 1, null).Status);
    }

    [Fact]
    public void DisabledMissingAndScaledCapacityAreIndependent()
    {
        Assert.Equal("disabled", NativeEncumbrance.Evaluate(null, null).Status);
        Assert.Equal("disabled", NativeEncumbrance.Evaluate(1000, 150).Status);
        Assert.Equal("unresolved", NativeEncumbrance.Evaluate(null, 150, true).Status);
        Assert.Equal("unresolved", NativeEncumbrance.Evaluate(0, null, true).Status);
        Assert.Equal("invalid-input", NativeEncumbrance.Evaluate(-1, 150, true).Status);
        Assert.Equal("invalid-input", NativeEncumbrance.Evaluate(0, -1, true).Status);
        var fine = NativeSpatialResolution.Load(10, -4, 0, NativeSpatialLoadActivity.Carry);
        Assert.Equal("unencumbered", NativeEncumbrance.Evaluate(6.25m, fine.CarryCapacity, true).Status);
        Assert.Equal("encumbered", NativeEncumbrance.Evaluate(12.5m, fine.CarryCapacity, true).Status);
        Assert.Equal("heavily-encumbered", NativeEncumbrance.Evaluate(12.51m, fine.CarryCapacity, true).Status);
        var large = NativeSpatialResolution.Load(10, 1, 0, NativeSpatialLoadActivity.Carry);
        Assert.Equal("unencumbered", NativeEncumbrance.Evaluate(100, large.CarryCapacity, true).Status);
        Assert.Equal("assistance-required", NativeEncumbrance.Evaluate(1, 0, true).Status);
        Assert.Equal("unencumbered", NativeEncumbrance.Evaluate(0, 0, true).Status);
    }
}
