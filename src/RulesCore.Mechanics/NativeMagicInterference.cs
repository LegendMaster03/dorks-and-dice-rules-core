namespace RulesCore.Mechanics;

public enum NativeMagicInterferenceKind { InterruptCasting, Counter, Dispel, Suppress, Oppose }
public enum NativeMagicInterferenceTargetKind { InProgressCast, EstablishedOccurrence }
public enum NativeMagicInterferenceOutcome { Unsupported, NoEffect, InterruptCast, EndOccurrence, SuppressOccurrence }

/// <summary>Exact verified target reference. An established pending payload is
/// not an in-progress cast. The latter is owned by casting lifecycle (B).</summary>
public sealed record NativeMagicInterferenceTarget(string Id, NativeMagicInterferenceTargetKind Kind,
    string SourceId, string CasterId, int EffectiveMagicalLevel, bool ActualSpellCast,
    NativeMagicEffectPhase? OccurrencePhase = null);

/// <summary>Resolved source policy adapter input, never raw client authority.
/// Exact qualification, timing, perception, opposition relationship, costs,
/// checks and selected outcome must be verified independently. No default
/// level comparator or resource refund is implied.</summary>
public sealed record NativeMagicInterferenceEvidence(string EventId, string EvidenceId,
    string ActorId, string PolicyId, NativeMagicInterferenceKind Kind,
    NativeMagicInterferenceTarget Target, int? OpposingEffectiveMagicalLevel,
    NativeMagicInterferenceOutcome Outcome, string? SuppressionId = null,
    long? SuppressionExpiresAt = null);
public interface INativeMagicInterferenceAuthority
{
    bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicInterferenceEvidence evidence);
}
public sealed record NativeMagicPendingCastInterference(string CastId, string EventId,
    string EvidenceId, string PolicyId, string ActorId, int TargetEffectiveMagicalLevel,
    int? OpposingEffectiveMagicalLevel);

public sealed record NativeMagicInterferencePlan(string Status,
    NativeMagicLifecycleEvent? OccurrenceEvent = null,
    NativeMagicPendingCastInterference? CastInterruption = null, string? Reason = null);

/// <summary>Routes a verified interference outcome to the appropriate
/// lifecycle without deciding the unresolved Counterspell or refund policies.
/// The resulting D event still requires lifecycle authority and CAS; B must
/// verify and process the exact pending-cast interruption independently.</summary>
public static class NativeMagicInterference
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;

    public static NativeMagicInterferencePlan Plan(NativeMagicLifecycleSnapshot snapshot,
        NativeMagicInterferenceEvidence evidence, INativeMagicInterferenceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(authority);
        NativeMagicInterferencePlan Fail(string status, string reason) => new(status, Reason: reason);
        if (evidence.Target is not { } target || !Id(target.Id) || !Id(target.SourceId) ||
            !Id(target.CasterId) || !Id(evidence.EventId) || !Id(evidence.EvidenceId) ||
            !Id(evidence.ActorId) || !Id(evidence.PolicyId) || !Enum.IsDefined(evidence.Kind) ||
            !Enum.IsDefined(evidence.Outcome) || !Enum.IsDefined(target.Kind) ||
            target.EffectiveMagicalLevel is < 0 or > 9 ||
            evidence.OpposingEffectiveMagicalLevel is < 0 or > 9 ||
            snapshot.Occurrences is null || snapshot.Revision < 0 || snapshot.Tick < 0)
            return Fail("invalid-input", "Exact target, event and effective levels required.");
        if (!authority.Authorizes(snapshot, evidence))
            return Fail("unauthorized", "Source policy and actual interference evidence not verified.");

        bool cast = target.Kind == NativeMagicInterferenceTargetKind.InProgressCast;
        if (cast)
        {
            if (target.OccurrencePhase is not null || !target.ActualSpellCast ||
                evidence.Kind is NativeMagicInterferenceKind.Dispel or NativeMagicInterferenceKind.Suppress)
                return Fail("ineligible", "This operation does not target an in-progress actual spell cast.");
        }
        else
        {
            var matches = snapshot.Occurrences.Where(x => x.Id == target.Id).ToArray();
            if (matches.Length != 1 || matches[0].Phase == NativeMagicEffectPhase.Terminated ||
                matches[0].Phase != target.OccurrencePhase || matches[0].SourceId != target.SourceId ||
                matches[0].CasterId != target.CasterId ||
                matches[0].EffectiveMagicalLevel != target.EffectiveMagicalLevel ||
                evidence.Kind is NativeMagicInterferenceKind.Counter or NativeMagicInterferenceKind.InterruptCasting)
                return Fail("ineligible", "Current established occurrence does not qualify for this operation.");
        }
        if (evidence.Outcome == NativeMagicInterferenceOutcome.Unsupported)
            return Fail("unsupported-policy", "No resolved comparison or interruption policy.");
        if (evidence.Outcome == NativeMagicInterferenceOutcome.NoEffect)
            return cast ? new("resolved") : new("resolved", OccurrenceEvent: new(evidence.EventId,
                snapshot.Revision, NativeMagicLifecycleEventKind.InterferenceNoEffect, snapshot.Tick,
                evidence.ActorId, evidence.PolicyId, TargetId: target.Id, Disposition: NativeMagicDisposition.Preserve,
                OpposingEffectiveLevel: evidence.OpposingEffectiveMagicalLevel, EvidenceId: evidence.EvidenceId));
        if (cast)
        {
            if (evidence.Outcome != NativeMagicInterferenceOutcome.InterruptCast)
                return Fail("ineligible", "A pending cast is interrupted, not dispelled or suppressed.");
            return new("resolved", CastInterruption: new(target.Id, evidence.EventId, evidence.EvidenceId,
                evidence.PolicyId, evidence.ActorId, target.EffectiveMagicalLevel,
                evidence.OpposingEffectiveMagicalLevel));
        }

        bool suppress = evidence.Outcome == NativeMagicInterferenceOutcome.SuppressOccurrence;
        if (evidence.Outcome is not (NativeMagicInterferenceOutcome.EndOccurrence or NativeMagicInterferenceOutcome.SuppressOccurrence) ||
            evidence.Kind == NativeMagicInterferenceKind.Suppress && !suppress ||
            suppress && (target.OccurrencePhase is not (NativeMagicEffectPhase.Active or NativeMagicEffectPhase.Suppressed) ||
                !Id(evidence.SuppressionId) ||
                evidence.SuppressionExpiresAt is long end && end <= snapshot.Tick))
            return Fail("ineligible", "Outcome is incompatible with the established effect phase.");
        var kind = evidence.Kind switch
        {
            NativeMagicInterferenceKind.Dispel => NativeMagicLifecycleEventKind.Dispel,
            NativeMagicInterferenceKind.Suppress => NativeMagicLifecycleEventKind.Suppress,
            _ => NativeMagicLifecycleEventKind.Oppose
        };
        return new("resolved", OccurrenceEvent: new(evidence.EventId, snapshot.Revision, kind,
            snapshot.Tick, evidence.ActorId, evidence.PolicyId, TargetId: target.Id,
            Disposition: suppress ? NativeMagicDisposition.Suppress : NativeMagicDisposition.Terminate,
            SuppressionId: evidence.SuppressionId, SuppressionExpiresAt: evidence.SuppressionExpiresAt,
            OpposingEffectiveLevel: evidence.OpposingEffectiveMagicalLevel, EvidenceId: evidence.EvidenceId));
    }
}
