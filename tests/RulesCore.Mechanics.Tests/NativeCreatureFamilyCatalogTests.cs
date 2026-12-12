using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCreatureFamilyCatalogTests
{
    [Theory]
    [InlineData("goblin-minion", "size.small", 7)]
    [InlineData("goblin-warrior", "size.small", 10)]
    [InlineData("goblin-boss", "size.small", 21)]
    [InlineData("hobgoblin-warrior", "size.medium", 11)]
    [InlineData("hobgoblin-captain", "size.medium", 58)]
    [InlineData("bugbear-warrior", "size.medium", 33)]
    [InlineData("bugbear-stalker", "size.medium", 65)]
    public void ActualMembersResolveFamilyCharacteristicsWithoutChangingHealth(
        string name, string size, int hp)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "data", "rulesets", "first-party-001", "native")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(directory!.FullName, "data", "rulesets"), "first-party-001"));
        var projection = new NativeCreatureProjector(catalog).ProjectEffective(new(
            catalog.RulesetId, catalog.Fingerprint, "monster." + name, "family-test", []));
        Assert.Equal(size, projection.SizeId);
        Assert.Equal(30, projection.Values["movement.walk"].Value);
        Assert.Equal(60, projection.Senses!["sense.darkvision"]);
        Assert.Equal(hp, projection.Values["hit-points.maximum"].Value);
        Assert.Equal("creature-type.fey", projection.CreatureTypeId);
    }
}
