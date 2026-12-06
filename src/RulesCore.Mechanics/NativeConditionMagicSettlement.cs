using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One exact termination receipt for an effect with an applicable
/// Concentration commitment. Multiple condition sources do not terminate
/// the same magical occurrence more than once.</summary>
public sealed record NativeConditionMagicTermination(string EventId, string EvidenceId,
    string MagicOccurrenceId, string MaintenanceId, NativeConditionConcentrationEnd Cause);
public sealed record NativeConditionMagicRequest(NativeConditionOccurrenceCommand Conditions,
    string MagicScopeId, long ExpectedMagicRevision,
    IReadOnlyList<NativeConditionMagicTermination> Terminations);
public interface INativeConditionMagicAuthority : INativeConditionOccurrenceAuthority, INativeMagicalLifecycleAuthority
{
    /// <summary>Verify complete scope coverage (including other owners if
    /// applicable), current actor mappings and all actual termination
    /// evidence. Reject unsupported source exceptions, pending cast or
    /// dependent effect/inventory/relationship consequences unless they
    /// can be settled by their owners in the same transaction.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeConditionOccurrenceSnapshot conditions,
        NativeMagicLifecycleSnapshot magic, NativeConditionMagicRequest request,
        NativeConditionOccurrencePlan stagedConditions);
}
public sealed record NativeConditionMagicPlan(string Status,
    NativeConditionOccurrencePlan? Conditions = null, NativeMagicLifecycleSnapshot? Magic = null,
    string? Reason = null);

/// <summary>Compose the existing condition and magical lifecycle planners.
/// No new persistence or action costs. The receiving owner commits all
/// candidates and required dependent transitions atomically.</summary>
public static class NativeConditionMagicSettlement
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
    private static NativeConditionMagicPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeConditionMagicPlan Plan(NativeCatalogSnapshot catalog,
        NativeConditionOccurrenceSnapshot conditions, NativeMagicLifecycleSnapshot magic,
        NativeConditionMagicRequest request, INativeConditionMagicAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.Conditions is not { } command || !Id(r.MagicScopeId) ||
            magic.ScopeId != r.MagicScopeId || !NativeMagicalPersistence.Valid(magic) ||
            r.Terminations is null || r.Terminations.Count > 10000 ||
            r.Terminations.Any(x => x is null || !Id(x.EventId) || !Id(x.EvidenceId) ||
                !Id(x.MagicOccurrenceId) || !Id(x.MaintenanceId) || x.Cause is null) ||
            r.Terminations.Select(x => x.EventId).Distinct(StringComparer.Ordinal).Count() != r.Terminations.Count ||
            r.Terminations.Select(x => x.MagicOccurrenceId).Distinct(StringComparer.Ordinal).Count() != r.Terminations.Count ||
            r.Terminations.Any(x => x.EventId == command.EventId))
            return Fail("invalid-input", "Exact scope and unique linked termination receipts required.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current magical catalog required.");
        if (magic.Revision != r.ExpectedMagicRevision || conditions.Revision != command.ExpectedRevision)
            return Fail("stale-revision", "Condition or magical scope changed.");
        var staged = NativeConditionOccurrenceResolution.Plan(catalog, conditions, command, authority);
        if (staged.Status != "resolved" || staged.Snapshot is null || staged.ConcentrationEnds is not { } causes)
            return Fail(staged.Status, staged.Reason ?? "Condition receiving rejected.");

        var actors = causes.Select(x => x.TargetId).ToHashSet(StringComparer.Ordinal);
        var due = magic.Occurrences.Where(x => x.Phase != NativeMagicEffectPhase.Terminated &&
            x.Maintenance.Any(m => m.Kind == NativeMagicMaintenanceKind.Concentration &&
                actors.Contains(m.ResponsibleActorId))).ToDictionary(x => x.Id, StringComparer.Ordinal);
        if (!due.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.Terminations.Select(x => x.MagicOccurrenceId)))
            return Fail("adjudication-required", "Every applicable live concentration occurrence must be settled exactly once.");
        foreach (var termination in r.Terminations)
        {
            if (!causes.Contains(termination.Cause) ||
                !due[termination.MagicOccurrenceId].Maintenance.Any(m => m.Id == termination.MaintenanceId &&
                    m.Kind == NativeMagicMaintenanceKind.Concentration &&
                    m.ResponsibleActorId == termination.Cause.TargetId))
                return Fail("invalid-input", "Termination must refer to an exact staged condition and maintained occurrence.");
        }
        if (!authority.Authorizes(catalog, conditions, magic, r, staged))
            return Fail("unauthorized", "Complete condition and magical consequences not verified.");

        var next = magic;
        foreach (var termination in r.Terminations)
        {
            var c = termination.Cause;
            var change = NativeMagicalPersistence.Plan(next,
                new(termination.EventId, next.Revision, NativeMagicLifecycleEventKind.Condition,
                    next.Tick, c.TargetId, c.ConditionId, TargetId: termination.MagicOccurrenceId,
                    Disposition: NativeMagicDisposition.Terminate, MaintenanceId: termination.MaintenanceId,
                    EvidenceId: termination.EvidenceId), authority);
            if (change.Status != "resolved" || change.Snapshot is not { } candidate)
                return Fail(change.Status, change.Reason ?? "Condition-triggered termination rejected.");
            next = candidate;
        }
        return new("resolved", staged, next);
    }
}
