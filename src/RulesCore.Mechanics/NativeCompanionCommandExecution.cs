using RulesCore.Content;

namespace RulesCore.Mechanics;

// Snapshot of existing relationship, encounter and scheduler owners. The
// authorization collection is loaded with the relationship revision, not
// a new persistent aggregate. Actor IDs are owner-verified encounter mappings.
public sealed record NativeCompanionCommandExecutionState(
    NativeCompanionRelationshipState Relationships,
    IReadOnlyList<NativeCompanionAuthorization> Authorizations,
    NativeCombatActivityState OwnerActivity, NativeCombatActivityState CompanionActivity,
    NativeCombatEventState Events, string ScheduleOwnerId, long ScheduleRevision,
    NativeDelayInitiativeMode InitiativeMode,
    NativeCompanionCreatureFacts Facts, IReadOnlyList<NativeCompanionEntitlement> Entitlements,
    IReadOnlyList<NativeCompanionCapacityGrant> CapacityGrants,
    NativeCompanionScheduleEvidence? Schedule = null);

public sealed record NativeCompanionCommandExecutionScope(string RulesetId, string Fingerprint,
    string RelationshipId, long ExpectedRelationshipRevision, long ExpectedOwnerActivityRevision,
    long ExpectedCompanionActivityRevision, long ExpectedScheduleRevision,
    NativeDelayInitiativeMode InitiativeMode);

public sealed record NativeCompanionCommandIssueRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId,
    NativeCombatActivityCommand Commitment, NativeCombatEventCommand Checkpoint,
    string? RequiredCheckpointId = null, string? RequiredTurnId = null, string? RestrictedTargetId = null);

public sealed record NativeCompanionCommandExecutionRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId,
    NativeCompanionActivityRequest Use, NativeCombatEventCommand Checkpoint,
    NativeCombatActivityCommand? RecurringOwnerCost = null);

public sealed record NativeCompanionCommandExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null,
    NativeCompanionRelationshipState? Relationships = null,
    IReadOnlyList<NativeCompanionAuthorization>? Authorizations = null,
    NativeCombatActivityState? OwnerActivity = null,
    NativeCombatActivityState? CompanionActivity = null,
    NativeCombatEventState? Events = null,
    NativeCombatCommitmentPlan? Commitment = null, string? Reason = null);

public interface INativeCompanionCommandExecutionAuthority : INativeCompanionCommandAuthority, INativeCombatEventAuthority
{
    // Verify canonical definition, restored entitlement, complete roster,
    // actual creature capability/conditions, communication, target, owner and
    // creature actor mapping, the scheduler's actual mode and logical windows,
    // all read revisions, exact source cost and restrictions. The owner must
    // also verify the existing issued permission and historical issue payment.
    bool AuthorizesIssue(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
        NativeCompanionCommandIssueRequest request);
    bool AuthorizesExecution(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
        NativeCompanionCommandExecutionRequest request, NativeCompanionAuthorization authorization);
    // Only new claims, not historical issue receipts or scheduler references.
    // Check the existing committed receipt owner, including closed events.
    bool CanClaimReceipts(NativeCompanionCommandExecutionState current, IReadOnlyList<string> receipts);
    // Recheck all read dependencies and new receipt claims; receive the exact
    // staged activity/event, permission and all dependent effects together.
    // Refuse if an actual owner cannot participate. These methods do not write.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
        NativeCompanionCommandIssueRequest request, NativeCompanionCommandExecutionPlan candidate);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
        NativeCompanionCommandExecutionRequest request, NativeCompanionCommandExecutionPlan candidate);
}

