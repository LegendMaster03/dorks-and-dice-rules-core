using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCoupDeGraceSave(string EventId, int FortitudeTotal);

/// <summary>One verified automatic critical damage event with optional
/// subsequent Fortitude evidence. The health owner stages all consequences
/// using the same ordinary HP state, never a second attack or damage pool.</summary>
public sealed record NativeCoupDeGraceRequest(NativeVerifiedDamageRequest Damage,
    NativeCoupDeGraceSave? Save = null, string? ZeroConsequenceEventId = null,
    NativeVerifiedSavingThrowRequest? VerifiedSave = null,
    NativeCombatDefeatEvidence? DirectZeroDefeat = null);

public interface INativeCoupDeGraceAuthority : INativeCombatDamageAuthority
{
    /// <summary>Verify exact paid Coup de Grace occurrence, current helpless
    /// target and eligible attack, critical settlement and damage grouping,
    /// actual Fortitude roll and modifiers (if supplied), event ordering and
    /// all survival/defeat exceptions. Verify ordinary mitigated damage is the
    /// applicable 'damage dealt' for this source. The host stages/commits
    /// all consequences, including any event windows and receipts.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health, NativeCoupDeGraceRequest request);
}

public sealed record NativeCoupDeGracePlan(string Status, int? FortitudeDc = null,
    bool? FortitudeSucceeded = null, NativeVerifiedDamagePlan? Damage = null,
    NativeHealthState? Health = null, NativeHealthResult? DirectZero = null,
    string? Reason = null, NativeCombatDefeatEvidence? DirectZeroDefeat = null,
    NativeCombatSurvivalSpend? SurvivalSpend = null);

