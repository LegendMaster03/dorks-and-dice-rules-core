using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeArmorDefenseTests
{
    [Theory]
    [InlineData(NativeDefenseProfile.Normal, 4)]
    [InlineData(NativeDefenseProfile.Touch, -2)]
    [InlineData(NativeDefenseProfile.FlatFooted, 6)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, -2)]
    public void ArmorContributionIsIndependentOfIntrinsicAndDexterityDefense(
        NativeDefenseProfile profile, int expectedDelta)
    {
        Assert.True(NativeDefenses.IsRecognizedContribution("armor-avoidance"));
        foreach (var dexterity in new[] { -3, 0, 3 })
        {
            var baseline = new Dictionary<string, int>
            {
                ["natural-armor"] = 2, ["size"] = -1,
                ["intrinsic-deflection"] = 1, ["deflection"] = 1,
                ["shield"] = 2, ["dexterity"] = dexterity, ["dodge"] = 2
            };
            var armored = new Dictionary<string, int>(baseline)
            {
                ["armor"] = 6, ["armor-avoidance"] = -2
            };
            Assert.Equal(NativeDefenses.EvaluateBase(baseline), NativeDefenses.EvaluateBase(armored));
            Assert.Equal(expectedDelta,
                NativeDefenses.Evaluate(profile, armored) - NativeDefenses.Evaluate(profile, baseline));
        }
    }
}
