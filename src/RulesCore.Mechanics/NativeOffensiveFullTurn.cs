namespace RulesCore.Mechanics;

public enum NativeOffensiveFullTurnKind { Charge, WhirlwindAttack, CoupDeGrace }

/// <summary>Exact selected targets and charge-specific speed and deadline.
/// Source authority verifies learned technique access, physical eligibility,
/// actual reach and applicable attack at each constituent checkpoint.</summary>
public sealed record NativeOffensiveFullTurnDeclaration(NativeOffensiveFullTurnKind Kind,
    IReadOnlyList<string> TargetIds, decimal? ChargeSpeed = null,
    NativeEffectBoundary? ChargeDeadline = null);
public sealed record NativeChargeApproach(decimal Distance, bool DirectTowardTarget,
    bool Unobstructed, bool DifficultTerrain = false, bool VerifiedTerrainException = false);
public sealed record NativeOffensiveFullTurnOccurrence(string Id, string SourceId,
    NativeOffensiveFullTurnDeclaration Declaration, bool ApproachCompleted,
    IReadOnlyList<string> AttemptedTargetIds, bool Resolved = false);

/// <summary>One already authorized and paid constituent attack, not an
/// Attack Action or independent entitlement. Correlate with its exact roll,
/// event and settlement receipts. Coup de Grace uses the automatic critical
/// damage path, not a fabricated natural die.</summary>
public sealed record NativeOffensiveAttackGrant(string ProcedureId, string EncounterId,
    string EventId, string ActorId, string TargetId, string SourceId,
    NativeOffensiveFullTurnKind Kind);
public sealed record NativeChargeExposure(string Id, string SourceId, NativeEffectBoundary Deadline);

public static class NativeOffensiveFullTurn
{
    internal static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    internal static bool DeadlineValid(NativeEffectBoundary? d, string actorId) =>
        d is not null && d.ActorId == actorId && Id(d.OccurrenceId) && d.Phase == NativeEffectBoundaryPhase.Start;

    internal static bool ValidDeclaration(NativeOffensiveFullTurnDeclaration? d, string actorId) =>
        d is not null && Enum.IsDefined(d.Kind) && d.TargetIds is not null &&
        d.TargetIds.Count is >= 1 and <= 10_000 &&
        d.TargetIds.All(t => Id(t) && t != actorId) &&
        d.TargetIds.Distinct(StringComparer.Ordinal).Count() == d.TargetIds.Count &&
        (d.Kind == NativeOffensiveFullTurnKind.WhirlwindAttack || d.TargetIds.Count == 1) &&
        (d.Kind == NativeOffensiveFullTurnKind.Charge
            ? d.ChargeSpeed is >= 5 and <= 500_000m && DeadlineValid(d.ChargeDeadline, actorId)
            : d.ChargeSpeed is null && d.ChargeDeadline is null);

    internal static bool ValidOccurrence(NativeOffensiveFullTurnOccurrence? o, string actorId) =>
        o is null || Id(o.Id) && Id(o.SourceId) && ValidDeclaration(o.Declaration, actorId) &&
        o.AttemptedTargetIds is not null && o.AttemptedTargetIds.Count <= o.Declaration.TargetIds.Count &&
        o.AttemptedTargetIds.Distinct(StringComparer.Ordinal).Count() == o.AttemptedTargetIds.Count &&
        o.AttemptedTargetIds.All(t => o.Declaration.TargetIds.Contains(t, StringComparer.Ordinal)) &&
        (o.Declaration.Kind == NativeOffensiveFullTurnKind.Charge
            ? o.ApproachCompleted || o.AttemptedTargetIds.Count == 0 : !o.ApproachCompleted);

    internal static bool ValidExposure(NativeChargeExposure? e, string actorId) =>
        e is null || Id(e.Id) && Id(e.SourceId) && DeadlineValid(e.Deadline, actorId);

    internal static bool ValidGrant(NativeOffensiveAttackGrant? g) =>
        g is not null && Id(g.ProcedureId) && Id(g.EncounterId) && Id(g.EventId) &&
        Id(g.ActorId) && Id(g.TargetId) && g.ActorId != g.TargetId && Id(g.SourceId) && Enum.IsDefined(g.Kind);
}
