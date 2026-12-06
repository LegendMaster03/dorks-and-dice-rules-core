using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCombatDamageBasis { MitigatedDamage, OrdinaryHpLost, TemporaryAndOrdinaryHpLost }
public sealed record NativeDamageAtZeroEvidence(string EventId, string PolicyId, bool Critical);
public sealed record NativeCombatConcentrationCheck(NativeCombatDamageBasis Basis,
    NativeMagicConcentrationDamageEvidence Evidence, NativeVerifiedSavingThrowRequest Save);
public enum NativeCombatDefeatKind { MassiveDamage, Knockout, DmDefeat, RelentlessEndurance }

/// <summary>Distinct consequence receipt. The survival occurrence identifies
/// the actual acquired, available source use; the owning transaction must
/// spend/recharge that existing resource, not create a new ledger.</summary>
public sealed record NativeCombatDefeatEvidence(string EventId, NativeCombatDefeatKind Kind,
    string? SourceOccurrenceId = null, NativeCombatSurvivalUse? SurvivalUse = null);

/// <summary>Existing owner resource snapshot and the verified Origin
/// projection for the actual acquired Relentless Endurance occurrence.
/// No separate combat resource ledger or recovery schedule.</summary>
public sealed record NativeCombatSurvivalUse(string ResourceOwnerId, long ExpectedRevision,
    NativeOriginRestSurvivalProjector.RelentlessEnduranceEffect Grant, NativeResource Resource);

public sealed record NativeCombatSurvivalSpend(string TargetId, string EventId,
    NativeCombatSurvivalUse Before, NativeResourceChange Change);

public interface INativeCombatSurvivalResourceAuthority
{
    // Verify the actual effective Origin/source projection and exact resource
    // binding, current revision and count, entitlement, and non-replay.
    // The final atomic owner must receive the resource replacement along
    // with health, event and all other consequences.
    bool AuthorizesSurvival(NativeCatalogSnapshot catalog, NativeHealthState before,
        NativeCombatDefeatEvidence evidence, NativeCombatSurvivalSpend candidate);
}

internal static class NativeCombatSurvivalResolution
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    internal static NativeCombatSurvivalSpend? Prepare(NativeCatalogSnapshot catalog,
        NativeHealthState before, string targetId, NativeCombatDefeatEvidence evidence, object authority)
    {
        if (evidence.Kind != NativeCombatDefeatKind.RelentlessEndurance ||
            before.Dead || before.CurrentHitPoints <= 0 || !Id(targetId) ||
            evidence.SurvivalUse is not { Grant: { } grant, Resource: { } resource } use ||
            !Id(use.ResourceOwnerId) || use.ExpectedRevision is < 0 or >= long.MaxValue - 1 ||
            !Id(grant.GrantId) || !Id(grant.SourceId) || !Id(grant.OccurrencePath) ||
            grant.GrantId != evidence.SourceOccurrenceId ||
            grant.Trigger != "reduced-to-zero-hit-points-but-not-killed-outright" ||
            grant.HitPointsInstead != 1 || grant.Uses != 1 || grant.Recharge != "long-rest" ||
            !Id(resource.Id) || resource.Maximum != grant.Uses || resource.Recovery != grant.Recharge ||
            resource.SpellLevel is not null || resource.Current is not int current ||
            authority is not INativeCombatSurvivalResourceAuthority resourceAuthority)
            return null;
        var change = NativeResourceResolution.Spend(resource, current, 1);
        if (change.Status != "resolved" || change.Current != 0)
            return null;
        var candidate = new NativeCombatSurvivalSpend(targetId, evidence.EventId, use, change);
        return resourceAuthority.AuthorizesSurvival(catalog, before, evidence, candidate) ? candidate : null;
    }
}

public interface INativeCombatDefeatAuthority
{
    bool AuthorizesDefeat(NativeCatalogSnapshot catalog, NativeHealthState before,
        NativeCombatHealthSettlementRequest request, NativeVerifiedDamagePlan staged,
        NativeCombatDefeatEvidence evidence);
}

public sealed record NativeHealthConditionChange(string TargetId, string ConditionId,
    string SourceOccurrenceId, bool Add);

