using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact receiver-owned held occurrence, not a whole inventory stack.
// Grip, securing and physical availability are verified by the owner.
internal sealed record NativeDisarmingTargetHolding(string ItemOccurrenceId, string HolderId,
    long Revision, NativeHeldItemGrip Grip, bool NaturalOrIntegrated = false, bool Secured = false);
internal sealed record NativeDisarmingStrikeRequest(NativeEquipmentMasteryContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    NativeVerifiedDamageRequest OriginatingDamage, NativeCombatHealthSettlementPlan SettledDamage,
    NativeCombatEventCommand Resolution, NativeDisarmingTargetHolding TargetHolding,
    NativeEquipmentManeuverRoll Defense, NativeDisarmDisposition? Disposition = null,
    string? PossessionEventId = null);
internal sealed record NativeDisarmingPossessionReceipt(string EventId, long ExpectedHoldingRevision,
    NativeItemPossessionHandoff Change);
internal interface INativeDisarmingStrikeAuthority : INativeCombatEventAuthority
{
    // Verify the actual committed damaging hit and historical attack total,
    // selected face and source (not a candidate supplied by the client),
    // exact current target holding/revision, reach and grip, defender dice
    // and modifiers, complete actor-wide mastery history, all dependent
    // inventory/equipment/limb/hold consequences and non-replay.
    // Commit use, event and exact possession handoff together, even on
    // failed contest; do not repeat the attack, damage or its payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeDisarmingStrikeRequest request);
}
internal sealed record NativeDisarmingStrikePlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativeEquipmentManeuverPlan? Contest = null, NativeDisarmingPossessionReceipt? Possession = null,
    string? Reason = null);

// The complete receiving path retains the existing rider comparison and
// composes its successful custody change with ordinary weapon-hold loss.
// Historical damage/attack evidence is read-only. The owner must receive
// the actual drop, all dependent effects and the one-use record together.
internal sealed record NativeDisarmingStrikeExecutionRequest(NativeDisarmingStrikeRequest Rider,
    NativeCombatTargetContext Target, long ExpectedTargetRevision, long ExpectedGrappleRevision,
    long ExpectedConditionRevision, NativeGrappleEquipmentLossRequest? Loss = null);
internal sealed record NativeDisarmingStrikeExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeDisarmingStrikePlan? Rider = null,
    NativeGrappleEquipmentLossPlan? Loss = null, string? Reason = null);
