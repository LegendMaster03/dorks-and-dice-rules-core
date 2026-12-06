using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One ordinary recovery or death-save event. The boundary receipt
/// identifies the actual eligible logical start, not a second turn refresh.
/// The zero condition occurrence identifies only the ordinary HP-derived
/// Unconscious grant, never all sources of unconsciousness.</summary>
public sealed record NativeDirectZeroEvidence(string SourceActivityId, string EvidenceId,
    NativeCombatDefeatEvidence? Defeat = null, NativeCriticalChainRequest? CriticalChain = null,
    NativeVerifiedCombatAttackRequest? Attack = null);

public interface INativeDirectZeroAuthority
{
    // Verify the exact committed critical/source consequence, its selected
    // owner (including triple failure on the actor), entitlement, non-replay,
    // current vitality and all dependent effects. A source occurrence for
    // survival must be spent atomically by its existing owner.
    bool AuthorizesDirectZero(NativeCatalogSnapshot catalog, NativeHealthState before,
        NativeCombatRecoveryRequest request, NativeHealthResult proposed);
}

/// <summary>An independently adjudicated ordinary defeat at zero HP. The
/// authorization is an existing owner-issued decision, not damage or a die roll.</summary>
public sealed record NativeDmDefeatEvidence(string AuthorizationId);

public interface INativeDmDefeatAuthority
{
    bool AuthorizesDmDefeat(NativeCatalogSnapshot catalog, NativeHealthState before,
        NativeCombatRecoveryRequest request, NativeHealthResult candidate);
}

public sealed record NativeCombatRecoveryRequest(string EncounterId, string TargetId,
    string HealthOwnerId, string SourceId, string RulesetId, string Fingerprint,
    NativeHealthCommand Health, string? ZeroConditionOccurrenceId = null,
    NativeEffectBoundary? DeathSaveBoundary = null, string? BoundaryReceiptId = null,
    NativeDirectZeroEvidence? DirectZero = null, NativeDmDefeatEvidence? DmDefeat = null);

public interface INativeCombatRecoveryAuthority : INativeHealthAuthority
{
    /// <summary>Verify current owner and target mapping, ordinary zero policy,
    /// source and timing eligibility, live exact HP-derived condition grant,
    /// current dice and modifiers, all dependent effects, and event uniqueness.
    /// Death saves require the actual applicable start occurrence (including
    /// Delay disposition), verified receipt and no previous save at that
    /// boundary. Persist exact condition removal and associated resource and
    /// effect transitions with health, or none.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeCombatRecoveryRequest request, NativeHealthResult outcome);
}

public sealed record NativeCombatRecoveryPlan(string Status, NativeHealthResult? Health = null,
    NativeHealthConditionChange? Condition = null, bool BecameDead = false, string? Reason = null,
    NativeCombatDefeatEvidence? Defeat = null, NativeCombatSurvivalSpend? SurvivalSpend = null);

