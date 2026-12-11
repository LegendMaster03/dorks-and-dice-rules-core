using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCompanionCooperativeAttackRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    string NaturalAttackProfileId, NativeCombatTimedRollRequest Roll, string? RelationshipCapabilityOccurrenceKey = null);

public interface INativeCompanionCooperativeAttackAuthority : INativeCombatTimedRollAuthority,
    INativeProjectedCombatAttackAuthority, INativeContextualAttackAuthority
{
    // Verify actual coordinated participants, exact source-authored natural
    // profile (including damage/reach), historical owner and companion costs,
    // target restrictions, current scheduler/position, condition and roll evidence.
    bool AuthorizesCoordinatedAttack(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeAttackRequest request, NativeCompanionAuthorization authorization,
        NativeApplicableRecipientGrant? capability);
    bool CanReceiveCoordinatedAttackAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeAttackRequest request, NativeCombatTimedRollPlan candidate,
        NativeApplicableRecipientGrant? capability);
}

// The paid attack and its historically committed roll are exact owner
// evidence, not a second attack request. Ordinary target/health execution
// receives damage, mitigation, conditions, magic and the event checkpoint.
public sealed record NativeCompanionCooperativeDamageRequest(
    NativeCompanionCooperativeAttackRequest PaidAttack,
    NativeVerifiedCombatAttackRequest CommittedAttack,
    NativeCombatTargetContext Target, long ExpectedMappingRevision,
    NativeCombatHealthExecutionRequest Settlement);

public interface INativeCompanionCooperativeDamageAuthority : INativeCombatTargetExecutionAuthority,
    INativeProjectedCombatAttackAuthority, INativeContextualAttackAuthority
{
    // Verify the actual prior accepted roll (including timed-effect use),
    // paid activity and consumed permission, exact actual source/target and
    // historical receipt. No new charge or timed-effect consumption.
    bool AuthorizesCoordinatedDamage(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCombatHealthExecutionState target, NativeCompanionCooperativeDamageRequest request,
        NativeCompanionAuthorization authorization, NativeApplicableRecipientGrant? capability);
    bool CanReceiveCoordinatedDamageAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCombatHealthExecutionState target, NativeCompanionCooperativeDamageRequest request,
        NativeCombatHealthExecutionPlan candidate, NativeApplicableRecipientGrant? capability);
}

