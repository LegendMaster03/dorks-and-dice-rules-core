namespace RulesCore.Mechanics;

public sealed record NativePaintingErasure(string TargetId, string OriginalStateEvidenceId,
    NativePaintingDimensions Dimensions, bool OrdinaryNonmagicalInanimate, bool Unattended,
    bool IdentityMaterialConditionPreserved);
public sealed record NativePaintingEraseCommand(string EventId, string ManifestationId, long ExpectedRevision,
    NativePaintingErasure Erasure, bool ActionAvailable, decimal DistanceFeet,
    bool EnvironmentalConsequencesAuthorized, bool TargetStillEligible, bool SuppliesAuthorized);
public sealed record NativePaintingEraseRestoreCommand(NativePaintingRestorationCommand Restoration,
    decimal DistanceFeet);
public sealed record NativeThinnerBudget(string Status, int TotalCapacity = 0, int MaximumThinnerUnits = 0,
    int ErasureUnits = 0, int CorrosionUnits = 0, int AvailableThinnerUnits = 0, int AvailablePaintingUnits = 0,
    int AcidDice = 0, int AcidDieFaces = 6);
public sealed record NativeThinnerCorrosionCommand(string EventId, long ExpectedRevision, string TargetId,
    bool ActionAvailable, decimal DistanceFeet, bool TargetEligible, bool SuppliesAuthorized,
    string AttackResolutionId, bool Hit);
public sealed record NativeThinnerCorrosionResult(string Status, NativePaintingCanvas? Canvas = null,
    string? TargetId = null, string? DamageType = null, int DamageDice = 0, int DieFaces = 6,
    int? AvailableThinnerUnits = null);
