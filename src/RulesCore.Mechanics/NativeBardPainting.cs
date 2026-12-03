namespace RulesCore.Mechanics;

public sealed record NativeBardPaintingSource(string BardId, int BardLevel,
    NativeBardCharacterProjection Binding);
public sealed record NativePaintingDimensions(decimal WidthFeet, decimal HeightFeet, decimal DepthFeet);
public enum NativePaintingSizePreset { Tiny, Small, Medium, Large, Huge, Gargantuan }

/// <summary>Table-adjudicated subject, not a universal item definition.
/// The exact functional intent and eligibility are verified by the existing
/// knowledge/material/activity owner. A prop never inherits unknown function.</summary>
public sealed record NativePaintingSubject(string SubjectId, NativePaintingDimensions Dimensions,
    int RequiredPaintingLevel, bool Functional, bool KnowledgeVerified,
    bool EligibleOrdinaryInanimateRepresentation, bool CreatesGenuineOrConsumableResource);

public sealed record NativePreparedArtwork(string ArtworkId, string CreatorId,
    string PreparationEventId, string Fingerprint, NativePaintingSubject Subject,
    int ChargedSquareFeet, NativePaintingAlteration? Alteration = null);

/// <summary>One reservation per manifestation, including all dependent
/// pieces and derivatives. A transfer or partial damage never divides it.</summary>
public sealed record NativePaintingReservation(string ManifestationId, string CreatorId,
    string ArtworkId, NativePaintingDimensions Dimensions, int ChargedSquareFeet,
    NativePaintingAlteration? Alteration = null, bool PhysicalAnimationEligible = false, NativePaintingErasure? Erasure = null);
public sealed record NativePaintingCanvas(string CreatorId, long Revision,
    IReadOnlyList<NativePaintingReservation> Active, string? AnimatedManifestationId = null,
    long? LastAnimationCommandTurn = null, NativePaintingSustainedTask? SustainedTask = null,
    IReadOnlyList<string>? CorrosionEvents = null, string? LastCorrosionRecoveryRestId = null);

public sealed record NativePaintingPreparationCommand(string EventId, string ArtworkId,
    NativePaintingSubject Subject, long PreparationSeconds, bool SuppliesAndSurfaceAuthorized,
    bool CheckRequired, bool? CheckSucceeded);
public sealed record NativePaintingPreparationResult(string Status, NativePreparedArtwork? Artwork = null,
    long? RequiredSeconds = null);

public sealed record NativePaintingActivationCommand(string EventId, string ManifestationId,
    long ExpectedRevision, NativePreparedArtwork Artwork, bool ActionAvailable,
    bool CreatorCanInteract, decimal DistanceFromDepictionFeet, bool SuitableUnoccupiedSpace,
    bool SubjectStillEligible, bool ArtworkUnused,
    bool AnimateAtActivation = false, bool EligiblePhysicalAnimation = false);
public sealed record NativePaintingRapidCommand(string EventId, string ManifestationId,
    string ArtworkId, long ExpectedRevision, NativePaintingSubject Subject,
    bool ActionAvailable, bool SuppliesAndSurfaceAuthorized, bool SuitableUnoccupiedSpace,
    bool CheckRequired, bool? CheckSucceeded);

public enum NativePaintingEndReason { VoluntaryDismissal, CompleteDestruction, CreatorDeath, MagicalTermination, CapacityReduction }
public sealed record NativePaintingEndCommand(string EventId, string ManifestationId,
    long ExpectedRevision, NativePaintingEndReason Reason, bool ActionAvailable,
    bool AllDependentMatterEnds, bool TerminationAuthorized);

public sealed record NativePaintingCanvasResult(string Status, NativePaintingCanvas? Canvas = null,
    NativePaintingReservation? Manifestation = null, string? SpentArtworkId = null,
    int? AvailableSquareFeet = null);

