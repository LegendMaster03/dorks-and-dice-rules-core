using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// A bounded authored delegation: the companion executes its own ordinary
// Skill check for an owner's task. No universal Help bonus, extra dice,
// second payment, permission transfer or independent check formula.
public sealed record NativeCompanionCooperativeSkillState(
    NativeCompanionCommandExecutionState Command, Guid CharacterId, long CharacterRevision,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> Acquisitions,
    NativeEffectiveCreatureRequest Creature, long CreatureStateRevision, long EffectRevision,
    IReadOnlyList<NativeCompanionOtherProjectionEvidence>? OtherCreatures = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null,
    NativeCreatureAdvancementEvidence? Advancement = null);

public sealed record NativeCompanionOtherProjectionEvidence(NativeEffectiveCreatureRequest Projection, long StateRevision,
    NativeCreatureAdvancementEvidence? Advancement = null);

public sealed record NativeCompanionCooperativeSkillRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    NativeCombatTimedAbilityCheckRequest Check, string? RelationshipCapabilityOccurrenceKey = null,
    NativeCompanionCooperationKind Kind = NativeCompanionCooperationKind.Skill);

public interface INativeCompanionCooperativeSkillAuthority : INativeCombatTimedAbilityCheckAuthority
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

// The actual scene/check owner supplies verified observed facts. These are
// references, not a new knowledge store, a universal communication channel,
// an automatic information grant or a second perception roll.
public sealed record NativeCompanionObservationEvidence(string ObservationId, string ObserverActorId,
    string SubjectId, string ReceiverActorId, string HistoricalRollReceiptId, int CheckTotal,
    IReadOnlyList<string> ObservedFactIds, string CommunicationEvidenceId);

public sealed record NativeCompanionObservationDeliveryRequest(NativeCompanionCooperativeSkillRequest PaidCheck,
    NativeCompanionObservationEvidence Evidence, NativeCombatEventCommand Checkpoint, string DeliveryReceiptId);

public sealed record NativeCompanionObservationDeliveryPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatEventState? Events = null, NativeCompanionObservationEvidence? Delivery = null, string? Reason = null);

