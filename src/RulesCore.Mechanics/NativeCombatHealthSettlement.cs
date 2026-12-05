using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCombatDamageBasis { MitigatedDamage, OrdinaryHpLost, TemporaryAndOrdinaryHpLost }
public sealed record NativeDamageAtZeroEvidence(string EventId, string PolicyId, bool Critical);
public sealed record NativeCombatConcentrationCheck(NativeCombatDamageBasis Basis,
    NativeMagicConcentrationDamageEvidence Evidence, NativeVerifiedSavingThrowRequest Save);
public sealed record NativeHealthConditionChange(string TargetId, string ConditionId,
    string SourceOccurrenceId, bool Add);

/// <summary>Explicit ordinary health procedure and exact scoped magical
/// consequences. The authority verifies applicability, not the browser.
/// The magic scope may be character- or encounter-owned.</summary>
public sealed record NativeCombatHealthSettlementRequest(NativeVerifiedDamageRequest Damage,
    string MagicScopeId, long ExpectedMagicRevision,
    IReadOnlyList<NativeCombatConcentrationCheck> Concentration,
    NativeDamageAtZeroEvidence? AtZero = null,
    string? OrdinaryZeroPolicyId = null, string? ZeroConditionOccurrenceId = null);

public interface INativeCombatHealthSettlementAuthority : INativeCombatDamageAuthority,
    INativeMagicConcentrationAuthority, INativeMagicalLifecycleAuthority, INativeSavingThrowAuthority
{
    /// <summary>Verify current magic scope and target/maintainer mapping,
    /// exact source, ordinary HP policy, all damage/condition/maintenance
    /// consequences, complete applicable check coverage, unique receipts,
    /// critical status and any special survival/defeat exceptions.
    /// No unresolved consequence may be omitted to obtain a resolved plan.
    /// Condition on-apply and dependent transitions remain with their owner.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeMagicLifecycleSnapshot magic, NativeCombatHealthSettlementRequest request,
        NativeVerifiedDamagePlan damage);
}

public sealed record NativeCombatHealthSettlementPlan(string Status,
    NativeHealthState? Health = null, NativeMagicLifecycleSnapshot? Magic = null,
    NativeVerifiedDamagePlan? Damage = null, NativeHealthResult? ZeroConsequence = null,
    NativeHealthConditionChange? Condition = null, string? Reason = null);