/// <summary>Explicit ordinary health procedure and exact scoped magical
/// consequences. The authority verifies applicability, not the browser.
/// The magic scope may be character- or encounter-owned.</summary>
public sealed record NativeCombatHealthSettlementRequest(NativeVerifiedDamageRequest Damage,
    string MagicScopeId, long ExpectedMagicRevision,
    IReadOnlyList<NativeCombatConcentrationCheck> Concentration,
    NativeDamageAtZeroEvidence? AtZero = null,
    string? OrdinaryZeroPolicyId = null, string? ZeroConditionOccurrenceId = null,
    NativeCombatDefeatEvidence? Defeat = null);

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
    NativeHealthConditionChange? Condition = null, string? Reason = null,
    NativeCombatDefeatEvidence? Defeat = null, NativeCoupDeGracePlan? CoupDeGrace = null,
    NativeCombatSurvivalSpend? SurvivalSpend = null);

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
        NativeCoupDeGraceRequest? coupRequest)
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
        if ((damage.Origin == NativeDamageOriginKind.AutomaticCriticalAttack) != (coupRequest is not null))
            return Fail("adjudication-required", "Use the specialized automatic-critical procedure and settle its consequences.");
        INativeCoupDeGraceAuthority? coupAuthority = null;
        if (coupRequest is not null)
        {
            if (coupRequest.Damage != damage || authority is not INativeCoupDeGraceAuthority specialized)
                return Fail("unauthorized", "Exact automatic critical and Fortitude receiving authority required.");
            var invalid = NativeCoupDeGraceResolution.Validate(catalog, health, coupRequest, specialized);
            if (invalid is not null) return Fail(invalid.Status, invalid.Reason ?? "Coup de Grace rejected.");
            coupAuthority = specialized;
        }
        if ((r.OrdinaryZeroPolicyId is null) != (r.ZeroConditionOccurrenceId is null) ||
            r.ZeroConditionOccurrenceId is not null && !Id(r.ZeroConditionOccurrenceId))
            return Fail("invalid-input", "Exact ordinary zero-HP condition source required.");

        var staged = NativeVerifiedCombatDamage.Plan(catalog, health, damage, authority);
        if (staged.Status != "resolved" || staged.Health is not { State: { } after } outcome ||
            staged.Mitigation?.FinalDamage is not int dealt)
            return Fail(staged.Status, staged.Reason ?? "Verified damage did not settle.");
        if (outcome.ExcessDamage is not int excess)
            return Fail("invalid-input", "Actual damage excess required.");
        bool massive = excess >= health.MaximumHitPoints;
        bool reachedZero = outcome.ReachedZero;
        if (massive && r.Defeat?.Kind != NativeCombatDefeatKind.MassiveDamage)
            return Fail("adjudication-required", "Massive damage requires its exact defeat receipt.");
        if (r.Defeat is { } defeat)
        {
            if (!Id(defeat.EventId) || !Enum.IsDefined(defeat.Kind) ||
                (defeat.Kind == NativeCombatDefeatKind.RelentlessEndurance
                    ? !Id(defeat.SourceOccurrenceId) || defeat.SurvivalUse is null
                    : defeat.SourceOccurrenceId is not null || defeat.SurvivalUse is not null) ||
                (defeat.Kind switch
                {
                    NativeCombatDefeatKind.MassiveDamage => !massive,
                    NativeCombatDefeatKind.Knockout => massive || !outcome.ReachedZero ||
                        damage.Origin != NativeDamageOriginKind.Attack ||
                        damage.Attack?.AttackKind != "melee" || staged.Attack?.Attack?.Hit != true,
                    NativeCombatDefeatKind.DmDefeat => massive || !(outcome.ReachedZero || outcome.DamagedAtZero),
                    NativeCombatDefeatKind.RelentlessEndurance => massive || !outcome.ReachedZero,
                    _ => true
                }))
                return Fail("ineligible", "Defeat disposition conflicts with actual damage and source eligibility.");
            if (authority is not INativeCombatDefeatAuthority defeatAuthority ||
                !defeatAuthority.AuthorizesDefeat(catalog, health, r, staged, defeat))
                return Fail("unauthorized", "Exact defeat choice, survival entitlement and dependent consequences not verified.");
        }
        bool survival = r.Defeat?.Kind == NativeCombatDefeatKind.RelentlessEndurance;
        NativeCombatSurvivalSpend? survivalSpend = null;
        if (survival)
        {
            survivalSpend = NativeCombatSurvivalResolution.Prepare(catalog, health, damage.TargetId, r.Defeat!, authority);
            if (survivalSpend is null)
                return Fail("survival-resource-unavailable", "Exact acquired survival grant and available resource required.");
        }
        bool fatal = r.Defeat?.Kind is NativeCombatDefeatKind.MassiveDamage or NativeCombatDefeatKind.DmDefeat;
        reachedZero &= !survival;
        if ((r.AtZero is not null) != (outcome.DamagedAtZero && !fatal))
            return Fail("adjudication-required", "Exact applicable damage-at-zero procedure required.");

        // Verify complete consequences against the actual damage candidate
        // before staging any dependent transitions.
        if (!authority.Authorizes(catalog, health, magic, r, staged))
            return Fail("unauthorized", "Exact settlement and applicable consequences were not verified.");

        var receiptIds = new HashSet<string>(StringComparer.Ordinal) { damage.EventId };
        if (damage.Attack is { } attack && !receiptIds.Add(attack.EventId))
            return Fail("invalid-input", "Damage and attack require distinct occurrences.");
        if (damage.AutomaticCriticalGrant is { } automatic &&
            (!receiptIds.Add(automatic.EventId) || !receiptIds.Add(automatic.ProcedureId)))
            return Fail("invalid-input", "Damage and automatic attack require distinct occurrences.");
        if (damage.CriticalEvidenceId is { } critical && !receiptIds.Add(critical))
            return Fail("invalid-input", "Critical evidence must not alias damage or attack.");
        if (r.Defeat is { } consequence)
        {
            if (!receiptIds.Add(consequence.EventId) ||
                consequence.SourceOccurrenceId is { } occurrence &&
                (receiptIds.Contains(occurrence) || occurrence == damage.CriticalEvidenceId))
                return Fail("invalid-input", "Defeat requires a fresh receipt and distinct survival source occurrence.");
            if (after.Revision >= long.MaxValue - 1)
                return Fail("invalid-input", "Health revision exceeds supported range.");
            after = NativeHealthResolution.SettleAuthorizedDefeat(after, consequence.Kind);
            // A replacement is not healing or a completed zero-HP transition.
            // Damage taken still includes the full mitigated damage event.
            if (survival)
            {
                outcome = outcome with { State = after, HitPointsLost = health.CurrentHitPoints - 1,
                    ReachedZero = false };
                staged = staged with { Health = outcome, Triggers = staged.Triggers is { } triggers
                    ? triggers with { OrdinaryHitPointsLost = health.CurrentHitPoints - 1, ReachedZero = false }
                    : null };
            }
        }
        NativeHealthResult? zero = null;
        NativeHealthConditionChange? condition = null;
        if (r.AtZero is { } atZero)
        {
            if (!Id(atZero.EventId) || !receiptIds.Add(atZero.EventId) ||
                damage.Origin is NativeDamageOriginKind.Attack or NativeDamageOriginKind.AutomaticCriticalAttack &&
                atZero.Critical != (damage.AttackDisposition == NativeDamageAttackDisposition.ResolvedCriticalHit))
                return Fail("invalid-input", "Exact separate damage-at-zero receipt and critical status required.");
            zero = NativeHealthResolution.Apply(after, new(atZero.EventId, after.Revision,
                NativeHealthOperation.RecordDamageAtZero, dealt, DeathSavePolicyId: atZero.PolicyId,
                CriticalDamageAtZero: atZero.Critical, DamageAtZeroExcess: excess), authority);
            if (zero.Status != "resolved" || zero.State is not { } settled)
                return Fail(zero.Status, zero.Reason ?? "Damage-at-zero consequence rejected.");
            after = settled;
        }
        NativeCoupDeGracePlan? coup = null;
        if (coupRequest is not null)
        {
            if (survival && coupRequest.DirectZeroDefeat?.Kind == NativeCombatDefeatKind.RelentlessEndurance)
                return Fail("invalid-input", "One Relentless Endurance entitlement cannot replace two reductions in this procedure.");
            foreach (var id in new[] { coupRequest.VerifiedSave?.EventId ?? coupRequest.Save?.EventId,
                coupRequest.ZeroConsequenceEventId, coupRequest.DirectZeroDefeat?.EventId }.Where(x => x is not null))
                if (!receiptIds.Add(id!))
                    return Fail("invalid-input", "Coup de Grace consequences must have distinct receipts.");
            coup = NativeCoupDeGraceResolution.PlanAfterDamage(catalog, coupRequest, coupAuthority!,
                staged, after, r.ZeroConditionOccurrenceId);
            if (coup.Status != "resolved" || coup.Health is null)
                return Fail(coup.Status, coup.Reason ?? "Coup de Grace consequences rejected.");
            after = coup.Health;
            reachedZero |= coup.DirectZero?.ReachedZero == true;
        }
        if ((r.OrdinaryZeroPolicyId is not null) != reachedZero)
            return Fail("adjudication-required", "Exact applicable zero-HP procedure required.");
        if (reachedZero && r.OrdinaryZeroPolicyId != NativeHealthResolution.OrdinaryDeathSavePolicy)
            return Fail("unsupported-policy", "Ordinary zero-HP condition policy required.");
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
        if (r.Defeat?.SourceOccurrenceId is { } sourceOccurrence && receiptIds.Contains(sourceOccurrence) ||
            coupRequest?.DirectZeroDefeat?.SourceOccurrenceId is { } directOccurrence && receiptIds.Contains(directOccurrence))
            return Fail("invalid-input", "Survival source occurrence cannot alias a new receipt.");
        return new("resolved", after, nextMagic, staged, zero, condition,
            Defeat: r.Defeat ?? coup?.DirectZeroDefeat, CoupDeGrace: coup,
            SurvivalSpend: survivalSpend ?? coup?.SurvivalSpend);
    }
}
