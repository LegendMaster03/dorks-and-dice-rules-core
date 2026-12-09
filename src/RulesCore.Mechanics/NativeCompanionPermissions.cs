namespace RulesCore.Mechanics;

public enum NativeCompanionAutonomyKind
{
    OrdinaryMovement, RoutineCommunication, RoutineBehavior, SelfPreservation,
    Offensive, TacticalAssistance, SpecialAbility
}

public enum NativeCompanionCooperationKind
{
    Communication, SharedPerception, CoordinatedAttack, Protection, Magic, Movement, Skill
}

public enum NativeCompanionCommandWindow { Immediate, SingleActivity, TurnLimited, Continuing }

/// <summary>Native activity payment requirements, not a separate budget.
/// Source-specific additional costs are verified by the existing owner.
/// Owner cost procedure references identify exact authored procedures, not generic
/// permission to charge a resource. Null means no owner cost for that phase.</summary>
public sealed record NativeCompanionCommandDefinition(string Id, string InvocationOccurrenceId,
    string ActivityId, string ActivitySourceId, NativeCombatActivityKind ActivityKind,
    IReadOnlyList<NativeCombatPayment> AllowedCompanionPayments, NativeCompanionCommandWindow Window,
    string? IssueCostProcedureId = null, string? RecurringCostProcedureId = null,
    string? CommunicationRequirementId = null, string? RestrictionId = null);

/// <summary>Existing owner-issued authorization reference. The owner must establish
/// issuance, exact current scope, non-replay, expiration and any paid cost before
/// use. No authority is conferred by deserializing this record.</summary>
public sealed record NativeCompanionAuthorization(string Id, string CharacterId, string RelationshipId,
    string CreatureOccurrenceId, string EncounterId, string ActorId, string InvocationOccurrenceId,
    string CommandId, string ActivityId, NativeCompanionCommandWindow Window,
    string? IssueCostReceiptId = null, string? RequiredCheckpointId = null,
    string? RequiredTurnId = null, string? RestrictedTargetId = null,
    bool Consumed = false, bool Revoked = false);

public sealed record NativeCompanionActivityRequest(string ActivityId, string CheckpointId,
    NativeCombatActivityCommand Activity, string? TargetId = null, string? RecurringCostReceiptId = null);

/// <summary>Verify the exact owner-issued permission and its current revision,
/// canonical procedure and source occurrence, actor/individual binding, existing
/// communication/training, target and timing facts, capacity, inherent capability,
/// conditions, all cost receipts (including any newly staged recurring owner cost),
/// and non-replay. The owner receives all replacement candidates and cost/effect
/// handoffs in one atomic transaction; neither authorization nor activity
/// candidates are committed receipts.</summary>
public interface INativeCompanionCommandAuthority : INativeCombatActivityAuthority
{
    bool AuthorizesUse(NativeCompanionRelationship relationship, NativeCompanionCreatureFacts facts,
        NativeCompanionEntitlement entitlement, NativeCompanionCommandDefinition definition,
        NativeCompanionAuthorization authorization, NativeCombatActivityState state,
        NativeCompanionActivityRequest request);
}

public sealed record NativeCompanionCommandUsePlan(string Status,
    NativeCompanionAuthorization? Authorization = null, NativeCombatActivityPlan? Activity = null,
    string? Reason = null);