/// <summary>Verify exact earned source, actual activity/check and supply
/// consumption, original artwork holding and unused occurrence, placement,
/// active reservations, and event identity. The host commits artwork use,
/// actual manifestation and reservation together. No second item store.</summary>
public interface INativeBardPaintingAuthority
{
    bool AuthorizesPreparation(NativeBardPaintingSource source, NativePaintingPreparationCommand command);
    bool AuthorizesActivation(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingActivationCommand command);
    bool AuthorizesRapid(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingRapidCommand command);
    bool AuthorizesEnding(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingEndCommand command);
}

public static class NativeBardPainting
{
    public const string ExpressionId = "artistic-expression.bard.painting";
    public const string AllaPrimaId = "artistic-technique.bard.alla-prima";
    public const string MuralismId = "artistic-technique.bard.muralism";

    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    internal static bool Source(NativeBardPaintingSource source) => source is not null &&
        Id(source.BardId) && source.BardLevel is >= 1 and <= 20 &&
        source.Binding is { Status: "resolved", ExpressionId: ExpressionId, Character: { } character } &&
        character.Status != "invalid" && character.RulesetId == "first-party-001" &&
        Id(character.Fingerprint) &&
        character.Values.GetValueOrDefault("competency.painting.level") is
            { Status: "resolved", Value: >= 0 and <= 6 };

    internal static bool Technique(NativeBardPaintingSource source, string id) =>
        Source(source) && source.BardLevel >= 10 &&
        source.Binding.TechniqueIds.Contains(id, StringComparer.Ordinal);
    internal static bool Specialization(NativeBardPaintingSource source, string id) =>
        Source(source) && source.BardLevel >= 3 && source.Binding.SpecializationId == id;
    internal static bool SpecializationFeature(NativeBardPaintingSource source, string specialization, string feature) =>
        Specialization(source, specialization) && source.BardLevel >= 6 &&
        source.Binding.Character!.FeatureIds.Contains(feature, StringComparer.Ordinal);
    private static bool Muralism(NativeBardPaintingSource source) => Technique(source, MuralismId);

    public static NativePaintingDimensions? Preset(NativePaintingSizePreset preset)
    {
        decimal size = preset switch
        {
            NativePaintingSizePreset.Tiny => 2.5m, NativePaintingSizePreset.Small => 3m,
            NativePaintingSizePreset.Medium => 5m, NativePaintingSizePreset.Large => 10m,
            NativePaintingSizePreset.Huge => 15m, NativePaintingSizePreset.Gargantuan => 20m,
            _ => 0m
        };
        return size > 0 ? new(size, size, size) : null;
    }

    internal static bool Geometry(NativePaintingDimensions? dimensions) =>
        dimensions is not null && dimensions.WidthFeet > 0 && dimensions.HeightFeet > 0 && dimensions.DepthFeet > 0;

    internal static NativePaintingCapacityResult? Capacity(NativeBardPaintingSource source,
        NativePaintingDimensions dimensions, int reserved) =>
        Source(source) && Geometry(dimensions) && reserved >= 0
            ? NativeBardIndependentMechanics.EvaluatePaintingCapacity(source.BardLevel,
                dimensions.WidthFeet, dimensions.HeightFeet, dimensions.DepthFeet, reserved, Muralism(source))
            : null;

    internal static bool Subject(NativeBardPaintingSource source, NativePaintingSubject subject) =>
        Source(source) && subject is not null && Id(subject.SubjectId) && Geometry(subject.Dimensions) &&
        subject.RequiredPaintingLevel is >= 0 and <= 6 &&
        source.Binding.Character!.Values["competency.painting.level"].Value >= subject.RequiredPaintingLevel &&
        subject.KnowledgeVerified && subject.EligibleOrdinaryInanimateRepresentation &&
        !subject.CreatesGenuineOrConsumableResource;

    internal static bool Check(bool required, bool? succeeded) => required ? succeeded is not null : succeeded is null;

