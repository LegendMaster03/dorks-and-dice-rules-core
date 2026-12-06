using RulesCore.Content;

namespace RulesCore.Mechanics;

// Historical contact and opposed checks belong to a paid constituent,
// not a second attack. This is the bounded ordinary Touch path. Critical
// contacts and unresolved contest dispositions remain separate.
internal sealed record NativeEquipmentTechniqueContestExecutionRequest(NativeCombatTargetContext Target,
    long ExpectedTargetRevision, string HistoricalRollReceiptId, NativeEquipmentTechniqueContestRequest Child,
    string? PositionOwnerId = null, long? ExpectedPositionRevision = null,
    NativeEquipmentTechniquePrecisionRollPlan? PrecisionRoll = null);
internal sealed record NativeEquipmentTechniqueContestExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeEquipmentTechniqueContestPlan? Settlement = null,
    string? Reason = null);
internal interface INativeEquipmentTechniqueContestExecutionAuthority : INativeEquipmentTechniqueContestAuthority,
    INativeCombatTargetMappingAuthority
{
    NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events,
        NativeEquipmentTechniqueContestExecutionRequest request);
    // Verify actual original declaration, ordered prefix and outstanding
    // constituent entitlement; historical check and effect receipts; all
    // current roots and exact complete consequences. Authorize only.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision, long? positionRevision,
        NativeEquipmentTechniqueContestExecutionRequest request, NativeEquipmentTechniqueContestExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTechniqueContestExecutionPlan PlanTechniqueContestExecution(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision, long? positionRevision,
        NativeEquipmentTechniqueContestExecutionRequest request, INativeEquipmentTechniqueContestExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentTechniqueContestExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Child is not { Child: { Step: { } step } child, Contact: { } contact, Resolution: { } cp } settlement ||
            r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            binding.TargetId != target.ActorId || step.TargetId != target.ActorId ||
            child.ActorId != actor.ActorId || actor.ActorId == target.ActorId ||
            settlement.ActorSizeId != actorBinding.SizeId || settlement.TargetSizeId != targetBinding.SizeId ||
            !ValidId(r.HistoricalRollReceiptId) || !ValidId(cp.CommandId) || !ValidId(cp.EvidenceId) ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != events.EncounterId || x.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Count(x => x == actor) != 1 || activities.Count(x => x == target) != 1)
            return Fail("invalid-input", "Exact mapped paid constituent, current activities and contact required.");
        if (settlement.Displacement is not null
            ? !ValidId(r.PositionOwnerId) || r.ExpectedPositionRevision is null or < 0 or long.MaxValue
            : r.PositionOwnerId is not null || r.ExpectedPositionRevision is not null || positionRevision is not null)
            return Fail("invalid-input", "Receive exactly the applicable position owner revision.");
        if (r.ExpectedTargetRevision != target.Revision || settlement.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision || settlement.ExpectedGrappleRevision != grapples.Revision ||
            settlement.ExpectedConditionRevision != conditions.Revision || r.ExpectedPositionRevision != positionRevision)
            return Fail("stale-revision", "Current constituent or consequence owner changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact current creature mapping required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != child.ChildEventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != child.TraitId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.During ||
            frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId)
            return Fail("invalid-timing", "Actual provisional constituent roll required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted constituent first.");
        var history = authority.Load(catalog, actor, target, events, r);
        if (history is null) return Fail("unauthorized", "Actual committed constituent rolls unavailable.");
        if (history.PaidReplacement is not null)
            return Fail("invalid-input", "A paid equipment constituent cannot also claim ordinary replacement payment.");
        if (!MatchesTechniquePrecisionRoll(actor, events, child, settlement.Precision, r.PrecisionRoll) ||
            r.PrecisionRoll is { } scoped && scoped.Roll != history.Contact)
            return Fail("invalid-input", "Selected constituent requires the exact historical precision contact.");
        var verified = NativeHistoricalManeuverRolls.Read(catalog, actor, target, events, frame,
            child.ChildEventId, child.TraitId, settlement.ActorSizeId, settlement.TargetSizeId, r.HistoricalRollReceiptId,
            contact, settlement.Contest, null, true, history, authority);
        if (verified.Status != "resolved" || verified.Receipts is not { } historical)
            return Fail(verified.Status, verified.Reason ?? "Historical contact or contest rejected.");
        var planned = PlanTechniqueContest(actor, events, projection, item, grapples, conditions, activities, settlement, authority);
        if (planned.Status != "resolved" || planned.ConsumedChild != child || planned.Succeeded is null ||
            planned.Activity is not { } nextActivity || planned.Events is not { } next ||
            planned.Grapples is not { } nextGrapples)
            return Fail(planned.Status == "resolved" ? "invalid-input" : planned.Status,
                planned.Reason ?? "Constituent settlement rejected.");
        void Reference(string? id) { if (id is not null) historical.Add(id); }
        Reference(child.DeclarationEventId);
        if (settlement.Precision is { } precision)
            foreach (var grant in precision.Grants)
            {
                Reference(grant.Use.EventId);
                Reference(grant.Use.OperationId.ToString("D"));
            }
        Reference(item.HoldingId);
        Reference(settlement.Commitment.BonusPaymentEventId);
        Reference(settlement.Commitment.Technique?.Use?.OperationId.ToString("D"));
        if (settlement.Commitment.Technique?.OrdinaryAttackCommitment is { } ordinary)
        {
            Reference(ordinary.AttackActionId);
            historical.UnionWith(ordinary.OpportunityIds);
        }
        foreach (var other in settlement.Commitment.Children!.Where(x => x != child)) Reference(other.ChildEventId);
        foreach (var current in events.Stack)
        {
            if (current.Opening.ActivityId != child.ChildEventId) Reference(current.Opening.ActivityId);
            Reference(current.Opening.EvidenceId);
            Reference(current.ProvisionalEvidenceId);
            Reference(current.ResolutionEvidenceId);
            Reference(current.ReevaluationEvidenceId);
        }
        historical.UnionWith(grapples.Holds.Select(x => x.Id));
        historical.UnionWith(conditions.Roots.Select(x => x.SourceOccurrenceId));
        var fresh = new List<string> { child.ChildEventId, cp.CommandId, cp.EvidenceId! };
        if (settlement.ConditionEventId is { } condition) fresh.Add(condition);
        if (settlement.Displacement?.ConditionEventId is { } movementCondition) fresh.Add(movementCondition);
        fresh.AddRange(planned.BreakReceiptIds ?? []);
        if (fresh.Any(x => !ValidId(x) || historical.Contains(x)) ||
            fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "New constituent receipts must be distinct from historical rolls and payment.");
        var revisions = activities.Select(x => new NativeCombatExecutionRevision("activity", x.ActorId, x.Revision,
            x.ActorId == actor.ActorId ? nextActivity.Revision : x.Revision)).ToList();
        revisions.AddRange(new NativeCombatExecutionRevision[] {
            new("events", events.EncounterId, events.Revision, next.Revision),
            new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, nextGrapples.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, planned.Conditions?.Snapshot?.Revision ?? conditions.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        });
        if (planned.Position is { } position && r.PositionOwnerId is { } owner && positionRevision is long revision)
            revisions.Add(new("position", owner, revision, revision + (position.Distance > 0 ? 1 : 0)));
        else if (settlement.Displacement is not null)
            return Fail("invalid-input", "Successful displacement requires its position receiving candidate.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, target.ActorId, child.TraitId, child.ChildEventId,
            child.ChildEventId, cp.CommandId, Array.AsReadOnly(fresh.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeEquipmentTechniqueContestExecutionPlan("ready-for-owner-commit", envelope, planned);
        return authority.CanReceiveAtomically(catalog, actor, target, events, projection, item, grapples, conditions,
            activities, mappingRevision, positionRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Constituent attempt, hold, position, condition and event require atomic receiving.");
    }
}
