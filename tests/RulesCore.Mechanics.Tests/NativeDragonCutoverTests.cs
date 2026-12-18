using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeDragonCutoverTests
{
    private static readonly DirectoryInfo Root = FindRoot();
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
        NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(Root.FullName, "data", "rulesets"), "first-party-001")));

    private static DirectoryInfo FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx"))) return dir;
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    }

    public static IEnumerable<object[]> Candidates()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root.FullName, "tests", "fixtures",
            "dragon-in-band-cutover.json")));
        foreach (var row in doc.RootElement.EnumerateArray())
            yield return new object[] { row.GetProperty("sourceId").GetString()!, row.GetProperty("replacementId").GetString()!,
                row.GetProperty("presetId").GetString()!, row.GetProperty("disposition").GetString()!,
                row.TryGetProperty("nativeManeuver", out var maneuver) ? maneuver.GetString()! : "" };
    }

    [Theory]
    [MemberData(nameof(Candidates))]
    public void EachImportedBlockHasAValidatedNativeComparisonAndAnExplicitDisposition(
        string sourceId, string replacementId, string presetId, string disposition, string nativeManeuver)
    {
        var catalog = Catalog.Value;
        using var historical = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root.FullName, "data", "rulesets",
            "first-party-001", "working", "bestiary", sourceId["monster.".Length..] + ".json")));
        var source = historical.RootElement.GetProperty("definition");
        Assert.Equal("replaced", disposition);
        Assert.False(catalog.TryGetById(sourceId, out _));
        var projector = new NativeCreatureProjector(catalog);
        var selected = Assert.Single(projector.ListLevelPresets(replacementId), p => p.Id == presetId);
        var preview = projector.ProjectAtLevel(replacementId, selected.TotalLevel);
        Assert.True(preview.Status == "partial", string.Join("; ", preview.Issues.Select(i => i.Detail)));
        Assert.Null(preview.SourceCombat);
        Assert.Null(preview.ChallengeRating);
        Assert.Contains(preview.NaturalAttackProfiles!, p => p.ProfileId == "claw");
        Assert.True(preview.Values["movement.fly"].Value > 0);
        var breath = Assert.Single(preview.LevelAbilities!, a => a.Id == "primary-breath");
        var actions = source.GetProperty("action").EnumerateArray()
            .Select(a => a.GetProperty("name").GetString()!).ToArray();
        Assert.Contains(actions, a => a.StartsWith(breath.DamageTypeId + " Breath", StringComparison.OrdinalIgnoreCase));

        // All source movement modes and passive terrain capabilities remain, not their source numbers.
        foreach (var mode in source.GetProperty("speed").EnumerateObject())
            Assert.True(preview.Values.TryGetValue("movement." + mode.Name, out var speed) && speed.Value > 0,
                "Missing movement mode: " + mode.Name);
        if (source.TryGetProperty("trait", out var traits))
            foreach (var trait in traits.EnumerateArray()
                .Where(t => t.GetProperty("name").GetString() is "Amphibious" or "Ice Walk"))
                Assert.Contains(preview.ReferenceTraits!, t => t.Name == trait.GetProperty("name").GetString());
        var signature = actions.SingleOrDefault(a => a.EndsWith(" Breath", StringComparison.Ordinal));
        if (signature is not null)
        {
            var secondary = Assert.Single(preview.LevelAbilities!, a => a.Id == "secondary-breath");
            Assert.Equal(presetId == "adult" ? (int?)null : 1, secondary.MaximumTargets);
            Assert.Equal(breath.UsageGroupId, secondary.UsageGroupId);
            Assert.Equal(signature, secondary.Control?.Name ??
                (secondary.PushFeet > 0 ? "Repulsion Breath" : null));
        }
        if (presetId != "adult") return;

        Assert.NotEmpty(source.GetProperty("legendary").EnumerateArray());
        Assert.Contains(preview.ReferenceTraits!, t => t.Name == "Dread Display" &&
            t.Description.StartsWith("Action, once per encounter.") && t.Description.Contains("Frightened"));
        Assert.Contains(preview.ReferenceTraits!, t => t.Name == "Rending Assault" &&
            t.Description.StartsWith("Action.") && t.Description.Contains("not an Attack Action"));
        string species = replacementId["monster.dragon-".Length..];
        var maneuver = Assert.Single(preview.ReferenceTraits!,
            t => t.Id == "trait.creature.dragon-" + species + "-maneuver");
        Assert.Equal(nativeManeuver, maneuver.Name);
        Assert.StartsWith("Bonus Action, once per encounter.", maneuver.Description);
        Assert.True(catalog.TryGetById("monster.ancient-" + species + "-dragon", out _));
    }
}