    // Validate identities and stored costs. Do not reprice existing work
    // when the creator loses levels or capacity; mandatory ending is separate.
    internal static int? Reserved(NativePaintingCanvas canvas, string creator)
    {
        if (canvas is null || canvas.CreatorId != creator || canvas.Revision < 0 ||
            canvas.Revision == long.MaxValue || canvas.LastAnimationCommandTurn is < 0 || canvas.Active is null || canvas.Active.Count > 300 ||
            canvas.Active.Any(r => r is null || r.CreatorId != creator ||
                !Id(r.ManifestationId) || !Id(r.ArtworkId) || !Geometry(r.Dimensions) ||
                r.ChargedSquareFeet is < 1 or > 300) ||
            canvas.Active.Select(r => r.ManifestationId).Distinct(StringComparer.Ordinal).Count() != canvas.Active.Count ||
            canvas.Active.Select(r => r.ArtworkId).Distinct(StringComparer.Ordinal).Count() != canvas.Active.Count)
            return null;
        if (canvas.LastCorrosionRecoveryRestId is not null && !Id(canvas.LastCorrosionRecoveryRestId) ||
            canvas.CorrosionEvents is { } corrosion && (corrosion.Count > 300 ||
                corrosion.Any(id => !Id(id) || canvas.Active.Any(r => r.ArtworkId == id)) ||
                corrosion.Distinct(StringComparer.Ordinal).Count() != corrosion.Count)) return null;
        foreach (var r in canvas.Active)
        {
            if (r.Erasure is { } erased && (!NativeBardThinner.Valid(erased) || erased.Dimensions != r.Dimensions ||
                r.Alteration is not null || r.PhysicalAnimationEligible)) return null;
            // Level 20 gives the maximum supported dimension. The geometry
            // helper still returns the actual cost if it exceeds capacity.
            var cost = NativeBardIndependentMechanics.EvaluatePaintingCapacity(20,
                r.Dimensions.WidthFeet, r.Dimensions.HeightFeet, r.Dimensions.DepthFeet, 0, true);
            if (cost.RequiredSquareFeet is not int area) return null;
            if (r.Alteration is { } alteration)
            {
                if (!NativeBardPaintingTechniques.ValidAlteration(alteration) ||
                    alteration.ResultDimensions != r.Dimensions || r.PhysicalAnimationEligible)
                    return null;
                var original = NativeBardIndependentMechanics.EvaluatePaintingCapacity(20,
                    alteration.OriginalDimensions.WidthFeet, alteration.OriginalDimensions.HeightFeet,
                    alteration.OriginalDimensions.DepthFeet, 0, true);
                if (original.RequiredSquareFeet is not int originalArea) return null;
                area = Math.Max(area, originalArea);
            }
            if (area != r.ChargedSquareFeet) return null;
        }
        var targets = canvas.Active.Select(r => r.Alteration?.TargetId ?? r.Erasure?.TargetId).Where(id => id is not null).ToArray();
        if (targets.Distinct(StringComparer.Ordinal).Count() != targets.Length ||
            canvas.SustainedTask is { } task && (!NativeBardPaintingTechniques.ValidTask(task) ||
                task.ManifestationId != canvas.AnimatedManifestationId || canvas.LastAnimationCommandTurn is not long last ||
                task.AssignedTurn > last) ||
            canvas.AnimatedManifestationId is not null &&
                !canvas.Active.Any(r => r.ManifestationId == canvas.AnimatedManifestationId &&
                    r.PhysicalAnimationEligible && r.Alteration is null))
            return null;
        return canvas.Active.Sum(r => r.ChargedSquareFeet) + (canvas.CorrosionEvents?.Count ?? 0);
    }

