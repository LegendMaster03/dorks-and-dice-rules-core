namespace RulesCore.Mechanics;

public enum NativePaintingAlterationKind { Quadratura, Cubism }

/// <summary>Exact real target and restoration evidence. A reversible change
/// is not a new object. Its original geometry and independently recorded
/// physical state remain associated with the reservation.</summary>
public sealed record NativePaintingAlteration(NativePaintingAlterationKind Kind,
    string TargetId, string OriginalStateEvidenceId, NativePaintingDimensions OriginalDimensions,
    NativePaintingDimensions ResultDimensions, bool EligibleOrdinaryNonmagicalInanimateTarget,
    bool NonLoadBearingSurface, bool PreservesRealIdentityMaterialAndDamage,
    bool ExpandedGeometry = false);

public sealed record NativePaintingAlterationPreparation(NativePaintingPreparationCommand Preparation,
    NativePaintingAlteration Alteration);
public sealed record NativePaintingAlterationActivation(NativePaintingActivationCommand Activation,
    bool OriginalStateStillCurrent, bool NoIntersectingCreatureOrObject, bool NoDirectDamageOrDisplacement,
    string? ReplacesManifestationId = null, bool CurrentAlterationStateVerified = false);
public sealed record NativePaintingRestorationCommand(string EventId, string ManifestationId,
    long ExpectedRevision, NativePaintingEndReason Reason, bool ActionAvailable,
    bool OriginalGeometryUnobstructed, string? ForcedEndingAdjudicationId,
    bool RestorationPreservesMaterialIdentityAndDamage);
public sealed record NativePaintingRestorationResult(string Status, NativePaintingCanvas? Canvas = null,
    string? TargetId = null, string? OriginalStateEvidenceId = null,
    int? AvailableSquareFeet = null);

public sealed record NativePaintingAnimationSwitch(string EventId, long ExpectedRevision,
    string ManifestationId, bool ActionAvailable, decimal DistanceFeet,
    bool Perceivable, bool BardAbleToAct, bool EligibleGroundLocomotion);
public sealed record NativePaintingAnimationCommand(string EventId, long ExpectedRevision,
    string ManifestationId, bool ActionAvailable, bool OnBardTurn, bool BardAbleToAct,
    decimal DistanceFeet, bool Perceivable, decimal MovementFeet,
    bool GroundPathAuthorized, string? SimpleInteractionId = null, bool NonoffensiveInteraction = false,
    bool UseMinorAction = false, long? BardTurn = null);
public sealed record NativePaintingAnimationResult(string Status, NativePaintingCanvas? Canvas = null,
    string? ManifestationId = null, decimal? MaximumAuthorizedMovementFeet = null,
    string? AuthorizedInteractionId = null);

/// <summary>Use existing art/activity, object/environment, action and effect
/// owners. Restoration evidence identifies a real pre-alteration state,
/// not a reconstructed pristine copy. Forced endings require an actual
/// safe-placement or DM adjudication decision, not automatic displacement.
/// All results are candidates; apply object/action and canvas changes together.</summary>
public interface INativeBardPaintingTechniqueAuthority
{
    bool AuthorizesPreparation(NativeBardPaintingSource source, NativePaintingAlterationPreparation command);
    bool AuthorizesActivation(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingAlterationActivation command);
    bool AuthorizesRestoration(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingRestorationCommand command);
    bool AuthorizesAnimationSwitch(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingAnimationSwitch command);
    bool AuthorizesAnimationCommand(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingAnimationCommand command);
}

public static class NativeBardPaintingTechniques
{
    public const string QuadraturaId = "artistic-specialization.bard.quadratura";
    public const string CubismId = "artistic-specialization.bard.cubism";
    public const string FuturismId = "artistic-specialization.bard.futurism";
    public const string ExpandedPerspectiveId = "artistic-specialization-feature.bard.quadratura-level-6";
    public const string SuccessiveRecompositionId = "artistic-specialization-feature.bard.cubism-level-6";
    public const string DirectedMotionId = "artistic-specialization-feature.bard.futurism-level-6";
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    internal static bool ValidAlteration(NativePaintingAlteration? a) =>
        a is not null && Enum.IsDefined(a.Kind) && Id(a.TargetId) && Id(a.OriginalStateEvidenceId) &&
        NativeBardPainting.Geometry(a.OriginalDimensions) && NativeBardPainting.Geometry(a.ResultDimensions) &&
        a.EligibleOrdinaryNonmagicalInanimateTarget && a.PreservesRealIdentityMaterialAndDamage &&
        (a.Kind == NativePaintingAlterationKind.Quadratura
            ? a.NonLoadBearingSurface && (a.ExpandedGeometry || a.OriginalDimensions == a.ResultDimensions)
            : !a.ExpandedGeometry);

    private static bool Eligible(NativeBardPaintingSource source, NativePaintingAlteration? a) =>
        ValidAlteration(a) && NativeBardPainting.Specialization(source,
            a!.Kind == NativePaintingAlterationKind.Quadratura ? QuadraturaId : CubismId) &&
        (!a.ExpandedGeometry || NativeBardPainting.SpecializationFeature(source, QuadraturaId, ExpandedPerspectiveId));

