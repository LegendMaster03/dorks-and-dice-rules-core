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
    private sealed class TechniqueAuthority(bool allowed = true) : INativeBardPaintingTechniqueAuthority
    {
        public bool AuthorizesPreparation(NativeBardPaintingSource source, NativePaintingAlterationPreparation command) => allowed;
        public bool AuthorizesActivation(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingAlterationActivation command) => allowed;
        public bool AuthorizesRestoration(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingRestorationCommand command) => allowed;
        public bool AuthorizesAnimationSwitch(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingAnimationSwitch command) => allowed;
        public bool AuthorizesAnimationCommand(NativeBardPaintingSource source, NativePaintingCanvas canvas,
            NativePaintingAnimationCommand command) => allowed;
    }
    private static NativeBardPaintingSource Source(int level = 3, int training = 1, params string[] techniques) =>
        new("bard", level, new("resolved", new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric> { ["competency.painting.level"] = new("resolved", training) },
            [], [], [], []), NativeBardPainting.ExpressionId, techniques.Where(t => t.StartsWith("artistic-technique.")).ToArray(), [],
            SpecializationId: techniques.SingleOrDefault(t => t.StartsWith("artistic-specialization."))));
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
    public void CubismChargesGreaterGeometryAndRequiresRestorationBeforeRelease()
    {
        var source = Source(5, 2, NativeBardPaintingTechniques.CubismId);
        var a = new NativePaintingAlteration(NativePaintingAlterationKind.Cubism, "real-chair", "original",
            new(3, 3, 2), new(2, 2, 1), true, false, true);
        var prep = new NativePaintingAlterationPreparation(Preparation() with {
            Subject = Chair() with { SubjectId = "real-chair", Dimensions = a.ResultDimensions },
            PreparationSeconds = 540 }, a);
        var art = NativeBardPaintingTechniques.PrepareAlteration(source, prep, new TechniqueAuthority()).Artwork!;
        Assert.Equal(9, art.ChargedSquareFeet);
        Assert.Equal("activation-ineligible", NativeBardPainting.Activate(source, Canvas(), Activation(art), new Authority()).Status);
        var cmd = new NativePaintingAlterationActivation(Activation(art), true, true, true);
        var activated = NativeBardPaintingTechniques.ActivateAlteration(source, Canvas(), cmd, new TechniqueAuthority());
        Assert.Equal("resolved", activated.Status);
        Assert.Equal(41, activated.AvailableSquareFeet);
        var canvas = activated.Canvas!;
        Assert.Equal("restoration-required", NativeBardPainting.End(source, canvas,
            new("end", "manifestation", 3, NativePaintingEndReason.VoluntaryDismissal, true, true, true), new Authority()).Status);
        var ending = new NativePaintingRestorationCommand("end", "manifestation", 3,
            NativePaintingEndReason.VoluntaryDismissal, true, false, null, true);
        Assert.Equal("restoration-obstructed", NativeBardPaintingTechniques.Restore(source, canvas, ending, new TechniqueAuthority()).Status);
        var forced = ending with { Reason = NativePaintingEndReason.CreatorDeath, ActionAvailable = false };
        Assert.Equal("forced-ending-adjudication-required", NativeBardPaintingTechniques.Restore(source, canvas, forced, new TechniqueAuthority()).Status);
        var ended = NativeBardPaintingTechniques.Restore(source, canvas,
            forced with { ForcedEndingAdjudicationId = "dm-decision" }, new TechniqueAuthority());
        Assert.Equal("resolved", ended.Status);
        Assert.Equal("real-chair", ended.TargetId);
        Assert.Equal("original", ended.OriginalStateEvidenceId);
        Assert.Empty(ended.Canvas!.Active);
        Assert.Equal(50, ended.AvailableSquareFeet);
    }

    [Fact]
    public void QuadraturaRejectsLoadBearingAndUnverifiedPlacement()
    {
        var source = Source(5, 1, NativeBardPaintingTechniques.QuadraturaId);
        var dims = new NativePaintingDimensions(3, 7, .25m);
        var a = new NativePaintingAlteration(NativePaintingAlterationKind.Quadratura, "wall", "original",
            dims, dims, true, true, true);
        var prep = new NativePaintingAlterationPreparation(Preparation() with {
            Subject = Chair() with { SubjectId = "wall", Dimensions = dims }, PreparationSeconds = 1260 }, a);
        Assert.Equal("preparation-ineligible", NativeBardPaintingTechniques.PrepareAlteration(source,
            prep with { Alteration = a with { NonLoadBearingSurface = false } }, new TechniqueAuthority()).Status);
        var art = NativeBardPaintingTechniques.PrepareAlteration(source, prep, new TechniqueAuthority()).Artwork!;
        Assert.Equal(21, art.ChargedSquareFeet);
        var cmd = new NativePaintingAlterationActivation(Activation(art), true, false, true);
        Assert.Equal("activation-ineligible", NativeBardPaintingTechniques.ActivateAlteration(source, Canvas(), cmd, new TechniqueAuthority()).Status);
        Assert.Equal("resolved", NativeBardPaintingTechniques.ActivateAlteration(source, Canvas(),
            cmd with { NoIntersectingCreatureOrObject = true }, new TechniqueAuthority()).Status);
    }

    [Fact]
    public void FuturismUsesSinglePhysicalSlotAndBoundedCommandsWithoutChangingCapacity()
    {
        var source = Source(5, 1, NativeBardPaintingTechniques.FuturismId);
        var art = NativeBardPainting.Prepare(source, Preparation(), new Authority()).Artwork!;
        var one = NativeBardPainting.Activate(source, Canvas(), Activation(art) with
            { AnimateAtActivation = true, EligiblePhysicalAnimation = true }, new Authority()).Canvas!;
        Assert.Equal("manifestation", one.AnimatedManifestationId);
        var secondArt = art with { ArtworkId = "art2", PreparationEventId = "prep2" };
        var two = NativeBardPainting.Activate(source, one, Activation(secondArt) with
            { ExpectedRevision = 3, ManifestationId = "second", EligiblePhysicalAnimation = true }, new Authority()).Canvas!;
        var sw = new NativePaintingAnimationSwitch("switch", 4, "second", true, 30, true, true, true);
        var switched = NativeBardPaintingTechniques.SwitchAnimation(source, two, sw, new TechniqueAuthority()).Canvas!;
        Assert.Equal("second", switched.AnimatedManifestationId);
        Assert.Equal(12, switched.Active.Sum(r => r.ChargedSquareFeet));
        var cmd = new NativePaintingAnimationCommand("command", 5, "second", true, true, true,
            30, true, 30, true, "open-door", true);
        var result = NativeBardPaintingTechniques.CommandAnimation(source, switched, cmd, new TechniqueAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(30m, result.MaximumAuthorizedMovementFeet);
        Assert.Equal("open-door", result.AuthorizedInteractionId);
        Assert.Equal("command-ineligible", NativeBardPaintingTechniques.CommandAnimation(source, switched,
            cmd with { ManifestationId = "manifestation" }, new TechniqueAuthority()).Status);
        Assert.Equal("command-ineligible", NativeBardPaintingTechniques.CommandAnimation(source, switched,
            cmd with { MovementFeet = 31 }, new TechniqueAuthority()).Status);
        Assert.Equal("command-ineligible", NativeBardPaintingTechniques.CommandAnimation(source, switched,
            cmd with { NonoffensiveInteraction = false }, new TechniqueAuthority()).Status);
        Assert.Equal("command-ineligible", NativeBardPaintingTechniques.CommandAnimation(source, switched,
            cmd with { Perceivable = false }, new TechniqueAuthority()).Status);
        var ended = NativeBardPainting.End(source, result.Canvas!,
            new("end", "second", 6, NativePaintingEndReason.VoluntaryDismissal, true, true, true), new Authority());
        Assert.Null(ended.Canvas!.AnimatedManifestationId);
        Assert.Single(ended.Canvas.Active);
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