internal interface INativeDisarmingStrikeExecutionAuthority : INativeDisarmingStrikeAuthority,
    INativeGrappleEquipmentAuthority, INativeCombatTargetMappingAuthority
{
    // Verify exact current source and target holdings and all read roots,
    // historical attack/damage and actual defender roll, complete actor-wide
    // use history, all custody/landing and condition consequences, and all
    // fresh receipt claims. Authorize the candidate only, without writing.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        long mappingRevision, long holdingRevision, NativeDisarmingStrikeExecutionRequest request,
        NativeDisarmingStrikeExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeDisarmingStrikeExecutionPlan PlanDisarmingStrikeExecution(
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        long mappingRevision, long holdingRevision, NativeDisarmingStrikeExecutionRequest request,
        INativeDisarmingStrikeExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeDisarmingStrikeExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.disarming-strike";
        var r = request;
        if (r.Rider is not { TargetHolding: { } holding, Resolution: { } cp,
                OriginatingDamage: { Attack: { } attack } damage, Context: { } context, Defense: { } defense } ||
            r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } binding ||
            binding.TargetId != target.ActorId || holding.HolderId != target.ActorId ||
            context.TargetId != target.ActorId || actor.ActorId == target.ActorId ||
            holdingRevision is < 0 or long.MaxValue ||
            holding.ItemOccurrenceId == item.HoldingId ||
            !ValidId(cp.EvidenceId) || !NativeGrappleResolution.Valid(grapples) ||
            grapples.EncounterId != events.EncounterId || conditions.ScopeId != events.EncounterId ||
            conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || !ValidId(x.TargetId) ||
                !ValidId(x.ConditionId) || !ValidId(x.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count)
            return Fail("invalid-input", "Exact creature, current holding, relationship roots and terminal rider required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedTargetRevision != target.Revision || holdingRevision != holding.Revision ||
            r.ExpectedGrappleRevision != grapples.Revision || r.ExpectedConditionRevision != conditions.Revision)
            return Fail("stale-revision", "Current target, holding, relationship or condition changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped participants required.");
        var planned = PlanDisarmingStrike(actor, events, projection, item, r.Rider, authority);
        if (planned.Status != "resolved" || planned.Use is not { } use ||
            planned.Events is not { } next || planned.Contest?.Succeeded is null)
            return Fail(planned.Status == "resolved" ? "invalid-input" : planned.Status,
                planned.Reason ?? "Disarming Strike comparison or settlement rejected.");
        if ((planned.Possession is not null) != (r.Loss is not null))
            return Fail("invalid-input", "Receive exactly the successful custody loss.");

        var historical = new HashSet<string>(StringComparer.Ordinal) {
            attack.EventId, damage.EventId, context.EventId, holding.ItemOccurrenceId, item.HoldingId
        };
        foreach (var frame in events.Stack)
        {
            historical.Add(frame.Opening.ActivityId);
            historical.Add(frame.Opening.EvidenceId);
            foreach (var evidence in new[] { frame.Opening.TriggerEvidenceId, frame.Opening.ResourceAuthorizationId,
                frame.ProvisionalEvidenceId, frame.ResolutionEvidenceId, frame.ReevaluationEvidenceId })
                if (evidence is not null) historical.Add(evidence);
        }
        historical.UnionWith(grapples.Holds.Select(x => x.Id));
        historical.UnionWith(conditions.Roots.Select(x => x.SourceOccurrenceId));
        var fresh = new List<string> { use.OperationId.ToString("D"), defense.EventId, cp.CommandId, cp.EvidenceId! };
        NativeGrappleEquipmentLossPlan? loss = null;
        if (planned.Possession is { } possession && r.Loss is { } transition)
        {
            if (transition.EncounterId != events.EncounterId || transition.EventId != possession.EventId ||
                transition.SourceId != trait || transition.ExpectedGrappleRevision != grapples.Revision ||
                transition.ExpectedConditionRevision != conditions.Revision ||
                transition.Before is not { } before || transition.After is not { } after ||
                before.HoldingId != holding.ItemOccurrenceId || before.Revision != holdingRevision ||
                before.HolderId != target.ActorId || before.HandIds is not { Count: > 0 } ||
                after.HoldingId != before.HoldingId || after.Revision != holdingRevision + 1 ||
                possession.Change.NewHolderId is not null || after.HolderId is not null ||
                after.HandIds is not { Count: 0 })
                return Fail("invalid-input", "Exact current held occurrence and Disarming Strike drop required.");
            fresh.Add(transition.EventId);
            if (transition.BreakEventId is { } br) fresh.Add(br);
            if (transition.ConditionEventId is { } cr) fresh.Add(cr);
            if (fresh.Any(x => !ValidId(x) || historical.Contains(x)) ||
                fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
                return Fail("duplicate-event", "Rider receipts must be new and distinct from historical evidence.");
            loss = NativeGrappleEquipmentSettlement.PlanLoss(catalog, grapples, conditions, target, transition, authority);
            if (loss.Status != "resolved" || loss.Grapples is null)
                return Fail(loss.Status == "resolved" ? "invalid-input" : loss.Status,
                    loss.Reason ?? "Dependent weapon-hold break rejected.");
        }
        if (fresh.Any(x => !ValidId(x) || historical.Contains(x)) ||
            fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "Rider receipts must be new and distinct from historical evidence.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, target.ActorId, trait, context.EventId,
            use.OperationId.ToString("D"), cp.CommandId, Array.AsReadOnly(fresh.ToArray()),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision),
                new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
                new("holding", holding.ItemOccurrenceId, holdingRevision, holdingRevision + (loss is null ? 0 : 1)),
                new("grapples", grapples.EncounterId, grapples.Revision, loss?.Grapples?.Revision ?? grapples.Revision),
                new("conditions", conditions.ScopeId, conditions.Revision, loss?.Conditions?.Snapshot?.Revision ?? conditions.Revision),
                new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
            }));
        var candidate = new NativeDisarmingStrikeExecutionPlan("ready-for-owner-commit", envelope, planned, loss);
        return authority.CanReceiveAtomically(catalog, actor, target, events, projection, item, grapples,
            conditions, mappingRevision, holdingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Rider use, custody, dependent holds and event require atomic receiving.");
    }

    internal NativeDisarmingStrikePlan PlanDisarmingStrike(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeDisarmingStrikeRequest request,
        INativeDisarmingStrikeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeDisarmingStrikePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.disarming-strike";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Context is not { Phase: NativeEquipmentMasteryPhase.SettledDamagingHit } context ||
            context.ActorId != actor.ActorId || context.TargetId == actor.ActorId ||
            r.Source is null || r.Source.DistanceFeet is null ||
            r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage ||
            r.SettledDamage is not { Status: "resolved", Damage: { Status: "resolved",
                Attack: { Attack: { Hit: true, AttackTotal: int total, NaturalDie: int face } },
                Health: { State: { } }, Mitigation: { FinalDamage: int } } } ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            attack.EncounterId != actor.EncounterId || damage.EncounterId != actor.EncounterId ||
            attack.AttackerId != actor.ActorId || attack.EventId != context.OriginatingAttackId ||
            attack.DefenderId != context.TargetId || damage.TargetId != context.TargetId ||
            damage.SourceId != attack.SourceId || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.AttackKind != "melee" ||
            r.TargetHolding is not { } target || !ValidId(target.ItemOccurrenceId) ||
            target.ItemOccurrenceId != context.EligibleHeldTargetItemId || target.HolderId != context.TargetId ||
            target.Revision is < 0 or long.MaxValue || !Enum.IsDefined(target.Grip) ||
            r.Defense is not { } defense || !ValidId(defense.EventId) ||
            r.Disposition is not (null or NativeDisarmDisposition.Drop) ||
            !ValidId(context.EventId) || !ValidId(attack.EventId) || !ValidId(damage.EventId) ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != actor.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed weapon hit, target holding and defender roll required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Current activity or event state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != damage.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact triggered rider must follow its completed damaging attack.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted rider first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, damage.EventId, context.EventId, defense.EventId, checkpoint.CommandId }
                .Any(x => !receipts.Add(x)) ||
            r.PossessionEventId is not null && (!ValidId(r.PossessionEventId) || !receipts.Add(r.PossessionEventId)))
            return Fail("invalid-input", "Attack, damage, rider, defense and possession receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Actual committed hit, exact holding and complete consequences not verified.");
        var staged = StageMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Disarming Strike use rejected.");
        if (staged.Effect != NativeEquipmentMasteryEffect.DisarmContest ||
            staged.TargetId != target.HolderId || staged.TargetItemId != target.ItemOccurrenceId)
            return Fail("invalid-input", "Exact eligible held item required.");
        if (target.NaturalOrIntegrated)
            return Fail("ineligible", "Ordinary Disarm does not release natural or integrated components.");
        if (target.Secured)
            return Fail("adjudication-required", "Resolve securing mechanism first.");
        var opposed = NativeEquipmentManeuverResolution.ResolveDisarmComparison(actor.ActorId,
            target.HolderId, target.ItemOccurrenceId, total, face, attack.CriticalThreatMinimum,
            defense, target.Grip, false, false, r.Disposition);
        if (opposed.Status != "resolved" || opposed.Succeeded is null)
            return Fail(opposed.Status, opposed.Reason ?? "Opposed Disarm unresolved.");
        if ((opposed.Possession is not null) != (r.PossessionEventId is not null))
            return Fail("invalid-input", "Receive exactly the successful possession change.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Rider completion rejected.");
        return new("resolved", use, advanced.State, opposed, opposed.Possession is { } change
            ? new(r.PossessionEventId!, target.Revision, change) : null);
    }
}
