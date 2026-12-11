using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCompanionEncounterOperation { Issue, Use, Boundary, Skill, Observation, Attack, Damage, Magic, Protection, Movement }

/// <summary>Only a scope and operation selector cross the in-process owner
/// boundary. Actor identity is verified by the existing service; it is not
/// assumed to be the character ID or the encounter actor ID. No HTTP DTO,
/// authentication credential, new receipt store or scheduler.</summary>
public sealed record NativeCompanionEncounterScope(Guid OwnerId, Guid CharacterId,
    NativeCompanionCommandExecutionScope Command, string EncounterId, string CreatureOccurrenceId,
    long CharacterRevision, long CreatureRevision, long EffectRevision, long EventRevision,
    string CheckpointId, NativeCompanionEncounterOperation Operation);

public sealed record NativeCompanionEncounterEvidence<T>(NativeCompanionEncounterScope Scope,
    NativeCompanionCooperativeSkillState Current, T Request, NativeRestoredRecipientFeats? RestoredFeats = null)
    where T : class;

/// <summary>The existing owner independently authenticates the actor and
/// loads the complete current character/class/feat receipts, roster, individual,
/// condition, effects, encounter activity, actual scheduler placement, event
/// history and exact operation evidence. No request-supplied state or test
/// authority. Return null for unavailable or unauthorized dependencies.
/// The existing operation-specific authority still verifies actual costs,
/// source entitlement, other target/position snapshots and final receiving.
/// Neither Load nor the receiving predicate commits state.</summary>
public interface INativeCompanionEncounterOwner<T> where T : class
{
    NativeCompanionEncounterEvidence<T>? Load(NativeCompanionEncounterScope scope);
}

public sealed record NativeCompanionOwnerBoundaryInput(NativeCombatBoundaryExecutionState Actor,
    NativeCompanionBoundaryRequest Request);
public sealed record NativeCompanionOwnerDamageInput(NativeCombatHealthExecutionState Target,
    NativeCompanionCooperativeDamageRequest Request);
public sealed record NativeCompanionOwnerMovementInput(NativeMountedState Mounted, NativeGrappleState Grapples,
    NativeConditionOccurrenceSnapshot Conditions, IReadOnlyList<NativeCombatActivityState> Activities,
    long PositionRevision, NativeCompanionAutonomousMovementRequest Request);

/// <summary>Production-callable in-process receiving over the existing
/// mechanics. No raw public endpoint and no additional permission, action,
/// event, turn, cost or effect engine. The existing transaction owner
/// rechecks every revision, receives the complete candidate, and atomically
/// claims its new receipts; a ready candidate is never a committed receipt.</summary>
public static class NativeCompanionEncounterReceiving
{
    private static bool Id(string? id) => id is { Length: > 0 and <= 256 } &&
        id == id.Trim() && !id.Any(char.IsControl);

