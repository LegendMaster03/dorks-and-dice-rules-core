namespace RulesCore.Mechanics;

/// <summary>Bounded configurable floor(damage/divisor), minimum, optional cap.
/// No default rule, save identity, damage basis or formula is selected. The
/// authority must verify the actual approved policy and actual damage basis.</summary>
public sealed record NativeMagicConcentrationDamagePolicy(string RuleId,
    string SavingThrowId, string DamageBasisId, int Divisor, int MinimumDc, int? MaximumDc);

public sealed record NativeMagicConcentrationCheckQuote(string Status, int? Dc = null,
    string? SavingThrowId = null, string? Reason = null);

public sealed record NativeMagicConcentrationDamageEvidence(string EventId, string EvidenceId,
    string OccurrenceId, string MaintenanceId, string MaintainerId,
    string DamageEventId, int Damage, NativeMagicConcentrationDamagePolicy Policy,
    string SaveEventId, string SaveIdentity, int SaveDc, bool SaveSucceeded);

public interface INativeMagicConcentrationAuthority
{
    bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicConcentrationDamageEvidence evidence);
}

public sealed record NativeMagicConcentrationPlan(string Status, NativeMagicLifecycleEvent? Event = null,
    string? Reason = null);

/// <summary>Damage formula adapter and exact save evidence bridge. Does not
/// implement roll modes, criticals, or the native saving throw calculation.
/// Does not decide which damage qualifies, which save is used, or whether
/// any particular spell requires this check.</summary>
public static class NativeMagicConcentration
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;

    public static NativeMagicConcentrationCheckQuote Quote(NativeMagicConcentrationDamagePolicy policy, int damage)
    {
        if (policy is null || !Id(policy.RuleId) || !Id(policy.SavingThrowId) ||
            !Id(policy.DamageBasisId) || policy.Divisor is < 1 or > 1000 ||
            policy.MinimumDc is < 0 or > 1000 || policy.MaximumDc is < 0 or > 1000 ||
            policy.MaximumDc is int cap && cap < policy.MinimumDc ||
            damage is < 1 or > 1_000_000)
            return new("unsupported-policy", Reason: "No supported explicit damage-check policy or damage basis.");
        int dc = Math.Max(policy.MinimumDc, damage / policy.Divisor);
        if (policy.MaximumDc is int max) dc = Math.Min(dc, max);
        return new("resolved", dc, policy.SavingThrowId);
    }

    public static NativeMagicConcentrationPlan Plan(NativeMagicLifecycleSnapshot snapshot,
        NativeMagicConcentrationDamageEvidence evidence, INativeMagicConcentrationAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(authority);
        NativeMagicConcentrationPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!Id(evidence.EventId) || !Id(evidence.EvidenceId) || !Id(evidence.DamageEventId) ||
            !Id(evidence.SaveEventId) || !Id(evidence.OccurrenceId) || !Id(evidence.MaintenanceId) ||
            !Id(evidence.MaintainerId) || !Id(evidence.SaveIdentity) || snapshot.Occurrences is null)
            return Fail("invalid-input", "Exact occurrence, damage event and resolved save evidence required.");
        var quote = Quote(evidence.Policy, evidence.Damage);
        if (quote.Status != "resolved")
            return Fail("unsupported-policy", quote.Reason!);
        var matches = snapshot.Occurrences.Where(o => o.Id == evidence.OccurrenceId).ToArray();
        if (matches.Length != 1 || matches[0].Phase == NativeMagicEffectPhase.Terminated ||
            !matches[0].Maintenance.Any(m => m.Id == evidence.MaintenanceId &&
                m.Kind == NativeMagicMaintenanceKind.Concentration &&
                m.ResponsibleActorId == evidence.MaintainerId))
            return Fail("ineligible", "Exact current concentration commitment required.");
        if (evidence.SaveIdentity != quote.SavingThrowId || evidence.SaveDc != quote.Dc)
            return Fail("invalid-input", "Save identity or DC does not match the resolved policy.");
        if (!authority.Authorizes(snapshot, evidence))
            return Fail("unauthorized", "Current commitment, actual damage, rule and save result must be independently verified.");
        return new("resolved", new(evidence.EventId, snapshot.Revision, NativeMagicLifecycleEventKind.Damage,
            snapshot.Tick, evidence.MaintainerId, evidence.Policy.RuleId, TargetId: evidence.OccurrenceId,
            Disposition: evidence.SaveSucceeded ? NativeMagicDisposition.Preserve : NativeMagicDisposition.Terminate,
            MaintenanceId: evidence.MaintenanceId, EvidenceId: evidence.EvidenceId));
    }
}
