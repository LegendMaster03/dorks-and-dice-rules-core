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
        public bool AuthorizesTaskAssignment(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingTaskAssignment command) => allowed;
        public bool AuthorizesTaskContinuation(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingTaskContinuation command) => allowed;
    }
    private sealed class ThinnerAuthority(bool allowed = true) : INativeBardThinnerAuthority
    {
        public bool AuthorizesErasure(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingEraseCommand command) => allowed;
        public bool AuthorizesRestoration(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingEraseRestoreCommand command) => allowed;
        public bool AuthorizesCorrosion(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativeThinnerCorrosionCommand command) => allowed;
        public bool AuthorizesRecovery(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativeThinnerRecoveryCommand command) => allowed;
    }
    private static NativeBardPaintingSource Source(int level = 3, int training = 1, params string[] techniques) =>
        new("bard", level, new("resolved", new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric> { ["competency.painting.level"] = new("resolved", training) },
            techniques.Where(t => t.StartsWith("artistic-specialization-feature.")).ToArray(), [], [], []), NativeBardPainting.ExpressionId, techniques.Where(t => t.StartsWith("artistic-technique.")).ToArray(), [],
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
        var source = Source(10, 1, NativeBardPainting.AllaPrimaId, NativeBardPainting.MuralismId);
        var cmd = new NativePaintingRapidCommand("rapid", "manifestation", "art", 2,
            Chair() with { Dimensions = new(2, 2, 1) }, true, true, true, false, null);
        var result = NativeBardPainting.Rapid(source, Canvas(), cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(146, result.AvailableSquareFeet);
        Assert.Equal("rapid-area-limit", NativeBardPainting.Rapid(source, Canvas(), cmd with
            { Subject = Chair() }, new Authority()).Status);
        Assert.Equal("technique-unavailable", NativeBardPainting.Rapid(Source(), Canvas(), cmd, new Authority()).Status);
        Assert.Equal(new NativePaintingDimensions(2.5m, 2.5m, 2.5m), NativeBardPainting.Preset(NativePaintingSizePreset.Tiny));
    }

    [Fact]
    public void ExpandedPerspectiveReservesBothGeometriesAndRetainsStructuralSafety()
    {
        var advanced = Source(6, 2, NativeBardPaintingTechniques.QuadraturaId, NativeBardPaintingTechniques.ExpandedPerspectiveId);
        var basic = Source(5, 2, NativeBardPaintingTechniques.QuadraturaId);
        var original = new NativePaintingDimensions(3, 7, .25m);
        var result = new NativePaintingDimensions(4, 7, .25m);
        var alteration = new NativePaintingAlteration(NativePaintingAlterationKind.Quadratura, "wall", "original",
            original, result, true, true, true, ExpandedGeometry: true);
        var prep = new NativePaintingAlterationPreparation(Preparation() with
        { Subject = Chair() with { SubjectId = "wall", Dimensions = result }, PreparationSeconds = 1680 }, alteration);
        Assert.Equal("preparation-ineligible", NativeBardPaintingTechniques.PrepareAlteration(basic, prep, new TechniqueAuthority()).Status);
        Assert.Equal("preparation-ineligible", NativeBardPaintingTechniques.PrepareAlteration(advanced,
            prep with { Alteration = alteration with { NonLoadBearingSurface = false } }, new TechniqueAuthority()).Status);
        var art = NativeBardPaintingTechniques.PrepareAlteration(advanced, prep, new TechniqueAuthority()).Artwork!;
        Assert.Equal(28, art.ChargedSquareFeet);
        var activated = NativeBardPaintingTechniques.ActivateAlteration(advanced, Canvas(),
            new(Activation(art), true, true, true), new TechniqueAuthority());
        Assert.Equal("resolved", activated.Status);
        Assert.Equal(32, activated.AvailableSquareFeet);
    }

    [Fact]
    public void ComplexCubismRequiresEarnedFeatureAndVerifiedKnowledge()
    {
        var source = Source(6, 2, NativeBardPaintingTechniques.CubismId, NativeBardPaintingTechniques.ComplexRecompositionId);
        var a = new NativePaintingAlteration(NativePaintingAlterationKind.Cubism, "real-chair", "original",
            new(3, 3, 2), new(4, 3, 2), true, false, true, FunctionalMovingParts: true);
        var prep = new NativePaintingAlterationPreparation(Preparation() with
        { Subject = Chair() with { SubjectId = "real-chair", Dimensions = a.ResultDimensions }, PreparationSeconds = 720 }, a);
        Assert.Equal("preparation-ineligible", NativeBardPaintingTechniques.PrepareAlteration(
            Source(5, 2, NativeBardPaintingTechniques.CubismId), prep, new TechniqueAuthority()).Status);
        Assert.Equal("preparation-ineligible", NativeBardPaintingTechniques.PrepareAlteration(source, prep with
        { Preparation = prep.Preparation with { Subject = prep.Preparation.Subject with { KnowledgeVerified = false } } }, new TechniqueAuthority()).Status);
        var art = NativeBardPaintingTechniques.PrepareAlteration(source, prep, new TechniqueAuthority()).Artwork!;
        Assert.Equal(12, art.ChargedSquareFeet);
        Assert.Equal("resolved", NativeBardPaintingTechniques.ActivateAlteration(source, Canvas(),
            new(Activation(art), true, true, true), new TechniqueAuthority()).Status);
    }

    [Fact]
    public void SustainedAnimationContinuesOnlyAssignedTaskAndStopsOnCompletion()
    {
        var source = Source(6, 2, NativeBardPaintingTechniques.FuturismId, NativeBardPaintingTechniques.SustainedAnimationId);
        var art = NativeBardPainting.Prepare(source, Preparation(), new Authority()).Artwork!;
        var canvas = NativeBardPainting.Activate(source, Canvas(), Activation(art) with
            { AnimateAtActivation = true, EligiblePhysicalAnimation = true }, new Authority()).Canvas!;
        var command = new NativePaintingAnimationCommand("command", 3, "manifestation", true, true, true,
            30, true, 30, true, "open-door", true);
        var assign = new NativePaintingTaskAssignment(command, "sweep-room", 4);
        Assert.Equal("specialization-unavailable", NativeBardPaintingTechniques.AssignTask(
            Source(5, 2, NativeBardPaintingTechniques.FuturismId), canvas, assign, new TechniqueAuthority()).Status);
        var result = NativeBardPaintingTechniques.AssignTask(source, canvas, assign, new TechniqueAuthority());
        Assert.Equal("resolved", result.Status);
        var step = new NativePaintingTaskContinuation("step", 4, "sweep-room", 5, 30, true, 30, true, null, true, false);
        Assert.Equal("task-ineligible", NativeBardPaintingTechniques.ContinueTask(source, result.Canvas!,
            step with { BardTurn = 4 }, new TechniqueAuthority()).Status);
        Assert.Equal("task-ineligible", NativeBardPaintingTechniques.ContinueTask(source, result.Canvas!,
            step with { TaskId = "different" }, new TechniqueAuthority()).Status);
        var continued = NativeBardPaintingTechniques.ContinueTask(source, result.Canvas!, step, new TechniqueAuthority());
        Assert.Equal("resolved", continued.Status);
        var stopped = NativeBardPaintingTechniques.ContinueTask(source, continued.Canvas!,
            step with { EventId = "end", ExpectedRevision = 5, BardTurn = 6, MovementFeet = 0, TaskCompletedOrBlocked = true }, new TechniqueAuthority());
        Assert.Equal("resolved", stopped.Status);
        Assert.Null(stopped.Canvas!.SustainedTask);
    }

    [Fact]
    public void ThinnerSharesCapacityAndRequiresRestoration()
    {
        var source = Source(3, 1, NativeBardThinner.Id);
        var erasure = new NativePaintingErasure("chair", "original", new(3, 2, 2), true, true, true);
        var command = new NativePaintingEraseCommand("erase", "erased", 2, erasure, true, 5, true, true, true);
        Assert.Equal("erasure-ineligible", NativeBardThinner.Erase(source, Canvas(),
            command with { Erasure = erasure with { Unattended = false } }, new ThinnerAuthority()).Status);
        Assert.Equal("unauthorized", NativeBardThinner.Erase(source, Canvas(), command, new ThinnerAuthority(false)).Status);
        var result = NativeBardThinner.Erase(source, Canvas(), command, new ThinnerAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(24, result.AvailableSquareFeet);
        Assert.Null(result.SpentArtworkId);
        Assert.Equal("restoration-required", NativeBardPainting.End(source, result.Canvas!,
            new("end", "erased", 3, NativePaintingEndReason.VoluntaryDismissal, true, true, true), new Authority()).Status);
        var restore = new NativePaintingEraseRestoreCommand(new("restore", "erased", 3,
            NativePaintingEndReason.VoluntaryDismissal, true, false, null, true), 5);
        Assert.Equal("restoration-obstructed", NativeBardThinner.Restore(source, result.Canvas!, restore, new ThinnerAuthority()).Status);
        var restored = NativeBardThinner.Restore(source, result.Canvas!,
            restore with { Restoration = restore.Restoration with { OriginalGeometryUnobstructed = true } }, new ThinnerAuthority());
        Assert.Equal("resolved", restored.Status);
        Assert.Equal(30, restored.AvailableSquareFeet);
        Assert.Equal("original", restored.OriginalStateEvidenceId);
    }

    [Fact]
    public void ThinnerUsesGeometryInsteadOfObjectCategoriesAndHasSharedPercentageLimit()
    {
        var basic = Source(3, 1, NativeBardThinner.Id);
        var advanced = Source(6, 2, NativeBardThinner.Id, NativeBardThinner.ExpandedErasureId);
        var section = new NativePaintingErasure("wall-section", "original", new(3, 3, .25m), true, true, true);
        var command = new NativePaintingEraseCommand("erase", "erased", 2, section, true, 5, true, true, true);
        Assert.Equal(7, NativeBardThinner.ProjectBudget(basic, Canvas()).MaximumThinnerUnits);
        Assert.Equal("thinner-capacity-limit", NativeBardThinner.Erase(basic, Canvas(), command, new ThinnerAuthority()).Status);
        Assert.Equal("resolved", NativeBardThinner.Erase(advanced, Canvas(), command, new ThinnerAuthority()).Status);
        Assert.Equal("erasure-ineligible", NativeBardThinner.Erase(advanced, Canvas(),
            command with { EnvironmentalConsequencesAuthorized = false }, new ThinnerAuthority()).Status);
        Assert.Equal("resolved", NativeBardThinner.Erase(basic, Canvas(),
            command with { Erasure = section with { Dimensions = new(2, 3, .25m) } }, new ThinnerAuthority()).Status);
        var mural = Source(10, 3, NativeBardThinner.Id, NativeBardThinner.ExpandedErasureId, NativeBardPainting.MuralismId);
        Assert.Equal(75, NativeBardThinner.ProjectBudget(mural, Canvas()).MaximumThinnerUnits);
    }

    [Fact]
    public void CorrosionSharesThinnerAndPaintingCapacityAndRecoversOnlyOnVerifiedRest()
    {
        var source = Source(3, 1, NativeBardThinner.Id);
        var erasure = new NativePaintingErasure("chair", "original", new(3, 2, 2), true, true, true);
        var erased = NativeBardThinner.Erase(source, Canvas(),
            new("erase", "erased", 2, erasure, true, 5, true, true, true), new ThinnerAuthority()).Canvas!;
        var command = new NativeThinnerCorrosionCommand("corrode", 3, "target", true, 5, true, true, "attack", true);
        Assert.Equal("unauthorized", NativeBardThinner.Corrode(source, erased, command, new ThinnerAuthority(false)).Status);
        var hit = NativeBardThinner.Corrode(source, erased, command, new ThinnerAuthority());
        Assert.Equal("resolved", hit.Status);
        Assert.Equal("acid", hit.DamageType);
        Assert.Equal(1, hit.DamageDice);
        Assert.Equal(6, hit.DieFaces);
        var budget = NativeBardThinner.ProjectBudget(source, hit.Canvas!);
        Assert.Equal(0, budget.AvailableThinnerUnits);
        Assert.Equal(23, budget.AvailablePaintingUnits);
        Assert.Equal("thinner-capacity-limit", NativeBardThinner.Corrode(source, hit.Canvas!,
            command with { EventId = "next", ExpectedRevision = 4 }, new ThinnerAuthority()).Status);
        var rest = new NativeThinnerRecoveryCommand("recover", 4, "rest");
        Assert.Equal("unauthorized", NativeBardThinner.RecoverCorrosion(source, hit.Canvas!, rest, new ThinnerAuthority(false)).Status);
        var recovered = NativeBardThinner.RecoverCorrosion(source, hit.Canvas!, rest, new ThinnerAuthority());
        Assert.Equal("resolved", recovered.Status);
        Assert.Single(recovered.Canvas!.Active);
        Assert.Equal(1, NativeBardThinner.ProjectBudget(source, recovered.Canvas).AvailableThinnerUnits);
        Assert.Equal("recovery-ineligible", NativeBardThinner.RecoverCorrosion(source, recovered.Canvas,
            rest with { ExpectedRevision = 5 }, new ThinnerAuthority()).Status);
        var advanced = Source(6, 2, NativeBardThinner.Id, NativeBardThinner.ExpandedErasureId);
        Assert.Equal(2, NativeBardThinner.Corrode(advanced, Canvas(),
            command with { ExpectedRevision = 2 }, new ThinnerAuthority()).DamageDice);
        var miss = NativeBardThinner.Corrode(advanced, Canvas(),
            command with { ExpectedRevision = 2, Hit = false }, new ThinnerAuthority());
        Assert.Equal(0, miss.DamageDice);
        Assert.Equal(29, miss.AvailableThinnerUnits);
    }
}
