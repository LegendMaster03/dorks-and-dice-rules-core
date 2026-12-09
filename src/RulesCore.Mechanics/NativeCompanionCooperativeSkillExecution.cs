using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// A bounded authored delegation: the companion executes its own ordinary
// Skill check for an owner's task. No universal Help bonus, extra dice,
// second payment, permission transfer or independent check formula.
internal sealed record NativeCompanionCooperativeSkillState(
    NativeCompanionCommandExecutionState Command, Guid CharacterId, long CharacterRevision,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> Acquisitions,
    NativeEffectiveCreatureRequest Creature, long CreatureStateRevision, long EffectRevision);

internal sealed record NativeCompanionCooperativeSkillRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    NativeCombatTimedAbilityCheckRequest Check, string? RelationshipCapabilityOccurrenceKey = null);

internal interface INativeCompanionCooperativeSkillAuthority : INativeCombatTimedAbilityCheckAuthority
{
    // Verify the explicitly authored delegated task, actual participating
    // owner and individual, canonical invocation/command, current complete
    // character and creature inputs, exact governing ability and modifier,
    // retained paid command activity and issuance/consumption receipts,
    // current scheduler and event scope, and a fresh actual check receipt.
    // The already paid activity is historical evidence, never paid again.
    // A relationship grant supplies the exact resolved recipient, executor,
    // provider and source provenance; verify its referenced feature actually
    // implements this task and that its provider's costs are received. A
    // generic capability identity is never itself an executable procedure.
    bool AuthorizesCooperation(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeSkillRequest request, NativeCompanionAuthorization authorization,
        NativeApplicableRecipientGrant? relationshipCapability);
    // Recheck all extra read dependencies and receive the existing timed
    // check candidate and effects/receipts together. Neither gate writes.
    bool CanReceiveCooperationAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeSkillRequest request, NativeCombatTimedAbilityCheckPlan candidate,
        NativeApplicableRecipientGrant? relationshipCapability);
}

