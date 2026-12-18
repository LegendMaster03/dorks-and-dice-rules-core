using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCompressionContainmentWebTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(directory.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    [Fact]
    public void InkScalesThroughProgressionAndCompressionUsesCurrentSize()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var small = projector.ProjectAtLevel("monster.octopus", 1);
        var enlarged = projector.ProjectAtLevel("monster.octopus", 1, sizeOverride: "size.large");
        var giant = Assert.Single(projector.ListLevelPresets("monster.octopus"), x => x.Id == "giant-octopus");
        var shrunkGiant = projector.ProjectAtLevel("monster.octopus", giant.TotalLevel, sizeOverride: "size.small");
        Assert.Equal("size.small", small.SizeId);
        Assert.Equal("size.large", enlarged.SizeId);
        Assert.Equal("size.small", shrunkGiant.SizeId);
        Assert.Contains("5-foot cube", Trait(small, "Ink Cloud"));
        Assert.Contains("5-foot cube", Trait(enlarged, "Ink Cloud"));
        Assert.Contains("10-foot cube", Trait(shrunkGiant, "Ink Cloud"));
        Assert.Contains("Once per Long Rest", Trait(shrunkGiant, "Ink Cloud"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("All eight arms", Trait(shrunkGiant, "Tentacle Hold"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(enlarged.ReferenceTraits!, x => x.Name == "Tentacle Hold");
        Assert.True(Catalog.Value.TryGetById("trait.creature.compression", out var compression));
        var openings = compression!.Definition.GetProperty("minimumOpeningInchesBySize");
        Assert.Equal(new decimal[] { 0.5m, 1m, 1.5m, 2m, 3m, 4m },
            openings.EnumerateObject().Select(x => x.Value.GetDecimal()));
        Assert.False(Catalog.Value.TryGetById("monster.giant-octopus", out _));
    }

    [Fact]
    public void ToadUsesAnExactJawAndTighterSizeLimitWithoutChangingFrog()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var toad = projector.ProjectAtLevel("monster.giant-toad", 5, sizeOverride: "size.medium");
        var jaw = new NativeGrappleHold("toad-bite", "toad", "prey", "jaw");
        bool Eligible(string size, bool occupied = false) =>
            NativeSwallowEligibility.CanSwallow(jaw, "toad", "prey", toad.SizeId, size, occupied, -1);
        Assert.True(Eligible("size.small"));
        Assert.False(Eligible("size.medium"));
        Assert.False(Eligible("size.small", true));
        Assert.False(NativeSwallowEligibility.CanSwallow(jaw with { LimbId = "claw" }, "toad", "prey",
            toad.SizeId, "size.small", false, -1));
        Assert.True(NativeSwallowEligibility.CanSwallow(jaw, "toad", "prey", toad.SizeId, "size.medium", false));
        var text = Trait(toad, "Swallow");
        Assert.Contains("Escape Artist", text);
        Assert.Contains("end of each", text);
        Assert.Contains("Total Cover", text);
        Assert.Contains("acid stops immediately", text);
        Assert.False(Catalog.Value.TryGetById("condition.swallowed", out _));
    }

    [Fact]
    public void WebIsADestructibleObjectOnlyOnTheGiantSpider()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var giant = projector.ProjectAtLevel("monster.giant-spider", 4);
        Assert.Contains("ordinary rules for objects", Trait(giant, "Web"));
        Assert.Contains("ends only the Restrained effect applied by that web", Trait(giant, "Web"));
        Assert.DoesNotContain(projector.ProjectAtLevel("monster.spider", 1, sizeOverride: "size.large")
            .ReferenceTraits!, t => t.Name == "Web");
        Assert.True(Catalog.Value.TryGetById("trait.creature.giant-spider-web", out var web));
        var obj = web!.Definition.GetProperty("webObject");
        Assert.Equal(10, obj.GetProperty("armorClass").GetInt32());
        Assert.Equal(5, obj.GetProperty("hitPoints").GetInt32());
    }

    private static string Trait(NativeEffectiveCreatureProjection p, string name) =>
        Assert.Single(p.ReferenceTraits!, x => x.Name == name).Description;
}
