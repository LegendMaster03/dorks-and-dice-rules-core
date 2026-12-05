using RulesCore.Content;

namespace RulesCore.Mechanics;

// References the actual frozen spell and prior activation; never a second
// casting or Reaction command. The target and health are current snapshots.
internal sealed record NativeHeldReadyPayloadRequest(NativeCombatTargetContext Target,
    long ExpectedReadyRevision, long ExpectedMagicRevision, NativeReadyPreparation Preparation,
    NativeReadyExecution Execution, NativeMagicActivation Activation,
    NativeMagicLifecycleEvent HistoricalTrigger, NativeCompletedMagicCast FrozenPayload,
    NativeMagicTarget Delivery, NativeCombatEventCommand Checkpoint, string? HistoricalRollReceiptId = null);

internal sealed record NativeHeldReadyPayloadPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeMagicEffectResult? Effect = null, NativeHealthState? Health = null,
    NativeCombatEventState? Events = null, string? Reason = null);

internal interface INativeHeldReadyPayloadAuthority : INativeCombatTargetMappingAuthority,
    INativeMagicEffectAuthority, INativeHealthAuthority, INativeMagicalLifecycleAuthority, INativeCombatEventAuthority
{
    // Verify the actual committed preparation and immutable frozen payload,
    // exact paid release and unconsumed delivery entitlement; current target,
    // historical committed attack/save roll (including applicable timed effects),
    // and complete source-specific eligibility and non-replay. The spell
    // effect resolver evaluates that evidence, never rolls again.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeCombatActivityState target, long mappingRevision, NativeHeldReadyPayloadRequest request);
    // Consume the actual delivery entitlement and commit every candidate,
    // including the health receipt, effect delivery evidence and event result.
    // Refuse if any required consequence has no receiving owner.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeCombatActivityState target, long mappingRevision, NativeHeldReadyPayloadRequest request,
        NativeHeldReadyPayloadPlan candidate);
}

internal static class NativeHeldReadyPayloadExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeHeldReadyPayloadPlan Fail(string status, string reason) => new(status, Reason: reason);

    // Bounded single-target no-effect and ordinary nonzero-HP healing /
    // temporary HP delivery. Damage, recovery from zero and persistent
    // effects require complete specialized/shared receiving, not a generic
    // write of the effect resolver's proposals.
    internal static NativeHeldReadyPayloadPlan Plan(NativeCatalogSnapshot catalog,
        NativeReadyExecutionState current, NativeCombatActivityState target, long mappingRevision,
        NativeHeldReadyPayloadRequest request, INativeHeldReadyPayloadAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Ready: { Preparation: null } ready, Activity: { } actor,
                Events: { } events, Magic: { } magic } ||
            !NativeMagicalPersistence.Valid(magic) || ready.EncounterId != actor.EncounterId ||
            ready.ActorId != actor.ActorId ||
            r.Preparation is not { Kind: NativeReadyActivityKind.Spell, HeldSpell: { } held } preparation ||
            !NativeReadyResolution.ValidPreparation(preparation, actor.ActorId) ||
            r.Execution is not { Kind: NativeReadyActivityKind.Spell } execution ||
            execution.PreparationId != preparation.Id || execution.ActivityId != preparation.ActivityId ||
            execution.MovementCost is not null || !Id(execution.TriggerEventId) ||
            r.Activation is not { } activation || r.HistoricalTrigger is not { Kind: NativeMagicLifecycleEventKind.Trigger } trigger ||
            r.FrozenPayload is not { } cast || r.Delivery is not { Health: { } health } delivery ||
            !NativeHealthResolution.Valid(health) || r.Target is not { Target: { } binding } ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.EncounterId != actor.EncounterId || cp.ActivityId != trigger.ActionReceiptId ||
            !Id(cp.ActivityId) || !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            trigger.EventId != activation.TriggerEventId || trigger.TargetId != held.PendingOccurrenceId ||
            trigger.TargetId != activation.OccurrenceId || trigger.ActorId != actor.ActorId ||
            trigger.ActionType != "reaction" || trigger.EvidenceId != cp.ActivityId ||
            trigger.ObservableKind != preparation.TriggerDefinitionId ||
            activation.OriginalCasterId != actor.ActorId || activation.ActivatorId != actor.ActorId ||
            cast.CastId != held.CastEventId || cast.CasterId != actor.ActorId ||
            activation.PaidTier != (cast.ActualTier == 0 ? (int?)null : cast.ActualTier) ||
            activation.EffectiveMagicalLevel != cast.EffectiveTier ||
            delivery.TargetId != binding.TargetId || health.OwnerId != binding.ReceiverOwnerId ||
            !Id(activation.PayloadId))
            return Fail("invalid-input", "Exact paid Ready release, frozen spell and current target required.");
        if (cast.RulesetId != catalog.RulesetId || cast.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedReadyRevision != ready.Revision || r.ExpectedMagicRevision != magic.Revision ||
            cp.ExpectedRevision != events.Revision || binding.ExpectedReceiverRevision != health.Revision)
            return Fail("stale-revision", "Ready, magic, event or target health changed.");
        var validation = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (validation is not null) return Fail(validation, "Exact current combatant mapping required.");
        if (binding.ReceiverKind != NativeCombatDamageReceiverKind.OrdinaryHealth)
            return Fail("receiver-required", "Use the actual specialized target receiver.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != cp.ActivityId || opening.ActorId != actor.ActorId ||
            opening.SourceId != preparation.SourceId || opening.Kind != NativeCombatEventKind.Reaction ||
            opening.ParentId != execution.TriggerEventId || opening.ResourceAuthorizationId != cp.ActivityId ||
            opening.Trigger != NativeCombatTriggerKind.Event || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact active paid release event required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted release first.");
        var occurrence = magic.Occurrences.SingleOrDefault(x => x.Id == held.PendingOccurrenceId);
        if (occurrence is not { Phase: NativeMagicEffectPhase.Terminated, EndReason: "trigger-consumed",
                Trigger: { } payload } || occurrence.CreationEventId != cast.CastId ||
            occurrence.CasterId != actor.ActorId || occurrence.SourceId != cast.SpellId ||
            occurrence.SourceOccurrenceId != cast.SourceOccurrenceId || occurrence.EffectId != cast.DefinitionId ||
            occurrence.PaidTier != activation.PaidTier || occurrence.EffectiveMagicalLevel != activation.EffectiveMagicalLevel ||
            payload.PayloadId != activation.PayloadId || payload.ObservableKind != trigger.ObservableKind ||
            payload.EligibleActorId != actor.ActorId || payload.RequiredActionType != "reaction" ||
            !occurrence.Maintenance.Any(m => m.Id == held.ConcentrationRequirementId &&
                m.Kind == NativeMagicMaintenanceKind.Concentration && m.ResponsibleActorId == actor.ActorId) ||
            !magic.Receipts.Any(x => x.EventId == cast.CastId) ||
            !magic.Receipts.Any(x => x.EventId == trigger.EventId && x.ConsumedActionId == cp.ActivityId))
            return Fail("invalid-input", "Original cast and consumed pending payload receipt required.");
        var definition = NativeMagicEffectCandidates.Find(cast.DefinitionId);
        if (definition is null || definition.SpellId != cast.SpellId)
            return Fail("receiver-required", "Exact approved spell definition required.");
        // The historical roll is a read dependency. Do not claim its receipt
        // or perform another timed-roll operation at terminal delivery.
        if (delivery.DefenseRoll is not null)
        {
            if (!Id(r.HistoricalRollReceiptId) || frame.Phase != NativeCombatEventPhase.During ||
                frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId ||
                delivery.ExtremeAttackHit is not null || delivery.CriticalExtraDice is not null)
                return Fail("receiver-required", "Exact ordinary historical roll required; critical outcomes use specialized receiving.");
        }
        else if (r.HistoricalRollReceiptId is not null)
            return Fail("invalid-input", "No historical roll may be claimed for a roll-free delivery.");
        var references = new[] { cast.CastId, preparation.Id, preparation.ActivityId, held.PendingOccurrenceId,
            held.ConcentrationRequirementId, trigger.EventId, activation.PayloadId, cp.ActivityId,
            execution.TriggerEventId, opening.EvidenceId, opening.TriggerEvidenceId, frame.ProvisionalEvidenceId,
            frame.ReevaluationEvidenceId, r.HistoricalRollReceiptId };
        var receipts = new List<string> { cp.CommandId, cp.EvidenceId! };
        if (receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            receipts.Any(id => references.Contains(id, StringComparer.Ordinal) || magic.Receipts.Any(x => x.EventId == id)))
            return Fail("duplicate-event", "Terminal receipts must not alias prior cast, release or roll evidence.");
        if (!authority.Authorizes(catalog, current, target, mappingRevision, r))
            return Fail("unauthorized", "Actual frozen payload, roll and unconsumed delivery not verified.");
        var historical = NativeMagicalPersistence.Plan(magic, trigger, authority);
        if (historical.Status != "duplicate")
            return Fail(historical.Status == "resolved" ? "invalid-input" : historical.Status,
                "Exact historical activation command digest required.");
        var effect = NativeMagicEffectResolution.Resolve(catalog, cast, [delivery], authority, authority);
        if (effect.Status != "resolved" || effect.Targets is not { Count: 1 } targets ||
            effect.Persistent is null)
            return Fail(effect.Status == "resolved" ? "invalid-input" : effect.Status,
                effect.Reason ?? "Actual spell delivery rejected.");
        var outcome = targets[0];
        var nextHealth = health;
        if (effect.Persistent.Count != 0)
            return Fail("receiver-required", "Persistent effects require their complete magical lifecycle receiver.");
        if (outcome.DeliveryOutcome == "negated" && outcome.Outcomes.Count == 0)
        {
            // Successful save, ordinary miss, or independently verified
            // negation. No damage/health mutation or payment is inferred.
        }
        else if (definition.Delivery == NativeMagicDelivery.Automatic &&
            outcome.Outcomes is { Count: 1 } &&
            outcome.Outcomes[0] is { Kind: NativeMagicOutcomeKind.Heal or NativeMagicOutcomeKind.TemporaryHitPoints,
                HealthCommand: { } command, HealthResult: { State: { } after } healthResult })
        {
            if (healthResult.RecoveredFromZero)
                return Fail("receiver-required", "Recovery from zero requires exact condition and relationship receiving.");
            if (health.CurrentHitPoints == 0)
                return Fail("receiver-required", "Zero-HP effects require their exact ordinary or specialized consequence receiver.");
            if (!Id(command.EventId) || references.Contains(command.EventId, StringComparer.Ordinal) ||
                receipts.Contains(command.EventId, StringComparer.Ordinal) ||
                magic.Receipts.Any(x => x.EventId == command.EventId))
                return Fail("duplicate-event", "Health receipt must be new and distinct.");
            receipts.Add(command.EventId);
            nextHealth = after;
        }
        else
            return Fail("receiver-required", "Damage and other effects require their complete source-specific consequence receiver.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } nextEvents)
            return Fail(advanced.Status, advanced.Reason ?? "Terminal delivery checkpoint rejected.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("ready", actor.ActorId, ready.Revision, ready.Revision),
            new("events", events.EncounterId, events.Revision, nextEvents.Revision),
            new("magic", magic.ScopeId, magic.Revision, magic.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision),
            new("health", health.OwnerId, health.Revision, nextHealth.Revision)
        };
        if (target.ActorId != actor.ActorId)
            revisions.Add(new("activity", target.ActorId, target.Revision, target.Revision));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, delivery.TargetId, preparation.SourceId, cp.ActivityId,
            cp.EvidenceId!, cp.CommandId, Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeHeldReadyPayloadPlan("ready-for-owner-commit", envelope, effect, nextHealth, nextEvents);
        return authority.CanReceiveAtomically(catalog, current, target, mappingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Exact delivery entitlement, effect, health and terminal event must receive atomically.");
    }
}