    private static string? Read<T>(NativeCatalogSnapshot catalog, NativeCompanionEncounterScope scope,
        NativeCompanionEncounterOperation operation, INativeCompanionEncounterOwner<T> owner,
        out NativeCompanionCooperativeSkillState s, out T request) where T : class
    {
        s = null!; request = null!;
        if (scope is null || owner is null || scope.OwnerId == Guid.Empty || scope.CharacterId == Guid.Empty ||
            scope.Command is not { } command || !Id(scope.CheckpointId) || !Id(scope.EncounterId) ||
            !Id(scope.CreatureOccurrenceId) || scope.Operation != operation ||
            scope.CharacterRevision < 0 || scope.CreatureRevision < 0 || scope.EffectRevision < 0 ||
            scope.EventRevision < 0)
            return "invalid-input";
        if (command.RulesetId != catalog.RulesetId || command.Fingerprint != catalog.Fingerprint)
            return "ruleset-version-mismatch";
        if (owner.Load(scope) is not { Current: { } current, Request: { } loaded } e || e.Scope != scope ||
            current.CharacterId != scope.CharacterId || current.Command is not { } c ||
            c.Relationships.CharacterId != scope.CharacterId.ToString("D") ||
            c.Events.EncounterId != scope.EncounterId || current.Creature.OccurrenceId != scope.CreatureOccurrenceId ||
            e.RestoredFeats is { } feats && feats.Scope.OwnerId != scope.OwnerId)
            return "unauthorized";
        if (current.CharacterRevision != scope.CharacterRevision || current.CreatureStateRevision != scope.CreatureRevision ||
            current.EffectRevision != scope.EffectRevision || c.Events.Revision != scope.EventRevision)
            return "stale-revision";
        if ((current.OtherCreatures ?? []).Any(i => i is null || i.Projection is null) ||
            !NativeCreatureAdvancementBinding.ValidateIndividuals(scope.OwnerId,
                (current.OtherCreatures ?? []).Select(i => (i.Projection, i.StateRevision, i.Advancement))
                    .Append((current.Creature, current.CreatureStateRevision, current.Advancement))))
            return "unresolved-advancement-evidence";
        if (NativeRecipientFeatAcquisition.Combine(catalog, scope.CharacterId, scope.CharacterRevision,
                current.Acquisitions, e.RestoredFeats) is not { } acquisitions)
            return "invalid-acquisition-scope";
        // Restore canonical facts and invocation identities through the
        // complete ordinary creature/recipient binder even for Issue/Use and
        // turn boundaries, rather than trusting caller-authored capabilities.
        current = current with { Acquisitions = acquisitions };
        var bound = NativeCompanionCooperativeBinding.ProjectTarget(catalog, current, command.RelationshipId);
        if (bound.Status != "partial" || bound.Creature is not { } creature || bound.Entitlements is not { } entitlements)
            return bound.Status == "partial" ? "unresolved-creature" : bound.Status;
        // The owner-loaded binder already knows the exact advancement
        // grants for this creature. A legacy activity authority may not
        // silently omit them or provide a different projected grant set.
        if (operation == NativeCompanionEncounterOperation.Use &&
            loaded is NativeCompanionCommandExecutionRequest use &&
            use.Use.Activity.Kind == NativeCombatActivityKind.BeginAttackAction &&
            !NativeCreatureAttackCapacity.Matches(creature.AdvancementAttackCapacity ?? [],
                use.Use.Activity.AttackCapacityGrants))
            return "creature-attack-capacity-unresolved";
        c = c with { Facts = NativeCompanionRecipientBinding.Facts(creature), Entitlements = entitlements };
        var invalid = NativeCompanionCommandExecution.ValidateRelationshipScope(catalog, c, command, false, out _);
        if (invalid is not null) return invalid;
        s = current with { Command = c }; request = loaded;
        return null;
    }