public static class NativeCoupDeGraceResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCoupDeGracePlan Fail(string status, string reason, int? dc = null) =>
        new(status, dc, Reason: reason);

    public static NativeCoupDeGracePlan Plan(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeCoupDeGraceRequest request, INativeCoupDeGraceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        if (request.DirectZeroDefeat is not null)
            return Fail("adjudication-required", "Use the composed health receiver for survival or defeat consequences.");
        var invalid = Validate(catalog, health, request, authority);
        if (invalid is not null) return invalid;
        var hit = NativeVerifiedCombatDamage.Plan(catalog, health, request.Damage, authority);
        if (hit.Status != "resolved" || hit.Mitigation?.FinalDamage is not int dealt ||
            hit.Health?.State is not { } after)
            return Fail(hit.Status, hit.Reason ?? "Critical damage requires settlement.");

        // Standalone legacy adapter cannot receive the complete zero-HP,
        // defeat, magic and relationship consequences. Use composed receiving.
        if (dealt == 0 || hit.Health.DamagedAtZero || hit.Health.ExcessDamage >= health.MaximumHitPoints)
            return Fail("adjudication-required", "Use composed receiving for exceptional damage.");
        return PlanAfterDamage(catalog, request, authority, hit, after, null);
    }

    internal static NativeCoupDeGracePlan? Validate(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeCoupDeGraceRequest r, INativeCoupDeGraceAuthority authority)
    {
        var saveEventId = r.VerifiedSave?.EventId ?? r.Save?.EventId;
        if (r.Save is not null && r.VerifiedSave is not null)
            return Fail("invalid-input", "Use one Fortitude evidence pathway, not both.");
        if (r.Damage is not { } damage || damage.Origin != NativeDamageOriginKind.AutomaticCriticalAttack ||
            damage.AutomaticCriticalGrant is not { Kind: NativeOffensiveFullTurnKind.CoupDeGrace } grant ||
            ((r.Save is not null || r.VerifiedSave is not null) &&
                (!Id(saveEventId) || saveEventId == damage.EventId || saveEventId == grant.EventId ||
                    saveEventId == damage.CriticalEvidenceId || saveEventId == grant.ProcedureId)) ||
            (r.ZeroConsequenceEventId is not null && (!Id(r.ZeroConsequenceEventId) || saveEventId is null ||
                r.ZeroConsequenceEventId == saveEventId || r.ZeroConsequenceEventId == damage.EventId ||
                r.ZeroConsequenceEventId == grant.EventId || r.ZeroConsequenceEventId == grant.ProcedureId ||
                r.ZeroConsequenceEventId == damage.CriticalEvidenceId)) ||
            r.DirectZeroDefeat is { } defeat && (r.ZeroConsequenceEventId is null || !Id(defeat.EventId) ||
                new[] { damage.EventId, damage.CriticalEvidenceId, grant.EventId, grant.ProcedureId, saveEventId,
                    r.ZeroConsequenceEventId }.Contains(defeat.EventId, StringComparer.Ordinal) ||
                defeat.Kind is not (NativeCombatDefeatKind.DmDefeat or NativeCombatDefeatKind.RelentlessEndurance) ||
                (defeat.Kind == NativeCombatDefeatKind.RelentlessEndurance
                    ? !Id(defeat.SourceOccurrenceId) || defeat.SurvivalUse is null ||
                        new[] { damage.EventId, damage.CriticalEvidenceId, grant.EventId, grant.ProcedureId, saveEventId,
                            r.ZeroConsequenceEventId, defeat.EventId }.Contains(defeat.SourceOccurrenceId, StringComparer.Ordinal)
                    : defeat.SourceOccurrenceId is not null || defeat.SurvivalUse is not null)))
            return Fail("invalid-input", "Exact automatic critical damage and distinct consequence receipts required.");
        return authority.Authorizes(catalog, health, r)
            ? null : Fail("unauthorized", "The exact Coup de Grace and applicable consequences were not verified.");
    }

    // Called only with the internally settled damage and ordinary defeat
    // state. A fatal damage consequence ends the procedure without a
    // fabricated Fortitude roll; immunity/zero-damage cases remain gated.
    internal static NativeCoupDeGracePlan PlanAfterDamage(NativeCatalogSnapshot catalog,
        NativeCoupDeGraceRequest r, INativeCoupDeGraceAuthority authority, NativeVerifiedDamagePlan hit,
        NativeHealthState after, string? zeroConditionOccurrenceId)
    {
        var damage = r.Damage;
        if (hit.Mitigation?.FinalDamage is not int dealt)
            return Fail("invalid-input", "Exact settled damage required.");
        if (after.Dead)
            return r.Save is null && r.VerifiedSave is null && r.ZeroConsequenceEventId is null &&
                r.DirectZeroDefeat is null
                ? new("resolved", Damage: hit, Health: after)
                : Fail("invalid-input", "Fatal damage does not permit a subsequent Fortitude or zero consequence receipt.");
        if (dealt == 0)
            return Fail("adjudication-required", "Coup de Grace immunity and zero-damage cases require their exact ruling.");
        long dcLong = 10L + dealt;
        if (dcLong > int.MaxValue) return Fail("invalid-input", "Fortitude DC exceeds supported range.");
        int dc = (int)dcLong;
        bool success;
        if (r.VerifiedSave is { } verified)
        {
            if (verified.EncounterId != damage.EncounterId || verified.ActorId != damage.TargetId ||
                verified.SourceId != damage.SourceId || verified.SaveId != "fortitude" || verified.Dc != dc)
                return Fail("invalid-input", "Fortitude save must match the exact damage procedure and derived DC.", dc);
            if (authority is not INativeSavingThrowAuthority saveAuthority)
                return Fail("unauthorized", "Shared saving throw authority required.", dc);
            var result = NativeVerifiedSavingThrow.Resolve(catalog, verified, saveAuthority);
            if (result.Status != "resolved" || result.Succeeded is not bool succeeded)
                return Fail(result.Status, result.Reason ?? "Fortitude save unresolved.", dc);
            success = succeeded;
        }
        else if (r.Save is { } external)
        {
            // Existing receipt adapter for independently resolved external
            // saves. INativeCoupDeGraceAuthority must verify exact receipt,
            // Fortitude identity, roll, modifiers, critical scope and DC.
            success = external.FortitudeTotal >= dc;
        }
        else
            return Fail("fortitude-save-required", "Resolve the target's verified Fortitude save.", dc);
        bool needsZero = !success && after.CurrentHitPoints > 0;
        if (needsZero != (r.ZeroConsequenceEventId is not null))
            return Fail("invalid-input", "Supply a distinct direct-zero receipt only when required.", dc);
        NativeHealthResult? zero = null;
        NativeCombatSurvivalSpend? spend = null;
        if (needsZero)
        {
            var command = new NativeHealthCommand(r.ZeroConsequenceEventId!, after.Revision, NativeHealthOperation.ReduceToZero);
            if (r.DirectZeroDefeat is { } defeat)
            {
                if (authority is not INativeCombatRecoveryAuthority recoveryAuthority)
                    return Fail("unauthorized", "Exact direct-zero defeat receiving authority required.", dc);
                var recovery = new NativeCombatRecoveryRequest(damage.EncounterId, damage.TargetId,
                    damage.HealthOwnerId, damage.SourceId, damage.RulesetId, damage.Fingerprint, command,
                    defeat.Kind == NativeCombatDefeatKind.RelentlessEndurance ? null : zeroConditionOccurrenceId,
                    DirectZero: new(damage.AutomaticCriticalGrant!.EventId, (r.VerifiedSave?.EventId ?? r.Save?.EventId)!, defeat));
                var settled = NativeCombatRecoverySettlement.Plan(catalog, after, recovery, recoveryAuthority);
                if (settled.Status != "resolved" || settled.Health is null)
                    return Fail(settled.Status, settled.Reason ?? "Direct-zero defeat rejected.", dc);
                zero = settled.Health;
                spend = settled.SurvivalSpend;
            }
            else
                zero = NativeHealthResolution.Apply(after, command, authority);
            if (zero.Status != "resolved" || zero.State is not { } reduced)
                return Fail(zero.Status, zero.Reason ?? "Direct zero-HP consequence requires settlement.", dc);
            after = reduced;
        }
        return new("resolved", dc, success, hit, after, zero, DirectZeroDefeat: r.DirectZeroDefeat, SurvivalSpend: spend);
    }
}
