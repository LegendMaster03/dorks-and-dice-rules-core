using RulesCore.Content;

namespace RulesCore.Mechanics;

// References the actual frozen spell and prior activation; never a second
// casting or Reaction command. The target and health are current snapshots.
internal sealed record NativeHeldReadyPayloadRequest(NativeCombatTargetContext Target,
    long ExpectedReadyRevision, long ExpectedMagicRevision, NativeReadyPreparation Preparation,
    NativeReadyExecution Execution, NativeMagicActivation Activation,
    NativeMagicLifecycleEvent HistoricalTrigger, NativeCompletedMagicCast FrozenPayload,
    NativeMagicTarget Delivery, NativeCombatEventCommand Checkpoint, string? HistoricalRollReceiptId = null,
    NativeHeldReadyHealthReceiving? HealthReceiving = null,
    NativeHeldReadyPersistentReceiving? PersistentReceiving = null);

// Explicit verified scope clock conversion and the fresh active occurrence.
// The original pending cast remains a terminated tombstone; the new
// establishment uses a distinct receipt, not the historical cast ID.
internal sealed record NativeHeldReadyPersistentReceiving(NativeMagicLifecycleEvent Establish,
    int TicksPerSecond);

internal sealed record NativeHeldReadyHealthReceiving(NativeCombatHealthExecutionState State,
    NativeCombatHealthExecutionRequest Request, NativeVerifiedSavingThrowRequest? Save = null);

internal sealed record NativeHeldReadyPayloadPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeMagicEffectResult? Effect = null, NativeHealthState? Health = null,
    NativeCombatEventState? Events = null, string? Reason = null,
    NativeCombatHealthExecutionPlan? HealthExecution = null,
    NativeMagicLifecycleSnapshot? Magic = null, NativeMagicPersistentBinding? PersistentBinding = null);

internal interface INativeHeldReadyPayloadAuthority : INativeCombatTargetMappingAuthority,
    INativeMagicEffectAuthority, INativeHealthAuthority, INativeMagicalLifecycleAuthority, INativeCombatEventAuthority
{
    // Verify the actual committed preparation and immutable frozen payload,
    // exact paid release and unconsumed delivery entitlement; current target,
    // historical committed attack/save roll (including applicable timed effects),
    // and complete source-specific eligibility and non-replay. For persistent
    // receiving verify the actual scope clock unit/conversion, supported
    // modifier property review, concentration continuity, coexistence and
    // all exact replacements. The effect resolver never rolls again.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeCombatActivityState target, long mappingRevision, NativeHeldReadyPayloadRequest request);
    // Consume the actual delivery entitlement and commit every candidate,
    // including the health receipt, effect delivery evidence and event result.
    // For persistent delivery receive the new lifecycle snapshot and exact
    // immutable modifier binding (including replacement consequences).
    // Refuse if any required consequence has no receiving owner.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeCombatActivityState target, long mappingRevision, NativeHeldReadyPayloadRequest request,
        NativeHeldReadyPayloadPlan candidate);
}

internal interface INativeHeldReadyPayloadHealthAuthority : INativeHeldReadyPayloadAuthority,
    INativeCombatHealthExecutionAuthority
{
    // The shared health authority verifies actual complete typed grouping,
    // mitigation, condition, maintenance and relationship consequences.
    // Its ordinary atomic gate is necessary, not sufficient: the outer
    // held-delivery gate must also consume the original spell entitlement.
}

internal static class NativeHeldReadyPayloadExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeHeldReadyPayloadPlan Fail(string status, string reason) => new(status, Reason: reason);

    // Single-target ordinary spell delivery. Damage and healing from zero
    // use the shared health/condition/magic/relationship owner contract.
    // Bounded self-recipient persistent modifiers use the existing lifecycle
    // and immutable modifier binding; other persistent effects remain gated.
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
        var nextMagic = magic;
        NativeMagicPersistentBinding? persistentBinding = null;
        if (effect.Persistent.Count != 0)
        {
            // The existing ongoing modifier consumer supports a single
            // recipient in its own scope, also the original caster. Do not
            // create unusable cross-owner or multi-target active effects.
            if (effect.Persistent.Count != 1 || outcome.DeliveryOutcome != "full" ||
                outcome.Outcomes.Count != 0 || definition.Delivery != NativeMagicDelivery.Automatic ||
                delivery.TargetId != actor.ActorId || magic.ScopeId != actor.ActorId ||
                target != actor || r.HealthReceiving is not null ||
                r.PersistentReceiving is not { Establish: { } establish } persistent ||
                persistent.TicksPerSecond <= 0)
                return Fail("receiver-required", "Exact supported same-owner persistent modifier receiver required.");
            var plan = effect.Persistent[0];
            if (plan.CastId != cast.CastId || plan.CasterId != cast.CasterId ||
                plan.TargetId != delivery.TargetId || plan.DefinitionId != cast.DefinitionId ||
                plan.SpellId != cast.SpellId || plan.SourceOccurrenceId != cast.SourceOccurrenceId ||
                plan.ActualTier != cast.ActualTier || plan.EffectiveTier != cast.EffectiveTier ||
                plan.DurationSeconds <= 0 || plan.Components is not { Count: > 0 } ||
                plan.Components.Any(c => c.Kind != NativeMagicOutcomeKind.Modifier ||
                    c.Timing != NativeMagicTiming.Persistent ||
                    c.ModifierOperation != NativeMagicModifierOperation.Add ||
                    c.PropertyId is not ("attack-roll" or "saving-throw" or "ability-check")))
                return Fail("receiver-required", "Exact supported persistent modifier components required.");
            long duration = (long)plan.DurationSeconds * persistent.TicksPerSecond;
            if (duration <= 0 || magic.Tick > long.MaxValue - duration)
                return Fail("invalid-input", "Verified scope duration exceeds the supported clock range.");
            if (establish.Kind != NativeMagicLifecycleEventKind.Establish ||
                establish.ExpectedRevision != magic.Revision || establish.Tick != magic.Tick ||
                establish.ActorId != actor.ActorId || establish.EvidenceId != cp.EvidenceId ||
                establish.ActionReceiptId is not null || establish.ActionType is not null ||
                establish.Establishment is not { Phase: NativeMagicEffectPhase.Active } active ||
                !Id(establish.EventId) || !Id(active.Id) || active.CreationEventId != establish.EventId ||
                active.CasterId != cast.CasterId || active.SourceId != cast.SpellId ||
                active.SourceOccurrenceId != cast.SourceOccurrenceId || active.EffectId != cast.DefinitionId ||
                active.PaidTier != activation.PaidTier || active.EffectiveMagicalLevel != cast.EffectiveTier ||
                active.RecipientIds is not { Count: 1 } || active.RecipientIds[0] != delivery.TargetId ||
                active.CreatedAt != magic.Tick || active.ExpiresAt != magic.Tick + duration ||
                active.Trigger is not null || active.CarrierId is not null || active.Reservation is not null ||
                active.Maintenance is null || active.Maintenance.Count != (plan.Concentration ? 1 : 0) ||
                active.Maintenance.Any(m => m is null || m.Kind != NativeMagicMaintenanceKind.Concentration ||
                    m.ResponsibleActorId != actor.ActorId || m.Id == held.ConcentrationRequirementId))
                return Fail("invalid-input", "Fresh active effect must match the exact resolved duration, recipient and maintenance.");
            if (establish.EventId == active.Id ||
                references.Contains(establish.EventId, StringComparer.Ordinal) ||
                references.Contains(active.Id, StringComparer.Ordinal) ||
                receipts.Contains(establish.EventId, StringComparer.Ordinal) ||
                receipts.Contains(active.Id, StringComparer.Ordinal) ||
                magic.Receipts.Any(x => x.EventId == establish.EventId || x.EventId == active.Id))
                return Fail("duplicate-event", "Active effect and establishment must not alias historical delivery or new receipts.");
            // Stage only through the existing verified lifecycle. Explicit
            // coexistence/replacement remains an owner policy, not a default.
            var established = NativeMagicalPersistence.Plan(magic, establish, authority);
            if (established.Status != "resolved" || established.Snapshot is not { } afterMagic ||
                established.Activation is not null ||
                afterMagic.Occurrences.SingleOrDefault(x => x.Id == active.Id) is not { Phase: NativeMagicEffectPhase.Active })
                return Fail(established.Status == "resolved" ? "invalid-input" : established.Status,
                    established.Reason ?? "Exact active effect establishment rejected.");
            nextMagic = afterMagic;
            persistentBinding = new(active.Id, cast.GrantId, cast.SpellId,
                definition.SourceRelease, definition.SourcePage, definition.FormId, plan);
            receipts.Add(establish.EventId);
        }
        else if (r.PersistentReceiving is not null)
            return Fail("invalid-input", "Unrelated persistent receiving supplied for this spell outcome.");
        // The actual source-pinned effect result, not a claimed damage or
        // heal amount, determines whether the complete shared health path
        // must receive the spell. Never settle both paths or advance twice.
        if (outcome.Outcomes is { Count: 1 } &&
            outcome.Outcomes[0] is { } resolved &&
            (resolved.Kind == NativeMagicOutcomeKind.Damage ||
                resolved.Kind == NativeMagicOutcomeKind.Heal && resolved.HealthResult?.RecoveredFromZero == true))
        {
            if (r.HealthReceiving is not { State: { } hs, Request: { } hr } receiving ||
                authority is not INativeHeldReadyPayloadHealthAuthority shared)
                return Fail("receiver-required", "Actual complete shared health and consequence receiver required.");
            if (hs.Health != health || hs.Magic != magic || hs.Events != events ||
                hs.Activities is null || hs.Activities.Any(a => a is null) ||
                hs.Activities.Count(a => a == actor) != 1 || hs.Activities.Count(a => a == target) != 1 ||
                hr.Checkpoint != cp || hr.CoupDeGrace is not null)
                return Fail("invalid-input", "Shared health receiving must bind the same exact owner snapshots and release.");
            if (resolved.Kind == NativeMagicOutcomeKind.Damage)
            {
                if (hr.Damage?.Damage is not { } dr || hr.Recovery is not null ||
                    dr.TargetId != delivery.TargetId || dr.HealthOwnerId != health.OwnerId ||
                    dr.SourceId != preparation.SourceId || dr.IncomingDamage != resolved.Amount)
                    return Fail("invalid-input", "Exact resolved spell damage grouping and source required.");
                // Attack-origin damage retains all applicable attack/defense
                // and mitigation rules. A save-based spell is not an attack.
                if (definition.Delivery == NativeMagicDelivery.Attack)
                {
                    if (dr.Origin != NativeDamageOriginKind.Attack ||
                        dr.AttackDisposition != NativeDamageAttackDisposition.OrdinaryHit ||
                        dr.Attack is not { Training.Kind: NativeCombatAttackSourceKind.Spell } attack ||
                        receiving.Save is not null || attack.EventId != cp.ActivityId ||
                        attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
                        attack.AttackerSizeId != r.Target.Actor.SizeId ||
                        attack.DefenderSizeId != r.Target.TargetCombatant.SizeId ||
                        attack.FirstDie != delivery.DefenseRoll?.First ||
                        attack.SecondDie != delivery.DefenseRoll?.Second)
                        return Fail("invalid-input", "Exact historical native spell attack required.");
                    var actual = NativeVerifiedCombatAttack.Resolve(catalog, attack, shared);
                    if (actual.Status != "resolved" || actual.Attack is not { Hit: true } hit ||
                        hit.NaturalDie != outcome.SelectedRoll || hit.AttackTotal != outcome.Total ||
                        hit.ArmorClass != outcome.Defense || hit.RollMode != delivery.DefenseRoll?.Mode)
                        return Fail("receiver-required", "Actual ordinary native attack must agree with the spell delivery; critical or conflicting outcomes need adjudication.");
                }
                else if (definition.Delivery == NativeMagicDelivery.Save)
                {
                    if (dr.Origin != NativeDamageOriginKind.Other || dr.Attack is not null ||
                        receiving.Save is not { } save || save.EventId != cp.ActivityId ||
                        save.EncounterId != actor.EncounterId || save.ActorId != target.ActorId ||
                        save.SourceId != preparation.SourceId || save.Dc != outcome.Defense ||
                        save.SaveId != definition.Save?.ToString().ToLowerInvariant() ||
                        save.FirstDie != delivery.DefenseRoll?.First || save.SecondDie != delivery.DefenseRoll?.Second)
                        return Fail("invalid-input", "Exact historical native saving throw required.");
                    var actual = NativeVerifiedSavingThrow.Resolve(catalog, save, shared);
                    if (actual.Status != "resolved" || actual.Succeeded is not bool succeeded ||
                        actual.NaturalFace != outcome.SelectedRoll || actual.Total != outcome.Total ||
                        actual.Mode != delivery.DefenseRoll?.Mode ||
                        (outcome.DeliveryOutcome == "partial" && !succeeded) ||
                        (outcome.DeliveryOutcome == "full" && succeeded &&
                            definition.SaveSuccess != NativeMagicSuccessEffect.Full))
                        return Fail("receiver-required", "Actual ordinary native save must agree with the spell delivery.");
                }
                else return Fail("receiver-required", "Unsupported spell damage delivery.");
            }
            else if (hr.Recovery is not { } recovery || hr.Damage is not null || receiving.Save is not null ||
                definition.Delivery != NativeMagicDelivery.Automatic ||
                recovery.Health != resolved.HealthCommand || recovery.SourceId != preparation.SourceId ||
                recovery.TargetId != delivery.TargetId || recovery.HealthOwnerId != health.OwnerId)
                return Fail("invalid-input", "Exact resolved healing and ordinary zero-HP source required.");

            var settled = NativeCombatHealthExecution.PlanSpellOutcome(catalog, hs, hr, resolved, shared);
            if (settled.Status != "ready-for-owner-commit" || settled.Envelope is not { } received ||
                settled.Health is not { } afterHealth || settled.Events is not { } afterEvents)
                return Fail(settled.Status, settled.Reason ?? "Complete spell health consequences rejected.");
            // Health Apply copies the read-only Hit Dice collection on
            // each pure evaluation. Compare its contents, not its identity.
            if (resolved.Kind == NativeMagicOutcomeKind.Heal &&
                (resolved.HealthResult?.State is not { } expected ||
                    afterHealth with { HitDice = expected.HitDice } != expected ||
                    !afterHealth.HitDice.SequenceEqual(expected.HitDice)))
                return Fail("invalid-input", "Shared recovery must match the resolved spell healing candidate.");
            if (received.NewReceiptIds.Count(id => id == cp.CommandId) != 1 ||
                received.NewReceiptIds.Any(id => id != cp.CommandId &&
                    (receipts.Contains(id, StringComparer.Ordinal) || references.Contains(id, StringComparer.Ordinal))) ||
                received.Revisions.Any(x => x.Domain is "ready" or "target-mapping"))
                return Fail("duplicate-event", "Shared health receipts must not alias prior delivery evidence.");
            var mergedReceipts = receipts.Concat(received.NewReceiptIds.Where(id => id != cp.CommandId)).ToArray();
            if (mergedReceipts.Distinct(StringComparer.Ordinal).Count() != mergedReceipts.Length)
                return Fail("duplicate-event", "Combined spell receipt identities must be unique.");
            var merged = received with {
                NewReceiptIds = Array.AsReadOnly(mergedReceipts),
                Revisions = Array.AsReadOnly(received.Revisions.Concat(new NativeCombatExecutionRevision[] {
                    new("ready", actor.ActorId, ready.Revision, ready.Revision),
                    new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
                }).ToArray())
            };
            var combined = new NativeHeldReadyPayloadPlan("ready-for-owner-commit", merged, effect,
                afterHealth, afterEvents, HealthExecution: settled with { Envelope = merged });
            return authority.CanReceiveAtomically(catalog, current, target, mappingRevision, r, combined) ? combined :
                Fail("owner-transaction-unavailable", "Spell entitlement and all health consequences must receive atomically.");
        }
        if (r.HealthReceiving is not null)
            return Fail("invalid-input", "Unrelated health receiving supplied for this spell outcome.");
        if (persistentBinding is not null)
        {
            // Persistent-only delivery has no immediate health mutation.
        }
        else if (outcome.DeliveryOutcome == "negated" && outcome.Outcomes.Count == 0)
        {
            // Successful save, ordinary miss, or independently verified
            // negation. No damage/health mutation or payment is inferred.
        }
        else if (definition.Delivery == NativeMagicDelivery.Automatic &&
            outcome.Outcomes is { Count: 1 } &&
            outcome.Outcomes[0] is { Kind: NativeMagicOutcomeKind.Heal or NativeMagicOutcomeKind.TemporaryHitPoints,
                HealthCommand: { } command, HealthResult: { State: { } after } healthResult })
        {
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
            return Fail("receiver-required", "Other effects require their complete source-specific consequence receiver.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } nextEvents)
            return Fail(advanced.Status, advanced.Reason ?? "Terminal delivery checkpoint rejected.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("ready", actor.ActorId, ready.Revision, ready.Revision),
            new("events", events.EncounterId, events.Revision, nextEvents.Revision),
            new("magic", magic.ScopeId, magic.Revision, nextMagic.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision),
            new("health", health.OwnerId, health.Revision, nextHealth.Revision)
        };
        if (target.ActorId != actor.ActorId)
            revisions.Add(new("activity", target.ActorId, target.Revision, target.Revision));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, delivery.TargetId, preparation.SourceId, cp.ActivityId,
            cp.EvidenceId!, cp.CommandId, Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeHeldReadyPayloadPlan("ready-for-owner-commit", envelope, effect, nextHealth, nextEvents,
            Magic: nextMagic, PersistentBinding: persistentBinding);
        return authority.CanReceiveAtomically(catalog, current, target, mappingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Exact delivery entitlement, effect, health and terminal event must receive atomically.");
    }
}
