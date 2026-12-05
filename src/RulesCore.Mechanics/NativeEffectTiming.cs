namespace RulesCore.Mechanics;

public enum NativeEffectCriterionKind { FixedTime, FixedRounds, TurnBoundary, Condition, MaintenanceFailure, ExplicitTermination }
public enum NativeEffectTerminationCombination { Any, All }
public enum NativeEffectBoundaryPhase { Start, End }
public enum NativeEffectCriterionState { Unknown, Unsatisfied, Satisfied }

/// <summary>Stable logical boundary occurrence, not an initiative index.
/// Original deadlines remain bound to this occurrence during voluntary Delay.
/// The scheduler identifies the actual or retained original boundary.</summary>
public sealed record NativeEffectBoundary(string ActorId, string OccurrenceId, NativeEffectBoundaryPhase Phase);

/// <summary>Elapsed duration uses game-world seconds from activation, not wall
/// time. FixedRounds uses a whole number of six-second rounds. Condition,
/// MaintenanceFailure and ExplicitTermination refer to exact authored criteria.</summary>
public sealed record NativeEffectTerminationCriterion(string Id, NativeEffectCriterionKind Kind,
    decimal? Duration = null, NativeEffectBoundary? Boundary = null, string? RequirementId = null);

public sealed record NativeEffectTimingOccurrence(string Id, string ScopeId,
    string SourceId, string SourceOccurrenceId, string TargetId, string ActivationEventId,
    decimal ActivatedAtSeconds, IReadOnlyList<NativeEffectTerminationCriterion> Criteria,
    NativeEffectTerminationCombination Combination = NativeEffectTerminationCombination.Any);

/// <summary>Verified evidence at the current observation, or exact historical
/// satisfaction evidence where the authored combination requires it. Missing
/// evidence is unknown, not an assertion that a condition is false.</summary>
public sealed record NativeEffectCriterionFact(string CriterionId, NativeEffectCriterionState State,
    string EvidenceId, NativeEffectBoundary? Boundary = null);

public sealed record NativeEffectTimingObservation(string ScopeId, string EventId,
    decimal ElapsedWorldSeconds, IReadOnlyList<NativeEffectCriterionFact> Facts);

public interface INativeEffectTimingAuthority
{
    /// <summary>Verify current live occurrence, canonical duration definitions,
    /// source and target, elapsed game-world clock including equivalent round
    /// position, exact boundary identity and phase, applicable current or
    /// historical criterion evidence, and event uniqueness. Commit any actual
    /// termination through the occurrence's owning lifecycle, not this evaluator.</summary>
    bool Authorizes(NativeEffectTimingOccurrence occurrence, NativeEffectTimingObservation observation);
}

public sealed record NativeEffectCriterionResult(string CriterionId, NativeEffectCriterionState State,
    decimal? DeadlineSeconds = null, string? EvidenceId = null);

public sealed record NativeEffectTimingResult(string Status,
    IReadOnlyList<NativeEffectCriterionResult>? Criteria = null, string? Reason = null);

/// <summary>Shared duration arithmetic and criterion evaluation. No new effect
/// ownership, wall-clock timer, recurrence grants, or automatic termination of
/// other occurrences. An empty criterion list represents an indefinite effect
/// with no automatic expiration; explicit removal remains an owning operation.</summary>
public static class NativeEffectTiming
{
    public const decimal SecondsPerRound = 6;
    private const int MaxCriteria = 1024;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static bool ValidBoundary(NativeEffectBoundary? b) =>
        b is not null && Id(b.ActorId) && Id(b.OccurrenceId) && Enum.IsDefined(b.Phase);

    private static bool ValidCriterion(NativeEffectTerminationCriterion c) =>
        Id(c.Id) && (c.Kind switch
        {
            NativeEffectCriterionKind.FixedTime => c.Duration is > 0 && c.Boundary is null && c.RequirementId is null,
            NativeEffectCriterionKind.FixedRounds => c.Duration is > 0 &&
                decimal.Truncate(c.Duration.Value) == c.Duration.Value &&
                c.Boundary is null && c.RequirementId is null,
            NativeEffectCriterionKind.TurnBoundary => c.Duration is null &&
                ValidBoundary(c.Boundary) && c.RequirementId is null,
            NativeEffectCriterionKind.Condition or NativeEffectCriterionKind.MaintenanceFailure or
                NativeEffectCriterionKind.ExplicitTermination => c.Duration is null && c.Boundary is null && Id(c.RequirementId),
            _ => false
        });

