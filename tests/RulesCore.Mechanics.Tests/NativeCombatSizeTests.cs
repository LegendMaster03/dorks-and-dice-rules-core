using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatSizeTests
{
    [Theory]
    [InlineData(-10000)]
    [InlineData(-5)]
    [InlineData(-4)]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(10000)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void SignedSizeRoundTripsAndDimensionsStayPositive(int size)
    {
        Assert.Equal(size, NativeCombatSize.Index(NativeCombatSize.Id(size)));
        Assert.True(NativeCombatSize.ReferenceDimensionFeet(size) > 0);
        Assert.True(NativeSpatialResolution.Footprint(size)!.WidthFeet > 0);
    }

    [Fact]
    public void LegacyNamesAndNumericAliasesShareOneScale()
    {
        Assert.Equal(-4, NativeCombatSize.Index("size.fine"));
        Assert.Equal(0, NativeCombatSize.Index("size.medium"));
        Assert.Equal(4, NativeCombatSize.Index("size.colossal"));
        Assert.Equal(4, NativeCombatSize.Index("size.index.4"));
        Assert.Null(NativeCombatSize.Index("size.index.+4"));
        Assert.Null(NativeCombatSize.Index("size.index.04"));
        Assert.Null(NativeCombatSize.Index("size.planetary"));
        Assert.Equal(1, NativeCombatSize.Difference("size.index.5", "size.colossal"));
        Assert.Equal(-10004, NativeCombatSize.Difference("size.fine", "size.index.10000"));
        Assert.Null(NativeCombatSize.Difference(int.MaxValue, int.MinValue));
    }

    [Fact]
    public void ReferenceScaleIsQuadraticAndReciprocalWithoutChangingNamedSpaces()
    {
        Assert.Equal(5m, NativeCombatSize.ReferenceDimensionFeet(0));
        Assert.Equal(30m, NativeCombatSize.ReferenceDimensionFeet(4));
        Assert.Equal(37.8125m, NativeCombatSize.ReferenceDimensionFeet(5));
        Assert.InRange(NativeCombatSize.ScaleFactor(8) * NativeCombatSize.ScaleFactor(-8), 0.999999999999999999m, 1.000000000000000001m);
        Assert.Equal(0.5m, NativeSpatialResolution.Footprint(-4)!.WidthFeet);
        Assert.Equal(30m, NativeSpatialResolution.Footprint(4)!.WidthFeet);
        Assert.Equal(37.8125m, NativeSpatialResolution.Footprint(5)!.WidthFeet);
        Assert.True(NativeSpatialResolution.Footprint(-5)!.WidthFeet < 0.5m);
        Assert.True(NativeSpatialResolution.Footprint(12000)!.WidthFeet > 40_000_000m);
        Assert.True(NativeSpatialResolution.WithinReach(40_000_000m, 50_000_000m).Eligible);
    }

    [Fact]
    public void ExtendedSizeParticipatesInExistingSpatialAndHandlingRules()
    {
        Assert.True(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Grapple,
            "size.colossal", "size.index.5").Eligible);
        Assert.False(NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Grapple,
            "size.colossal", "size.index.6").Eligible);
        Assert.Equal("resolved", NativeSpatialResolution.Load(10, 8, 1000, NativeSpatialLoadActivity.Carry).Status);
        Assert.Equal(8, NativeEquipmentHandling.Capacity(8, 10));
        Assert.Equal(-8, NativeEquipmentHandling.Capacity(-8, 10));
    }
}
