using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardSpecializationTests
{
    [Fact]
    public void PaintingSpecializationIsSeparateExclusiveAndReplayValidated()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native", "rules", "bard-artistic-expressions.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(Path.Combine(dir!.FullName, "data", "rulesets"), "first-party-001"));
        var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", NativeBardPainting.ExpressionId)!;
        state = NativeBardArtisticAdvancement.Advance(catalog, state, 0, 1, 0, null).State!;
        state = NativeBardArtisticAdvancement.Advance(catalog, state, 1, 2, 1, null).State!;
        var preview = NativeBardArtisticAdvancement.Advance(catalog, state, 2, 3, 1, null, NativeBardPainting.AllaPrimaId);
        Assert.Equal("choice-required", preview.Status);
        Assert.Equal(3, preview.SpecializationOptions!.Count);
        Assert.Equal("invalid-specialization", NativeBardArtisticAdvancement.Advance(catalog, state, 2, 3, 1, null,
            NativeBardPainting.AllaPrimaId, "artistic-specialization.bard.slow-cooking").Status);
        Assert.Equal("invalid-technique", NativeBardArtisticAdvancement.Advance(catalog, state, 2, 3, 1, null,
            NativeBardPaintingTechniques.FuturismId, NativeBardPaintingTechniques.CubismId).Status);
        var accepted = NativeBardArtisticAdvancement.Advance(catalog, state, 2, 3, 1, null,
            NativeBardPainting.AllaPrimaId, NativeBardPaintingTechniques.CubismId);
        Assert.Equal("resolved", accepted.Status);
        var next = accepted.State!;
        var projected = NativeBardArtisticAdvancement.ProjectTraining(catalog, next);
        Assert.Equal(NativeBardPaintingTechniques.CubismId, projected.SpecializationId);
        Assert.Equal(NativeBardPainting.AllaPrimaId, Assert.Single(projected.TechniqueIds));
        Assert.Equal("invalid-specialization", NativeBardArtisticAdvancement.Advance(catalog, next, 3, 4, 1, null,
            selectedSpecializationId: NativeBardPaintingTechniques.FuturismId).Status);
        Assert.Equal("invalid", NativeBardArtisticAdvancement.ProjectTraining(catalog, next with
        { Levels = [next.Levels[0], next.Levels[1], next.Levels[2] with { SpecializationId = null }] }).Status);
    }
}