    public static NativePaintingPreparationResult Prepare(NativeBardPaintingSource source,
        NativePaintingPreparationCommand command, INativeBardPaintingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Subject(source, command.Subject) || !Id(command.EventId) || !Id(command.ArtworkId) ||
            command.EventId == command.ArtworkId || !command.SuppliesAndSurfaceAuthorized ||
            !Check(command.CheckRequired, command.CheckSucceeded))
            return new("preparation-ineligible");
        var capacity = Capacity(source, command.Subject.Dimensions, 0);
        if (capacity is not { Status: "capacity-eligible", RequiredSquareFeet: int area })
            return new(capacity?.Status ?? "geometry-unresolved");
        var seconds = 60L * area;
        if (command.PreparationSeconds < seconds) return new("preparation-incomplete", RequiredSeconds: seconds);
        if (!authority.AuthorizesPreparation(source, command)) return new("unauthorized");
        // A failed authorized attempt consumes applicable time/pigment at the
        // activity owner, but creates no artwork and reserves no capacity.
        if (command.CheckSucceeded == false) return new("check-failed", RequiredSeconds: seconds);
        return new("resolved", new(command.ArtworkId, source.BardId, command.EventId,
            source.Binding.Character!.Fingerprint, command.Subject, area), seconds);
    }

    public static NativePaintingCanvasResult Activate(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingActivationCommand command, INativeBardPaintingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Source(source) || Reserved(canvas, source.BardId) is not int reserved)
            return new("canvas-unresolved");
        if (canvas.Revision != command.ExpectedRevision) return new("stale-revision");
        var artwork = command.Artwork;
        if (artwork is null || artwork.Alteration is not null || artwork.CreatorId != source.BardId ||
            artwork.Fingerprint != source.Binding.Character!.Fingerprint ||
            !Id(artwork.ArtworkId) || !Id(artwork.PreparationEventId) ||
            !Id(command.EventId) || command.EventId == artwork.PreparationEventId ||
            !Id(command.ManifestationId) || !command.ArtworkUnused || !Subject(source, artwork.Subject) ||
            !command.SubjectStillEligible || !command.ActionAvailable || !command.CreatorCanInteract ||
            command.DistanceFromDepictionFeet is < 0 or > 5 || !command.SuitableUnoccupiedSpace ||
            canvas.Active.Any(r => r.ManifestationId == command.ManifestationId || r.ArtworkId == artwork.ArtworkId) ||
            (canvas.CorrosionEvents?.Contains(artwork.ArtworkId, StringComparer.Ordinal) ?? false))
            return new("activation-ineligible");
        var capacity = Capacity(source, artwork.Subject.Dimensions, reserved);
        if (capacity is not { Status: "capacity-eligible", RequiredSquareFeet: int area })
            return new(capacity?.Status ?? "geometry-unresolved");
        if (area != artwork.ChargedSquareFeet) return new("artwork-geometry-mismatch");
        if (command.AnimateAtActivation &&
            (!command.EligiblePhysicalAnimation || !Specialization(source, NativeBardPaintingTechniques.FuturismId)))
            return new("animation-ineligible");
        if (!authority.AuthorizesActivation(source, canvas, command)) return new("unauthorized");
        var added = Add(canvas, new(command.ManifestationId, source.BardId, artwork.ArtworkId,
            artwork.Subject.Dimensions, area, PhysicalAnimationEligible: command.EligiblePhysicalAnimation),
            capacity.TotalSquareFeet, artwork.ArtworkId);
        // Starting a new physical animation leaves the previous one static.
        return command.AnimateAtActivation
            ? added with { Canvas = added.Canvas! with { AnimatedManifestationId = command.ManifestationId, SustainedTask = null } }
            : added;
    }

    public static NativePaintingCanvasResult Rapid(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingRapidCommand command, INativeBardPaintingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Technique(source, AllaPrimaId)) return new("technique-unavailable");
        if (Reserved(canvas, source.BardId) is not int reserved) return new("canvas-unresolved");
        if (canvas.Revision != command.ExpectedRevision) return new("stale-revision");
        if (!Subject(source, command.Subject) || command.Subject.RequiredPaintingLevel > 1 ||
            !Id(command.EventId) || !Id(command.ManifestationId) || !Id(command.ArtworkId) ||
            !command.ActionAvailable || !command.SuppliesAndSurfaceAuthorized || !command.SuitableUnoccupiedSpace ||
            !Check(command.CheckRequired, command.CheckSucceeded) ||
            canvas.Active.Any(r => r.ManifestationId == command.ManifestationId || r.ArtworkId == command.ArtworkId) ||
            (canvas.CorrosionEvents?.Contains(command.ArtworkId, StringComparer.Ordinal) ?? false))
            return new("activation-ineligible");
        var capacity = Capacity(source, command.Subject.Dimensions, reserved);
        if (capacity is not { Status: "capacity-eligible", RequiredSquareFeet: int area })
            return new(capacity?.Status ?? "geometry-unresolved");
        if (area > 5) return new("rapid-area-limit");
        if (!authority.AuthorizesRapid(source, canvas, command)) return new("unauthorized");
        if (command.CheckSucceeded == false) return new("check-failed");
        // No independently usable prepared artwork is produced.
        return Add(canvas, new(command.ManifestationId, source.BardId, command.ArtworkId,
            command.Subject.Dimensions, area), capacity.TotalSquareFeet, command.ArtworkId);
    }

    internal static NativePaintingCanvasResult Add(NativePaintingCanvas canvas,
        NativePaintingReservation reservation, int total, string spentArtwork) =>
        new("resolved", canvas with { Revision = canvas.Revision + 1,
            Active = Array.AsReadOnly(canvas.Active.Append(reservation).ToArray()) },
            reservation, spentArtwork, total - canvas.Active.Sum(r => r.ChargedSquareFeet) - (canvas.CorrosionEvents?.Count ?? 0) - reservation.ChargedSquareFeet);

    public static NativePaintingCanvasResult End(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingEndCommand command, INativeBardPaintingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        // Ending must remain possible even if the source loses its class,
        // training or technique. The existing effect owner verifies identity.
        if (source is null || !Id(source.BardId) || Reserved(canvas, source.BardId) is not int reserved)
            return new("canvas-unresolved");
        if (canvas.Revision != command.ExpectedRevision) return new("stale-revision");
        if (!Id(command.EventId) || !Id(command.ManifestationId) || !Enum.IsDefined(command.Reason) ||
            !command.TerminationAuthorized || !command.AllDependentMatterEnds ||
            command.Reason == NativePaintingEndReason.VoluntaryDismissal && !command.ActionAvailable)
            return new("ending-ineligible");
        var target = canvas.Active.SingleOrDefault(r => r.ManifestationId == command.ManifestationId);
        if (target is null) return new("manifestation-unavailable");
        // Real material must be restored through the alteration ending path.
        if (target.Alteration is not null || target.Erasure is not null) return new("restoration-required");
        if (!authority.AuthorizesEnding(source, canvas, command)) return new("unauthorized");
        return Release(source, canvas, target, reserved);
    }

    internal static NativePaintingCanvasResult Release(NativeBardPaintingSource source,
        NativePaintingCanvas canvas, NativePaintingReservation target, int reserved)
    {
        var next = canvas with { Revision = canvas.Revision + 1,
            Active = Array.AsReadOnly(canvas.Active.Where(r => r.ManifestationId != target.ManifestationId).ToArray()),
            AnimatedManifestationId = canvas.AnimatedManifestationId == target.ManifestationId
                ? null : canvas.AnimatedManifestationId,
            SustainedTask = canvas.SustainedTask?.ManifestationId == target.ManifestationId ? null : canvas.SustainedTask };
        int? available = Source(source) ? Math.Max(0,
            NativeBardIndependentMechanics.PaintingCapacity(source.BardLevel, Muralism(source)) -
            (reserved - target.ChargedSquareFeet)) : null;
        return new("resolved", next, AvailableSquareFeet: available);
    }
}
