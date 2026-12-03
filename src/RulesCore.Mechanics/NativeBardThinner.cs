namespace RulesCore.Mechanics;

public sealed record NativePaintingErasure(string TargetId, string OriginalStateEvidenceId,
    NativePaintingDimensions Dimensions, bool OrdinaryNonmagicalInanimate, bool Unattended,
    bool ArchitecturalSection, bool NonLoadBearing, bool IdentityMaterialConditionPreserved);
public sealed record NativePaintingEraseCommand(string EventId, string ManifestationId, long ExpectedRevision,
    NativePaintingErasure Erasure, bool ActionAvailable, decimal DistanceFeet,
    bool NoDamageOrDisplacement, bool TargetStillEligible, bool SuppliesAuthorized);
public sealed record NativePaintingEraseRestoreCommand(NativePaintingRestorationCommand Restoration,
    decimal DistanceFeet);
public interface INativeBardThinnerAuthority
{
    bool AuthorizesErasure(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingEraseCommand command);
    bool AuthorizesRestoration(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingEraseRestoreCommand command);
}
public static class NativeBardThinner
{
    public const string Id = "artistic-specialization.bard.thinner";
    public const string ExpandedErasureId = "artistic-specialization-feature.bard.thinner-level-6";
    private static bool Key(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    internal static bool Valid(NativePaintingErasure e) => e is not null && Key(e.TargetId) &&
        Key(e.OriginalStateEvidenceId) && NativeBardPainting.Geometry(e.Dimensions) &&
        e.OrdinaryNonmagicalInanimate && e.Unattended && e.IdentityMaterialConditionPreserved &&
        (!e.ArchitecturalSection || e.NonLoadBearing);

    public static NativePaintingCanvasResult Erase(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingEraseCommand command, INativeBardThinnerAuthority authority)
    {
        if (!NativeBardPainting.Specialization(source, Id)) return new("specialization-unavailable");
        if (NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved) return new("canvas-unresolved");
        if (command is null || command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        var e = command.Erasure;
        if (!Valid(e) || e.ArchitecturalSection && !NativeBardPainting.SpecializationFeature(source, Id, ExpandedErasureId) ||
            !Key(command.EventId) || !Key(command.ManifestationId) || !command.ActionAvailable ||
            command.DistanceFeet is < 0 or > 5 || !command.NoDamageOrDisplacement || !command.TargetStillEligible ||
            !command.SuppliesAuthorized || canvas.Active.Any(r => r.ManifestationId == command.ManifestationId ||
                r.ArtworkId == command.EventId || r.Alteration?.TargetId == e.TargetId || r.Erasure?.TargetId == e.TargetId))
            return new("erasure-ineligible");
        var cap = NativeBardPainting.Capacity(source, e.Dimensions, reserved);
        if (cap is not { Status: "capacity-eligible", RequiredSquareFeet: int area })
            return new(cap?.Status ?? "geometry-unresolved");
        if (!authority.AuthorizesErasure(source, canvas, command)) return new("unauthorized");
        // The event is the reservation's source identity, not a prepared artwork.
        return NativeBardPainting.Add(canvas, new(command.ManifestationId, source.BardId,
            command.EventId, e.Dimensions, area, Erasure: e), cap.TotalSquareFeet, command.EventId)
            with { SpentArtworkId = null };
    }

    public static NativePaintingRestorationResult Restore(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingEraseRestoreCommand command, INativeBardThinnerAuthority authority)
    {
        if (source is null || NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved)
            return new("canvas-unresolved");
        var c = command?.Restoration;
        if (c is null || c.ExpectedRevision != canvas.Revision) return new("stale-revision");
        if (!Key(c.EventId) || !Key(c.ManifestationId) || !Enum.IsDefined(c.Reason) ||
            !c.RestorationPreservesMaterialIdentityAndDamage) return new("restoration-unresolved");
        var target = canvas.Active.SingleOrDefault(r => r.ManifestationId == c.ManifestationId);
        if (target?.Erasure is not { } e) return new("erasure-unavailable");
        if (c.Reason == NativePaintingEndReason.VoluntaryDismissal)
        {
            if (!c.ActionAvailable || command!.DistanceFeet is < 0 or > 5) return new("action-unavailable");
            if (!c.OriginalGeometryUnobstructed) return new("restoration-obstructed");
        }
        else if (!c.OriginalGeometryUnobstructed && !Key(c.ForcedEndingAdjudicationId))
            return new("forced-ending-adjudication-required");
        if (!authority.AuthorizesRestoration(source, canvas, command!)) return new("unauthorized");
        var result = NativeBardPainting.Release(source, canvas, target, reserved);
        return new("resolved", result.Canvas, e.TargetId, e.OriginalStateEvidenceId, result.AvailableSquareFeet);
    }
}
