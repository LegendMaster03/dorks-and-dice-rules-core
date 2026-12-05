using RulesCore.Content;

namespace RulesCore.Mechanics;

// One source-specific follow-up, not a new technique or another attack.
// The existing settlement planners own entitlement, contest arithmetic,
// geometry and conditions. This receiver adds historical check verification
// and a single complete read/write envelope for the actual owner.
internal sealed record NativeEquipmentFollowUpExecutionRequest(NativeCombatTargetContext Target,
    long ExpectedTargetRevision, string HistoricalRollReceiptId, string? PositionOwnerId = null,
    long? ExpectedPositionRevision = null, NativeBatteryStrikeRequest? Battery = null,
    NativeShieldSlamRequest? Slam = null, NativeEquipmentRedirectStrikeRequest? Redirect = null,
    NativeEquipmentSkewerRequest? Skewer = null);
internal sealed record NativeEquipmentFollowUpExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeBatteryStrikePlan? Push = null,
    NativeEquipmentRiderContestPlan? Redirect = null, NativeEquipmentSkewerPlan? Skewer = null, string? Reason = null);
internal interface INativeEquipmentFollowUpExecutionAuthority : INativeBatteryStrikeAuthority,
    INativeShieldSlamAuthority, INativeEquipmentRedirectStrikeAuthority, INativeEquipmentSkewerAuthority,
    INativeCombatTargetMappingAuthority
{
    // Load actual historical check and effect receipts. Verify original
    // paid declaration/hits or Block, current entitlement, all historical
    // provenance and absence of replay. This does not roll again.
    NativeCombatTimedContestPlan? Load(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events,
        NativeEquipmentFollowUpExecutionRequest request);
    // Verify all current revisions and complete source-specific consequences,
    // including position, conditions, relationships and mastery use. Only
    // the actual owner may commit this complete candidate and new receipts.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision, long? positionRevision,
        NativeEquipmentFollowUpExecutionRequest request, NativeEquipmentFollowUpExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentFollowUpExecutionPlan PlanFollowUpExecution(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision, long? positionRevision,
        NativeEquipmentFollowUpExecutionRequest request, INativeEquipmentFollowUpExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentFollowUpExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if ((r.Battery is null ? 0 : 1) + (r.Slam is null ? 0 : 1) + (r.Redirect is null ? 0 : 1) + (r.Skewer is null ? 0 : 1) != 1)
            return Fail("invalid-input", "Exactly one typed mastery follow-up required.");
        var battery = r.Battery;
        var slam = r.Slam;
        var redirect = r.Redirect;
        var skewer = r.Skewer;
        string trait = battery is not null ? "trait.equipment.battery-strike" :
            slam is not null ? "trait.equipment.shield-slam" :
            skewer is not null ? "trait.equipment.skewer" : "trait.equipment.redirect-strike";
        var contest = battery?.Contest ?? slam?.Contest ?? redirect?.Contest ?? skewer?.Contest;
        var cp = battery?.Resolution ?? slam?.Resolution ?? redirect?.Resolution ?? skewer?.Resolution;
        var movement = battery?.Displacement ?? slam?.Displacement ?? redirect?.Displacement;
        string? eventId = battery?.Context?.EventId ?? slam?.Context?.EventId ?? redirect?.Context?.EventId ?? skewer?.Context?.EventId;
        var expectedActor = battery?.ExpectedActivityRevision ?? slam?.ExpectedActivityRevision ?? redirect?.ExpectedActivityRevision ?? skewer?.ExpectedActivityRevision;
        var expectedGrapples = battery?.ExpectedGrappleRevision ?? slam?.ExpectedGrappleRevision ?? redirect?.ExpectedGrappleRevision ?? skewer?.ExpectedGrappleRevision;
        var expectedConditions = battery?.ExpectedConditionRevision ?? slam?.ExpectedConditionRevision ?? redirect?.ExpectedConditionRevision ?? skewer?.ExpectedConditionRevision;
        if (r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            binding.TargetId != target.ActorId || actor.ActorId == target.ActorId ||
            contest is not { Initiator: { } a, Opponent: { } b } ||
            a.ActorId != actor.ActorId || b.ActorId != target.ActorId ||
            a.SizeId != actorBinding.SizeId || b.SizeId != targetBinding.SizeId ||
            contest.SourceId != trait || cp is null || cp.ActivityId != eventId ||
            !ValidId(eventId) || !ValidId(cp.CommandId) || !ValidId(cp.EvidenceId) ||
            !ValidId(r.HistoricalRollReceiptId) || activities.Count > 10000 ||
            activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != events.EncounterId || x.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Count(x => x == actor) != 1 || activities.Count(x => x == target) != 1)
            return Fail("invalid-input", "Exact mapped follow-up participants and current activity snapshots required.");
        if (movement is not null
            ? !ValidId(r.PositionOwnerId) || r.ExpectedPositionRevision is null or < 0 or long.MaxValue
            : r.PositionOwnerId is not null || r.ExpectedPositionRevision is not null || positionRevision is not null)
            return Fail("invalid-input", "Receive exactly the applicable position owner revision.");
        if (expectedActor != actor.Revision || r.ExpectedTargetRevision != target.Revision ||
            cp.ExpectedRevision != events.Revision || expectedGrapples != grapples.Revision ||
            expectedConditions != conditions.Revision || r.ExpectedPositionRevision != positionRevision)
            return Fail("stale-revision", "Current follow-up participant, event or consequence owner changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact creature mapping required.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != eventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect || frame.Phase != NativeCombatEventPhase.During ||
            frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId)
            return Fail("invalid-timing", "Actual current provisional follow-up contest required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted follow-up first.");
        var history = authority.Load(catalog, actor, target, events, r);
        if (history is null) return Fail("unauthorized", "Actual committed timed contest unavailable.");
        var verified = NativeHistoricalManeuverRolls.Read(catalog, actor, target, events, frame,
            eventId!, trait, actorBinding.SizeId, targetBinding.SizeId, r.HistoricalRollReceiptId,
            null, contest, null, false, new(Contest: history));
        if (verified.Status != "resolved" || verified.Receipts is not { } historical)
            return Fail(verified.Status, verified.Reason ?? "Historical follow-up contest rejected.");
        NativeBatteryStrikePlan? push = battery is not null
            ? PlanBatteryStrike(actor, events, projection, item, grapples, conditions, activities, battery, authority)
            : slam is not null ? PlanShieldSlam(actor, events, projection, item, grapples, conditions, activities, slam, authority) : null;
        var redirected = redirect is null ? null :
            PlanRedirectStrike(actor, events, projection, item, grapples, conditions, activities, redirect, authority);
        var skewered = skewer is null ? null : PlanSkewer(actor, events, projection, item, grapples, conditions, skewer, authority);
        string status = push?.Status ?? redirected?.Status ?? skewered!.Status;
        var use = push?.Use ?? redirected?.Use ?? skewered?.Use;
        var next = push?.Events ?? redirected?.Events ?? skewered?.Events;
        var position = push?.Displacement?.Position ?? redirected?.Position;
        var nextGrapples = push?.Displacement?.Grapples ?? redirected?.Grapples ?? skewered?.Grapples ?? grapples;
        var nextConditions = push?.Prone?.Snapshot ?? push?.Displacement?.Conditions?.Snapshot ??
            redirected?.Conditions?.Snapshot ?? skewered?.Conditions?.Snapshot ?? conditions;
        if (status != "resolved" || use is null || next is null ||
            (push?.Contest ?? redirected?.Contest ?? skewered?.Contest)?.Succeeded is null ||
            (position is not null) != (movement is not null))
            return Fail(status == "resolved" ? "invalid-input" : status,
                push?.Reason ?? redirected?.Reason ?? skewered?.Reason ?? "Follow-up consequence rejected.");

        void Reference(string? id) { if (id is not null) historical.Add(id); }
        Reference(eventId);
        Reference(item.HoldingId);
        var commitment = battery?.Commitment ?? slam?.Commitment ?? skewer?.Commitment;
        Reference(commitment?.Technique?.Use?.EventId);
        Reference(commitment?.Technique?.Use?.OperationId.ToString("D"));
        Reference(commitment?.BonusPaymentEventId);
        if (commitment?.Children is { } children)
            foreach (var child in children) Reference(child.ChildEventId);
        foreach (var hit in new[] { battery?.First, battery?.Second, slam?.Hit,
            skewer is null ? null : new NativeBatteryStrikeHit(skewer.OriginatingDamage, skewer.SettledAttack) })
        {
            Reference(hit?.Damage.EventId);
            Reference(hit?.Damage.Attack?.EventId);
            if (hit?.Settlement.Events?.Stack.LastOrDefault() is { } settled)
            {
                Reference(settled.Opening.EvidenceId);
                Reference(settled.ResolutionEvidenceId);
                Reference(settled.ProvisionalEvidenceId);
                Reference(settled.ReevaluationEvidenceId);
            }
        }
        if (redirect is not null)
        {
            Reference(redirect.OriginatingDamage.EventId);
            Reference(redirect.OriginatingDamage.Attack?.EventId);
            Reference(redirect.Block.Grant.ResponseEventId);
            Reference(redirect.Block.Grant.GrantOccurrenceId);
            Reference(redirect.Block.Grant.SettlementEvidenceId);
            Reference(redirect.Block.Block.Use?.OperationId.ToString("D"));
        }
        foreach (var current in events.Stack)
        {
            Reference(current.Opening.ActivityId);
            Reference(current.Opening.EvidenceId);
            Reference(current.Opening.TriggerEvidenceId);
            Reference(current.Opening.ResourceAuthorizationId);
            Reference(current.ProvisionalEvidenceId);
            Reference(current.ResolutionEvidenceId);
            Reference(current.ReevaluationEvidenceId);
        }
        historical.UnionWith(grapples.Holds.Select(x => x.Id));
        historical.UnionWith(conditions.Roots.Select(x => x.SourceOccurrenceId));
        var fresh = new List<string> { use.OperationId.ToString("D"), cp.CommandId, cp.EvidenceId! };
        if (slam?.ProneEventId is { } prone) fresh.Add(prone);
        if (skewer?.ConditionEventId is { } hold) fresh.Add(hold);
        if (movement?.ConditionEventId is { } condition) fresh.Add(condition);
        fresh.AddRange(push?.Displacement?.BreakReceiptIds ?? redirected?.BreakReceiptIds ?? []);
        if (fresh.Any(x => !ValidId(x) || historical.Contains(x)) ||
            fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "New follow-up receipts must be distinct from historical evidence.");
        var revisions = activities.Select(x => new NativeCombatExecutionRevision("activity", x.ActorId, x.Revision, x.Revision)).ToList();
        revisions.AddRange(new NativeCombatExecutionRevision[] {
            new("events", events.EncounterId, events.Revision, next.Revision),
            new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, nextGrapples.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, nextConditions.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        });
        if (position is not null && r.PositionOwnerId is { } owner && positionRevision is long revision)
            revisions.Add(new("position", owner, revision, revision + (position.Distance > 0 ? 1 : 0)));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, target.ActorId, trait, eventId!,
            use.OperationId.ToString("D"), cp.CommandId, Array.AsReadOnly(fresh.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeEquipmentFollowUpExecutionPlan("ready-for-owner-commit", envelope, push, redirected, skewered);
        return authority.CanReceiveAtomically(catalog, actor, target, events, projection, item, grapples, conditions,
            activities, mappingRevision, positionRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Follow-up use, position, conditions and event require atomic receiving.");
    }
}
