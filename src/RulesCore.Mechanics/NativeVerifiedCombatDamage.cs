using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeDamageOriginKind { Attack, Other, AutomaticCriticalAttack }
public enum NativeDamageAttackDisposition { OrdinaryHit, OrdinaryMiss, ResolvedCriticalHit, ResolvedCriticalMiss }

/// <summary>One verified damage event. The legacy fields describe a single
/// effective group. Typed groups combine only contributions of this event;
/// ApplicableDamageReduction then represents once-per-event general DR.
/// All facts are source-filtered by the owner, not client entitlements.</summary>
public sealed record NativeVerifiedDamageRequest(string EncounterId, string EventId,
    string SourceId, string TargetId, string HealthOwnerId, long ExpectedHealthRevision,
    string RulesetId, string Fingerprint, NativeDamageOriginKind Origin,
    int IncomingDamage, int DamageModificationPercent = 0,
    IReadOnlyList<int>? ApplicableDamageReduction = null,
    NativeVerifiedCombatAttackRequest? Attack = null,
    NativeDamageAttackDisposition? AttackDisposition = null,
    string? CriticalEvidenceId = null, NativeOffensiveAttackGrant? AutomaticCriticalGrant = null,
    NativeDefensiveEffectGrant? DefensiveDamageGrant = null,
    IReadOnlyList<NativeCombatDamageGroup>? DamageGroups = null, string? DefensiveGroupId = null,
    NativeTypedCriticalDamage? TypedCritical = null,
    IReadOnlyList<IReadOnlyList<int>>? ContextualProfileRolls = null,
    NativeCriticalChainRequest? CriticalChain = null,
    NativeVerifiedDefensiveBypass? DefensiveBypass = null,
    NativeCreatureDamageTargetScope? CreatureDefenseTarget = null);

// Preserve the original settled response grant. A bypass is a separate
// hit-scoped receipt, not a reduced or reissued defensive grant.
public sealed record NativeVerifiedDefensiveBypass(string RiderEventId, Guid OperationId,
    string DefensiveSettlementEvidenceId, int Amount);

public interface INativeDefensiveBypassAuthority : INativeCombatDamageAuthority
{
    // Verify the original full mitigation, actual acquired rider and
    // exact once-only allocation including all other bypassed flat DR.
    bool AuthorizesDefensiveBypass(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request, NativeVerifiedDefensiveBypass bypass);
}

public interface INativeCombatDamageAuthority : INativeCombatAttackAuthority, INativeHealthAuthority
{
    /// <summary>Verify actual current health owner/target mapping, event and
    /// source identity, non-replay, actual damage dice and typed grouping,
    /// percentage and applicable non-bypassed DR (excluding separately supplied
    /// defensive grant), exact settled defensive damage grant, applicable grouping,
    /// eligibility, suppression, stacking and non-replay, exact
    /// attack settlement and any critical outcome evidence (including exact paid
    /// automatic-critical constituent grant, actual eligible attack and current
    /// helplessness, applicable critical formula and no fabricated natural die). The ordinary HP
    /// pathway must be applicable to this target. Commit all staged transitions
    /// (including zero-HP and damage-triggered consequences) atomically.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health, NativeVerifiedDamageRequest request);
}

/// <summary>New typed receiving requires explicit owner support. An existing
/// single-group authority does not automatically authorize mixed damage.</summary>
public interface INativeGroupedCombatDamageAuthority : INativeCombatDamageAuthority
{
    bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation,
        NativeTypedCriticalResult? critical);
}

public sealed record NativeCombatDamageTriggers(bool SuccessfulHit, bool DamagingHit,
    bool DamageTaken, int OrdinaryHitPointsLost, int TemporaryHitPointsLost,
    bool ReachedZero, bool DamagedAtZero);

public sealed record NativeVerifiedDamagePlan(string Status,
    NativeVerifiedCombatAttackResult? Attack = null,
    NativeCombatDamageResult? Mitigation = null, NativeHealthResult? Health = null,
    string? Reason = null, NativeGroupedCombatDamageResult? GroupedMitigation = null,
    NativeCombatDamageTriggers? Triggers = null,
    IReadOnlyList<NativeCombatExecutionRevision>? DefenseReadRevisions = null);

