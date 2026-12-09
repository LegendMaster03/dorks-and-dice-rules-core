using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeCompanionCooperativeAttackRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    string NaturalAttackProfileId, NativeCombatTimedRollRequest Roll, string? RelationshipCapabilityOccurrenceKey = null);

internal interface INativeCompanionCooperativeAttackAuthority : INativeCombatTimedRollAuthority,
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

/// <summary>One representative coordinated attack using an already paid
/// ordinary activity, the actual creature's projected natural accuracy and
/// the existing timed combat roll. Damage remains with its ordinary receiver;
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
        var options = effective.NaturalAttackAccuracy.Where(a => a.ProfileId == r.NaturalAttackProfileId).ToArray();
        if (options.Length != 1 || effective.SizeId != attack.AttackerSizeId ||
            progression.IndividualOccurrenceId != effective.OccurrenceId ||
            options[0].BaseAttackBonus != progression.BaseAttackBonus ||
            options[0].ProficiencyModifier != progression.ProficiencyModifier ||
            options[0].GoverningAbility != profile.AbilityId || options[0].AbilityModifier != attack.Training.AbilityModifier ||
            options[0].Delivery != attack.AttackKind || profile.ProfileOccurrenceId != r.NaturalAttackProfileId ||
            options[0].ConditionAdjustment != attack.Training.OtherModifiers ||
            auth.RestrictedTargetId is { } target && target != attack.DefenderId)
            return Fail("invalid-attack-evidence", "Exact projected natural attack and authorized target required.");
        if (!authority.AuthorizesCoordinatedAttack(catalog, s, r, auth, bound.RelationshipCapability))
            return Fail("unauthorized", "Actual coordinated participants, costs and attack profile not verified.");
        var plan = NativeCombatTimedRoll.Plan(catalog, s.Command.CompanionActivity, s.Command.Events,
            s.EffectRevision, r.Roll, authority);
        if (plan.Status != "ready-for-owner-commit" || plan.Envelope is not { } envelope)
            return Fail(plan.Status, plan.Reason ?? "Ordinary attack roll rejected.");
        var candidate = plan with { Envelope = envelope with {
            Revisions = Array.AsReadOnly(envelope.Revisions.Concat(
                NativeCompanionCooperativeBinding.Dependencies(s, relationship, effective)).ToArray())
        }};
        return authority.CanReceiveCoordinatedAttackAtomically(catalog, s, r, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Coordinated roll and exact participant dependencies require atomic receiving.");
    }
}