    // Command and boundary previously depended only on their relationship
    // snapshots. Bind the character and complete individual read set to
    // their existing atomic gate as well. No second operation or gate.
    private static IReadOnlyList<NativeCombatExecutionRevision> IndividualReads(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s)
    {
        var reads = new List<NativeCombatExecutionRevision> {
            new("character", s.CharacterId.ToString("D"), s.CharacterRevision, s.CharacterRevision),
            new("creature-state", s.Creature.OccurrenceId, s.CreatureStateRevision, s.CreatureStateRevision)
        };
        reads.AddRange((s.OtherCreatures ?? []).Select(e => new NativeCombatExecutionRevision("creature-state",
            e.Projection.OccurrenceId, e.StateRevision, e.StateRevision)));
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.EncounterEvidence(s), reads))
            throw new InvalidOperationException("Validated synchronization dependencies changed during projection.");
        return reads.AsReadOnly();
    }

    private static bool Exact(NativeCompanionEncounterScope scope, NativeCompanionCommandExecutionScope command,
        string checkpoint, long revision) =>
        command == scope.Command && checkpoint == scope.CheckpointId && revision == scope.EventRevision;

    public static NativeCompanionCommandExecutionPlan Issue(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionCommandIssueRequest> owner,
        INativeCompanionCommandExecutionAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Issue, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Scope, r.Checkpoint.CommandId, r.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCommandExecution.IssueBound(catalog, s.Command, r, authority, IndividualReads(catalog, s));
    }

    public static NativeCompanionCommandExecutionPlan Use(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionCommandExecutionRequest> owner,
        INativeCompanionCommandExecutionAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Use, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Scope, r.Checkpoint.CommandId, r.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCommandExecution.UseBound(catalog, s.Command, r, authority, IndividualReads(catalog, s));
    }

    public static NativeCompanionBoundaryPlan Boundary(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionOwnerBoundaryInput> owner,
        INativeCompanionBoundaryAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Boundary, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, scope.Command, r.Request.Boundary.Boundary.EventId, r.Request.Boundary.ExpectedEventRevision) ||
            r.Request.RelationshipId != scope.Command.RelationshipId ||
            r.Request.ExpectedRelationshipRevision != scope.Command.ExpectedRelationshipRevision ||
            r.Request.Boundary.RulesetId != scope.Command.RulesetId ||
            r.Request.Boundary.Fingerprint != scope.Command.Fingerprint ||
            r.Request.Boundary.ExpectedScheduleRevision != scope.Command.ExpectedScheduleRevision)
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionInitiativeReceiving.PlanBound(catalog, s.Command, r.Actor, s.EffectRevision, r.Request, authority, IndividualReads(catalog, s));
    }

    public static NativeCombatTimedAbilityCheckPlan Skill(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionCooperativeSkillRequest> owner,
        INativeCompanionCooperativeSkillAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Skill, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Scope, r.Check.Checkpoint.CommandId, r.Check.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCooperativeSkillExecution.Plan(catalog, s, r, authority);
    }

    public static NativeCompanionObservationDeliveryPlan Observation(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionObservationDeliveryRequest> owner,
        INativeCompanionObservationDeliveryAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Observation, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.PaidCheck.Scope, r.Checkpoint.CommandId, r.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCooperativeSkillExecution.PlanObservation(catalog, s, r, authority);
    }

    public static NativeCombatTimedRollPlan Attack(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionCooperativeAttackRequest> owner,
        INativeCompanionCooperativeAttackAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Attack, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Scope, r.Roll.Checkpoint.CommandId, r.Roll.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCooperativeAttackExecution.Plan(catalog, s, r, authority);
    }

    public static NativeCombatHealthExecutionPlan Damage(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionOwnerDamageInput> owner,
        INativeCompanionCooperativeDamageAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Damage, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Request.PaidAttack.Scope, r.Request.Settlement.Checkpoint.CommandId, r.Request.Settlement.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCooperativeAttackExecution.PlanHit(catalog, s, r.Target, r.Request, authority);
    }

    public static NativeCompanionCooperativeMagicPlan Magic(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionCooperativeMagicRequest> owner,
        INativeCompanionCooperativeMagicAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Magic, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Scope, r.Checkpoint.CommandId, r.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCooperativeMagicExecution.Plan(catalog, s, r, authority);
    }

    public static NativeCompanionCooperativeProtectionPlan Protection(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionCooperativeProtectionRequest> owner,
        INativeCompanionCooperativeProtectionAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Protection, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Scope, r.Settlement.CommandId, r.Settlement.ExpectedEventRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionCooperativeProtectionExecution.Plan(catalog, s, r, authority);
    }

    public static NativeMovementSpatialPlan Movement(NativeCatalogSnapshot catalog,
        NativeCompanionEncounterScope scope, INativeCompanionEncounterOwner<NativeCompanionOwnerMovementInput> owner,
        INativeCompanionAutonomousMovementAuthority authority)
    {
        var error = Read(catalog, scope, NativeCompanionEncounterOperation.Movement, owner, out var s, out var r);
        if (error is not null) return new(error, Reason: "Current owner-loaded encounter scope rejected.");
        if (!Exact(scope, r.Request.Scope, r.Request.Movement.TimedMovement.Checkpoint.CommandId, r.Request.Movement.TimedMovement.Checkpoint.ExpectedRevision))
            return new("invalid-input", Reason: "Owner-loaded operation does not match selected checkpoint and scope.");
        return NativeCompanionAutonomousMovementExecution.Plan(catalog, new(s, r.Mounted, r.Grapples, r.Conditions, r.Activities, r.PositionRevision), r.Request, authority);
    }

}