/// <summary>Links the existing attack, mitigation and health evaluators.
/// No critical arithmetic, fractional rounding, death, or automatic spillover
/// into a different vitality pool is invented.</summary>
public static class NativeVerifiedCombatDamage
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    public static NativeVerifiedDamagePlan Plan(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request, INativeCombatDamageAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return new("ruleset-version-mismatch", Reason: "Current native catalog required.");
        if (!NativeHealthResolution.Valid(health) || !Id(r.EncounterId) || !Id(r.EventId) ||
            !Id(r.SourceId) || !Id(r.TargetId) || !Id(r.HealthOwnerId) ||
            r.HealthOwnerId != health.OwnerId || !Enum.IsDefined(r.Origin) ||
            r.IncomingDamage < 0 || r.DamageModificationPercent is < -100 or > 100 ||
            r.CriticalEvidenceId is not null && (r.CriticalEvidenceId == r.EventId ||
                r.CriticalEvidenceId == r.Attack?.EventId || r.CriticalEvidenceId == r.AutomaticCriticalGrant?.EventId) ||
            (r.DamageGroups is null
                ? r.DefensiveGroupId is not null || r.TypedCritical is not null || r.CriticalChain is not null
                : r.DamageModificationPercent != 0 ||
                  (r.DefensiveDamageGrant is null) != (r.DefensiveGroupId is null) ||
                  (r.AttackDisposition == NativeDamageAttackDisposition.ResolvedCriticalHit) != (r.TypedCritical is not null) ||
                  (r.Attack is not null && r.TypedCritical is not null) != (r.CriticalChain is not null)) ||
            (r.ApplicableDamageReduction?.Count ?? 0) > 100 ||
            (r.ApplicableDamageReduction?.Any(v => v < 0) ?? false) ||
            (r.Origin switch
            {
                NativeDamageOriginKind.Attack => r.Attack is null || r.AttackDisposition is not { } d ||
                    !Enum.IsDefined(d) || r.AutomaticCriticalGrant is not null,
                NativeDamageOriginKind.AutomaticCriticalAttack =>
                    r.Attack is not null || r.AttackDisposition != NativeDamageAttackDisposition.ResolvedCriticalHit ||
                    !Id(r.CriticalEvidenceId) || r.AutomaticCriticalGrant is not { } g ||
                    !NativeOffensiveFullTurn.ValidGrant(g) || g.Kind != NativeOffensiveFullTurnKind.CoupDeGrace ||
                    g.EncounterId != r.EncounterId || g.SourceId != r.SourceId || g.TargetId != r.TargetId ||
                    g.EventId == r.EventId,
                _ => r.Attack is not null || r.AttackDisposition is not null ||
                    r.CriticalEvidenceId is not null || r.AutomaticCriticalGrant is not null
            }))
            return new("invalid-input", Reason: "Invalid damage source, target, health owner or attack evidence.");
        if (r.ExpectedHealthRevision != health.Revision)
            return new("stale-revision", Reason: "Current health state changed.");
        if (r.Attack is { } a &&
            (a.EncounterId != r.EncounterId || a.DefenderId != r.TargetId || a.SourceId != r.SourceId ||
             a.RulesetId != r.RulesetId || a.Fingerprint != r.Fingerprint ||
             (r.AttackDisposition is NativeDamageAttackDisposition.ResolvedCriticalHit or NativeDamageAttackDisposition.ResolvedCriticalMiss
                ? !Id(r.CriticalEvidenceId) : r.CriticalEvidenceId is not null)))
            return new("invalid-input", Reason: "Damage must refer to the exact attack and applicable critical evidence.");
        if (r.DefensiveDamageGrant is { } defense && (!NativeDefensiveResponseResolution.ValidGrant(defense) ||
            defense.Kind != NativeDefensiveEffectKind.FlatDamageReduction ||
            r.Origin is not (NativeDamageOriginKind.Attack or NativeDamageOriginKind.AutomaticCriticalAttack) ||
            defense.EncounterId != r.EncounterId ||
            defense.AttackEventId != (r.Attack?.EventId ?? r.AutomaticCriticalGrant?.EventId) ||
            defense.AttackerId != (r.Attack?.AttackerId ?? r.AutomaticCriticalGrant?.ActorId) ||
            defense.ProtectedTargetId != r.TargetId || defense.DamageEventId != r.EventId ||
            (r.DamageGroups is null && (r.ApplicableDamageReduction?.Count ?? 0) >= 100)))
            return new("invalid-input", Reason: "Defensive mitigation must match the exact grouped attack damage.");
        if (r.DefensiveBypass is { } bypass)
        {
            if (r.DefensiveDamageGrant is not { } originalDefense ||
                r.Origin != NativeDamageOriginKind.Attack ||
                r.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
                bypass.Amount is < 1 or > 3 || bypass.Amount > originalDefense.Amount ||
                bypass.DefensiveSettlementEvidenceId != originalDefense.SettlementEvidenceId ||
                !Id(bypass.RiderEventId) || bypass.OperationId == Guid.Empty ||
                new[] { r.EventId, r.Attack!.EventId, originalDefense.ResponseEventId,
                    originalDefense.SettlementEvidenceId }.Contains(bypass.RiderEventId, StringComparer.Ordinal))
                return new("invalid-input", Reason: "Exact original defensive grant and distinct hit-scoped bypass required.");
            if (authority is not INativeDefensiveBypassAuthority bypassAuthority ||
                !bypassAuthority.AuthorizesDefensiveBypass(catalog, health, r, bypass))
                return new("unauthorized", Reason: "Actual defensive bypass allocation not verified.");
        }
        if (!authority.Authorizes(catalog, health, r))
            return new("unauthorized", Reason: "Exact current damage source and settlement not verified.");

        NativeVerifiedCombatAttackResult? attack = null;
        if (r.Attack is not null)
        {
            attack = NativeVerifiedCombatAttack.Resolve(catalog, r.Attack, authority);
            if (attack.Status == "resolved" && attack.Attack?.Hit is bool hit)
            {
                if (r.AttackDisposition != (hit ? NativeDamageAttackDisposition.OrdinaryHit :
                    NativeDamageAttackDisposition.OrdinaryMiss))
                    return new("invalid-input", attack, Reason: "Claimed disposition conflicts with resolved attack.");
                if (!hit)
                    return new("miss", attack, Reason: "An ordinary miss does not authorize this damage.");
            }
            else if (attack.Status == "critical-resolution-required")
            {
                if (r.AttackDisposition == NativeDamageAttackDisposition.ResolvedCriticalMiss &&
                    attack.Attack?.Hit == false)
                    return new("miss", attack, Reason: "Critical failure does not authorize damage to this target.");
                if (r.AttackDisposition != NativeDamageAttackDisposition.ResolvedCriticalHit ||
                    attack.Attack?.Hit != true)
                    return new("critical-resolution-required", attack,
                        Reason: "Resolve the applicable critical outcome before damage.");
            }
            else
                return new(attack.Status, attack, Reason: attack.Reason);
        }

        var profile = r.Attack?.ContextualProfile;
        if (profile is null && r.Attack?.Training.Kind is
            NativeCombatAttackSourceKind.Unarmed or NativeCombatAttackSourceKind.Natural)
            return new("profile-required", attack, Reason: "Exact damaging anatomical profile required.");
        if (profile is null && r.ContextualProfileRolls is not null ||
            profile is not null && (r.DamageGroups is null ||
                (r.TypedCritical is null) != (r.ContextualProfileRolls is not null)))
            return new("invalid-input", attack, Reason: "Contextual damage needs exact typed profile rolls or critical dice.");
        if (profile is not null && profile.DamageDice.Count == 0)
            return new("no-damage", attack, Reason: "Non-damaging contact does not authorize a damage event.");

        // The actual target owner opts in to canonical creature defense
        // receiving. Legacy requests retain their previously verified
        // source-filtered mitigation; an opted-in target cannot omit scope.
        var nativeDefense = NativeCreatureDamageDefenses.Receive(catalog, health, r, authority);
        if (nativeDefense.Status != "resolved")
            return new(nativeDefense.Status, attack, Reason: nativeDefense.Reason);
        // Temporary spell-granted traits are independently restored from
        // the existing magical lifecycle, not the permanent acquisition list.
        var magicDefense = NativeMagicTraitDamageReceiving.Receive(catalog, health, r,
            nativeDefense.Groups ?? r.DamageGroups, nativeDefense.Revisions, authority);
        if (magicDefense.Status != "resolved")
            return new(magicDefense.Status, attack, Reason: magicDefense.Reason);
        // Outgoing per-instance modifiers see the already composed target
        // defenses. They do not mutate the target's grants, health or pools.
        var outgoing = NativeOutgoingTraitDamageReceiving.Receive(catalog, health, r,
            magicDefense.Groups ?? r.DamageGroups, magicDefense.Revisions, authority);
        if (outgoing.Status != "resolved")
            return new(outgoing.Status, attack, Reason: outgoing.Reason);
        NativeCombatDamageResult mitigation;
        NativeGroupedCombatDamageResult? grouped = null;
        if (r.DamageGroups is { } groups)
        {
            NativeTypedCriticalResult? critical = null;
            if (r.TypedCritical is { } composition)
            {
                if (r.Attack is { } originating && (attack is null ||
                    !NativeTypedCriticalResolution.MatchesAttackCritical(originating, attack, r.CriticalChain, composition, authority)))
                    return new("invalid-input", attack, Reason: "Critical tier must match the verified originating attack and actual escalation dice.");
                critical = NativeTypedCriticalResolution.Resolve(composition);
                if (!NativeTypedCriticalResolution.MatchesDamageGroups(critical, groups))
                    return new("invalid-input", attack, Reason: "Typed critical dice must match the exact originating damage groups.");
            }
            grouped = NativeGroupedCombatDamage.Resolve(outgoing.Groups ?? groups, r.ApplicableDamageReduction,
                r.DefensiveGroupId, (r.DefensiveDamageGrant?.Amount ?? 0) - (r.DefensiveBypass?.Amount ?? 0));
            if (grouped.Status != "resolved" || grouped.IncomingDamage != r.IncomingDamage ||
                grouped.ModifiedDamage is not int modified || grouped.FinalDamage is not int final)
                return new("invalid-input", attack, Reason: grouped.Reason ?? "Incoming damage must match grouped totals.");
            if (profile is not null && (r.TypedCritical is { } criticalProfile
                ? !NativeContextualAttackProfiles.MatchesCriticalDamage(profile, criticalProfile)
                : !NativeContextualAttackProfiles.MatchesOrdinaryDamage(profile, r.ContextualProfileRolls, groups)))
                return new("invalid-input", attack, Reason: "Damage components do not match the verified contextual profile.");
            if (authority is not INativeGroupedCombatDamageAuthority groupedAuthority ||
                !groupedAuthority.AuthorizesGroupedDamage(catalog, health, r, grouped, critical))
                return new("unauthorized", attack, Reason: "Exact typed damage, dice, mitigation and scoped grants not verified.");
            mitigation = new("resolved", ModifiedDamage: modified,
                AppliedDamageReduction: modified - final, FinalDamage: final);
        }
        else
        {
            IReadOnlyList<int>? reductions = r.ApplicableDamageReduction;
            if (r.DefensiveDamageGrant is { } reduction)
                reductions = (reductions ?? []).Append(reduction.Amount - (r.DefensiveBypass?.Amount ?? 0)).ToArray();
            mitigation = NativeCombatDamageResolver.Resolve(new(r.RulesetId, r.Fingerprint,
                r.IncomingDamage, r.DamageModificationPercent, reductions));
        }
        if (mitigation.Status != "resolved" || mitigation.FinalDamage is not int damage)
            return new(mitigation.Status, attack, mitigation, Reason: mitigation.Reason);

        // No preview HP proposal: the shared health owner applies the
        // actual temporary HP grant and reports exact zero-HP handoffs.
        var applied = NativeHealthResolution.Apply(health, new(r.EventId, health.Revision,
            NativeHealthOperation.ApplyDamage, damage), authority);
        if (applied.Status != "resolved")
            return new(applied.Status, attack, mitigation, Reason: applied.Reason);
        bool successfulHit = r.Origin == NativeDamageOriginKind.AutomaticCriticalAttack || attack?.Attack?.Hit == true;
        var triggers = new NativeCombatDamageTriggers(successfulHit, successfulHit && damage > 0,
            damage > 0, applied.HitPointsLost ?? 0, applied.TemporaryHitPointsLost ?? 0,
            applied.ReachedZero, applied.DamagedAtZero);
        return new("resolved", attack, mitigation, applied, GroupedMitigation: grouped, Triggers: triggers,
            DefenseReadRevisions: outgoing.Revisions);
    }
}
