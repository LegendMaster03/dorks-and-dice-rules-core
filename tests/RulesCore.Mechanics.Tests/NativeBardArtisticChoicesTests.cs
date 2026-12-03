using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardArtisticChoicesTests
{
    private const string Cooking = "artistic-expression.bard.cooking";
    private const string Painting = "artistic-expression.bard.painting";
    private const string Singing = "artistic-expression.bard.singing";
    private const string Fusion = "artistic-technique.bard.fusion-cuisine";
    private const string Chef = "artistic-technique.bard.chef-de-cuisine";

    private static NativeCatalogSnapshot Catalog()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "bard-artistic-expressions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Native Bard rules unavailable.");
    }

    [Fact]
    public void CookingUsesTrainingAtTheOccurrenceAndDoesNotRepeatTechniques()
    {
        var catalog = Catalog();
        var first = NativeBardArtisticChoices.Evaluate(catalog, 10, Cooking, [], 1, null);
        Assert.Equal("choices-available", first.Status);
        Assert.Equal(3, first.Options.Count);
        Assert.Equal("training-required", Assert.Single(first.Options, o => o.Id == Chef).Status);
        var later = NativeBardArtisticChoices.Evaluate(catalog, 14, Cooking, [new(10, Fusion)], 2, null);
        Assert.DoesNotContain(later.Options, o => o.Id == Fusion);
        Assert.Equal("eligible", Assert.Single(later.Options, o => o.Id == Chef).Status);
    }

    [Fact]
    public void RejectsCrossExpressionAndDuplicateOrMissingHistory()
    {
        var catalog = Catalog();
        Assert.Equal("invalid", NativeBardArtisticChoices.Evaluate(catalog, 14, Painting, [new(10, Fusion)], 2, null).Status);
        Assert.Equal("invalid", NativeBardArtisticChoices.Evaluate(catalog, 18, Cooking, [new(10, Fusion), new(14, Fusion)], 2, null).Status);
        Assert.Equal("unresolved", NativeBardArtisticChoices.Evaluate(catalog, 14, Cooking, [], 2, null).Status);
        foreach (var level in new[] { 3, 6 })
            Assert.Equal("not-a-selection-milestone", NativeBardArtisticChoices.Evaluate(catalog, level, Cooking, [], 2, null).Status);
    }

    [Fact]
    public void SingingUsesSkillProficiencyNotCompetencyLevels()
    {
        var catalog = Catalog();
        var known = NativeBardArtisticChoices.Evaluate(catalog, 10, Singing, [], null, true);
        Assert.Equal(3, known.Options.Count);
        Assert.All(known.Options, o => Assert.Equal("eligible", o.Status));
        var missing = NativeBardArtisticChoices.Evaluate(catalog, 10, Singing, [], null, null);
        Assert.Equal("unresolved", missing.Status);
        Assert.All(missing.Options, o => Assert.Equal("unresolved", o.Status));
        var untrained = NativeBardArtisticChoices.Evaluate(catalog, 10, Singing, [], 6, false);
        Assert.Equal("no-eligible-choice", untrained.Status);
    }

    [Fact]
    public void PaintingProvidesTwoIndependentTechniqueChoices()
    {
        var result = NativeBardArtisticChoices.Evaluate(Catalog(), 10, Painting, [], 1, null);
        Assert.Equal(2, result.Options.Count);
        Assert.All(result.Options, o => Assert.StartsWith("artistic-technique.", o.Id));
        Assert.All(result.Options, o => Assert.Equal("eligible", o.Status));
    }
}
