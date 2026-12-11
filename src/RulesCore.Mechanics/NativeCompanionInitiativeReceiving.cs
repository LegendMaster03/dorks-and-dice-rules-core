using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only mapping of the actual encounter scheduler's existing
/// controller link, effective initiative, active block and current logical
/// actor turns. It neither builds a layout nor advances the scheduler.
/// The owning scheduler must independently establish each placement and
/// the current boundary history; a preview is not authoritative evidence.</summary>
public sealed record NativeCompanionScheduleEvidence(string EncounterId, string ScheduleOwnerId,
    long Revision, NativeDelayInitiativeMode Mode, string ActiveBlockId,
    IReadOnlyList<string> ActiveMemberIds, string OwnerActorId, string CompanionActorId,
    string CompanionControllerId, decimal OwnerEffectiveInitiative, decimal CompanionEffectiveInitiative,
    string? OwnerOpenTurnId, string? CompanionOpenTurnId,
    string RelationshipId, string CreatureOccurrenceId);

public sealed record NativeCompanionBoundaryRequest(string RelationshipId, long ExpectedRelationshipRevision,
    long ExpectedOtherActivityRevision, NativeCombatBoundaryExecutionRequest Boundary);

public sealed record NativeCompanionBoundaryPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatBoundaryExecutionPlan? Boundary = null,
    NativeCompanionRelationshipState? Relationships = null,
    IReadOnlyList<NativeCompanionAuthorization>? Authorizations = null, string? Reason = null);

public interface INativeCompanionBoundaryAuthority : INativeCombatBoundaryExecutionAuthority
{
    // Verify the actual existing scheduler/controller link, correct complete
    // roster and due actor boundary, ordinary Delay semantics, existing
    // relationship/permission scope and all historical claims. No additional
    // turn or refresh is authorized by the companion relationship.
    bool AuthorizesCompanionBoundary(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
        NativeCombatBoundaryExecutionState actor, NativeCompanionBoundaryRequest request);
    bool CanReceiveCompanionBoundaryAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
        NativeCombatBoundaryExecutionState actor, NativeCompanionBoundaryRequest request,
        NativeCompanionBoundaryPlan candidate);
}