internal static class NativeCompanionCooperativeSkillExecution
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    private static NativeCombatTimedAbilityCheckPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeCombatTimedAbilityCheckPlan Plan(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s, NativeCompanionCooperativeSkillRequest r,
        INativeCompanionCooperativeSkillAuthority authority)
    {
        var check = r.Check;
        var command = s.Command;
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision ||
            s.CreatureStateRevision != r.ExpectedCreatureStateRevision)
            return Fail("stale-revision", "Character or individual state changed.");
        if (s.CharacterId.ToString("D") != command.Relationships.CharacterId ||
            s.CreatureStateRevision < 0 || !Id(r.CapabilityId) || !Id(r.AuthorizationId) ||
            !Id(r.CommitmentEvidenceId) ||
            r.RelationshipCapabilityOccurrenceKey is { } key && !Id(key) || check.Tumble is not null ||
            check.SkillId is not { } skillId ||
            !catalog.TryGetById(skillId, out var skill) || skill?.Category != "skill" ||
            !skill.Definition.TryGetProperty("defaultAbility", out var ability) || ability.ValueKind != JsonValueKind.String ||
            ability.GetString() != check.Check.Ability ||
            !s.Creature.ConditionIds.ToHashSet(StringComparer.Ordinal).SetEquals(check.Check.ConditionIds))
            return Fail("invalid-input", "Exact default-ability Skill, conditions and delegated task required.");

        // Use the same recipient composition as ordinary creature projection.
        // Do not consume supplied arbitrary modifier values or grant lists.
        var bound = NativeCompanionRecipientBinding.Project(catalog, s.CharacterId, s.CharacterRevision,
            command.Relationships, s.Creature, s.Acquisitions, command.CapacityGrants);
        if (bound.Status != "partial" || bound.Creature is not { } effective || bound.Entitlements is not { } entitlements ||
            effective.Values.GetValueOrDefault(skillId + ".total") is not { Status: "resolved", Value: int total })
            return Fail("unresolved-check", "Current native Skill total or recipient binding unresolved.");
        var canonical = command with { Facts = NativeCompanionRecipientBinding.Facts(effective), Entitlements = entitlements };
        var invalid = NativeCompanionCommandExecution.ValidateScope(catalog, canonical, r.Scope, r.Definition,
            out var relationship, out var entitlement);
        if (invalid is not null) return Fail(invalid, "Current relationship or command scope rejected.");
        var d = r.Definition;
        var auth = command.Authorizations.SingleOrDefault(a => a.Id == r.AuthorizationId);
        if (auth is null || auth.Revoked || auth.CharacterId != relationship!.CharacterId ||
            auth.RelationshipId != relationship.RelationshipId || auth.CreatureOccurrenceId != effective.OccurrenceId ||
            auth.ActorId != command.CompanionActivity.ActorId || auth.EncounterId != command.Events.EncounterId ||
            auth.InvocationOccurrenceId != entitlement!.OccurrenceId || auth.CommandId != d.Id ||
            auth.ActivityId != d.ActivityId || auth.Window != d.Window ||
            auth.Window is (NativeCompanionCommandWindow.Immediate or NativeCompanionCommandWindow.SingleActivity) && !auth.Consumed)
            return Fail("unauthorized", "Exact earned cooperative capability and paid command authorization required.");
        NativeApplicableRecipientGrant? relationshipCapability = null;
        if (r.RelationshipCapabilityOccurrenceKey is { } occurrence)
        {
            // This bounded delegation supports a relationship recipient, the
            // actual companion executor and the character resource provider.
            // Other provider roles require their actual existing receiver;
            // do not silently redirect their resource costs to the character.
            relationshipCapability = bound.Grants?.Contributions.SingleOrDefault(g =>
                g.EffectKind == "capability" && g.EffectId == r.CapabilityId &&
                g.Recipient == "relationship" && g.RecipientOccurrenceId == relationship.RelationshipId &&
                g.ExecutorOccurrenceId == effective.OccurrenceId &&
                g.ResourceProviderOccurrenceId == relationship.CharacterId &&
                g.OccurrenceKey == occurrence);
            if (relationshipCapability is null)
                return Fail("unauthorized", "Exact current relationship capability and supported activity roles required.");
        }
        else if (entitlement.CooperativeCapabilityIds?.Contains(r.CapabilityId, StringComparer.Ordinal) != true ||
            !NativeCompanionPermissions.AllowsCooperation(relationship, canonical.Facts, entitlements,
                r.CapabilityId, NativeCompanionCooperationKind.Skill))
            return Fail("unauthorized", "Exact directly granted cooperative capability required.");
        if (command.Events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During, NeedsReevaluation: false } frame ||
            frame.Opening.ActivityId != check.Checkpoint.ActivityId || frame.Opening.ActorId != command.CompanionActivity.ActorId ||
            frame.Opening.SourceId != d.ActivitySourceId || check.SourceId != d.ActivitySourceId ||
            frame.ProvisionalEvidenceId != r.CommitmentEvidenceId ||
            check.VerifiedModifier != total ||
            new[] { check.RollReceiptId, check.Checkpoint.CommandId, r.CommitmentEvidenceId,
                check.Checkpoint.ActivityId, auth.Id }.Distinct(StringComparer.Ordinal).Count() != 5)
            return Fail("invalid-check-evidence", "Exact paid activity and current projected Skill modifier required.");
        if (!authority.AuthorizesCooperation(catalog, s, r, auth, relationshipCapability))
            return Fail("unauthorized", "Actual delegated task, payment history and check evidence were not verified.");

        // The ordinary check owner handles dice, conditions, timed effects
        // and the checkpoint. No companion-specific roll arithmetic.
        var plan = NativeCombatTimedAbilityCheck.Plan(catalog, command.CompanionActivity,
            command.Events, s.EffectRevision, check, authority);
        if (plan.Status != "ready-for-owner-commit" || plan.Envelope is not { } envelope)
            return Fail(plan.Status, plan.Reason ?? "Ordinary Skill check rejected.");
        var dependencies = new NativeCombatExecutionRevision[] {
            new("character", relationship.CharacterId, s.CharacterRevision, s.CharacterRevision),
            new("companion-relationship", relationship.CharacterId, command.Relationships.Revision, command.Relationships.Revision),
            new("creature-state", effective.OccurrenceId, s.CreatureStateRevision, s.CreatureStateRevision),
            new("activity", command.OwnerActivity.ActorId, command.OwnerActivity.Revision, command.OwnerActivity.Revision),
            new("schedule", command.ScheduleOwnerId, command.ScheduleRevision, command.ScheduleRevision)
        };
        var candidate = plan with { Envelope = envelope with
        {
            Revisions = Array.AsReadOnly(envelope.Revisions.Concat(dependencies).ToArray())
        }};
        return authority.CanReceiveCooperationAtomically(catalog, s, r, candidate, relationshipCapability) ? candidate :
            Fail("owner-transaction-unavailable", "Cooperative check and its exact participant dependencies require atomic receiving.");
    }
}
