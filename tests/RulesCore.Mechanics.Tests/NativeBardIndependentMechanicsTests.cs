using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardIndependentMechanicsTests
{
    [Theory]
    [InlineData(1, 6, 0, 0, false)]
    [InlineData(2, 6, 6, 0, false)]
    [InlineData(3, 6, 6, 1, false)]
    [InlineData(5, 8, 6, 1, true)]
    [InlineData(6, 8, 6, 2, true)]
    [InlineData(9, 8, 8, 2, true)]
    [InlineData(10, 10, 8, 3, true)]
    [InlineData(13, 10, 10, 3, true)]
    [InlineData(14, 10, 10, 4, true)]
    [InlineData(15, 12, 10, 4, true)]
    [InlineData(17, 12, 12, 4, true)]
    [InlineData(18, 12, 12, 5, true)]
    [InlineData(20, 12, 12, 5, true)]
    public void SharedAdvancementMatchesApprovedMilestones(int level, int inspiration,
        int rest, int techniques, bool shortRest)
    {
        Assert.Equal(inspiration, NativeBardIndependentMechanics.InspirationDieFaces(level));
        Assert.Equal(rest, NativeBardIndependentMechanics.RestorativeExpressionDieFaces(level));
        Assert.Equal(techniques, NativeBardIndependentMechanics.TechniqueSelections(level));
        Assert.Equal(shortRest, NativeBardIndependentMechanics.InspirationRecoversOnShortRest(level));
        Assert.Equal(level, NativeBardIndependentMechanics.SingingInitiationMaximum(level));
    }

    [Theory]
    [InlineData(-3, 1)]
    [InlineData(0, 1)]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    public void CharismaBasedMaximaHaveIndependentMinimums(int modifier, int expected)
    {
        Assert.Equal(expected, NativeBardIndependentMechanics.InspirationMaximum(modifier));
        Assert.Equal(expected, NativeBardIndependentMechanics.RefreshmentBatchMaximum(modifier));
    }

    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 0)]
    [InlineData(3, 0, 0)]
    [InlineData(4, 0, 1)]
    [InlineData(4, 1, 1)]
    [InlineData(4, 2, 0)]
    [InlineData(4, 5, 0)]
    [InlineData(8, 2, 1)]
    [InlineData(12, 3, 1)]
    [InlineData(16, 4, 1)]
    [InlineData(20, 5, 1)]
    [InlineData(20, 6, 0)]
    public void ArtisticTrainingIsAnIncrementNotAMinimumFloor(int level, int current, int increment)
    {
        Assert.Equal(increment, NativeBardIndependentMechanics.ArtisticCompetencyIncrement(level, current));
    }

    [Fact]
    public void PaintingRoundsUpAndUsesTheGreaterDimensionalBound()
    {
        var tiny = NativeBardIndependentMechanics.EvaluatePaintingCapacity(1, 2.5m, 2.5m, 2.5m, 0);
        Assert.Equal("capacity-eligible", tiny.Status);
        Assert.Equal(7, tiny.RequiredSquareFeet);
        var cube = NativeBardIndependentMechanics.EvaluatePaintingCapacity(20, 11m, 11m, 11m, 0);
        Assert.Equal(134, cube.RequiredSquareFeet);
        var minute = NativeBardIndependentMechanics.EvaluatePaintingCapacity(1, 0.01m, 0.01m, 0.01m, 0);
        Assert.Equal(1, minute.RequiredSquareFeet);
    }

    [Fact]
    public void PaintingUsesSimultaneousReservationsAndIndependentDimensionLimit()
    {
        var door = NativeBardIndependentMechanics.EvaluatePaintingCapacity(5, 7m, 3m, .25m, 29);
        Assert.Equal("capacity-eligible", door.Status);
        Assert.Equal(21, door.AvailableSquareFeet);
        Assert.Equal(21, door.RequiredSquareFeet);
        var insufficient = NativeBardIndependentMechanics.EvaluatePaintingCapacity(5, 7m, 3m, .25m, 30);
        Assert.Equal("insufficient-capacity", insufficient.Status);
        var beam = NativeBardIndependentMechanics.EvaluatePaintingCapacity(5, 20m, 1m, 1m, 0);
        Assert.Equal("dimension-limit", beam.Status);
        Assert.Null(beam.RequiredSquareFeet);
        var over = NativeBardIndependentMechanics.EvaluatePaintingCapacity(5, 1m, 1m, 1m, 51);
        Assert.Equal("insufficient-capacity", over.Status);
        Assert.Equal(0, over.AvailableSquareFeet);
        Assert.Equal(75, NativeBardIndependentMechanics.PaintingCapacity(5, true));
    }

    [Fact]
    public void InvalidInputsDoNotBecomeEligible()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeBardIndependentMechanics.PaintingCapacity(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeBardIndependentMechanics.ArtisticCompetencyIncrement(4, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeBardIndependentMechanics.EvaluatePaintingCapacity(1, 1, 0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeBardIndependentMechanics.EvaluatePaintingCapacity(1, 1, 1, 1, -1));
    }
}