/// <summary>Composition of the existing logical turn receiver with the
/// relationship owner. Uses Standard singleton blocks or Block Initiative
/// active members from the actual scheduler, not a second initiative engine.</summary>
public static class NativeCompanionInitiativeReceiving
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 256;

    internal static bool MatchesSchedule(NativeCompanionCommandExecutionState s)
    {
        if (s.Schedule is not { } schedule || schedule.EncounterId != s.Events.EncounterId ||
            schedule.ScheduleOwnerId != s.ScheduleOwnerId || schedule.Revision != s.ScheduleRevision ||
            schedule.Mode != s.InitiativeMode || !Enum.IsDefined(schedule.Mode) ||
            !Id(schedule.ActiveBlockId) || schedule.ActiveMemberIds is not { Count: > 0 and <= 4096 } members ||
            members.Any(id => !Id(id)) || members.Distinct(StringComparer.Ordinal).Count() != members.Count ||
            schedule.Mode == NativeDelayInitiativeMode.Standard && members.Count != 1 ||
            !Id(schedule.RelationshipId) || !Id(schedule.CreatureOccurrenceId) ||
            s.Relationships.Maintained.Count(r => r.RelationshipId == schedule.RelationshipId &&
                r.CreatureOccurrenceId == schedule.CreatureOccurrenceId && r.DefinitionId == s.Facts.DefinitionId &&
                r.Deployment == NativeCompanionDeployment.Deployed) != 1 ||
            schedule.OwnerActorId != s.OwnerActivity.ActorId || schedule.CompanionActorId != s.CompanionActivity.ActorId ||
            schedule.CompanionControllerId != schedule.OwnerActorId || schedule.OwnerActorId == schedule.CompanionActorId ||
            schedule.OwnerEffectiveInitiative != schedule.CompanionEffectiveInitiative ||
            schedule.OwnerOpenTurnId != s.OwnerActivity.TurnId || schedule.CompanionOpenTurnId != s.CompanionActivity.TurnId ||
            s.OwnerActivity.Budget.OnTurn && !members.Contains(schedule.OwnerActorId, StringComparer.Ordinal) ||
            s.CompanionActivity.Budget.OnTurn && !members.Contains(schedule.CompanionActorId, StringComparer.Ordinal) ||
            schedule.OwnerOpenTurnId is not null && schedule.OwnerOpenTurnId == schedule.CompanionOpenTurnId)
            return false;
        return true;
    }

    public static NativeCompanionBoundaryPlan Plan(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState current, NativeCombatBoundaryExecutionState actor,
        long effectRevision, NativeCompanionBoundaryRequest request, INativeCompanionBoundaryAuthority authority) =>
        PlanBound(catalog, current, actor, effectRevision, request, authority, []);

    internal static NativeCompanionBoundaryPlan PlanBound(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState current, NativeCombatBoundaryExecutionState actor,
        long effectRevision, NativeCompanionBoundaryRequest request, INativeCompanionBoundaryAuthority authority,
        IReadOnlyList<NativeCombatExecutionRevision> reads)
    {
        NativeCompanionBoundaryPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request.Boundary;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (request.ExpectedRelationshipRevision != current.Relationships.Revision ||
            r.ExpectedScheduleRevision != current.ScheduleRevision)
            return Fail("stale-revision", "Relationship or schedule changed.");
        if (!MatchesSchedule(current) || current.Schedule!.RelationshipId != request.RelationshipId ||
            !NativeCombatActivityResolution.Valid(current.OwnerActivity) ||
            !NativeCombatActivityResolution.Valid(current.CompanionActivity) ||
            current.Relationships.Revision is < 0 or long.MaxValue ||
            r.ScheduleOwnerId != current.ScheduleOwnerId || r.InitiativeMode != current.InitiativeMode ||
            actor.Events != current.Events)
            return Fail("unresolved-schedule", "Exact shared controller mapping, active block and actor snapshots required.");
        var isCompanion = actor.Activity.ActorId == current.CompanionActivity.ActorId;
        if (!isCompanion && actor.Activity.ActorId != current.OwnerActivity.ActorId)
            return Fail("invalid-input", "Boundary actor is not an actual participant.");
        var expected = isCompanion ? current.CompanionActivity : current.OwnerActivity;
        var other = isCompanion ? current.OwnerActivity : current.CompanionActivity;
        if (actor.Activity != expected || other.Revision != request.ExpectedOtherActivityRevision)
            return Fail("stale-revision", "Exact independent actor revisions required.");
        var relationship = current.Relationships.Maintained.SingleOrDefault(x => x.RelationshipId == request.RelationshipId);
        var capacity = NativeCompanionRelationships.ResolveCapacity(current.Relationships.CharacterId, current.CapacityGrants);
        if (NativeCompanionRelationships.CheckCapacity(current.Relationships.CharacterId,
                current.Relationships.Maintained, [], capacity) != "resolved" ||
            relationship is not { Deployment: NativeCompanionDeployment.Deployed } ||
            relationship.DefinitionId != current.Facts.DefinitionId ||
            !NativeCompanionRelationships.HasAccess(relationship.CharacterId, current.Facts,
                current.Entitlements.Where(e => relationship.InvocationOccurrenceIds.Contains(e.OccurrenceId, StringComparer.Ordinal)).ToArray()))
            return Fail("unauthorized", "Actual deployed relationship and access required.");
        if (!current.Schedule!.ActiveMemberIds.Contains(actor.Activity.ActorId, StringComparer.Ordinal))
            return Fail("invalid-timing", "Actor is not a member of the actual active scheduler block.");
        if (current.Authorizations.Any(a => a is null || a.CharacterId != relationship.CharacterId) ||
            current.Authorizations.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != current.Authorizations.Count)
            return Fail("invalid-input", "Exact current authorization coverage required.");
        if (!authority.AuthorizesCompanionBoundary(catalog, current, actor, request))
            return Fail("unauthorized", "Existing scheduler did not verify the exact logical boundary.");
        var boundary = NativeCombatBoundaryExecution.Plan(catalog, actor, current.ScheduleRevision, effectRevision, r, authority);
        if (boundary.Status != "ready-for-owner-commit" || boundary.Envelope is not { } envelope ||
            boundary.Boundary?.Activity is not { } next)
            return Fail(boundary.Status, boundary.Reason ?? "Ordinary logical boundary rejected.");

        // Expire turn-bound authorizations only when that actual companion
        // turn ends. Continuing, unrelated and already consumed permissions
        // remain as recorded. Other checkpoint expiration remains with the
        // existing event owner. Never issue or refresh a permission here.
        var permissions = current.Authorizations.Select(a =>
            isCompanion && r.Boundary.Boundary.Phase == NativeEffectBoundaryPhase.End &&
            expected.Budget.OnTurn && !next.Budget.OnTurn &&
            a.RelationshipId == relationship.RelationshipId && a.CreatureOccurrenceId == relationship.CreatureOccurrenceId &&
            a.ActorId == expected.ActorId && a.EncounterId == expected.EncounterId &&
            a.RequiredTurnId == expected.TurnId && !a.Consumed && !a.Revoked
                ? a with { Revoked = true } : a).ToArray();
        var changed = !permissions.SequenceEqual(current.Authorizations);
        var relationships = changed ? current.Relationships with { Revision = current.Relationships.Revision + 1 } : current.Relationships;
        var dependencies = new NativeCombatExecutionRevision[] {
            new("companion-relationship", relationship.CharacterId, current.Relationships.Revision, relationships.Revision),
            new("activity", other.ActorId, other.Revision, other.Revision)
        };
        // Regeneration and the enclosing roster both depend on the mapped
        // individual and may include the same external progression reads.
        // The combined owner receives one exact revision per dependency.
        var revisions = envelope.Revisions.ToList();
        foreach (var read in dependencies.Concat(reads))
        {
            var existing = revisions.SingleOrDefault(v => v.Domain == read.Domain && v.OwnerId == read.OwnerId);
            if (existing is null) revisions.Add(read);
            else if (existing != read)
                return Fail("stale-revision", "Boundary and companion receiving dependencies disagree.");
        }
        var candidate = new NativeCompanionBoundaryPlan("ready-for-owner-commit", envelope with {
            Revisions = revisions.AsReadOnly()
        }, boundary, relationships, Array.AsReadOnly(permissions));
        return authority.CanReceiveCompanionBoundaryAtomically(catalog, current, actor, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Existing scheduler, boundary, effects and permissions require atomic receiving.");
    }
}