public interface INativeCompanionObservationDeliveryAuthority : INativeCombatEventAuthority
{
    // Verify actual already committed check and exact total, observed subject
    // and specific discoverable facts, live communication eligibility/channel,
    // current recipient mapping and all historical payment/roll receipts.
    bool AuthorizesObservationDelivery(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionObservationDeliveryRequest request, NativeCompanionAuthorization authorization,
        NativeApplicableRecipientGrant? capability);
    // Existing encounter/scene and participant owners receive the exact
    // disclosed observations and terminal checkpoint together, or refuse.
    bool CanReceiveObservationAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionObservationDeliveryRequest request, NativeCompanionObservationDeliveryPlan candidate,
        NativeApplicableRecipientGrant? capability);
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

        if (r.Kind is not (NativeCompanionCooperationKind.Skill or NativeCompanionCooperationKind.SharedPerception))
            return Fail("invalid-input", "This receiver supports Skill checks or explicitly granted shared perception checks.");
        // Shared perception is bounded to the existing native Perception Skill.
        // The owner verifies actual communication/sensory context and reports
        // the result to the identified participant; no universal telepathy.
        if (r.Kind == NativeCompanionCooperationKind.SharedPerception && skillId != "skill.perception")
            return Fail("invalid-input", "Shared perception requires an actual native Perception check.");
        var bound = NativeCompanionCooperativeBinding.Resolve(catalog, s, r.Scope, r.Definition,
            r.AuthorizationId, r.CapabilityId, r.RelationshipCapabilityOccurrenceKey, r.Kind,
            r.CommitmentEvidenceId, check.Checkpoint.ActivityId, check.SourceId, check.RollReceiptId,
            check.Checkpoint.CommandId);
        if (bound.Status != "resolved" || bound.Creature is not { } effective ||
            bound.Relationship is not { } relationship || bound.Authorization is not { } auth)
            return Fail(bound.Status, bound.Reason ?? "Current paid cooperative scope unresolved.");
        var relationshipCapability = bound.RelationshipCapability;
        if (effective.Values.GetValueOrDefault(skillId + ".total") is not { Status: "resolved", Value: int total })
            return Fail("unresolved-check", "Current native Skill total unresolved.");
        if (check.VerifiedModifier != total)
            return Fail("invalid-check-evidence", "Exact projected Skill modifier required.");
        if (!authority.AuthorizesCooperation(catalog, s, r, auth, relationshipCapability))
            return Fail("unauthorized", "Actual delegated task, payment history and check evidence were not verified.");

        // The ordinary check owner handles dice, conditions, timed effects
        // and the checkpoint. No companion-specific roll arithmetic.
        var plan = NativeCombatTimedAbilityCheck.Plan(catalog, command.CompanionActivity,
            command.Events, s.EffectRevision, check, authority);
        if (plan.Status != "ready-for-owner-commit" || plan.Envelope is not { } envelope)
            return Fail(plan.Status, plan.Reason ?? "Ordinary Skill check rejected.");
        var dependencies = NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship, effective);
        var candidate = plan with { Envelope = envelope with
        {
            Revisions = Array.AsReadOnly(envelope.Revisions.Concat(dependencies).ToArray())
        }};
        return authority.CanReceiveCooperationAtomically(catalog, s, r, candidate, relationshipCapability) ? candidate :
            Fail("owner-transaction-unavailable", "Cooperative check and its exact participant dependencies require atomic receiving.");
    }
    // Deliver an already committed Perception result to the authorized
    // owner participant. Never recalculate a roll after timed effects were
    // consumed, reveal another target's facts or grant universal telepathy.
    internal static NativeCompanionObservationDeliveryPlan PlanObservation(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s, NativeCompanionObservationDeliveryRequest request,
        INativeCompanionObservationDeliveryAuthority authority)
    {
        NativeCompanionObservationDeliveryPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request.PaidCheck;
        var e = request.Evidence;
        var cp = request.Checkpoint;
        var command = s.Command;
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision || s.CreatureStateRevision != r.ExpectedCreatureStateRevision ||
            command.Events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Character, individual or event state changed.");
        if (r.Kind != NativeCompanionCooperationKind.SharedPerception || r.Check.SkillId != "skill.perception" ||
            r.Check.Check.ActorId != command.CompanionActivity.ActorId || e.ObserverActorId != r.Check.Check.ActorId ||
            e.ReceiverActorId != command.OwnerActivity.ActorId || !Id(e.ObservationId) || !Id(e.SubjectId) ||
            !Id(e.CommunicationEvidenceId) || e.ObservedFactIds is not { Count: <= 100 } ||
            e.ObservedFactIds.Any(id => !Id(id)) ||
            e.ObservedFactIds.Distinct(StringComparer.Ordinal).Count() != e.ObservedFactIds.Count ||
            e.HistoricalRollReceiptId != r.Check.RollReceiptId ||
            cp.EncounterId != command.Events.EncounterId || cp.ActivityId != r.Check.Checkpoint.ActivityId ||
            cp.Operation != NativeCombatEventOperation.Resolve || cp.Outcome != NativeCombatEventOutcome.Completed ||
            cp.EvidenceId != request.DeliveryReceiptId)
            return Fail("invalid-input", "Exact historical observation, authorized receiver and terminal delivery checkpoint required.");
        var bound = NativeCompanionCooperativeBinding.Resolve(catalog, s, r.Scope, r.Definition,
            r.AuthorizationId, r.CapabilityId, r.RelationshipCapabilityOccurrenceKey, NativeCompanionCooperationKind.SharedPerception,
            e.HistoricalRollReceiptId, cp.ActivityId, r.Check.SourceId, request.DeliveryReceiptId, cp.CommandId);
        if (bound.Status != "resolved" || bound.Creature is not { } effective ||
            bound.Relationship is not { } relationship || bound.Authorization is not { } auth)
            return Fail(bound.Status, bound.Reason ?? "Current paid observation scope unresolved.");
        if (auth.RestrictedTargetId is { } target && target != e.SubjectId)
            return Fail("unauthorized", "Observation is outside the actual command subject.");
        var historical = new[] { r.AuthorizationId, r.CommitmentEvidenceId, r.Check.RollReceiptId,
            r.Check.Checkpoint.CommandId, cp.ActivityId, e.ObservationId, e.CommunicationEvidenceId };
        if (historical.Distinct(StringComparer.Ordinal).Count() != historical.Length ||
            historical.Contains(cp.CommandId, StringComparer.Ordinal) ||
            historical.Contains(request.DeliveryReceiptId, StringComparer.Ordinal) ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(command.Events, cp.CommandId, request.DeliveryReceiptId) ||
            !authority.AuthorizesObservationDelivery(catalog, s, request, auth, bound.RelationshipCapability))
            return Fail("unauthorized", "Actual retained check, observed facts and communication evidence not verified.");
        var advanced = NativeCombatEventResolution.Plan(command.Events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Observation delivery checkpoint rejected.");
        var revisions = NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship, effective)
            .Concat(new NativeCombatExecutionRevision[] {
                new("activity", command.CompanionActivity.ActorId, command.CompanionActivity.Revision, command.CompanionActivity.Revision),
                new("events", command.Events.EncounterId, command.Events.Revision, next.Revision)
            }).ToArray();
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            command.Events.EncounterId, e.ObserverActorId, e.ReceiverActorId, r.Check.SourceId,
            cp.ActivityId, request.DeliveryReceiptId, cp.CommandId,
            Array.AsReadOnly(new[] { request.DeliveryReceiptId, cp.CommandId }), Array.AsReadOnly(revisions));
        var candidate = new NativeCompanionObservationDeliveryPlan("ready-for-owner-commit", envelope, next,
            e with { ObservedFactIds = Array.AsReadOnly(e.ObservedFactIds.ToArray()) });
        return authority.CanReceiveObservationAtomically(catalog, s, request, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Exact disclosed observation and terminal event require atomic receiving.");
    }
}

