using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeSpatialResolutionTests
{
    [Theory]
    [InlineData("size.fine", 0.5)]
    [InlineData("size.tiny", 2.5)]
    [InlineData("size.small", 5)]
    [InlineData("size.medium", 5)]
    [InlineData("size.colossal", 30)]
    public void FootprintDefaultsDoNotOverrideAuthoredGeometry(string size, double feet)
    {
        Assert.Equal((decimal)feet, NativeSpatialResolution.Footprint(size)!.WidthFeet);
        Assert.Equal(new NativeSpatialFootprint(7, 12), NativeSpatialResolution.Footprint(size, new(7, 12)));
        Assert.Null(NativeSpatialResolution.Footprint(size, new(0, 5)));
        Assert.True(NativeSpatialResolution.WithinReach(7, 10).Eligible);
        Assert.False(NativeSpatialResolution.WithinReach(7, 5).Eligible);
    }

    [Fact]
    public void SizeLimitsAreProcedureSpecificAndRepositionRespectsScopedExceptions()
    {
        Assert.True(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Grapple, "size.medium", "size.large").Eligible);
        Assert.False(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Grapple, "size.medium", "size.huge").Eligible);
        Assert.True(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Pin, "size.medium", "size.huge", true).Eligible);
        Assert.True(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Overrun, "size.fine", "size.colossal").Eligible);
        Assert.True(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Reposition, "size.medium", "size.large").Eligible);
        Assert.False(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Reposition, "size.medium", "size.huge").Eligible);
        Assert.True(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Reposition, "size.medium", "size.huge", true).Eligible);
    }

    [Fact]
    public void SqueezeRequiresClearanceAndComposesDifficultTerrain()
    {
        var result = NativeSpatialResolution.Squeeze("size.medium", "size.small", true, 5);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(10m, result.MovementCost);
        Assert.True(result.AttackDisadvantage);
        Assert.True(result.ReflexDisadvantage);
        Assert.True(result.SuppressPositiveDexterityAndDodge);
        Assert.Equal("ineligible", NativeSpatialResolution.Squeeze("size.medium", "size.small", false, 5).Status);
        Assert.Equal("ineligible", NativeSpatialResolution.Squeeze("size.medium", "size.tiny", true, 5).Status);
        Assert.Equal("resolved", NativeSpatialResolution.Squeeze("size.medium", "size.tiny", true, 5, true).Status);
        var difficult = NativeSpatialResolution.Squeeze("size.medium", "size.small", true, 5, otherTerrainCostApplies: true);
        Assert.Equal("resolved", difficult.Status);
        Assert.Equal(20m, difficult.MovementCost);
    }

    [Theory]
    [InlineData(NativeSpatialOccupant.Willing, "size.medium", true)]
    [InlineData(NativeSpatialOccupant.Incapacitated, "size.medium", true)]
    [InlineData(NativeSpatialOccupant.Unwilling, "size.large", false)]
    [InlineData(NativeSpatialOccupant.Unwilling, "size.huge", true)]
    [InlineData(NativeSpatialOccupant.Unwilling, "size.tiny", true)]
    public void OccupiedPassageAndEndPositionAreDistinct(NativeSpatialOccupant occupant, string size, bool eligible)
    {
        var result = NativeSpatialResolution.Passage("size.medium", size, occupant, true);
        Assert.Equal(eligible, result.Eligible);
        Assert.Equal(eligible, result.DifficultTerrain);
        Assert.False(NativeSpatialResolution.Passage("size.medium", size, occupant, false, true).Eligible);
        Assert.Equal(size is "size.huge" or "size.tiny", NativeSpatialResolution.EndInOccupiedSpace("size.medium", size, true).Eligible);
        Assert.True(NativeSpatialResolution.EndInOccupiedSpace("size.medium", size, true, true).Eligible);
    }

    [Fact]
    public void DisplacementStopsAtVerifiedObstructionWithoutAddingConsequences()
    {
        var result = NativeSpatialResolution.ForcedDisplacement(15, 8, true);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(8m, result.Distance);
        Assert.True(result.StoppedByObstruction);
        Assert.Equal("invalid-input", NativeSpatialResolution.ForcedDisplacement(15, 8, false).Status);
        Assert.Equal("invalid-input", NativeSpatialResolution.ForcedDisplacement(5, 10, false).Status);
    }

    [Fact]
    public void CapacityUsesExactScopedSizeAndDistinguishesCarryPushAndLift()
    {
        var fine = NativeSpatialResolution.Load(10, "size.fine", 0, NativeSpatialLoadActivity.Carry);
        Assert.Equal(18.75m, fine.CarryCapacity);
        var push = NativeSpatialResolution.Load(10, "size.medium", 200, NativeSpatialLoadActivity.PushOrDrag);
        Assert.Equal(150m, push.CarryCapacity);
        Assert.Equal(300m, push.PushDragLiftMaximum);
        Assert.Equal(5m, push.SpeedCeiling);
        Assert.Null(NativeSpatialResolution.Load(10, "size.medium", 200, NativeSpatialLoadActivity.Lift).SpeedCeiling);
        Assert.Equal("assistance-required", NativeSpatialResolution.Load(10, "size.medium", 200, NativeSpatialLoadActivity.Carry).Status);
        Assert.Equal("assistance-required", NativeSpatialResolution.Load(10, "size.medium", 301, NativeSpatialLoadActivity.PushOrDrag).Status);
        Assert.Null(NativeSpatialResolution.Load(10, "size.large", 200, NativeSpatialLoadActivity.PushOrDrag).SpeedCeiling);
    }
}