    private static NativeEffectTimingResult Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeEffectTimingResult Evaluate(NativeEffectTimingOccurrence occurrence,
        NativeEffectTimingObservation observation, INativeEffectTimingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(authority);
        var o = occurrence;
        var e = observation;
        if (!Id(o.Id) || !Id(o.ScopeId) || !Id(o.SourceId) || !Id(o.SourceOccurrenceId) ||
            !Id(o.TargetId) || !Id(o.ActivationEventId) || !Id(e.EventId) ||
            o.ScopeId != e.ScopeId || o.ActivatedAtSeconds < 0 ||
            e.ElapsedWorldSeconds < o.ActivatedAtSeconds ||
            !Enum.IsDefined(o.Combination) || o.Criteria is null || e.Facts is null ||
            o.Criteria.Count > MaxCriteria || e.Facts.Count > MaxCriteria ||
            o.Criteria.Any(c => c is null || !ValidCriterion(c)) ||
            o.Criteria.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != o.Criteria.Count ||
            e.Facts.Any(f => f is null || !Id(f.CriterionId) || !Id(f.EvidenceId) ||
                !Enum.IsDefined(f.State)) ||
            e.Facts.Select(f => f.CriterionId).Distinct(StringComparer.Ordinal).Count() != e.Facts.Count)
            return Fail("invalid-input", "Invalid occurrence, duration, scope, or observation.");

        var criteria = o.Criteria.ToDictionary(c => c.Id, StringComparer.Ordinal);
        foreach (var f in e.Facts)
        {
            if (!criteria.TryGetValue(f.CriterionId, out var c) ||
                c.Kind is NativeEffectCriterionKind.FixedTime or NativeEffectCriterionKind.FixedRounds ||
                (c.Kind == NativeEffectCriterionKind.TurnBoundary
                    ? f.Boundary != c.Boundary : f.Boundary is not null))
                return Fail("invalid-input", "Criterion evidence must refer to the exact non-clock criterion or bound turn occurrence.");
        }

        if (!authority.Authorizes(o, e))
            return Fail("unauthorized", "The live occurrence and exact timing evidence were not verified.");

        var facts = e.Facts.ToDictionary(f => f.CriterionId, StringComparer.Ordinal);
        var results = new List<NativeEffectCriterionResult>();
        foreach (var c in o.Criteria)
        {
            if (c.Kind is NativeEffectCriterionKind.FixedTime or NativeEffectCriterionKind.FixedRounds)
            {
                decimal deadline;
                try
                {
                    deadline = o.ActivatedAtSeconds + c.Duration!.Value *
                        (c.Kind == NativeEffectCriterionKind.FixedRounds ? SecondsPerRound : 1);
                }
                catch (OverflowException)
                {
                    return Fail("invalid-input", "Duration exceeds the supported elapsed clock range.");
                }
                results.Add(new(c.Id, e.ElapsedWorldSeconds >= deadline
                    ? NativeEffectCriterionState.Satisfied : NativeEffectCriterionState.Unsatisfied,
                    deadline, e.EventId));
            }
            else if (facts.TryGetValue(c.Id, out var f))
                results.Add(new(c.Id, f.State, EvidenceId: f.EvidenceId));
            else
                results.Add(new(c.Id, NativeEffectCriterionState.Unknown));
        }

        string status;
        if (results.Count == 0) status = "retain";
        else if (o.Combination == NativeEffectTerminationCombination.Any)
            status = results.Any(x => x.State == NativeEffectCriterionState.Satisfied) ? "terminate" :
                results.Any(x => x.State == NativeEffectCriterionState.Unknown) ? "evidence-required" : "retain";
        else
            status = results.Any(x => x.State == NativeEffectCriterionState.Unsatisfied) ? "retain" :
                results.Any(x => x.State == NativeEffectCriterionState.Unknown) ? "evidence-required" : "terminate";
        return new(status, Array.AsReadOnly(results.ToArray()));
    }
}