/// <summary>Ordinary damage settlement candidate. No new HP or magic store,
/// automatic concentration formula, exceptional survival or defeat ruling.</summary>
public static class NativeCombatHealthSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatHealthSettlementPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCombatHealthSettlementPlan PlanDamage(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeCombatHealthSettlementRequest request, INativeCombatHealthSettlementAuthority authority) =>
        PlanCore(catalog, health, magic, request, authority, null);

    // Only the exact specialized execution coordinator can supply an
    // internally computed Coup de Grace plan. No public bypass of ordinary
    // damage eligibility, and no recomputation of the actual damage.
    internal static NativeCombatHealthSettlementPlan PlanCore(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeCombatHealthSettlementRequest request, INativeCombatHealthSettlementAuthority authority,
        NativeCoupDeGracePlan? coup)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.Damage is not { } damage || !Id(r.MagicScopeId) || magic.ScopeId != r.MagicScopeId ||
            r.Concentration is null || r.Concentration.Count > 1000 || !NativeMagicalPersistence.Valid(magic))
            return Fail("invalid-input", "Exact damage and current magical scope required.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current magical ruleset required.");
        if (r.ExpectedMagicRevision != magic.Revision || damage.ExpectedHealthRevision != health.Revision)
            return Fail("stale-revision", "Health or magical scope changed.");
        if ((damage.Origin == NativeDamageOriginKind.AutomaticCriticalAttack) != (coup is not null))
            return Fail("adjudication-required", "Use the specialized automatic-critical procedure and settle its consequences.");
        if (coup is not null && (coup.Status != "resolved" || coup.Health is null || coup.Damage is null))
            return Fail("adjudication-required", "Exact settled automatic critical and Fortitude consequences required.");
        if ((r.OrdinaryZeroPolicyId is null) != (r.ZeroConditionOccurrenceId is null) ||
            r.ZeroConditionOccurrenceId is not null && !Id(r.ZeroConditionOccurrenceId))
            return Fail("invalid-input", "Exact ordinary zero-HP condition source required.");

        var staged = coup?.Damage ?? NativeVerifiedCombatDamage.Plan(catalog, health, damage, authority);
        if (staged.Status != "resolved" || staged.Health is not { State: { } after } outcome ||
            staged.Mitigation?.FinalDamage is not int dealt)
            return Fail(staged.Status, staged.Reason ?? "Verified damage did not settle.");
        if (outcome.ExcessDamage >= health.MaximumHitPoints ||
            outcome.DamagedAtZero && dealt >= health.MaximumHitPoints)
            return Fail("adjudication-required", "Massive damage or exceptional defeat requires settlement.");
        bool reachedZero = outcome.ReachedZero || coup?.DirectZero?.ReachedZero == true;
        if ((r.AtZero is not null) != outcome.DamagedAtZero ||
            (r.OrdinaryZeroPolicyId is not null) != reachedZero)
            return Fail("adjudication-required", "Exact applicable zero-HP procedure required.");
        if (reachedZero && r.OrdinaryZeroPolicyId != NativeHealthResolution.OrdinaryDeathSavePolicy)
            return Fail("unsupported-policy", "Ordinary zero-HP condition policy required.");
        if (outcome.DamagedAtZero && outcome.ExcessDamage == 0)
            return Fail("adjudication-required", "Damage fully absorbed at zero HP requires an explicit trigger ruling.");

        // Verify complete consequences against the actual damage candidate
        // before staging any dependent transitions.
        if (!authority.Authorizes(catalog, health, magic, r, staged))
            return Fail("unauthorized", "Exact settlement and applicable consequences were not verified.");

        var receiptIds = new HashSet<string>(StringComparer.Ordinal) { damage.EventId };
        if (damage.Attack is { } attack && !receiptIds.Add(attack.EventId))
            return Fail("invalid-input", "Damage and attack require distinct occurrences.");
        NativeHealthResult? zero = null;
        NativeHealthConditionChange? condition = null;
        if (r.AtZero is { } atZero)
        {
            if (!Id(atZero.EventId) || !receiptIds.Add(atZero.EventId) ||
                damage.Origin == NativeDamageOriginKind.Attack &&
                atZero.Critical != (damage.AttackDisposition == NativeDamageAttackDisposition.ResolvedCriticalHit))
                return Fail("invalid-input", "Exact separate damage-at-zero receipt and critical status required.");
            zero = NativeHealthResolution.Apply(after, new(atZero.EventId, after.Revision,
                NativeHealthOperation.RecordDamageAtZero, dealt, DeathSavePolicyId: atZero.PolicyId,
                CriticalDamageAtZero: atZero.Critical), authority);
            if (zero.Status != "resolved" || zero.State is not { } settled)
                return Fail(zero.Status, zero.Reason ?? "Damage-at-zero consequence rejected.");
            after = settled;
        }
        if (reachedZero)
            condition = new(damage.TargetId, "condition.unconscious", r.ZeroConditionOccurrenceId!, true);

        var nextMagic = magic;
        var commitments = new HashSet<(string, string)>();
        foreach (var check in r.Concentration)
        {
            if (check is null || check.Evidence is not { } evidence ||
                !Id(evidence.EventId) || !Id(evidence.SaveEventId) ||
                evidence.DamageEventId != damage.EventId || evidence.MaintainerId != damage.TargetId ||
                !receiptIds.Add(evidence.EventId) || !receiptIds.Add(evidence.SaveEventId) ||
                !commitments.Add((evidence.OccurrenceId, evidence.MaintenanceId)))
                return Fail("invalid-input", "Exact distinct damage-triggered concentration and save receipts required.");
            int? basis = check.Basis switch
            {
                NativeCombatDamageBasis.MitigatedDamage => dealt,
                NativeCombatDamageBasis.OrdinaryHpLost => outcome.HitPointsLost,
                NativeCombatDamageBasis.TemporaryAndOrdinaryHpLost =>
                    outcome.HitPointsLost + outcome.TemporaryHitPointsLost,
                _ => null
            };
            if (basis is not > 0 || evidence.Damage != basis)
                return Fail("invalid-input", "Damage basis must match the verified settlement.");
            // Bind the calculation to the actual damage, policy and save
            // receipt, rather than accepting a separately asserted result.
            if (check.Save is not { } save || evidence.Policy is not { } policy ||
                save.EncounterId != damage.EncounterId || save.EventId != evidence.SaveEventId ||
                save.ActorId != evidence.MaintainerId || save.SourceId != policy.RuleId ||
                save.SaveId != evidence.SaveIdentity || save.Dc != evidence.SaveDc)
                return Fail("invalid-input", "Concentration requires the exact linked saving throw.");
            var quote = NativeMagicConcentration.Quote(policy, basis.Value);
            if (quote.Status != "resolved")
                return Fail(quote.Status, quote.Reason ?? "Concentration policy unresolved.");
            if (save.SaveId != quote.SavingThrowId || save.Dc != quote.Dc)
                return Fail("invalid-input", "Save identity and DC must match the damage policy.");
            var resolvedSave = NativeVerifiedSavingThrow.Resolve(catalog, save, authority);
            if (resolvedSave.Status != "resolved" || resolvedSave.Succeeded is not bool succeeded)
                return Fail(resolvedSave.Status, resolvedSave.Reason ?? "Concentration save unresolved.");
            if (evidence.SaveSucceeded != succeeded)
                return Fail("invalid-input", "Concentration evidence contradicts the verified save.");
            var concentration = NativeMagicConcentration.Plan(nextMagic, evidence, authority);
            if (concentration.Status != "resolved" || concentration.Event is not { } lifecycle)
                return Fail(concentration.Status, concentration.Reason ?? "Concentration settlement rejected.");
            var effect = NativeMagicalPersistence.Plan(nextMagic, lifecycle, authority);
            if (effect.Status != "resolved" || effect.Snapshot is not { } next)
                return Fail(effect.Status, effect.Reason ?? "Magical maintenance rejected.");
            nextMagic = next;
        }

        // Direct reduction is not damage. All concentration basis and
        // mitigation above use the original damage outcome exclusively.
        return new("resolved", coup?.Health ?? after, nextMagic, staged, zero, condition);
    }
}