    private static (string Status, int? Area, int? Total) Cost(NativeBardPaintingSource source,
        NativePaintingAlteration a, int reserved)
    {
        var old = NativeBardPainting.Capacity(source, a.OriginalDimensions, reserved);
        var result = NativeBardPainting.Capacity(source, a.ResultDimensions, reserved);
        if (old?.RequiredSquareFeet is not int oldArea || result?.RequiredSquareFeet is not int newArea)
            return ("dimension-limit", null, null);
        var area = Math.Max(oldArea, newArea);
        return (area <= result.AvailableSquareFeet ? "capacity-eligible" : "insufficient-capacity",
            area, result.TotalSquareFeet);
    }

    public static NativePaintingPreparationResult PrepareAlteration(NativeBardPaintingSource source,
        NativePaintingAlterationPreparation command, INativeBardPaintingTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        var p = command.Preparation;
        var a = command.Alteration;
        if (!Eligible(source, a) || p is null || !NativeBardPainting.Subject(source, p.Subject) ||
            p.Subject.SubjectId != a.TargetId || p.Subject.Dimensions != a.ResultDimensions ||
            !Id(p.EventId) || !Id(p.ArtworkId) || p.EventId == p.ArtworkId ||
            !p.SuppliesAndSurfaceAuthorized || !NativeBardPainting.Check(p.CheckRequired, p.CheckSucceeded))
            return new("preparation-ineligible");
        var cost = Cost(source, a, 0);
        if (cost.Status != "capacity-eligible" || cost.Area is not int area) return new(cost.Status);
        var seconds = 60L * area;
        if (p.PreparationSeconds < seconds) return new("preparation-incomplete", RequiredSeconds: seconds);
        if (!authority.AuthorizesPreparation(source, command)) return new("unauthorized");
        if (p.CheckSucceeded == false) return new("check-failed", RequiredSeconds: seconds);
        return new("resolved", new(p.ArtworkId, source.BardId, p.EventId,
            source.Binding.Character!.Fingerprint, p.Subject, area, a), seconds);
    }