// Shared read/permission composition for concrete cooperation receivers.
// Underlying activity/effect owners still verify exact execution evidence.
internal sealed record NativeCompanionCooperativeBindingResult(string Status,
    NativeEffectiveCreatureProjection? Creature = null, NativeCompanionRelationship? Relationship = null,
    NativeCompanionAuthorization? Authorization = null, NativeApplicableRecipientGrant? RelationshipCapability = null,
    string? Reason = null);

internal static class NativeCompanionCooperativeBinding
{
    internal static NativeCompanionBoundProjection ProjectTarget(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s, string relationshipId)
    {
        var others = s.OtherCreatures ?? [];
        if (s.CharacterId.ToString("D") != s.Command.Relationships.CharacterId || s.CreatureStateRevision < 0 ||
            others.Any(e => e is null || e.StateRevision < 0 || e.Projection.OccurrenceId == s.Creature.OccurrenceId) ||
            !s.Command.Relationships.Maintained.Any(rel => rel.RelationshipId == relationshipId &&
                rel.CreatureOccurrenceId == s.Creature.OccurrenceId && rel.DefinitionId == s.Creature.DefinitionId))
            return new("invalid-recipient");
        if (!NativeCreatureAdvancementBinding.ValidateIndividuals(null,
                others.Select(e => (e.Projection, e.StateRevision, e.Advancement))
                    .Append((s.Creature, s.CreatureStateRevision, s.Advancement))))
            return new("unresolved-advancement-evidence");
        var roster = NativeCompanionRecipientBinding.ProjectRoster(catalog, s.CharacterId, s.CharacterRevision,
            s.Command.Relationships, others.Select(e => e.Projection).Append(s.Creature).ToArray(),
            s.Acquisitions, s.Command.CapacityGrants, s.Selections,
            others.Select(e => e.Advancement).Append(s.Advancement).OfType<NativeCreatureAdvancementEvidence>().ToArray());
        return new(roster.Status, roster.Creatures?.GetValueOrDefault(s.Creature.OccurrenceId), roster.Grants, roster.Entitlements);
    }

