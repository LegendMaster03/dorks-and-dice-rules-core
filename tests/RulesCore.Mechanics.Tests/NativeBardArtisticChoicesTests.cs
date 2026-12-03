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
    public void CookingUsesTrainingAtTheOccurrenceAndDoesNotGrantLaterTechniques()
    {
        var catalog = Catalog();
        var first = NativeBardArtisticChoices.Evaluate(catalog, 3, Cooking, [], 1, null);
        Assert.Equal("choices-available", first.Status);
        Assert.Equal(2, first.Options.Count);
        Assert.All(first.Options, o => Assert.Equal("eligible", o.Status));
        Assert.DoesNotContain(first.Options, o => o.Id == Chef);
        var later = NativeBardArtisticChoices.Evaluate(catalog, 6, Cooking, [new(3, Fusion)], 1, null);
        Assert.DoesNotContain(later.Options, o => o.Id == Fusion);
        Assert.Equal("training-required", Assert.Single(later.Options, o => o.Id == Chef).Status);
        var trained = NativeBardArtisticChoices.Evaluate(catalog, 6, Cooking, [new(3, Fusion)], 2, null);
        Assert.Equal("eligible", Assert.Single(trained.Options, o => o.Id == Chef).Status);
    }

    [Fact]
    public void RejectsCrossExpressionAndDuplicateOrMissingHistory()
    {
        var catalog = Catalog();
        Assert.Equal("invalid", NativeBardArtisticChoices.Evaluate(catalog, 6, Painting, [new(3, Fusion)], 2, null).Status);
        Assert.Equal("invalid", NativeBardArtisticChoices.Evaluate(catalog, 10, Cooking, [new(3, Fusion), new(6, Fusion)], 2, null).Status);
        Assert.Equal("unresolved", NativeBardArtisticChoices.Evaluate(catalog, 6, Cooking, [], 2, null).Status);
        Assert.Equal("not-a-selection-milestone", NativeBardArtisticChoices.Evaluate(catalog, 4, Cooking, [], 2, null).Status);
    }

    [Fact]
    public void SingingUsesSkillProficiencyNotCompetencyLevels()
    {
        var catalog = Catalog();
        var known = NativeBardArtisticChoices.Evaluate(catalog, 3, Singing, [], null, true);
        Assert.Equal(2, known.Options.Count);
        Assert.All(known.Options, o => Assert.Equal("eligible", o.Status));
        var missing = NativeBardArtisticChoices.Evaluate(catalog, 3, Singing, [], null, null);
        Assert.Equal("unresolved", missing.Status);
        Assert.All(missing.Options, o => Assert.Equal("unresolved", o.Status));
        var untrained = NativeBardArtisticChoices.Evaluate(catalog, 3, Singing, [], 6, false);
        Assert.Equal("no-eligible-choice", untrained.Status);
    }

    [Fact]
    public void PaintingProvidesTwoIndependentTechniqueChoices()
    {
        var result = NativeBardArtisticChoices.Evaluate(Catalog(), 3, Painting, [], 1, null);
        Assert.Equal(2, result.Options.Count);
        Assert.All(result.Options, o => Assert.StartsWith("artistic-technique.", o.Id));
        Assert.All(result.Options, o => Assert.Equal("eligible", o.Status));
    }
}