    public static NativePaintingCanvasResult ActivateAlteration(NativeBardPaintingSource source,
        NativePaintingCanvas canvas, NativePaintingAlterationActivation command,
        INativeBardPaintingTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardPainting.Source(source) ||
            NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved)
            return new("canvas-unresolved");
        var c = command.Activation;
        if (c is null || c.ExpectedRevision != canvas.Revision) return new("stale-revision");
        var replacement = command.ReplacesManifestationId is string replaceId
            ? canvas.Active.SingleOrDefault(r => r.ManifestationId == replaceId) : null;
        if (command.ReplacesManifestationId is not null &&
            (!NativeBardPainting.SpecializationFeature(source, CubismId, SuccessiveRecompositionId) ||
             replacement?.Alteration is not { Kind: NativePaintingAlterationKind.Cubism } ||
             !command.CurrentAlterationStateVerified || c.ManifestationId != replacement.ManifestationId))
            return new("recomposition-ineligible");
        if (command.ReplacesManifestationId is null && command.CurrentAlterationStateVerified)
            return new("recomposition-ineligible");
        if (c.Artwork is not { Alteration: { } a } art || !Eligible(source, a) ||
            art.CreatorId != source.BardId || art.Fingerprint != source.Binding.Character!.Fingerprint ||
            !Id(art.ArtworkId) || !Id(art.PreparationEventId) || !Id(c.EventId) ||
            c.EventId == art.PreparationEventId || !Id(c.ManifestationId) ||
            !NativeBardPainting.Subject(source, art.Subject) || art.Subject.SubjectId != a.TargetId ||
            art.Subject.Dimensions != a.ResultDimensions || !c.SubjectStillEligible ||
            !c.ArtworkUnused || !c.ActionAvailable || !c.CreatorCanInteract ||
            c.DistanceFromDepictionFeet is < 0 or > 5 || !c.SuitableUnoccupiedSpace ||
            c.AnimateAtActivation || c.EligiblePhysicalAnimation ||
            !command.OriginalStateStillCurrent || !command.NoIntersectingCreatureOrObject ||
            !command.NoDirectDamageOrDisplacement ||
            canvas.Active.Any(r => r.ArtworkId == art.ArtworkId ||
                r.ManifestationId != replacement?.ManifestationId &&
                (r.ManifestationId == c.ManifestationId || r.Alteration?.TargetId == a.TargetId)) ||
            replacement?.Alteration is { } prior &&
                (a.Kind != NativePaintingAlterationKind.Cubism || a.TargetId != prior.TargetId ||
                 a.OriginalStateEvidenceId != prior.OriginalStateEvidenceId || a.OriginalDimensions != prior.OriginalDimensions))
            return new("activation-ineligible");
        var cost = Cost(source, a, reserved - (replacement?.ChargedSquareFeet ?? 0));
        if (cost.Status != "capacity-eligible" || cost.Area is not int area || cost.Total is not int total)
            return new(cost.Status);
        if (area != art.ChargedSquareFeet) return new("artwork-geometry-mismatch");
        if (!authority.AuthorizesActivation(source, canvas, command)) return new("unauthorized");
        var next = new NativePaintingReservation(c.ManifestationId, source.BardId,
            art.ArtworkId, a.ResultDimensions, area, a);
        if (replacement is null) return NativeBardPainting.Add(canvas, next, total, art.ArtworkId);
        // This is one atomic substitution. Never release the old reservation
        // or restore the real target between the two forms.
        var updated = canvas with { Revision = canvas.Revision + 1,
            Active = canvas.Active.Select(r => r.ManifestationId == replacement.ManifestationId ? next : r).ToArray() };
        return new("resolved", updated, next, art.ArtworkId,
            total - (reserved - replacement.ChargedSquareFeet + area));
    }

    public static NativePaintingRestorationResult Restore(NativeBardPaintingSource source,
        NativePaintingCanvas canvas, NativePaintingRestorationCommand command,
        INativeBardPaintingTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (source is null || NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved)
            return new("canvas-unresolved");
        if (command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        if (!Id(command.EventId) || !Id(command.ManifestationId) || !Enum.IsDefined(command.Reason) ||
            !command.RestorationPreservesMaterialIdentityAndDamage)
            return new("restoration-unresolved");
        var target = canvas.Active.SingleOrDefault(r => r.ManifestationId == command.ManifestationId);
        if (target?.Alteration is not { } a) return new("alteration-unavailable");
        if (command.Reason == NativePaintingEndReason.VoluntaryDismissal)
        {
            if (!command.ActionAvailable) return new("action-unavailable");
            if (!command.OriginalGeometryUnobstructed) return new("restoration-obstructed");
        }
        else if (!command.OriginalGeometryUnobstructed && !Id(command.ForcedEndingAdjudicationId))
            return new("forced-ending-adjudication-required");
        if (!authority.AuthorizesRestoration(source, canvas, command)) return new("unauthorized");
        var released = NativeBardPainting.Release(source, canvas, target, reserved);
        return new("resolved", released.Canvas, a.TargetId, a.OriginalStateEvidenceId,
            released.AvailableSquareFeet);
    }

    public static NativePaintingAnimationResult SwitchAnimation(NativeBardPaintingSource source,
        NativePaintingCanvas canvas, NativePaintingAnimationSwitch command,
        INativeBardPaintingTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardPainting.Specialization(source, FuturismId)) return new("specialization-unavailable");
        if (NativeBardPainting.Reserved(canvas, source.BardId) is null) return new("canvas-unresolved");
        if (command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        if (!Id(command.EventId) || !Id(command.ManifestationId) || !command.ActionAvailable ||
            !command.BardAbleToAct || !command.Perceivable || command.DistanceFeet is < 0 or > 30 ||
            !command.EligibleGroundLocomotion ||
            !canvas.Active.Any(r => r.ManifestationId == command.ManifestationId &&
                r.PhysicalAnimationEligible && r.Alteration is null))
            return new("animation-ineligible");
        if (!authority.AuthorizesAnimationSwitch(source, canvas, command)) return new("unauthorized");
        return new("resolved", canvas with { Revision = canvas.Revision + 1,
            AnimatedManifestationId = command.ManifestationId }, command.ManifestationId);
    }

    public static NativePaintingAnimationResult CommandAnimation(NativeBardPaintingSource source,
        NativePaintingCanvas canvas, NativePaintingAnimationCommand command,
        INativeBardPaintingTechniqueAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardPainting.Specialization(source, FuturismId)) return new("specialization-unavailable");
        if (NativeBardPainting.Reserved(canvas, source.BardId) is null) return new("canvas-unresolved");
        if (command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        var advanced = NativeBardPainting.SpecializationFeature(source, FuturismId, DirectedMotionId);
        if (command.UseMinorAction && !advanced ||
            advanced && (command.BardTurn is not long turn || turn < 0 ||
                canvas.LastAnimationCommandTurn is long last && turn <= last))
            return new("command-ineligible");
        if (!Id(command.EventId) || !Id(command.ManifestationId) ||
            canvas.AnimatedManifestationId != command.ManifestationId ||
            !command.ActionAvailable || !command.OnBardTurn || !command.BardAbleToAct ||
            !command.Perceivable || command.DistanceFeet < 0 || command.DistanceFeet > (advanced ? 60 : 30) ||
            command.MovementFeet is < 0 or > 30 || !command.GroundPathAuthorized ||
            command.SimpleInteractionId is not null &&
                (!Id(command.SimpleInteractionId) || !command.NonoffensiveInteraction))
            return new("command-ineligible");
        if (!authority.AuthorizesAnimationCommand(source, canvas, command)) return new("unauthorized");
        // Command permission only, no creature turn or independent combat stats.
        // The owner verifies ActionAvailable for the requested action type,
        // the actual Bard turn and the exact event before committing.
        return new("resolved", canvas with { Revision = canvas.Revision + 1,
            LastAnimationCommandTurn = advanced ? command.BardTurn : canvas.LastAnimationCommandTurn },
            command.ManifestationId, command.MovementFeet, command.SimpleInteractionId);
    }
}