/// <summary>Permission checks only; no inherent activity, resource, training or
/// cooperation execution is granted by a successful query.</summary>
public static class NativeCompanionPermissions
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value);

    public static bool Applicable(NativeCompanionRelationship relationship,
        NativeCompanionCreatureFacts facts, NativeCompanionEntitlement entitlement) =>
        relationship.CharacterId == entitlement.CharacterId &&
        relationship.DefinitionId == facts.DefinitionId &&
        relationship.InvocationOccurrenceIds.Contains(entitlement.OccurrenceId, StringComparer.Ordinal) &&
        NativeCompanionRelationships.Evaluate(entitlement.Eligibility, facts) == NativeCompanionEligibilityStatus.Eligible;

    /// <summary>The owner must classify an actual activity; self-preservation here
    /// means ordinary safety or Dodge, not an offensive action relabeled as safety.
    /// This permission query deliberately does not check creature ability or payment.</summary>
    public static bool AllowsDeployedAutonomy(NativeCompanionRelationship relationship,
        NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> verified,
        string activityId, NativeCompanionAutonomyKind kind)
    {
        if (!Id(activityId) || !Enum.IsDefined(kind) ||
            relationship.Deployment != NativeCompanionDeployment.Deployed ||
            relationship.DefinitionId != facts.DefinitionId)
            return false;
        var applicable = verified.Where(e => Applicable(relationship, facts, e)).ToArray();
        if (!applicable.Any(e => e.EstablishesAccess)) return false;
        return kind is NativeCompanionAutonomyKind.OrdinaryMovement or
            NativeCompanionAutonomyKind.RoutineCommunication or NativeCompanionAutonomyKind.RoutineBehavior or
            NativeCompanionAutonomyKind.SelfPreservation ||
            applicable.Any(e => e.AutonomousActivityIds?.Contains(activityId, StringComparer.Ordinal) == true);
    }

    /// <summary>Capability families are classification only. The authored
    /// capability and participant evidence must be resolved by its owning system.</summary>
    public static bool AllowsCooperation(NativeCompanionRelationship relationship,
        NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> verified,
        string capabilityId, NativeCompanionCooperationKind kind)
    {
        if (!Id(capabilityId) || !Enum.IsDefined(kind)) return false;
        var applicable = verified.Where(e => Applicable(relationship, facts, e)).ToArray();
        return applicable.Any(e => e.EstablishesAccess) &&
            applicable.Any(e => e.CooperativeCapabilityIds?.Contains(capabilityId, StringComparer.Ordinal) == true);
    }

    public static NativeCompanionCommandUsePlan PlanUse(NativeCompanionRelationship relationship,
        NativeCompanionCreatureFacts facts, NativeCompanionEntitlement entitlement,
        NativeCompanionCommandDefinition definition, NativeCompanionAuthorization authorization,
        NativeCombatActivityState state, NativeCompanionActivityRequest request,
        INativeCompanionCommandAuthority authority)
    {
        var permitted = AuthorizeUse(relationship, facts, entitlement, definition, authorization, state, request, authority);
        if (permitted.Status != "resolved") return permitted;
        var settlement = NativeCombatActivityResolution.Plan(state, request.Activity, authority);
        return settlement.Status == "resolved" && settlement.State is not null
            ? permitted with { Activity = settlement }
            : new(settlement.Status, Reason: settlement.Reason ?? "Ordinary activity settlement rejected.");
    }

    // Permission/consumption candidate only. The integrated execution path
    // composes the shared activity/event commitment exactly once.
    internal static NativeCompanionCommandUsePlan AuthorizeUse(NativeCompanionRelationship relationship,
        NativeCompanionCreatureFacts facts, NativeCompanionEntitlement entitlement,
        NativeCompanionCommandDefinition definition, NativeCompanionAuthorization authorization,
        NativeCombatActivityState state, NativeCompanionActivityRequest request,
        INativeCompanionCommandAuthority authority)
    {
        NativeCompanionCommandUsePlan Fail(string status, string reason) => new(status, Reason: reason);
        var activity = request.Activity;
        if (!Id(authorization.Id) || !Id(request.CheckpointId) || !Id(definition.Id) ||
            !Id(definition.ActivityId) || !Id(definition.ActivitySourceId) ||
            !Enum.IsDefined(definition.Window) || !Enum.IsDefined(definition.ActivityKind) ||
            definition.ActivityKind is NativeCombatActivityKind.StartTurn or NativeCombatActivityKind.EndTurn or
                NativeCombatActivityKind.ExpireDefense or NativeCombatActivityKind.ExpireChargeExposure)
            return Fail("invalid-input", "Invalid command or activity definition.");
        if (relationship.Deployment != NativeCompanionDeployment.Deployed ||
            !Applicable(relationship, facts, entitlement) ||
            entitlement.CommandIds?.Contains(definition.Id, StringComparer.Ordinal) != true ||
            definition.InvocationOccurrenceId != entitlement.OccurrenceId ||
            authorization.InvocationOccurrenceId != entitlement.OccurrenceId ||
            authorization.CharacterId != relationship.CharacterId ||
            authorization.RelationshipId != relationship.RelationshipId ||
            authorization.CreatureOccurrenceId != relationship.CreatureOccurrenceId ||
            authorization.EncounterId != state.EncounterId || authorization.ActorId != state.ActorId ||
            activity.EncounterId != state.EncounterId || activity.ActorId != state.ActorId ||
            authorization.CommandId != definition.Id || authorization.ActivityId != definition.ActivityId ||
            request.ActivityId != definition.ActivityId || authorization.Window != definition.Window ||
            activity.SourceId != definition.ActivitySourceId || activity.Kind != definition.ActivityKind ||
            !definition.AllowedCompanionPayments.Contains(activity.Payment) ||
            (authorization.RestrictedTargetId is not null && authorization.RestrictedTargetId != request.TargetId) ||
            (activity.OffensiveTargetId is not null && activity.OffensiveTargetId != request.TargetId))
            return Fail("unauthorized", "Activity does not match the applicable command permission.");
        if (authorization.Consumed || authorization.Revoked)
            return Fail("expired-authorization", "Permission is no longer usable.");
        if ((authorization.Window == NativeCompanionCommandWindow.Immediate && !Id(authorization.RequiredCheckpointId)) ||
            (authorization.Window == NativeCompanionCommandWindow.TurnLimited && !Id(authorization.RequiredTurnId)) ||
            (authorization.RequiredCheckpointId is not null && authorization.RequiredCheckpointId != request.CheckpointId) ||
            (authorization.RequiredTurnId is not null &&
             (authorization.RequiredTurnId != state.TurnId || authorization.RequiredTurnId != activity.TurnId)))
            return Fail("expired-authorization", "Permission is outside its authored checkpoint or turn.");
        if ((definition.IssueCostProcedureId is not null && !Id(authorization.IssueCostReceiptId)) ||
            (definition.RecurringCostProcedureId is not null && !Id(request.RecurringCostReceiptId)) ||
            (request.RecurringCostReceiptId is not null &&
             (request.RecurringCostReceiptId == authorization.IssueCostReceiptId ||
              request.RecurringCostReceiptId == activity.EventId)) ||
            (authorization.IssueCostReceiptId is not null && authorization.IssueCostReceiptId == activity.EventId))
            return Fail("missing-cost-evidence", "Required owner cost evidence is missing or conflated.");
        if (!authority.AuthorizesUse(relationship, facts, entitlement, definition, authorization, state, request))
            return Fail("unauthorized", "Current owner evidence does not authorize command use.");
        var next = authorization.Window is NativeCompanionCommandWindow.Immediate or NativeCompanionCommandWindow.SingleActivity
            ? authorization with { Consumed = true } : authorization;
        return new("resolved", next);
    }
}
