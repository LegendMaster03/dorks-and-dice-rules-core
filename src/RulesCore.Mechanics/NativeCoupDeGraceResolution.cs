using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCoupDeGraceSave(string EventId, int FortitudeTotal);

/// <summary>One verified automatic critical damage event with optional
/// subsequent Fortitude evidence. The health owner stages all consequences
/// using the same ordinary HP state, never a second attack or damage pool.</summary>
public sealed record NativeCoupDeGraceRequest(NativeVerifiedDamageRequest Damage,
    NativeCoupDeGraceSave? Save = null, string? ZeroConsequenceEventId = null,
    NativeVerifiedSavingThrowRequest? VerifiedSave = null);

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
    string? Reason = null);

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
        var r = request;
        var saveEventId = r.VerifiedSave?.EventId ?? r.Save?.EventId;
        if (r.Save is not null && r.VerifiedSave is not null)
            return Fail("invalid-input", "Use one Fortitude evidence pathway, not both.");
        if (r.Damage is not { } damage || damage.Origin != NativeDamageOriginKind.AutomaticCriticalAttack ||
            damage.AutomaticCriticalGrant is not { Kind: NativeOffensiveFullTurnKind.CoupDeGrace } grant ||
            ((r.Save is not null || r.VerifiedSave is not null) &&
                (!Id(saveEventId) || saveEventId == damage.EventId || saveEventId == grant.EventId)) ||
            (r.ZeroConsequenceEventId is not null && (!Id(r.ZeroConsequenceEventId) || saveEventId is null ||
                r.ZeroConsequenceEventId == saveEventId || r.ZeroConsequenceEventId == damage.EventId ||
                r.ZeroConsequenceEventId == grant.EventId)))
            return Fail("invalid-input", "Exact automatic critical damage and distinct consequence receipts required.");
        if (!authority.Authorizes(catalog, health, r))
            return Fail("unauthorized", "The exact Coup de Grace and applicable consequences were not verified.");

        var hit = NativeVerifiedCombatDamage.Plan(catalog, health, damage, authority);
        if (hit.Status != "resolved" || hit.Mitigation?.FinalDamage is not int dealt ||
            hit.Health?.State is not { } after)
            return Fail(hit.Status, hit.Reason ?? "Critical damage requires settlement.");

        // No default ruling for immunity/zero damage, massive damage, or
        // special survival/alternative vitality. The owner must adjudicate
        // the applicable consequences before an ordinary save is settled.
        if (dealt == 0 || hit.Health.DamagedAtZero || hit.Health.ExcessDamage >= health.MaximumHitPoints)
            return Fail("adjudication-required", "Resolve exceptional zero/massive damage or damage-at-zero consequences.");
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
        if (needsZero)
        {
            zero = NativeHealthResolution.Apply(after,
                new(r.ZeroConsequenceEventId!, after.Revision, NativeHealthOperation.ReduceToZero), authority);
            if (zero.Status != "resolved" || zero.State is not { } reduced)
                return Fail(zero.Status, zero.Reason ?? "Direct zero-HP consequence requires settlement.", dc);
            after = reduced;
        }
        return new("resolved", dc, success, hit, after, zero);
    }
}