    internal static NativeCompanionCooperativeBindingResult Resolve(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s, NativeCompanionCommandExecutionScope scope,
        NativeCompanionCommandDefinition d, string authorizationId, string capabilityId,
        string? capabilityOccurrence, NativeCompanionCooperationKind kind, string commitment,
        string activityId, string source, string receipt, string checkpoint)
    {
        NativeCompanionCooperativeBindingResult Fail(string status, string reason) => new(status, Reason: reason);
        var command = s.Command;
        var bound = ProjectTarget(catalog, s, scope.RelationshipId);
        if (bound.Status != "partial" || bound.Creature is not { } effective || bound.Entitlements is not { } entitlements)
            return Fail("unresolved-check", "Current native recipient binding unresolved.");
        var canonical = command with { Facts = NativeCompanionRecipientBinding.Facts(effective), Entitlements = entitlements };
        var invalid = NativeCompanionCommandExecution.ValidateScope(catalog, canonical, scope, d,
            out var relationship, out var entitlement);
        if (invalid is not null) return Fail(invalid, "Current relationship or command scope rejected.");
        var auth = command.Authorizations.SingleOrDefault(a => a.Id == authorizationId);
        if (auth is null || auth.Revoked || auth.CharacterId != relationship!.CharacterId ||
            auth.RelationshipId != relationship.RelationshipId || auth.CreatureOccurrenceId != effective.OccurrenceId ||
            auth.ActorId != command.CompanionActivity.ActorId || auth.EncounterId != command.Events.EncounterId ||
            auth.InvocationOccurrenceId != entitlement!.OccurrenceId || auth.CommandId != d.Id ||
            auth.ActivityId != d.ActivityId || auth.Window != d.Window ||
            auth.Window is (NativeCompanionCommandWindow.Immediate or NativeCompanionCommandWindow.SingleActivity) && !auth.Consumed)
            return Fail("unauthorized", "Exact earned cooperative capability and paid command authorization required.");
        NativeApplicableRecipientGrant? relationshipCapability = null;
        if (capabilityOccurrence is { } occurrence)
        {
            relationshipCapability = bound.Grants?.Contributions.SingleOrDefault(g =>
                g.EffectKind == "capability" && g.EffectId == capabilityId &&
                g.Recipient == "relationship" && g.RecipientOccurrenceId == relationship.RelationshipId &&
                g.ExecutorOccurrenceId == effective.OccurrenceId &&
                g.ResourceProviderOccurrenceId == relationship.CharacterId && g.OccurrenceKey == occurrence);
            if (relationshipCapability is null)
                return Fail("unauthorized", "Exact current relationship capability and supported activity roles required.");
        }
        else if (entitlement.CooperativeCapabilityIds?.Contains(capabilityId, StringComparer.Ordinal) != true ||
            !NativeCompanionPermissions.AllowsCooperation(relationship, canonical.Facts, entitlements, capabilityId, kind))
            return Fail("unauthorized", "Exact directly granted cooperative capability required.");
        if (command.Events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During, NeedsReevaluation: false } frame ||
            frame.Opening.ActivityId != activityId || frame.Opening.ActorId != command.CompanionActivity.ActorId ||
            frame.Opening.SourceId != d.ActivitySourceId || source != d.ActivitySourceId ||
            frame.ProvisionalEvidenceId != commitment ||
            new[] { receipt, checkpoint, commitment, activityId, auth.Id }.Distinct(StringComparer.Ordinal).Count() != 5)
            return Fail("invalid-check-evidence", "Exact paid activity and distinct new receipt required.");
        return new("resolved", effective, relationship, auth, relationshipCapability);
    }

    internal static IReadOnlyList<NativeCombatExecutionRevision> Dependencies(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState s,
        NativeCompanionRelationship relationship, NativeEffectiveCreatureProjection effective, bool includeOwnerActivity = true)
    {
        var revisions = new List<NativeCombatExecutionRevision> {
         new("character", relationship.CharacterId, s.CharacterRevision, s.CharacterRevision),
         new("companion-relationship", relationship.CharacterId, s.Command.Relationships.Revision, s.Command.Relationships.Revision),
         new("creature-state", effective.OccurrenceId, s.CreatureStateRevision, s.CreatureStateRevision),
         new("schedule", s.Command.ScheduleOwnerId, s.Command.ScheduleRevision, s.Command.ScheduleRevision)
        };
        if (includeOwnerActivity)
            revisions.Add(new("activity", s.Command.OwnerActivity.ActorId, s.Command.OwnerActivity.Revision, s.Command.OwnerActivity.Revision));
        revisions.AddRange((s.OtherCreatures ?? []).Select(e => new NativeCombatExecutionRevision("creature-state",
            e.Projection.OccurrenceId, e.StateRevision, e.StateRevision)));
        // ProjectTarget already verified consistent full-roster dependencies.
        // An inconsistent read set is never an executable candidate.
        if (!NativeCreatureSynchronization.AddReads(catalog, NativeCreatureSynchronization.EncounterEvidence(s), revisions))
            throw new InvalidOperationException("Validated synchronization dependencies changed during projection.");
        return revisions.AsReadOnly();
    }
}