// Bounded commitment receiving: no new turn, scheduler, capability execution,
// persistence or implicit payment policy. Underlying effects settle through
// their existing receivers after the paid activity's commitment.
public static class NativeCompanionCommandExecution
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static NativeCompanionCommandExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static string? ValidateScope(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState s,
        NativeCompanionCommandExecutionScope scope, NativeCompanionCommandDefinition d,
        out NativeCompanionRelationship? relationship, out NativeCompanionEntitlement? entitlement)
    {
        entitlement = null;
        var invalid = ValidateRelationshipScope(catalog, s, scope, true, out relationship);
        if (invalid is not null) return invalid;
        if (!Id(d.Id) || !Id(d.ActivityId) || !Id(d.ActivitySourceId) ||
            !Id(d.InvocationOccurrenceId) || !Enum.IsDefined(d.Window) || !Enum.IsDefined(d.ActivityKind) ||
            d.ActivityKind is NativeCombatActivityKind.StartTurn or NativeCombatActivityKind.EndTurn or
                NativeCombatActivityKind.ExpireDefense or NativeCombatActivityKind.ExpireChargeExposure ||
            d.AllowedCompanionPayments is not { Count: > 0 } ||
            d.AllowedCompanionPayments.Any(p => !Enum.IsDefined(p)) ||
            d.AllowedCompanionPayments.Distinct().Count() != d.AllowedCompanionPayments.Count)
            return "invalid-input";
        var rel = relationship!;
        entitlement = s.Entitlements.SingleOrDefault(e => e.OccurrenceId == d.InvocationOccurrenceId);
        return entitlement is not null && NativeCompanionPermissions.Applicable(rel, s.Facts, entitlement) &&
            entitlement.CommandIds?.Contains(d.Id, StringComparer.Ordinal) == true ? null : "unauthorized";
    }

    // The same relationship/scheduler gate serves a directed command or an
    // ordinary autonomous activity. Only the former consumes directed scope.
    internal static string? ValidateRelationshipScope(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState s,
        NativeCompanionCommandExecutionScope scope, bool directed, out NativeCompanionRelationship? relationship)
    {
        relationship = null;
        if (scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint)
            return "ruleset-version-mismatch";
        if (s.Relationships.Revision != scope.ExpectedRelationshipRevision ||
            s.OwnerActivity.Revision != scope.ExpectedOwnerActivityRevision ||
            s.CompanionActivity.Revision != scope.ExpectedCompanionActivityRevision ||
            s.ScheduleRevision != scope.ExpectedScheduleRevision)
            return "stale-revision";
        if (s.Relationships.Revision is < 0 or long.MaxValue || s.ScheduleRevision < 0 ||
            !Id(s.ScheduleOwnerId) || !Enum.IsDefined(s.InitiativeMode) || s.InitiativeMode != scope.InitiativeMode ||
            !NativeCombatActivityResolution.Valid(s.OwnerActivity) ||
            !NativeCombatActivityResolution.Valid(s.CompanionActivity) ||
            s.OwnerActivity.ActorId == s.CompanionActivity.ActorId ||
            s.OwnerActivity.EncounterId != s.Events.EncounterId || s.CompanionActivity.EncounterId != s.Events.EncounterId ||
            s.OwnerActivity.Budget.PolicyId != s.CompanionActivity.Budget.PolicyId ||
            !Id(scope.RelationshipId) ||
            s.Authorizations.Any(a => a is null || !Id(a.Id) || a.CharacterId != s.Relationships.CharacterId) ||
            s.Authorizations.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != s.Authorizations.Count ||
            s.Entitlements.Any(e => e.CharacterId != s.Relationships.CharacterId || !Id(e.OccurrenceId) || !Id(e.SourceId)) ||
            s.Entitlements.Select(e => e.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != s.Entitlements.Count)
            return "invalid-input";
        if (!NativeCompanionInitiativeReceiving.MatchesSchedule(s) || s.Schedule!.RelationshipId != scope.RelationshipId)
            return "unresolved-schedule";
        var capacity = NativeCompanionRelationships.ResolveCapacity(s.Relationships.CharacterId, s.CapacityGrants);
        var capacityStatus = NativeCompanionRelationships.CheckCapacity(s.Relationships.CharacterId,
            s.Relationships.Maintained, directed ? [scope.RelationshipId] : [], capacity);
        if (capacityStatus != "resolved") return capacityStatus;
        relationship = s.Relationships.Maintained.SingleOrDefault(r => r.RelationshipId == scope.RelationshipId);
        if (relationship is not { Deployment: NativeCompanionDeployment.Deployed }) return "unauthorized";
        var rel = relationship;
        var attached = s.Entitlements.Where(e => rel.InvocationOccurrenceIds.Contains(e.OccurrenceId, StringComparer.Ordinal)).ToArray();
        if (rel.InvocationOccurrenceIds.Distinct(StringComparer.Ordinal).Count() != rel.InvocationOccurrenceIds.Count ||
            attached.Length != rel.InvocationOccurrenceIds.Count ||
            rel.DefinitionId != s.Facts.DefinitionId ||
            !NativeCompanionRelationships.HasAccess(rel.CharacterId, s.Facts, attached))
            return "unauthorized";
        return null;
    }

    // A bounded ordinary owner cost. Specialized resource, granted action/
    // reaction and complex dependent expenditure require their actual receiver.
    private static bool OrdinaryCost(NativeCombatActivityCommand c, string procedure) =>
        c.SourceId == procedure && c.Kind is (NativeCombatActivityKind.Action or
            NativeCombatActivityKind.BonusActivity or NativeCombatActivityKind.Reaction or
            NativeCombatActivityKind.ReplaceAttack or NativeCombatActivityKind.ObjectInteraction) &&
        c.Payment is (NativeCombatPayment.PrimaryAction or NativeCombatPayment.BonusAction or
            NativeCombatPayment.Reaction or NativeCombatPayment.AttackSlot or NativeCombatPayment.ObjectInteraction);

    private static bool AtCommitment(NativeCombatEventState events, NativeCombatActivityCommand activity,
        NativeCombatEventCommand cp) =>
        cp.Operation == NativeCombatEventOperation.Provisional && Id(cp.CommandId) && Id(cp.EvidenceId) &&
        cp.ActivityId == activity.EventId && events.Stack?.LastOrDefault() is
            { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false } frame &&
        frame.Opening.ActivityId == activity.EventId && frame.Opening.ActorId == activity.ActorId &&
        frame.Opening.SourceId == activity.SourceId;

    private static bool Fresh(NativeCompanionCommandExecutionState s, NativeCombatActivityCommand activity,
        NativeCombatEventCommand cp, string[] additional, INativeCompanionCommandExecutionAuthority authority,
        out string[] receipts)
    {
        receipts = new[] { activity.EventId, cp.CommandId, cp.EvidenceId! }.Concat(additional).ToArray();
        return receipts.All(Id) && receipts.Distinct(StringComparer.Ordinal).Count() == receipts.Length &&
            NativeCombatEventResolution.FreshCheckpointReceipts(s.Events, receipts.Skip(1).ToArray()) &&
            authority.CanClaimReceipts(s, receipts);
    }

    private static NativeCompanionCommandExecutionPlan Candidate(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState s, NativeCompanionRelationship relationship,
        NativeCombatActivityCommand activity, NativeCombatEventCommand cp,
        NativeCombatCommitmentPlan commitment, NativeCombatActivityState nextOwner,
        NativeCombatActivityState nextCompanion, IReadOnlyList<NativeCompanionAuthorization> permissions,
        string[] receipts, string? targetId)
    {
        var nextRelationships = s.Relationships with { Revision = s.Relationships.Revision + 1 };
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            s.Events.EncounterId, activity.ActorId, targetId ?? s.CompanionActivity.ActorId, activity.SourceId,
            activity.EventId, cp.CommandId, cp.EvidenceId!, Array.AsReadOnly(receipts),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("companion-relationship", relationship.CharacterId, s.Relationships.Revision, nextRelationships.Revision),
                new("activity", s.OwnerActivity.ActorId, s.OwnerActivity.Revision, nextOwner.Revision),
                new("activity", s.CompanionActivity.ActorId, s.CompanionActivity.Revision, nextCompanion.Revision),
                new("events", s.Events.EncounterId, s.Events.Revision, commitment.Events!.Revision),
                new("schedule", s.ScheduleOwnerId, s.ScheduleRevision, s.ScheduleRevision)
            }));
        return new("ready-for-owner-commit", envelope, nextRelationships, Array.AsReadOnly(permissions.ToArray()),
            nextOwner, nextCompanion, commitment.Events, commitment);
    }

    // The enclosing command transaction receives the same dependency reads
    // as the nested ordinary commitment, not just its relationship snapshot.
    private static NativeCompanionCommandExecutionPlan WithReads(NativeCompanionCommandExecutionPlan candidate,
        IReadOnlyList<NativeCombatExecutionRevision> reads)
    {
        var envelope = candidate.Envelope!;
        var revisions = envelope.Revisions.ToList();
        foreach (var read in reads.Concat(candidate.Commitment?.AttackCapacityReadRevisions ?? []))
        {
            var existing = revisions.SingleOrDefault(v => v.Domain == read.Domain && v.OwnerId == read.OwnerId);
            if (existing is null) revisions.Add(read);
            else if (existing.ExpectedRevision != read.ExpectedRevision || read.ExpectedRevision != read.CandidateRevision)
                return Fail("stale-revision", "Attack capacity or command read conflicts with the final receiving dependencies.");
        }
        return candidate with { Envelope = envelope with { Revisions = revisions.AsReadOnly() } };
    }

    public static NativeCompanionCommandExecutionPlan Issue(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState s, NativeCompanionCommandIssueRequest r,
        INativeCompanionCommandExecutionAuthority authority) => IssueBound(catalog, s, r, authority, []);

    internal static NativeCompanionCommandExecutionPlan IssueBound(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState s, NativeCompanionCommandIssueRequest r,
        INativeCompanionCommandExecutionAuthority authority, IReadOnlyList<NativeCombatExecutionRevision> reads)
    {
        var invalid = ValidateScope(catalog, s, r.Scope, r.Definition, out var rel, out var entitlement);
        if (invalid is not null) return Fail(invalid, "Current command scope or entitlement rejected.");
        var d = r.Definition;
        var pay = r.Commitment;
        var cp = r.Checkpoint;
        if (!Id(r.AuthorizationId) || s.Authorizations.Any(a => a.Id == r.AuthorizationId) ||
            (r.RequiredCheckpointId is not null && !Id(r.RequiredCheckpointId)) ||
            (r.RequiredTurnId is not null && !Id(r.RequiredTurnId)) ||
            (r.RestrictedTargetId is not null && !Id(r.RestrictedTargetId)) ||
            d.Window == NativeCompanionCommandWindow.Immediate && !Id(r.RequiredCheckpointId) ||
            d.Window == NativeCompanionCommandWindow.TurnLimited && !Id(r.RequiredTurnId) ||
            pay.ActorId != s.OwnerActivity.ActorId ||
            (d.IssueCostProcedureId is { } procedure
                ? !OrdinaryCost(pay, procedure)
                : pay.SourceId != d.Id || pay.Kind != NativeCombatActivityKind.FreeActivity || pay.Payment != NativeCombatPayment.None))
            return Fail("invalid-input", "Exact authored issue cost, new authorization and timing required.");
        if (!AtCommitment(s.Events, pay, cp)) return Fail("invalid-timing", "Exact current issuance event required.");
        if (!authority.AuthorizesIssue(catalog, s, r)) return Fail("unauthorized", "Owner did not verify issuance.");
        if (!Fresh(s, pay, cp, [r.AuthorizationId], authority, out var receipts))
            return Fail("duplicate-event", "Issuance receipt or authorization already claimed.");
        var commitment = NativeCombatCommitmentResolution.Plan(s.OwnerActivity, s.Events, pay, cp, authority, authority);
        if (commitment.Status != "resolved" || commitment.Activity is null || commitment.Events is null)
            return Fail(commitment.Status, commitment.Reason ?? "Issue commitment rejected.");
        var authorization = new NativeCompanionAuthorization(r.AuthorizationId, rel!.CharacterId, rel.RelationshipId,
            rel.CreatureOccurrenceId, s.Events.EncounterId, s.CompanionActivity.ActorId, entitlement!.OccurrenceId,
            d.Id, d.ActivityId, d.Window, d.IssueCostProcedureId is null ? null : pay.EventId,
            r.RequiredCheckpointId, r.RequiredTurnId, r.RestrictedTargetId);
        var candidate = Candidate(catalog, s, rel, pay, cp, commitment, commitment.Activity,
            s.CompanionActivity, s.Authorizations.Append(authorization).ToArray(), receipts, s.CompanionActivity.ActorId);
        candidate = WithReads(candidate, reads);
        if (candidate.Envelope is null) return candidate;
        return authority.CanReceiveAtomically(catalog, s, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Issuance, expenditure and receipt claims require atomic receiving.");
    }

    public static NativeCompanionCommandExecutionPlan Use(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState s, NativeCompanionCommandExecutionRequest r,
        INativeCompanionCommandExecutionAuthority authority) => UseBound(catalog, s, r, authority, []);

    internal static NativeCompanionCommandExecutionPlan UseBound(NativeCatalogSnapshot catalog,
        NativeCompanionCommandExecutionState s, NativeCompanionCommandExecutionRequest r,
        INativeCompanionCommandExecutionAuthority authority, IReadOnlyList<NativeCombatExecutionRevision> reads)
    {
        var invalid = ValidateScope(catalog, s, r.Scope, r.Definition, out var rel, out var entitlement);
        if (invalid is not null) return Fail(invalid, "Current command scope or entitlement rejected.");
        var d = r.Definition;
        var use = r.Use;
        var pay = use.Activity;
        var cp = r.Checkpoint;
        var authorization = s.Authorizations.SingleOrDefault(a => a.Id == r.AuthorizationId);
        if (authorization is null) return Fail("unauthorized", "No current issued permission.");
        if (use.CheckpointId != cp.EvidenceId || !AtCommitment(s.Events, pay, cp))
            return Fail("invalid-timing", "Exact current companion commitment required.");
        var cost = r.RecurringOwnerCost;
        if (d.RecurringCostProcedureId is { } procedure
            ? cost is null || !OrdinaryCost(cost, procedure) || cost.ActorId != s.OwnerActivity.ActorId ||
                cost.EventId != use.RecurringCostReceiptId
            : cost is not null || use.RecurringCostReceiptId is not null)
            return Fail("missing-cost-evidence", "Exact authored recurring owner commitment required.");
        if (!authority.AuthorizesExecution(catalog, s, r, authorization))
            return Fail("unauthorized", "Owner did not verify current issuance, costs and execution.");
        var permitted = NativeCompanionPermissions.AuthorizeUse(rel!, s.Facts, entitlement!, d,
            authorization, s.CompanionActivity, use, authority);
        if (permitted.Status != "resolved" || permitted.Authorization is null)
            return Fail(permitted.Status, permitted.Reason ?? "Permission rejected.");
        if (!Fresh(s, pay, cp, cost is null ? [] : [cost.EventId], authority, out var receipts) ||
            receipts.Contains(authorization.Id, StringComparer.Ordinal) ||
            authorization.IssueCostReceiptId is { } issue && receipts.Contains(issue, StringComparer.Ordinal))
            return Fail("duplicate-event", "Commitment or recurring cost receipt is not fresh.");
        var nextOwner = s.OwnerActivity;
        if (cost is not null)
        {
            // The source-specific command cost is subordinate to this existing
            // activity, not a separate turn or second event. The exact owner
            // verifies all dependent receiving in the combined transaction.
            var paid = NativeCombatActivityResolution.Plan(s.OwnerActivity, cost, authority);
            if (paid.Status != "resolved" || paid.State is null)
                return Fail(paid.Status, paid.Reason ?? "Recurring owner cost rejected.");
            nextOwner = paid.State;
        }
        var commitment = NativeCombatCommitmentResolution.Plan(s.CompanionActivity, s.Events, pay, cp, authority, authority);
        if (commitment.Status != "resolved" || commitment.Activity is null || commitment.Events is null)
            return Fail(commitment.Status, commitment.Reason ?? "Companion commitment rejected.");
        var permissions = s.Authorizations.Select(a => a.Id == authorization.Id ? permitted.Authorization : a).ToArray();
        var candidate = Candidate(catalog, s, rel!, pay, cp, commitment, nextOwner, commitment.Activity,
            permissions, receipts, use.TargetId);
        candidate = WithReads(candidate, reads);
        if (candidate.Envelope is null) return candidate;
        return authority.CanReceiveAtomically(catalog, s, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Owner cost, activity, permission consumption and receipts require atomic receiving.");
    }
}
