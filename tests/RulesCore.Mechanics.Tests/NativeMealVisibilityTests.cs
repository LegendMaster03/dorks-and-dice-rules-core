using System.Text.Json;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMealVisibilityTests
{
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    [Fact]
    public void HiddenQuirksRemainAuthoritativeAndCannotLeakThroughMirrors()
    {
        var effect = new NativeCraftingProperty("effect", Ref("effect-definition"), "secret");
        var ordinary = new NativeCraftingProperty("nutrition", Ref("nutrition"), "ingredient");
        var quirk = new NativeCraftingQuirkOccurrence("secret", Ref("boon"), "recipe-cooking", "root", [effect]);
        var meal = new NativeCraftingProduct("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
            [ordinary, effect], [quirk]);
        var hidden = NativeMealVisibility.Project(meal, 0, new HashSet<string> { "nutrition" }, new HashSet<string>(),
            new HashSet<NativeMealEffectDisclosure> { new("secret", "effect") });
        Assert.NotNull(hidden);
        Assert.Single(hidden!.Shared);
        Assert.Empty(hidden.Quirks);
        Assert.Same(quirk, Assert.Single(meal.Quirks));
        Assert.Equal(2, meal.Properties.Count);
        Assert.Null(NativeMealVisibility.Project(meal, 0, new HashSet<string> { "effect" },
            new HashSet<string>(), new HashSet<NativeMealEffectDisclosure>()));
        var discovered = NativeMealVisibility.Project(meal, 0, new HashSet<string> { "nutrition" },
            new HashSet<string> { "secret" }, new HashSet<NativeMealEffectDisclosure>());
        Assert.Empty(Assert.Single(discovered!.Quirks).Effects);
        var full = NativeMealVisibility.Project(meal, 0, new HashSet<string> { "nutrition" },
            new HashSet<string> { "secret" }, new HashSet<NativeMealEffectDisclosure> { new("secret", "effect") });
        Assert.Single(Assert.Single(full!.Quirks).Effects);
        Assert.Single(full.Shared);
    }

    [Theory]
    [InlineData("""{"$mealPortionIndex":"bad","value":{"a":1}}""")]
    [InlineData("""{"$mealPortionIndex":4,"value":{"a":1}}""")]
    [InlineData("""{"$mealPortionIndex":1,"value":{}}""")]
    [InlineData("""{"$mealPortionIndex":1,"value":{"$mealPortionIndex":2}}""")]
    public void MalformedScopedPropertiesFailClosed(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        var meal = new NativeCraftingProduct("meal", Ref("meal"), 4, NativeCraftingProductKind.Final,
            [new("scoped", Ref("property"), "meal", parsed.RootElement.Clone())], []);
        Assert.Null(NativeMealPortions.PropertiesFor(meal, 0));
        Assert.Null(NativeMealVisibility.Project(meal, 0, new HashSet<string>(), new HashSet<string>(), new HashSet<NativeMealEffectDisclosure>()));
    }
}
