using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeHelplessDefenseTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Theory]
    [InlineData("melee", NativeDefenseProfile.Normal, false, 6)]
    [InlineData("melee", NativeDefenseProfile.Normal, true, 6)]
    [InlineData("melee", NativeDefenseProfile.Touch, true, 1)]
    [InlineData("melee", NativeDefenseProfile.FlatFooted, true, 6)]
    [InlineData("melee", NativeDefenseProfile.TouchFlatFooted, true, 1)]
    [InlineData("ranged", NativeDefenseProfile.Normal, false, 10)]
    [InlineData("ranged", NativeDefenseProfile.Normal, true, 14)]
    [InlineData("ranged", NativeDefenseProfile.Touch, true, 9)]
    public void HelplessReplacesDexterityAndSharesOnlyTheMeleeExposureWithProne(
        string kind, NativeDefenseProfile profile, bool prone, int expected)
    {
        var catalog = Catalog();
        var parts = new Dictionary<string, int>
        {
            ["armor"] = 3, ["natural-armor"] = 2, ["dexterity"] = 4, ["dodge"] = 1
        };
        var result = NativeCombatAttackResolver.Resolve(catalog,
            new(catalog.RulesetId, catalog.Fingerprint, kind, 0, 11, null, profile, parts,
                DefenderConditionIds: prone ? ["condition.helpless", "condition.prone"] : ["condition.helpless"]));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.ArmorClass);
        Assert.Equal(10, NativeDefenses.EvaluateBase(parts));
        Assert.Equal(4, parts["dexterity"]);
    }

    [Fact]
    public void AGenericDisplayCannotPretendToKnowTheIncomingAttackType()
    {
        var result = NativeConditionEffects.ArmorClass(Catalog(), ["condition.helpless"],
            NativeDefenseProfile.Normal, new Dictionary<string, int> { ["dexterity"] = 2 });
        Assert.Equal("unsupported", result.Result.Status);
        Assert.Contains(result.Issues, x => x.Code == "conditional-defense-unresolved");
        Assert.DoesNotContain(result.Issues, x => x.Code == "defense-effect-unsupported");
    }
}