public sealed record NativeThinnerRecoveryCommand(string EventId, long ExpectedRevision, string LongRestEventId);
public interface INativeBardThinnerAuthority
{
    bool AuthorizesErasure(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingEraseCommand command);
    bool AuthorizesRestoration(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativePaintingEraseRestoreCommand command);
    bool AuthorizesCorrosion(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativeThinnerCorrosionCommand command) => false;
    bool AuthorizesRecovery(NativeBardPaintingSource source, NativePaintingCanvas canvas, NativeThinnerRecoveryCommand command) => false;
}
public static class NativeBardThinner
{
    public const string Id = "artistic-specialization.bard.thinner";
    public const string ExpandedErasureId = "artistic-specialization-feature.bard.thinner-level-6";
    private static bool Key(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    internal static bool Valid(NativePaintingErasure e) => e is not null && Key(e.TargetId) &&
        Key(e.OriginalStateEvidenceId) && NativeBardPainting.Geometry(e.Dimensions) &&
        e.OrdinaryNonmagicalInanimate && e.Unattended && e.IdentityMaterialConditionPreserved;

    public static NativeThinnerBudget ProjectBudget(NativeBardPaintingSource source, NativePaintingCanvas canvas)
    {
        if (!NativeBardPainting.Specialization(source, Id)) return new("specialization-unavailable");
        if (NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved) return new("canvas-unresolved");
        var total = NativeBardIndependentMechanics.PaintingCapacity(source.BardLevel,
            NativeBardPainting.Technique(source, NativeBardPainting.MuralismId));
        var advanced = NativeBardPainting.SpecializationFeature(source, Id, ExpandedErasureId);
        var maximum = total * (advanced ? 50 : 25) / 100;
        var erasure = canvas.Active.Where(r => r.Erasure is not null).Sum(r => r.ChargedSquareFeet);
        var corrosion = canvas.CorrosionEvents?.Count ?? 0;
        var available = Math.Max(0, total - reserved);
        return new("resolved", total, maximum, erasure, corrosion,
            Math.Max(0, Math.Min(maximum - erasure - corrosion, available)), available, advanced ? 2 : 1);
    }

    public static NativePaintingCanvasResult Erase(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativePaintingEraseCommand command, INativeBardThinnerAuthority authority)
    {
        if (!NativeBardPainting.Specialization(source, Id)) return new("specialization-unavailable");
        if (NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved) return new("canvas-unresolved");
        if (command is null || command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        var e = command.Erasure;
        if (!Valid(e) ||
            !Key(command.EventId) || !Key(command.ManifestationId) || !command.ActionAvailable ||
            command.DistanceFeet is < 0 or > 5 || !command.EnvironmentalConsequencesAuthorized || !command.TargetStillEligible ||
            !command.SuppliesAuthorized || canvas.Active.Any(r => r.ManifestationId == command.ManifestationId ||
                r.ArtworkId == command.EventId || r.Alteration?.TargetId == e.TargetId || r.Erasure?.TargetId == e.TargetId) ||
            (canvas.CorrosionEvents?.Contains(command.EventId, StringComparer.Ordinal) ?? false))
            return new("erasure-ineligible");
        var cap = NativeBardPainting.Capacity(source, e.Dimensions, reserved);
        if (cap is not { Status: "capacity-eligible", RequiredSquareFeet: int area })
            return new(cap?.Status ?? "geometry-unresolved");
        var budget = ProjectBudget(source, canvas);
        if (budget.Status != "resolved" || area > budget.AvailableThinnerUnits)
            return new("thinner-capacity-limit");
        if (!authority.AuthorizesErasure(source, canvas, command)) return new("unauthorized");
        // The event is the reservation's source identity, not a prepared artwork.
        return NativeBardPainting.Add(canvas, new(command.ManifestationId, source.BardId,
            command.EventId, e.Dimensions, area, Erasure: e), cap.TotalSquareFeet, command.EventId)
            with { SpentArtworkId = null };
    }

    // A corrosion attempt commits one unit even on a miss. The combat owner
    // verifies the ordinary attack resolution and applies acid damage and
    // capacity expenditure atomically; no second damage or defense system.
    public static NativeThinnerCorrosionResult Corrode(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativeThinnerCorrosionCommand command, INativeBardThinnerAuthority authority)
    {
        var budget = ProjectBudget(source, canvas);
        if (budget.Status != "resolved") return new(budget.Status);
        if (command is null || command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        if (!Key(command.EventId) || !Key(command.TargetId) || !Key(command.AttackResolutionId) ||
            command.EventId == command.AttackResolutionId || !command.ActionAvailable || !command.TargetEligible ||
            !command.SuppliesAuthorized || command.DistanceFeet is < 0 or > 5 ||
            canvas.Active.Any(r => r.ArtworkId == command.EventId) ||
            (canvas.CorrosionEvents?.Contains(command.EventId, StringComparer.Ordinal) ?? false))
            return new("corrosion-ineligible");
        if (budget.AvailableThinnerUnits < 1) return new("thinner-capacity-limit");
        if (!authority.AuthorizesCorrosion(source, canvas, command)) return new("unauthorized");
        var next = canvas with { Revision = canvas.Revision + 1,
            CorrosionEvents = Array.AsReadOnly((canvas.CorrosionEvents ?? []).Append(command.EventId).ToArray()) };
        return new("resolved", next, command.TargetId, "acid", command.Hit ? budget.AcidDice : 0,
            budget.AcidDieFaces, budget.AvailableThinnerUnits - 1);
    }

    // Only corrosion expenditure recovers on a verified long rest. Erased
    // matter retains its original reservation until actual restoration.
    public static NativePaintingCanvasResult RecoverCorrosion(NativeBardPaintingSource source, NativePaintingCanvas canvas,
        NativeThinnerRecoveryCommand command, INativeBardThinnerAuthority authority)
    {
        if (source is null || NativeBardPainting.Reserved(canvas, source.BardId) is not int reserved)
            return new("canvas-unresolved");
        if (command is null || command.ExpectedRevision != canvas.Revision) return new("stale-revision");
        if (!Key(command.EventId) || !Key(command.LongRestEventId) || command.EventId == command.LongRestEventId ||
            canvas.LastCorrosionRecoveryRestId == command.LongRestEventId)
            return new("recovery-ineligible");
        if (!authority.AuthorizesRecovery(source, canvas, command)) return new("unauthorized");
        var next = canvas with { Revision = canvas.Revision + 1, CorrosionEvents = [],
            LastCorrosionRecoveryRestId = command.LongRestEventId };
        int? available = NativeBardPainting.Source(source) ? Math.Max(0,
            NativeBardIndependentMechanics.PaintingCapacity(source.BardLevel,
                NativeBardPainting.Technique(source, NativeBardPainting.MuralismId)) -
            (reserved - (canvas.CorrosionEvents?.Count ?? 0))) : null;
        return new("resolved", next, AvailableSquareFeet: available);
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
