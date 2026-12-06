using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeProficiencyPlaytestTests
{
    [Theory]
    [InlineData(0, 0, 2, -2, 0, 0)]
    [InlineData(3, 0, 2, -2, 3, 3)]
    [InlineData(4, 1, 2, -1, 0, 4)]
    [InlineData(8, 2, 2, 0, 0, 8)]
    [InlineData(11, 2, 2, 0, 3, 11)]
    [InlineData(12, 3, 3, 0, 0, 0)]
    [InlineData(23, 5, 3, 2, 3, 11)]
    [InlineData(24, 6, 4, 2, 0, 0)]
    [InlineData(36, 9, 5, 4, 0, 0)]
    [InlineData(48, 12, 6, 6, 0, 0)]
    [InlineData(60, 15, 7, 8, 0, 0)]
    public void ConversionAndPaperRemaindersMatch(
        int points, int bab, int proficiency, int untrained, int babRemainder, int proficiencyRemainder)
    {
        var result = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId,
            [new("class", points)]);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(points, result.TotalPoints);
        Assert.Equal(bab, result.BaseAttackBonus);
        Assert.Equal(proficiency, result.ProficiencyModifier);
        Assert.Equal(bab, result.ProficientAttackContribution);
        Assert.Equal(untrained, result.NonproficientAttackContribution);
        Assert.Equal(babRemainder, result.PointsTowardNextBab);
        Assert.Equal(proficiencyRemainder, result.PointsTowardNextProficiency);
    }

    [Fact]
    public void MulticlassAndBuildContributionsCombineBeforeRoundingRegardlessOfOrder()
    {
        NativeProficiencyContribution[] input = [new("a", 7), new("b", 5), new("choice", 1), new("zero", 0)];
        var a = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId, input);
        var b = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId, input.Reverse().ToArray());
        Assert.Equal(a, b);
        Assert.Equal(13, a.TotalPoints);
        Assert.Equal(3, a.BaseAttackBonus);
        Assert.Equal(3, a.ProficiencyModifier);
        Assert.Equal(1, a.PointsTowardNextBab);
    }

    [Fact]
    public void AdvancementNeverDecreasesUntrainedAccuracyAndAllowsPlateaus()
    {
        var previous = -2;
        for (var p = 0; p <= 1000; p++)
        {
            var result = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId, [new("a", p)]);
            Assert.Equal("resolved", result.Status);
            Assert.True(result.NonproficientAttackContribution!.Value >= previous);
            Assert.Equal(result.ProficiencyModifier,
                result.ProficientAttackContribution - result.NonproficientAttackContribution);
            previous = result.NonproficientAttackContribution.Value;
        }
    }

    [Fact]
    public void EmptyAndZeroContributionsAreValid()
    {
        var empty = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId, []);
        var zero = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId, [new("a", 0)]);
        Assert.Equal(empty, zero);
        Assert.Equal(0, empty.TotalPoints);
    }

    [Fact]
    public void InvalidInputsFailClosed()
    {
        NativeProficiencyContribution[]?[] inputs =
        [
            null, [new("a", -1)], [new("a", 2), new("a", 3)],
            [new("", 1)], [new(" a", 1)], [null!],
            [new("a", int.MaxValue), new("b", 1)]
        ];
        foreach (var input in inputs)
        {
            var result = NativeProficiencyPlaytest.Resolve(NativeProficiencyPlaytest.PolicyId, input);
            Assert.Equal("invalid-input", result.Status);
            Assert.Null(result.BaseAttackBonus);
        }
        Assert.Equal("invalid-input", NativeProficiencyPlaytest.Resolve("unknown", []).Status);
    }
}
