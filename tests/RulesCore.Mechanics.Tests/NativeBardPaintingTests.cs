using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardPaintingTests
{
    private sealed class Authority(bool allowed = true) : INativeBardPaintingAuthority
    {
        public bool AuthorizesPreparation(NativeBardPaintingSource source, NativePaintingPreparationCommand command) => allowed;
        public bool AuthorizesActivation(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingActivationCommand command) => allowed;
        public bool AuthorizesRapid(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingRapidCommand command) => allowed;
        public bool AuthorizesEnding(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingEndCommand command) => allowed;
    }
    private static NativeBardPaintingSource Source(int level = 3, int training = 1, params string[] techniques) =>
        new("bard", level, new("resolved", new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric> { ["competency.painting.level"] = new("resolved", training) },
            [], [], [], []), NativeBardPainting.ExpressionId, techniques, []));
    private static NativePaintingSubject Chair() => new("chair", new(3, 2, 2), 1, true, true, true, false);
    private static NativePaintingPreparationCommand Preparation() => new("prepare", "art", Chair(), 360, true, false, null);
    private static NativePaintingCanvas Canvas() => new("bard", 2, []);
    private static NativePaintingActivationCommand Activation(NativePreparedArtwork art) =>
        new("activate", "manifestation", 2, art, true, true, 5, true, true, true);

    [Fact]
    public void PreparationNeedsTimeTrainingAndKnowledgeButDoesNotReserveCapacity()
    {
        var source = Source();
        var p = Preparation();
        var result = NativeBardPainting.Prepare(source, p, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(6, result.Artwork!.ChargedSquareFeet);
        Assert.Equal(360L, result.RequiredSeconds);
        Assert.Equal("preparation-incomplete", NativeBardPainting.Prepare(source, p with { PreparationSeconds = 359 }, new Authority()).Status);
        Assert.Equal("preparation-ineligible", NativeBardPainting.Prepare(Source(training: 0), p, new Authority()).Status);
        Assert.Equal("preparation-ineligible", NativeBardPainting.Prepare(source, p with
            { Subject = p.Subject with { CreatesGenuineOrConsumableResource = true } }, new Authority()).Status);
        Assert.Null(NativeBardPainting.Prepare(source, p with { CheckRequired = true, CheckSucceeded = false }, new Authority()).Artwork);
        Assert.Equal("unauthorized", NativeBardPainting.Prepare(source, p, new Authority(false)).Status);
    }

    [Fact]
    public void SuccessfulActivationConsumesExactArtworkAndReservesFullGeometry()
    {
        var source = Source();
        var art = NativeBardPainting.Prepare(source, Preparation(), new Authority()).Artwork!;
        var c = Canvas();
        var cmd = Activation(art);
        var result = NativeBardPainting.Activate(source, c, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("art", result.SpentArtworkId);
        Assert.Equal(24, result.AvailableSquareFeet);
        Assert.Equal(3L, result.Canvas!.Revision);
        Assert.Single(result.Canvas.Active);
        Assert.Empty(c.Active);
        Assert.Equal("activation-ineligible", NativeBardPainting.Activate(source, c,
            cmd with { SuitableUnoccupiedSpace = false }, new Authority()).Status);
        Assert.Equal("activation-ineligible", NativeBardPainting.Activate(source with { BardId = "other" },
            c with { CreatorId = "other" }, cmd, new Authority()).Status);
        Assert.Equal("stale-revision", NativeBardPainting.Activate(source, result.Canvas, cmd, new Authority()).Status);
        Assert.Equal("activation-ineligible", NativeBardPainting.Activate(source, result.Canvas,
            cmd with { ExpectedRevision = 3, ManifestationId = "second" }, new Authority()).Status);
    }

    [Fact]
    public void CapacityRemainsReservedUntilAllDependentMatterEnds()
    {
        var source = Source(level: 1);
        var art = NativeBardPainting.Prepare(source, Preparation(), new Authority()).Artwork!;
        var manifested = NativeBardPainting.Activate(source, Canvas(), Activation(art), new Authority()).Canvas!;
        var nextArt = art with { ArtworkId = "other-art", PreparationEventId = "other-preparation" };
        var attempt = NativeBardPainting.Activate(source, manifested,
            Activation(nextArt) with { ExpectedRevision = 3, ManifestationId = "second" }, new Authority());
        Assert.Equal("insufficient-capacity", attempt.Status);
        var end = new NativePaintingEndCommand("end", "manifestation", 3,
            NativePaintingEndReason.CompleteDestruction, false, false, true);
        Assert.Equal("ending-ineligible", NativeBardPainting.End(source, manifested, end, new Authority()).Status);
        var result = NativeBardPainting.End(source, manifested, end with { AllDependentMatterEnds = true }, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Empty(result.Canvas!.Active);
        Assert.Equal(10, result.AvailableSquareFeet);
    }

    [Fact]
    public void AllaPrimaUsesSameCapacityAndMuralismDoesNotCreateAnotherPool()
    {
        var source = Source(3, 1, NativeBardPainting.AllaPrimaId, NativeBardPainting.MuralismId);
        var cmd = new NativePaintingRapidCommand("rapid", "manifestation", "art", 2,
            Chair() with { Dimensions = new(2, 2, 1) }, true, true, true, false, null);
        var result = NativeBardPainting.Rapid(source, Canvas(), cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(41, result.AvailableSquareFeet);
        Assert.Equal("rapid-area-limit", NativeBardPainting.Rapid(source, Canvas(), cmd with
            { Subject = Chair() }, new Authority()).Status);
        Assert.Equal("technique-unavailable", NativeBardPainting.Rapid(Source(), Canvas(), cmd, new Authority()).Status);
        Assert.Equal(new NativePaintingDimensions(2.5m, 2.5m, 2.5m), NativeBardPainting.Preset(NativePaintingSizePreset.Tiny));
    }
}