/// <summary>One representative coordinated attack using an already paid
/// ordinary activity, the actual creature's projected natural accuracy and
/// the existing timed combat roll and ordinary damage receiver;
/// this does not grant an attack slot, a bonus or a second payment.</summary>
internal static class NativeCompanionCooperativeAttackExecution
{
    internal static NativeCombatTimedRollPlan Plan(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState s,
        NativeCompanionCooperativeAttackRequest r, INativeCompanionCooperativeAttackAuthority authority)
    {
        NativeCombatTimedRollPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision || s.CreatureStateRevision != r.ExpectedCreatureStateRevision)
            return Fail("stale-revision", "Character or individual state changed.");
        if (s.CharacterId.ToString("D") != s.Command.Relationships.CharacterId || s.CreatureStateRevision < 0 ||
            r.Roll.Attack is not { ContextualProfile: { } profile } attack ||
            attack.Training is not { Kind: NativeCombatAttackSourceKind.Natural, ProjectedProgression: { } progression } ||
            r.Roll.Save is not null || r.Roll.PaidTrip is not null || r.Roll.PaidReplacement is not null ||
            profile.Kind != NativeContextualAttackKind.Natural ||
            attack.AttackerId != s.Command.CompanionActivity.ActorId ||
            !s.Creature.ConditionIds.ToHashSet(StringComparer.Ordinal).SetEquals(attack.AttackerConditionIds ?? []))
            return Fail("invalid-input", "Exact ordinary natural attack, projected progression and current conditions required.");
        var bound = NativeCompanionCooperativeBinding.Resolve(catalog, s, r.Scope, r.Definition,
            r.AuthorizationId, r.CapabilityId, r.RelationshipCapabilityOccurrenceKey, NativeCompanionCooperationKind.CoordinatedAttack,
            r.CommitmentEvidenceId, r.Roll.Checkpoint.ActivityId, attack.SourceId, r.Roll.RollReceiptId, r.Roll.Checkpoint.CommandId);
        if (bound.Status != "resolved" || bound.Creature is not { } effective ||
            bound.Relationship is not { } relationship || bound.Authorization is not { } auth)
            return Fail(bound.Status, bound.Reason ?? "Current paid cooperative scope unresolved.");
        if (!MatchesAttack(effective, r.NaturalAttackProfileId, attack, auth))
            return Fail("invalid-attack-evidence", "Exact projected natural attack and authorized target required.");
        if (!authority.AuthorizesCoordinatedAttack(catalog, s, r, auth, bound.RelationshipCapability))
            return Fail("unauthorized", "Actual coordinated participants, costs and attack profile not verified.");
        var plan = NativeCombatTimedRoll.Plan(catalog, s.Command.CompanionActivity, s.Command.Events,
            s.EffectRevision, r.Roll, authority);
        if (plan.Status != "ready-for-owner-commit" || plan.Envelope is not { } envelope)
            return Fail(plan.Status, plan.Reason ?? "Ordinary attack roll rejected.");
        var candidate = plan with { Envelope = envelope with {
            Revisions = Array.AsReadOnly(envelope.Revisions.Concat(
                NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship, effective)).ToArray())
        }};
        return authority.CanReceiveCoordinatedAttackAtomically(catalog, s, r, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Coordinated roll and exact participant dependencies require atomic receiving.");
    }

    private static bool MatchesAttack(NativeEffectiveCreatureProjection effective, string naturalAttackProfileId,
        NativeVerifiedCombatAttackRequest attack, NativeCompanionAuthorization auth)
    {
        if (attack.ContextualProfile is not { } profile ||
            attack.Training is not { Kind: NativeCombatAttackSourceKind.Natural, ProjectedProgression: { } progression } ||
            profile.Kind != NativeContextualAttackKind.Natural) return false;
        var options = effective.NaturalAttackAccuracy.Where(a => a.ProfileId == naturalAttackProfileId).ToArray();
        var authored = effective.NaturalAttackProfiles?.SingleOrDefault(a => a.ProfileId == naturalAttackProfileId);
        // A catalog-authored ordinary damage profile is now independently
        // projected, not chosen by the request. Accuracy-only definitions
        // retain the existing separately authorized contextual profile route.
        if (authored is not null && !authored.Matches(profile)) return false;
        return options.Length == 1 && effective.SizeId == attack.AttackerSizeId &&
            progression.IndividualOccurrenceId == effective.OccurrenceId &&
            options[0].BaseAttackBonus == progression.BaseAttackBonus &&
            options[0].ProficiencyModifier == progression.ProficiencyModifier &&
            options[0].GoverningAbility == profile.AbilityId && options[0].AbilityModifier == attack.Training.AbilityModifier &&
            options[0].Delivery == attack.AttackKind && profile.ProfileOccurrenceId == naturalAttackProfileId &&
            options[0].ConditionAdjustment == attack.Training.OtherModifiers &&
            (auth.RestrictedTargetId is null || auth.RestrictedTargetId == attack.DefenderId);
    }

    // Settle one previously committed coordinated hit through ordinary
    // mapped damage receiving. Historical roll/commitment receipts are
    // references; this path neither re-rolls nor consumes another action.
    internal static NativeCombatHealthExecutionPlan PlanHit(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s, NativeCombatHealthExecutionState target,
        NativeCompanionCooperativeDamageRequest request, INativeCompanionCooperativeDamageAuthority authority)
    {
        NativeCombatHealthExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request.PaidAttack;
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision || s.CreatureStateRevision != r.ExpectedCreatureStateRevision ||
            request.Target.ExpectedMappingRevision != request.ExpectedMappingRevision)
            return Fail("stale-revision", "Character, individual or target mapping changed.");
        if (s.CharacterId.ToString("D") != s.Command.Relationships.CharacterId || s.CreatureStateRevision < 0 ||
            r.Roll.Attack is not { } submitted || r.Roll.Save is not null || r.Roll.PaidTrip is not null ||
            r.Roll.PaidReplacement is not null || request.CommittedAttack is not { } attack ||
            (submitted with { AdvantageGranted = attack.AdvantageGranted, DisadvantageGranted = attack.DisadvantageGranted }) != attack ||
            submitted.AdvantageGranted && !attack.AdvantageGranted || submitted.DisadvantageGranted && !attack.DisadvantageGranted ||
            attack.AttackerId != s.Command.CompanionActivity.ActorId ||
            !s.Creature.ConditionIds.ToHashSet(StringComparer.Ordinal).SetEquals(attack.AttackerConditionIds ?? []) ||
            request.Settlement is not { Damage: { Damage: { } damage }, Recovery: null, CoupDeGrace: null } settlement ||
            damage.Origin != NativeDamageOriginKind.Attack ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            damage.Attack != attack || damage.TargetId != attack.DefenderId || damage.SourceId != attack.SourceId ||
            settlement.Checkpoint.ActivityId != attack.EventId ||
            request.Target.Actor.CombatantId != attack.AttackerId ||
            request.Target.TargetCombatant.CombatantId != attack.DefenderId ||
            request.Target.Target.TargetId != attack.DefenderId ||
            target.Events != s.Command.Events ||
            !target.Activities.Contains(s.Command.CompanionActivity) || !target.Activities.Contains(s.Command.OwnerActivity))
            return Fail("invalid-input", "Exact committed attack, current paid participants and ordinary mapped hit required.");
        // Same cooperative gate, now at the committed roll rather than the
        // original paid-activity checkpoint. Historical commitment is still
        // independently checked by the existing owner below.
        var bound = NativeCompanionCooperativeBinding.Resolve(catalog, s, r.Scope, r.Definition,
            r.AuthorizationId, r.CapabilityId, r.RelationshipCapabilityOccurrenceKey, NativeCompanionCooperationKind.CoordinatedAttack,
            r.Roll.RollReceiptId, attack.EventId, attack.SourceId, damage.EventId, settlement.Checkpoint.CommandId);
        if (bound.Status != "resolved" || bound.Creature is not { } effective ||
            bound.Relationship is not { } relationship || bound.Authorization is not { } auth)
            return Fail(bound.Status, bound.Reason ?? "Current paid cooperative scope unresolved.");
        if (!MatchesAttack(effective, r.NaturalAttackProfileId, attack, auth))
            return Fail("invalid-attack-evidence", "Exact projected natural attack and authorized target required.");
        if (!authority.AuthorizesCoordinatedDamage(catalog, s, target, request, auth, bound.RelationshipCapability))
            return Fail("unauthorized", "Actual historical paid roll and complete damage evidence not verified.");

        var staged = NativeCombatTargetExecution.PlanOrdinary(catalog, request.Target,
            request.ExpectedMappingRevision, target, settlement, authority);
        if (staged.Status != "ready-for-owner-commit" || staged.Ordinary is not { Envelope: { } envelope } ordinary)
            return Fail(staged.Status, staged.Reason ?? "Ordinary mapped damage settlement rejected.");
        var prior = new[] { r.AuthorizationId, r.CommitmentEvidenceId, r.Roll.RollReceiptId,
            r.Roll.Checkpoint.CommandId, r.Roll.Checkpoint.ActivityId };
        if (prior.Distinct(StringComparer.Ordinal).Count() != prior.Length ||
            envelope.NewReceiptIds.Any(id => prior.Contains(id, StringComparer.Ordinal)))
            return Fail("invalid-input", "New receipt collides with an existing paid activity or roll reference.");
        var revisions = envelope.Revisions.ToList();
        foreach (var dependency in NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship, effective))
        {
            var existing = revisions.SingleOrDefault(v => v.Domain == dependency.Domain && v.OwnerId == dependency.OwnerId);
            if (existing is null) revisions.Add(dependency);
            else if (existing != dependency)
                return Fail("stale-revision", "Damage settlement conflicts with a cooperative participant dependency.");
        }
        var candidate = ordinary with { Envelope = envelope with { Revisions = revisions.AsReadOnly() } };
        return authority.CanReceiveCoordinatedDamageAtomically(catalog, s, target, request, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Coordinated hit and all ordinary consequences require atomic receiving.");
    }

}
