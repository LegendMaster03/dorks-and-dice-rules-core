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


    [Fact]
    public void AllEquipmentDescriptionPathsRenderAndUseSuppliedEffectiveValues()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        string? path = null;
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "data", "rulesets",
                "first-party-001", "native", "equipment-traits.json");
            if (File.Exists(candidate))
            {
                path = candidate;
                break;
            }
            directory = directory.Parent;
        }
        Assert.NotNull(path);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var records = document.RootElement.EnumerateArray().ToArray();
        Assert.Equal(62, records.Length);
        var templates = 0;
        var tokenCount = 0;
        foreach (var record in records)
        {
            var id = record.GetProperty("id").GetString();
            var description = record.GetProperty("description").GetString()!;
            var authored = NativeTraitPresentation.Describe(record);
            Assert.NotNull(authored);
            Assert.True(authored.IsResolved, id + ": " + string.Join(", ", authored.UnresolvedPaths));
            var tokens = System.Text.RegularExpressions.Regex.Matches(description, @"\{([^{}]+)\}");
            if (tokens.Count == 0)
            {
                Assert.Equal(description, authored.Text);
                continue;
            }

            templates++;
            tokenCount += tokens.Count;
            var populated = System.Text.Json.Nodes.JsonNode.Parse(record.GetRawText())!.AsObject();
            var expected = description;
            var values = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match token in tokens)
            {
                var fieldPath = token.Groups[1].Value;
                if (values.TryGetValue(fieldPath, out _)) continue;
                var segments = fieldPath.Split('.');
                var owner = populated;
                foreach (var segment in segments[..^1])
                    owner = Assert.IsType<System.Text.Json.Nodes.JsonObject>(owner[segment]);
                var field = segments[^1];
                Assert.Equal(JsonValueKind.Number, JsonSerializer.SerializeToElement(owner[field]).ValueKind);
                // Isolated presentation fixture: these are supplied effective
                // values, not newly supported gameplay configuration or defaults.
                var effective = 101 + values.Count;
                values.Add(fieldPath, effective);
                owner[field] = effective;
                expected = expected.Replace(token.Value,
                    effective.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    StringComparison.Ordinal);
            }

            var rendered = NativeTraitPresentation.Describe(JsonSerializer.SerializeToElement(populated));
            Assert.NotNull(rendered);
            Assert.True(rendered.IsResolved, id);
            Assert.Equal(expected, rendered.Text);
            Assert.NotEqual(authored.Text, rendered.Text);

            var first = values.Keys.First().Split('.');
            var missing = populated;
            foreach (var segment in first[..^1])
                missing = Assert.IsType<System.Text.Json.Nodes.JsonObject>(missing[segment]);
            Assert.True(missing.Remove(first[^1]));
            var unresolved = NativeTraitPresentation.Describe(JsonSerializer.SerializeToElement(populated));
            Assert.NotNull(unresolved);
            Assert.True(unresolved.ValidTemplate, id);
            Assert.False(unresolved.IsResolved);
            Assert.Null(unresolved.Text);
            Assert.Contains(string.Join(".", first), unresolved.UnresolvedPaths);
        }
        Assert.Equal(25, templates);
        Assert.Equal(27, tokenCount);
    }
}
