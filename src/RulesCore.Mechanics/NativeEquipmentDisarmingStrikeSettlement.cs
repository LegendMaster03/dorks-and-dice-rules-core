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
    long ExpectedConditionRevision, NativeGrappleEquipmentLossRequest? Loss = null,
    string? HistoricalRollReceiptId = null);
internal sealed record NativeDisarmingStrikeDefenseRequest(NativeDisarmingStrikeRequest Rider,
    NativeCombatTargetContext Target, long ExpectedTargetRevision, NativeCombatTimedActivityScope DefenderScope,
    string RollReceiptId, NativeCombatEventCommand Checkpoint);
internal sealed record NativeDisarmingStrikeDefensePlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatEventState? Events = null, NativeDisarmingTargetHolding? Holding = null,
    NativeEquipmentManeuverRoll? Defense = null, NativeEquipmentTimedUsePlan? Effects = null,
    string? Reason = null);
internal sealed record NativeDisarmingStrikeExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeDisarmingStrikePlan? Rider = null,
    NativeGrappleEquipmentLossPlan? Loss = null, string? Reason = null);
internal interface INativeDisarmingStrikeExecutionAuthority : INativeDisarmingStrikeAuthority,
    INativeGrappleEquipmentAuthority, INativeCombatTargetMappingAuthority, INativeEquipmentTimedUseAuthority
{
    // Only the defender rolls. Verify actual committed damaging hit and
    // rider entitlement, complete defender grants and exact dice/grip.
    bool AuthorizesDefense(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long holdingRevision, long effectRevision, NativeDisarmingStrikeDefenseRequest request);
    bool CanReceiveDefenseAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long holdingRevision, long effectRevision, NativeDisarmingStrikeDefenseRequest request,
        NativeDisarmingStrikeDefensePlan candidate);
    NativeDisarmingStrikeDefensePlan? LoadDefense(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeDisarmingStrikeExecutionRequest request);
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
    internal NativeDisarmingStrikeDefensePlan PlanDisarmingStrikeDefense(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long holdingRevision, long effectRevision, NativeDisarmingStrikeDefenseRequest request,
        INativeDisarmingStrikeExecutionAuthority authority)
    {
        static NativeDisarmingStrikeDefensePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.disarming-strike";
        var r = request;
        if (r.Rider is not { TargetHolding: { } holding, Defense: { } defense, Context: { } context,
                OriginatingDamage: { Attack: { } attack } damage,
                SettledDamage: { Status: "resolved", Damage: { Status: "resolved", Attack: { Attack: { Hit: true } } } } } ||
            r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } binding ||
            binding.TargetId != target.ActorId || context.ActorId != actor.ActorId ||
            context.TargetId != target.ActorId || context.OriginatingAttackId != attack.EventId ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId || damage.TargetId != target.ActorId ||
            holding.HolderId != target.ActorId || holding.ItemOccurrenceId != context.EligibleHeldTargetItemId ||
            !Enum.IsDefined(holding.Grip) || !NativeEquipmentManeuverResolution.ValidRoll(defense) ||
            r.DefenderScope is not { Effects: { Count: <= 4096 } } scope ||
            !ValidId(scope.EffectOwnerId) || effectRevision is < 0 or long.MaxValue ||
            holdingRevision is < 0 or long.MaxValue ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } cp ||
            cp.EncounterId != events.EncounterId || cp.ActivityId != context.EventId || cp.EvidenceId != r.RollReceiptId)
            return Fail("invalid-input", "Exact historical hit, defender, holding and provisional roll required.");
        if (scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint ||
            attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != r.Rider.ExpectedActivityRevision || target.Revision != r.ExpectedTargetRevision ||
            holdingRevision != holding.Revision || effectRevision != scope.ExpectedEffectRevision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current activity, holding, effects or event changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact current mapped participants required.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != context.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != trait || frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != damage.EventId)
            return Fail("invalid-timing", "Exact unresolved post-hit defender roll required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted rider first.");
        if (holding.NaturalOrIntegrated) return Fail("ineligible", "Ordinary Disarm cannot release natural or integrated components.");
        if (holding.Secured) return Fail("adjudication-required", "Resolve securing mechanism first.");
        var historical = new HashSet<string>(StringComparer.Ordinal) { attack.EventId, damage.EventId,
            context.EventId, holding.ItemOccurrenceId };
        foreach (var current in events.Stack)
        {
            historical.Add(current.Opening.EvidenceId);
            foreach (var id in new[] { current.Opening.TriggerEvidenceId, current.Opening.ResourceAuthorizationId,
                current.ProvisionalEvidenceId, current.ResolutionEvidenceId, current.ReevaluationEvidenceId })
                if (id is not null) historical.Add(id);
        }
        var fresh = new[] { defense.EventId, r.RollReceiptId, cp.CommandId };
        if (fresh.Any(x => !ValidId(x) || historical.Contains(x)) ||
            fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Length)
            return Fail("duplicate-event", "Distinct defender roll and checkpoint receipts required.");
        if (!authority.AuthorizesDefense(catalog, actor, target, events, mappingRevision, holdingRevision, effectRevision, r))
            return Fail("unauthorized", "Actual eligible defender roll and complete effects not verified.");
        var effects = NativeActiveTraitRollReceiving.Plan(catalog, scope.EffectOwnerId, effectRevision,
            new(events.EncounterId, defense.EventId, target.ActorId,
                NativeEquipmentTimedUseKind.Attack, scope.Effects, AttackTargetId: actor.ActorId), authority);
        if (effects.Status != "resolved" || effects.ConsumedOccurrenceIds is null || effects.ExpiredOccurrenceIds is null)
            return Fail(effects.Status, effects.Reason ?? "Defender timed effects rejected.");
        var retained = defense with { AdvantageGranted = defense.AdvantageGranted || effects.Advantage,
            DisadvantageGranted = defense.DisadvantageGranted || effects.Disadvantage };
        var roll = NativeEquipmentManeuverResolution.Roll(retained, holding.Grip == NativeHeldItemGrip.TwoHanded,
            holding.Grip == NativeHeldItemGrip.Loose);
        if (roll.Status != "resolved") return Fail(roll.Status, "Actual defender dice unresolved.");
        // Keep the completed roll even if comparison later needs adjudication.
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Defender checkpoint rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, target.ActorId, trait, context.EventId, r.RollReceiptId, cp.CommandId, Array.AsReadOnly(fresh),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision),
                new("holding", holding.ItemOccurrenceId, holdingRevision, holdingRevision),
                new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision),
                new("timed-effects", scope.EffectOwnerId, effectRevision, effectRevision +
                    (effects.ConsumedOccurrenceIds.Count != 0 || effects.ExpiredOccurrenceIds.Count != 0 ? 1 : 0))
            }));
        var candidate = new NativeDisarmingStrikeDefensePlan("ready-for-owner-commit", envelope, next, holding, retained, effects);
        return authority.CanReceiveDefenseAtomically(catalog, actor, target, events, mappingRevision,
            holdingRevision, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Defender roll and effect use require atomic receiving.");
    }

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
        if (!ValidId(r.HistoricalRollReceiptId) ||
            events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } currentFrame ||
            currentFrame.Opening.ActivityId != context.EventId || currentFrame.Opening.ActorId != actor.ActorId ||
            currentFrame.Opening.SourceId != trait || currentFrame.ProvisionalEvidenceId != r.HistoricalRollReceiptId)
            return Fail("invalid-timing", "Actual provisional defender roll required.");
        if (currentFrame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted rider first.");
        var history = authority.LoadDefense(catalog, actor, target, events, r);
        if (history is null) return Fail("unauthorized", "Actual committed defender roll unavailable.");
        if (history is not { Status: "ready-for-owner-commit", Envelope: { } h, Events: { } old,
                Defense: { } retained, Holding: { } oldHolding, Effects: { Status: "resolved" } } ||
            retained != defense || oldHolding != holding || old.EncounterId != events.EncounterId ||
            old.Revision > events.Revision || old.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } oldFrame ||
            oldFrame.Opening != currentFrame.Opening || oldFrame.ProvisionalEvidenceId != r.HistoricalRollReceiptId ||
            h.RulesetId != catalog.RulesetId || h.Fingerprint != catalog.Fingerprint ||
            h.EncounterId != events.EncounterId || h.ActorId != actor.ActorId || h.TargetId != target.ActorId ||
            h.SourceId != trait || h.ActivityId != context.EventId || h.OperationId != r.HistoricalRollReceiptId ||
            h.NewReceiptIds is not { Count: 3 } ||
            !h.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { defense.EventId, h.OperationId, h.CheckpointId }) ||
            h.NewReceiptIds.Any(x => !ValidId(x) || x == context.EventId) ||
            h.NewReceiptIds.Distinct(StringComparer.Ordinal).Count() != 3)
            return Fail("invalid-input", "Exact historical defender dice, holding and roll receipts required.");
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
        historical.UnionWith(h.NewReceiptIds);
        var fresh = new List<string> { use.OperationId.ToString("D"), cp.CommandId, cp.EvidenceId! };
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