public static class NativeCombatRecoverySettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatRecoveryPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCombatRecoveryPlan Plan(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeCombatRecoveryRequest request, INativeCombatRecoveryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!NativeHealthResolution.Valid(health) || !Id(r.EncounterId) || !Id(r.TargetId) ||
            !Id(r.HealthOwnerId) || r.HealthOwnerId != health.OwnerId || !Id(r.SourceId) ||
            r.Health is not { } command || !Id(command.EventId) ||
            command.Operation is not (NativeHealthOperation.Heal or NativeHealthOperation.SpendHitDie or
                NativeHealthOperation.Stabilize or NativeHealthOperation.DeathSave or NativeHealthOperation.ReduceToZero or
                NativeHealthOperation.ResolveDmDefeat))
            return Fail("invalid-input", "Exact ordinary recovery owner, source and operation required.");
        if (command.ExpectedRevision != health.Revision)
            return Fail("stale-revision", "Current health state changed.");
        if (health.Dead)
            return Fail("dead", "Ordinary recovery does not revive.");
        bool zero = health.CurrentHitPoints == 0;
        bool direct = command.Operation == NativeHealthOperation.ReduceToZero;
        bool dm = command.Operation == NativeHealthOperation.ResolveDmDefeat;
        if (dm != (r.DmDefeat is not null))
            return Fail("invalid-input", "Independent DM defeat requires exact adjudication evidence.");
        if (direct != (r.DirectZero is not null))
            return Fail("invalid-input", "A direct-zero consequence requires its exact source evidence.");
        var directDefeat = r.DirectZero?.Defeat;
        bool survival = directDefeat?.Kind == NativeCombatDefeatKind.RelentlessEndurance;
        if (r.DirectZero is { } evidence &&
            (!Id(evidence.SourceActivityId) || !Id(evidence.EvidenceId) ||
             new[] { evidence.SourceActivityId, evidence.EvidenceId, command.EventId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
             directDefeat is { } defeat &&
             (!Id(defeat.EventId) || defeat.EventId == command.EventId ||
              defeat.EventId == evidence.SourceActivityId || defeat.EventId == evidence.EvidenceId ||
              (defeat.Kind switch
              {
                  NativeCombatDefeatKind.DmDefeat => defeat.SourceOccurrenceId is not null || defeat.SurvivalUse is not null,
                  NativeCombatDefeatKind.RelentlessEndurance => zero || !Id(defeat.SourceOccurrenceId) || defeat.SurvivalUse is null ||
                      defeat.SourceOccurrenceId == defeat.EventId || defeat.SourceOccurrenceId == command.EventId ||
                      defeat.SourceOccurrenceId == evidence.SourceActivityId || defeat.SourceOccurrenceId == evidence.EvidenceId,
                  _ => true
              }))))
            return Fail("invalid-input", "Exact independent direct-zero and eligible defeat receipts required.");
        bool needsCondition = zero || direct && !survival;
        if (needsCondition != Id(r.ZeroConditionOccurrenceId) ||
            r.ZeroConditionOccurrenceId is not null && !Id(r.ZeroConditionOccurrenceId))
            return Fail("invalid-input", "Identify the exact existing or newly derived ordinary zero-HP condition.");
        bool save = command.Operation == NativeHealthOperation.DeathSave;
        if (save)
        {
            if (r.DeathSaveBoundary is not { } boundary || boundary.ActorId != r.TargetId ||
                boundary.Phase != NativeEffectBoundaryPhase.Start || !Id(boundary.OccurrenceId) ||
                !Id(r.BoundaryReceiptId) || r.BoundaryReceiptId == command.EventId)
                return Fail("invalid-timing", "Death save requires the exact eligible start boundary and distinct receipt.");
        }
        else if (r.DeathSaveBoundary is not null || r.BoundaryReceiptId is not null)
            return Fail("invalid-input", "Only a death save uses a death-save boundary receipt.");

        // This narrow contract never carries unrelated temporary HP, rest or
        // Hit Die facts into ordinary healing or stabilization.
        bool die = command.Operation == NativeHealthOperation.SpendHitDie;
        if (command.TemporaryGrantId is not null || command.TemporaryChoice is not null ||
            command.HitDieRecovery is not null ||
            !die && (command.HitDieOccurrenceId is not null || command.DieRoll is not null ||
                command.ConstitutionModifier is not null || command.MinimumDieHealing is not null) ||
            command.Operation == NativeHealthOperation.Stabilize && command.Amount != 0)
            return Fail("invalid-input", "Unrelated health operation inputs.");
        if (dm)
        {
            if (!zero || !Id(r.DmDefeat!.AuthorizationId) ||
                r.DmDefeat.AuthorizationId == command.EventId || command.Amount != 0 ||
                command.DeathSavePolicyId is not null || command.DeathSaveNaturalFace is not null ||
                command.DeathSaveTotal is not null || command.CriticalDamageAtZero is not null ||
                command.DamageAtZeroExcess is not null || health.Revision >= long.MaxValue - 1)
                return Fail("ineligible", "Independent defeat requires a living zero-HP owner and distinct adjudication evidence.");
            var defeated = new NativeHealthResult("resolved",
                NativeHealthResolution.SettleAuthorizedDefeat(health, NativeCombatDefeatKind.DmDefeat));
            if (!authority.Authorizes(health, command) ||
                !authority.Authorizes(catalog, health, r, defeated) ||
                authority is not INativeDmDefeatAuthority dmAuthority ||
                !dmAuthority.AuthorizesDmDefeat(catalog, health, r, defeated))
                return Fail("unauthorized", "The actual DM defeat and all required consequences were not verified.");
            return new("resolved", defeated, BecameDead: true,
                Defeat: new(command.EventId, NativeCombatDefeatKind.DmDefeat));
        }
        var outcome = NativeHealthResolution.Apply(health, command, authority);
        if (outcome.Status != "resolved" || outcome.State is not { } after)
            return Fail(outcome.Status, outcome.Reason ?? "Recovery rejected.");
        if (!authority.Authorizes(catalog, health, r, outcome))
            return Fail("unauthorized", "Exact recovery, condition source and timing consequences not verified.");
        if (direct)
        {
            if (r.DirectZero is { } exact &&
                (exact.CriticalChain is not null || exact.Attack is not null) &&
                !MatchesTriple(catalog, r, exact, authority))
                return Fail("invalid-input", "Direct-zero target must match the actual verified triple critical consequence.");
            if (authority is not INativeDirectZeroAuthority directAuthority ||
                !directAuthority.AuthorizesDirectZero(catalog, health, r, outcome))
                return Fail("unauthorized", "The exact direct-zero source and consequences were not verified.");
            NativeCombatSurvivalSpend? spend = null;
            if (survival)
            {
                spend = NativeCombatSurvivalResolution.Prepare(catalog, health, r.TargetId, directDefeat!, authority);
                if (spend is null)
                    return Fail("survival-resource-unavailable", "Exact acquired survival grant and available resource required.");
            }
            if (directDefeat is not null)
            {
                if (after.Revision >= long.MaxValue - 1)
                    return Fail("invalid-input", "Health revision exceeds supported range.");
                after = NativeHealthResolution.SettleAuthorizedDefeat(after, directDefeat.Kind);
                outcome = outcome with { State = after, ReachedZero = outcome.ReachedZero && !survival,
                    HitPointsLost = health.CurrentHitPoints - after.CurrentHitPoints };
            }
            var added = outcome.ReachedZero
                ? new NativeHealthConditionChange(r.TargetId, "condition.unconscious", r.ZeroConditionOccurrenceId!, true)
                : null;
            return new("resolved", outcome, added, !health.Dead && after.Dead, Defeat: directDefeat, SurvivalSpend: spend);
        }
        // Recovery ends only the ordinary zero-HP occurrence. Native
        // Unconscious persists Prone after ending; the condition owner
        // applies that rule and retains all independently sourced conditions.
        var condition = outcome.RecoveredFromZero
            ? new NativeHealthConditionChange(r.TargetId, "condition.unconscious", r.ZeroConditionOccurrenceId!, false)
            : null;
        return new("resolved", outcome, condition, !health.Dead && after.Dead);
    }

    private static bool MatchesTriple(NativeCatalogSnapshot catalog, NativeCombatRecoveryRequest request,
        NativeDirectZeroEvidence evidence, INativeCombatRecoveryAuthority authority)
    {
        if (evidence.Attack is not { } attack || evidence.CriticalChain is not { } chain ||
            authority is not INativeCombatAttackAuthority attackAuthority ||
            authority is not INativeCriticalAuthority criticalAuthority ||
            attack.EncounterId != request.EncounterId || attack.SourceId != request.SourceId ||
            attack.EventId != evidence.SourceActivityId || chain.EncounterId != attack.EncounterId ||
            chain.RollEventId != attack.EventId || chain.ActorId != attack.AttackerId ||
            chain.TargetId != attack.DefenderId || chain.Scope != NativeCriticalRollScope.Attack ||
            chain.CriticalThreatMinimum != attack.CriticalThreatMinimum || !chain.InitialQualifies)
            return false;
        var roll = NativeVerifiedCombatAttack.Resolve(catalog, attack, attackAuthority);
        if (roll.Status != "critical-resolution-required" || roll.Attack?.NaturalDie != chain.InitialNaturalFace)
            return false;
        var resolved = NativeCriticalResolution.Resolve(chain, criticalAuthority);
        return resolved.Status == "resolved" && resolved.Tier == 3 &&
            resolved.Outcome is NativeCriticalOutcome.ReduceTargetToZero or NativeCriticalOutcome.ReduceActorToZero &&
            resolved.ZeroHpOwnerId == request.TargetId;
    }

}
