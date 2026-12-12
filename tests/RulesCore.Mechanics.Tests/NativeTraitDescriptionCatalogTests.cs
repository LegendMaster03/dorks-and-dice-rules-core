using System.Text.Json;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeTraitDescriptionCatalogTests
{
    [Fact]
    public void AllCanonicalOriginDescriptionPathsResolveOrIdentifyUnboundParameters()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        string? native = null;
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "data", "rulesets", "first-party-001", "native");
            if (Directory.Exists(Path.Combine(path, "origination", "biological", "genes")))
            {
                native = path;
                break;
            }
            directory = directory.Parent;
        }
        Assert.NotNull(native);
        var paths = Directory.GetFiles(Path.Combine(native, "origination", "biological", "genes"), "*.json")
            .Append(Path.Combine(native, "origination", "construct-assembly", "origin-traits.json"));
        var count = 0;
        foreach (var path in paths)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var records = document.RootElement.ValueKind == JsonValueKind.Array
                ? document.RootElement.EnumerateArray().ToArray() : [document.RootElement];
            foreach (var definition in records)
            {
                count++;
                var id = definition.GetProperty("id").GetString();
                var result = NativeTraitPresentation.Describe(definition);
                Assert.NotNull(result);
                Assert.True(result.ValidTemplate, id);
                if (id == "trait.damage-type-resistance")
                    Assert.Equal(new[] { "damageResistance.damageType" }, result.UnresolvedPaths);
                else if (id == "trait.breath-weapon")
                    Assert.Equal(new[] { "area.shape", "area.lengthFeet", "damage.type" }, result.UnresolvedPaths);
                else if (id == "trait.temporary-damage-immunity")
                    Assert.Equal(new[] { "damageResistanceOverride.damageType" }, result.UnresolvedPaths);
                else
                    Assert.True(result.IsResolved, id + ": " + string.Join(", ", result.UnresolvedPaths));
                if (definition.TryGetProperty("alternateStrikeMode", out var mode) && mode.TryGetProperty("description", out _))
                {
                    var alternate = NativeTraitPresentation.DescribeAlternateStrikeMode(definition);
                    Assert.NotNull(alternate);
                    Assert.True(alternate.IsResolved, id + ": " + string.Join(", ", alternate.UnresolvedPaths));
                }
            }
        }
        Assert.Equal(105, count);
    }
}
