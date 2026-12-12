using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeReadyExecutionState(NativeReadyState Ready,
    NativeCombatActivityState Activity, NativeCombatEventState Events,
    NativeMagicLifecycleSnapshot Magic);

internal sealed record NativeReadyExecutionRequest(NativeCombatTimedActivityScope Scope,
    NativeReadyCommand Release, NativeCombatEventCommand Opening,
    long ExpectedMagicRevision, NativeMagicLifecycleEvent? TriggerPayload = null,
    decimal? UnmodifiedSpeed = null);

internal sealed record NativeReadyExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeReadyPlan? Ready = null,
    NativeCombatEventState? Events = null, NativeMagicLifecycleSnapshot? Magic = null,
    NativeMagicActivation? Payload = null, NativeEquipmentTimedUsePlan? Effects = null,
    string? Reason = null, NativeCombatEventFrame? ClosedEvent = null);

internal interface INativeReadyExecutionAuthority : INativeReadyAuthority,
    INativeEquipmentTimedUseAuthority, INativeCombatEventAuthority, INativeMagicalLifecycleAuthority
{
    // Verify actual committed preparation/cast, actual triggering event and
    // eligibility, complete current timed-effect observations, owner revisions,
    // and non-replay. For movement verify pre-equipment Speed, actual route,
    // movement cost, restrictions and eligibility of this prepared payload.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        long effectRevision, NativeReadyExecutionRequest request);

    // Receive the exact preparation consumption, Reaction expenditure, nested
    // event, effect expiry and magical activation/payload handoff together.
    // This predicate writes nothing. Opening is not terminal payload outcome;
    // the real owner retains and receives the exact execution entitlement.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        long effectRevision, NativeReadyExecutionRequest request, NativeReadyExecutionPlan candidate);
}

internal sealed record NativeReadyPreparationExecutionRequest(string RulesetId, string Fingerprint,
    NativeReadyCommand Prepare, NativeCombatEventCommand Checkpoint);

internal interface INativeReadyPreparationExecutionAuthority : INativeReadyAuthority, INativeCombatEventAuthority
{
    // Verify the actual selected payload/trigger/next-start deadline, current
    // prerequisites, source, ordinary or granted Action entitlement, exact
    // unpaid preparation event and non-replay. No held spell cast or payment
    // is inferred from this ordinary non-spell preparation.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeReadyState ready, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeReadyPreparationExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeReadyState ready, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeReadyPreparationExecutionRequest request, NativeReadyExecutionPlan candidate);
}

internal sealed record NativeReadyMaintenanceLossRequest(string RulesetId, string Fingerprint,
    long ExpectedEventRevision, long ExpectedMagicRevision, NativeReadyCommand Expire,
    NativeMagicLifecycleEvent Termination);

internal interface INativeReadyMaintenanceLossAuthority : INativeReadyAuthority, INativeMagicalLifecycleAuthority
{
    // Verify the actual failed concentration, its originating damage/save,
    // condition or voluntary end evidence, the exact current or previously
    // committed magical termination and all dependent consequences. This is
    // not a public command to terminate arbitrary magic. The current event
    // is a read dependency; its originating outcome is not resolved here.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeReadyMaintenanceLossRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeReadyMaintenanceLossRequest request, NativeReadyExecutionPlan candidate);
}

internal sealed record NativeHeldReadyCastingRequest(NativeReadyPreparationExecutionRequest Preparation,
    NativeCastingRequest CompleteCast, long ExpectedMagicRevision, NativeMagicLifecycleEvent Establish,
    NativeCompletedMagicCast FrozenPayload);

internal sealed record NativeHeldReadyCastingPlan(string Status, NativeReadyExecutionPlan? Ready = null,
    NativeCastingTransition? Casting = null, NativeCompletedMagicCast? FrozenPayload = null, string? Reason = null);

internal interface INativeHeldReadyCastingAuthority : INativeReadyPreparationExecutionAuthority,
    INativeCastingAuthority, INativeMagicalLifecycleAuthority
{
    // Verify actual initiated cast and reserved, not separately consumed,
    // Action claim, current acquired entitlement and costs, selected payload
    // definition approval and frozen statistics, holding concentration,
    // target/trigger policy and any replaced magical commitments.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeHeldReadyCastingRequest request);
    // Receive the casting terminal event, its payment and materials, the
    // single Ready Action, pending occurrence and exact frozen payload, any
    // replacements, Ready and combat event together. The historical cast
    // ID is also the scoped magic establishment receipt, not a second global
    // event claim. Map all resource/inventory/root before-values in the owner.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeHeldReadyCastingRequest request, NativeHeldReadyCastingPlan candidate);
}

// Ordinary prepared payload settlement references the actual consumed
// release and the already received payload result, not a second Action,
// Reaction, movement allowance or cast. The source/geometry owner supplies
// actual consequence evidence; this receiver closes the shared event.
internal sealed record NativeReadyOrdinaryCompletionRequest(string RulesetId, string Fingerprint,
    long ExpectedReadyRevision, long ExpectedActivityRevision, long ExpectedMagicRevision,
    NativeReadyPreparation Preparation, NativeReadyExecution Execution,
    NativeCombatExecutionEnvelope PaidRelease, string PayloadDispositionReceiptId,
    NativeCombatEventOutcome PayloadOutcome, NativeCombatEventCommand Checkpoint);

internal interface INativeReadyOrdinaryCompletionAuthority : INativeCombatEventAuthority
{
    // Verify the actual historical preparation, paid release/receipt,
    // exact executed or interrupted payload and all settled effects, including
    // any position, check or attack history. Do not reroll or pay again.
    bool AuthorizesOrdinaryCompletion(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeReadyOrdinaryCompletionRequest request);
    bool CanReceiveOrdinaryCompletionAtomically(NativeCatalogSnapshot catalog, NativeReadyExecutionState current,
        NativeReadyOrdinaryCompletionRequest request, NativeReadyExecutionPlan candidate);
}

internal static class NativeReadyExecutionReceiving
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeReadyExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeReadyExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeReadyExecutionState current, long effectRevision,
        NativeReadyExecutionRequest request, INativeReadyExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Ready: { Preparation: { } prepared } ready, Activity: { } actor,
                Events: { } events, Magic: { } magic } ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeMagicalPersistence.Valid(magic) ||
            ready.EncounterId != actor.EncounterId || ready.ActorId != actor.ActorId ||
            events.EncounterId != actor.EncounterId ||
            r.Scope is not { Effects: { Count: <= 4096 } } scope || !Id(scope.EffectOwnerId) ||
            effectRevision is < 0 or long.MaxValue ||
            r.Release is not { Operation: NativeReadyOperation.Execute } release ||
            r.Opening is not { Operation: NativeCombatEventOperation.Open, Opening: { } opening } cp ||
            cp.EncounterId != actor.EncounterId || cp.ActivityId != release.EventId ||
            opening.ActivityId != release.EventId || opening.ActorId != actor.ActorId ||
            opening.SourceId != prepared.SourceId || opening.Kind != NativeCombatEventKind.Reaction ||
            opening.Trigger != NativeCombatTriggerKind.Event || opening.ParentId != release.TriggerEventId ||
            opening.ResourceAuthorizationId != release.EventId ||
            new[] { release.EventId, cp.CommandId, prepared.Id, prepared.ActivityId, release.TriggerEventId }
                .Any(id => !Id(id)) ||
            new[] { release.EventId, cp.CommandId, prepared.Id, prepared.ActivityId, release.TriggerEventId }
                .Distinct(StringComparer.Ordinal).Count() != 5 ||
            (prepared.Kind == NativeReadyActivityKind.Movement) != r.UnmodifiedSpeed.HasValue)
            return Fail("invalid-input", "Exact live preparation, actual triggered release and separate opening required.");
        if (scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (release.ExpectedActivityRevision != actor.Revision || release.ExpectedRevision != ready.Revision ||
            cp.ExpectedRevision != events.Revision || effectRevision != scope.ExpectedEffectRevision ||
            r.ExpectedMagicRevision != magic.Revision)
            return Fail("stale-revision", "Current Ready, activity, event, effect or magic state changed.");
        if (events.Stack?.LastOrDefault() is not { } parent ||
            parent.Opening.ActivityId != release.TriggerEventId || parent.Phase != opening.Timing)
            return Fail("invalid-timing", "Only the exact current trigger window may be interrupted.");
        if (parent.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the current trigger before opening a response.");
        if (!authority.Authorizes(catalog, current, effectRevision, r))
            return Fail("unauthorized", "Actual preparation, trigger and applicable effects not verified.");

        var observation = new NativeEquipmentTimedUseRequest(actor.EncounterId, release.EventId, actor.ActorId,
            NativeEquipmentTimedUseKind.Reaction, scope.Effects);
        var effects = NativeEquipmentTimedUse.Plan(observation, authority, catalog);
        if (effects.Status != "resolved" || effects.ExpiredOccurrenceIds is null || effects.ConsumedOccurrenceIds is null)
            return Fail(effects.Status, effects.Reason ?? "Reaction restrictions unresolved.");
        if (effects.ReactionsPrevented)
            return Fail("ineligible", "An applicable effect prevents Reactions.");
        if (prepared.Kind == NativeReadyActivityKind.Movement)
        {
            var speed = NativeEquipmentTimedUse.Plan(observation with { Kind = NativeEquipmentTimedUseKind.Speed,
                ApplicableSpeed = r.UnmodifiedSpeed }, authority, catalog);
            var guard = NativeEquipmentTimedUse.Plan(observation with { Kind = NativeEquipmentTimedUseKind.VoluntaryMovement }, authority, catalog);
            if (speed.Status != "resolved") return Fail(speed.Status, speed.Reason ?? "Speed unresolved.");
            if (guard.Status != "resolved") return Fail(guard.Status, guard.Reason ?? "Movement restriction unresolved.");
            if (guard.VoluntaryMovementPrevented) return Fail("ineligible", "An applicable effect prevents voluntary movement.");
            if (speed.Speed != release.ApplicableSpeed || speed.ExpiredOccurrenceIds is null ||
                guard.ExpiredOccurrenceIds is null ||
                !effects.ExpiredOccurrenceIds.ToHashSet(StringComparer.Ordinal).SetEquals(speed.ExpiredOccurrenceIds) ||
                !effects.ExpiredOccurrenceIds.ToHashSet(StringComparer.Ordinal).SetEquals(guard.ExpiredOccurrenceIds))
                return Fail("invalid-input", "Prepared movement requires consistent current effective Speed and expiry.");
            effects = effects with { Speed = speed.Speed };
        }

        var staged = NativeReadyResolution.Plan(ready, actor, release, authority);
        if (staged.Status != "resolved" || staged.State is null || staged.ActivityState is null || staged.Execution is null)
            return Fail(staged.Status, staged.Reason ?? "Ready release rejected.");
        if ((staged.MagicHandoff is null) != (r.TriggerPayload is null))
            return Fail("receiver-required", "Receive the exact previously paid held magical payload.");
        var receipts = new List<string> { release.EventId, cp.CommandId };
        var references = new List<string> { prepared.Id, prepared.ActivityId, release.TriggerEventId!,
            parent.Opening.EvidenceId };
        foreach (var id in new[] { parent.Opening.TriggerEvidenceId, parent.ProvisionalEvidenceId,
            parent.ResolutionEvidenceId, parent.ReevaluationEvidenceId, opening.TriggerEvidenceId })
            if (id is not null) references.Add(id);
        var nextMagic = magic;
        NativeMagicActivation? activation = null;
        if (staged.MagicHandoff is { } handoff && r.TriggerPayload is { } trigger)
        {
            var occurrence = magic.Occurrences.SingleOrDefault(x => x.Id == handoff.PendingOccurrenceId);
            if (handoff.Kind != NativeReadyMagicHandoffKind.ReleaseHeldPayload ||
                occurrence is not { Phase: NativeMagicEffectPhase.Pending, Trigger: { } payload } ||
                occurrence.CreationEventId != handoff.CastEventId || occurrence.CasterId != actor.ActorId ||
                !occurrence.Maintenance.Any(x => x.Id == handoff.ConcentrationRequirementId &&
                    x.Kind == NativeMagicMaintenanceKind.Concentration && x.ResponsibleActorId == actor.ActorId) ||
                trigger.Kind != NativeMagicLifecycleEventKind.Trigger || trigger.TargetId != occurrence.Id ||
                trigger.ActorId != actor.ActorId || trigger.ExpectedRevision != magic.Revision ||
                trigger.Tick != magic.Tick || trigger.EvidenceId != release.EventId ||
                (payload.RequiredActionType is not null && trigger.ActionReceiptId != release.EventId))
                return Fail("invalid-input", "Exact original pending cast, concentration and paid release trigger required.");
            receipts.Add(trigger.EventId);
            references.AddRange(new[] { handoff.CastEventId, occurrence.Id,
                handoff.ConcentrationRequirementId, payload.PayloadId });
            var activated = NativeMagicalPersistence.Plan(magic, trigger, authority);
            if (activated.Status != "resolved" || activated.Snapshot is null || activated.Activation is null)
                return Fail(activated.Status, activated.Reason ?? "Held payload activation rejected.");
            nextMagic = activated.Snapshot;
            activation = activated.Activation;
        }
        if (receipts.Any(id => !Id(id)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            receipts.Any(id => references.Contains(id, StringComparer.Ordinal)) ||
            magic.Receipts.Any(x => receipts.Contains(x.EventId, StringComparer.Ordinal)))
            return Fail("duplicate-event", "New receipt identities must be distinct from historical preparation and cast.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Nested Ready event rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, prepared.SourceId, release.EventId,
            release.EventId, cp.CommandId, Array.AsReadOnly(receipts.ToArray()),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, staged.ActivityState.Revision),
                new("ready", actor.ActorId, ready.Revision, staged.State.Revision),
                new("events", events.EncounterId, events.Revision, advanced.State.Revision),
                new("magic", magic.ScopeId, magic.Revision, nextMagic.Revision),
                new("timed-effects", scope.EffectOwnerId, effectRevision,
                    effects.ExpiredOccurrenceIds.Count != 0 || effects.ConsumedOccurrenceIds.Count != 0
                        ? effectRevision + 1 : effectRevision)
            }));
        var candidate = new NativeReadyExecutionPlan("ready-for-owner-commit", envelope, staged,
            advanced.State, nextMagic, activation, effects);
        return authority.CanReceiveAtomically(catalog, current, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Ready, Reaction, effects, nested event and payload must receive atomically.");
    }

    // Ordinary non-spell preparation settles the existing Ready and Action
    // planner at the actual preparation event. Spell establishment must
    // compose the existing casting and magic owners rather than be inferred.
    internal static NativeReadyExecutionPlan PlanPreparation(NativeCatalogSnapshot catalog,
        NativeReadyState ready, NativeCombatActivityState actor, NativeCombatEventState events,
        NativeReadyPreparationExecutionRequest request, INativeReadyPreparationExecutionAuthority authority)
    {
        var staged = StagePreparation(catalog, ready, actor, events, request, authority, false);
        if (staged.Status != "ready-for-owner-commit") return staged;
        return authority.CanReceiveAtomically(catalog, ready, actor, events, request, staged) ? staged :
            Fail("owner-transaction-unavailable", "Preparation, Action, event and receipts must receive atomically.");
    }

    private static NativeReadyExecutionPlan StagePreparation(NativeCatalogSnapshot catalog,
        NativeReadyState ready, NativeCombatActivityState actor, NativeCombatEventState events,
        NativeReadyPreparationExecutionRequest request, INativeReadyPreparationExecutionAuthority authority,
        bool heldSpell)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!NativeCombatActivityResolution.Valid(actor) ||
            ready.EncounterId != actor.EncounterId || ready.ActorId != actor.ActorId ||
            events.EncounterId != actor.EncounterId ||
            r.Prepare is not { Operation: NativeReadyOperation.Prepare, Preparation: { } preparation } prepare ||
            !NativeReadyResolution.ValidPreparation(preparation, actor.ActorId) ||
            preparation.Id != prepare.EventId ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.EncounterId != actor.EncounterId || cp.ActivityId != prepare.EventId ||
            new[] { prepare.EventId, preparation.ActivityId, cp.CommandId, cp.EvidenceId }.Any(id => !Id(id)) ||
            new[] { prepare.EventId, preparation.ActivityId, cp.CommandId, cp.EvidenceId }
                .Distinct(StringComparer.Ordinal).Count() != 4 ||
            prepare.GrantedActionId is { } grant &&
                new[] { prepare.EventId, preparation.ActivityId, cp.CommandId, cp.EvidenceId }.Contains(grant, StringComparer.Ordinal))
            return Fail("invalid-input", "Exact preparation, selected payload and distinct completion checkpoint required.");
        if (prepare.ExpectedRevision != ready.Revision || prepare.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Ready, activity or event changed.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != prepare.EventId || opening.ActorId != actor.ActorId ||
            opening.SourceId != preparation.SourceId || opening.Kind != NativeCombatEventKind.Activity ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact current unresolved preparation event required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted preparation first.");
        var receipts = new[] { prepare.EventId, cp.CommandId, cp.EvidenceId! };
        if (receipts.Any(id => id == opening.EvidenceId || id == frame.ProvisionalEvidenceId ||
            id == frame.ReevaluationEvidenceId))
            return Fail("duplicate-event", "Preparation receipts must not alias prior event evidence.");
        if ((preparation.Kind == NativeReadyActivityKind.Spell) != heldSpell)
            return Fail("receiver-required", "Use the exact ordinary or held-spell preparation receiving path.");
        if (!authority.Authorizes(catalog, ready, actor, events, r))
            return Fail("unauthorized", "Actual preparation eligibility and commitment not verified.");
        var staged = NativeReadyResolution.Plan(ready, actor, prepare, authority);
        if (staged.Status != "resolved" || staged.State is not { } nextReady ||
            staged.ActivityState is not { } nextActor)
            return Fail(staged.Status, staged.Reason ?? "Ready preparation rejected.");
        if (staged.Execution is not null || nextReady.Preparation != preparation ||
            (heldSpell
                ? staged.MagicHandoff is not { Kind: NativeReadyMagicHandoffKind.EstablishHeldPayload }
                : staged.MagicHandoff is not null))
            return Fail("invalid-input", "Preparation must retain, not activate, its exact payload.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } nextEvents)
            return Fail(advanced.Status, advanced.Reason ?? "Preparation completion rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, preparation.SourceId, prepare.EventId,
            prepare.EventId, cp.CommandId, Array.AsReadOnly(receipts),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, nextActor.Revision),
                new("ready", actor.ActorId, ready.Revision, nextReady.Revision),
                new("events", events.EncounterId, events.Revision, nextEvents.Revision)
            }));
        return new("ready-for-owner-commit", envelope, staged, nextEvents);
    }

    // Ordinary one-Action direct cast: initiation is the existing historical
    // reservation, completion pays the spell and materials at preparation.
    // Neither effect delivery nor a second casting Action is performed.
    internal static NativeHeldReadyCastingPlan PlanHeldPreparation(NativeCatalogSnapshot catalog,
        NativeReadyExecutionState current, NativeHeldReadyCastingRequest request,
        INativeHeldReadyCastingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        NativeHeldReadyCastingPlan Reject(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (current is not { Ready: { } ready, Activity: { } actor, Events: { } events, Magic: { } magic } ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeMagicalPersistence.Valid(magic) ||
            r.Preparation is not { Prepare: { Operation: NativeReadyOperation.Prepare,
                Preparation: { Kind: NativeReadyActivityKind.Spell, HeldSpell: { } held } preparation } prepare,
                Checkpoint: { } cp } p ||
            r.CompleteCast is not { Phase: NativeCastingPhase.Complete, Identity: { } cast } complete ||
            complete.ExpectedRevision is < 0 or long.MaxValue ||
            r.Establish is not { Kind: NativeMagicLifecycleEventKind.Establish, Establishment:
                { Phase: NativeMagicEffectPhase.Pending, Trigger: { } trigger } pending } establish ||
            r.FrozenPayload is not { } frozen ||
            cast.CasterId != actor.ActorId || cast.EncounterId != actor.EncounterId ||
            cast.EventId != held.CastEventId || establish.EventId != cast.EventId ||
            pending.CreationEventId != cast.EventId || pending.CasterId != actor.ActorId ||
            pending.Id != held.PendingOccurrenceId || pending.SourceId != cast.SpellId ||
            pending.SourceOccurrenceId != cast.OccurrenceId || pending.EffectId != frozen.DefinitionId ||
            pending.PaidTier != (cast.PaymentRoute == NativeCastingPaymentRoute.AtWill ? (int?)null : cast.ActualTier) ||
            pending.EffectiveMagicalLevel != frozen.EffectiveTier ||
            pending.CarrierId != actor.ActorId || trigger.EligibleActorId != actor.ActorId ||
            trigger.ObservableKind != preparation.TriggerDefinitionId || trigger.RequiredActionType != "reaction" ||
            establish.ActorId != actor.ActorId || establish.Tick != magic.Tick ||
            establish.EvidenceId != cp.EvidenceId || establish.ActionReceiptId is not null ||
            frozen.CastId != cast.EventId || frozen.CasterId != cast.CasterId ||
            frozen.GrantId != cast.GrantId || frozen.SourceOccurrenceId != cast.OccurrenceId ||
            frozen.SpellId != cast.SpellId || frozen.ActualTier != cast.ActualTier ||
            frozen.EffectiveTier != cast.ActualTier || frozen.AscendantLevels != 0 ||
            frozen.TargetAdjustment != NativeMagicTargetAdjustment.None || frozen.InitialAdjustment is not null ||
            frozen.CharacterLevel is < 1 or > 1000 || frozen.CasterLevel is < 1 or > 1000 ||
            frozen.CastingAbilityModifier is < -1000000 or > 1000000 ||
            frozen.AttackBonus is < -1000000 or > 1000000 || frozen.BaseSaveDc is < 0 or > 1000000 ||
            !new[] { cast.EventId, held.PendingOccurrenceId, held.ConcentrationRequirementId,
                trigger.PayloadId, prepare.EventId, preparation.ActivityId, cp.CommandId, cp.EvidenceId }.All(Id) ||
            new[] { cast.EventId, held.PendingOccurrenceId, held.ConcentrationRequirementId,
                trigger.PayloadId, prepare.EventId, preparation.ActivityId, cp.CommandId, cp.EvidenceId }
                .Distinct(StringComparer.Ordinal).Count() != 8)
            return Reject("invalid-input", "Exact ordinary cast, held pending payload, trigger and distinct receipt identities required.");
        if (p.RulesetId != catalog.RulesetId || p.Fingerprint != catalog.Fingerprint ||
            cast.RulesetId != catalog.RulesetId || cast.Fingerprint != catalog.Fingerprint ||
            frozen.RulesetId != catalog.RulesetId || frozen.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Reject("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedMagicRevision != magic.Revision || establish.ExpectedRevision != magic.Revision ||
            prepare.ExpectedRevision != ready.Revision || prepare.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Reject("stale-revision", "Ready, activity, event or magic changed.");
        if (pending.Maintenance is not { } maintenance ||
            !maintenance.Any(m => m is not null && m.Id == held.ConcentrationRequirementId &&
                m.Kind == NativeMagicMaintenanceKind.Concentration && m.ResponsibleActorId == actor.ActorId))
            return Reject("invalid-input", "Exact holding concentration is required.");
        var definition = NativeMagicEffectCandidates.Find(catalog, cast.SpellId, frozen.DefinitionId);
        if (definition is null || definition.SpellId != cast.SpellId ||
            cast.ActualTier < definition.MinimumActualTier || cast.ActualTier > definition.MaximumActualTier ||
            !NativeMagicEffectResolution.MatchesSource(catalog, definition))
            return Reject("receiver-required", "Exact source-pinned deferred effect definition required.");
        if (magic.Receipts.Any(x => x.EventId == cast.EventId || x.EventId == prepare.EventId ||
                x.EventId == cp.CommandId || x.EventId == cp.EvidenceId))
            return Reject("duplicate-event", "Cast establishment and preparation receipts must be fresh in the magic scope.");
        if (!authority.Authorizes(catalog, current, r))
            return Reject("unauthorized", "Actual cast reservation and approved frozen held payload not verified.");
        var staged = StagePreparation(catalog, ready, actor, events, p, authority, true);
        if (staged.Status != "ready-for-owner-commit" || staged.Envelope is not { } envelope ||
            staged.Ready?.MagicHandoff is not { } handoff ||
            handoff.CastEventId != cast.EventId || handoff.PendingOccurrenceId != pending.Id ||
            handoff.ConcentrationRequirementId != held.ConcentrationRequirementId)
            return Reject(staged.Status == "ready-for-owner-commit" ? "invalid-input" : staged.Status,
                staged.Reason ?? "Exact held preparation rejected.");

        // Load exactly once and re-use the existing lifecycle, including
        // intrinsic casting compatibility, actual prior event, payment
        // projection, current conditions and material debit validation.
        var evidence = authority.Load(complete);
        if (evidence is null || evidence.Request != complete)
            return Reject("unauthorized", "Actual current casting evidence required.");
        if (evidence.CurrentRevision != complete.ExpectedRevision)
            return Reject("stale-revision", "Casting owner revision changed.");
        if (evidence.PriorEvent is not { State: NativeCastingEventState.Initiated, SettlementPending: false } prior ||
            prior.Context.Identity != cast || prior.ActionClaimId != prepare.EventId ||
            evidence.ActionClaimId != prepare.EventId ||
            evidence.ActionBudget is not { TimingUnit: "action", AuthorizedUnits: 1 } budget ||
            budget.Revision != actor.Revision ||
            evidence.Adjustment is not null || prior.Context.Adjustment is not null ||
            prior.PaymentClaimId is { } payment &&
                (envelope.NewReceiptIds.Contains(payment, StringComparer.Ordinal) ||
                 new[] { cast.EventId, pending.Id, held.ConcentrationRequirementId, trigger.PayloadId,
                     preparation.ActivityId, prepare.GrantedActionId }.Contains(payment, StringComparer.Ordinal)))
            return Reject("invalid-input", "One actual unpaid Ready Action reservation and exact casting claims required.");
        var casting = NativeCastingLifecycle.Resolve(catalog, complete, new ExactCastingEvidence(evidence));
        if (casting.Status != "resolved" || casting.NextEvent is not { State: NativeCastingEventState.Completed } terminal ||
            casting.CompletionHandoff is not { } completed ||
            completed.Context != terminal.Context || terminal.Context.Timing is not { Unit: "action", Count: 1 } ||
            terminal.Context.EffectiveTier != frozen.EffectiveTier ||
            terminal.Context.MinimumAccessTier != definition.BaseTier)
            return Reject(casting.Status == "resolved" ? "invalid-input" : casting.Status,
                casting.Reason ?? "Exact completed ordinary Action cast required.");
        var established = NativeMagicalPersistence.Plan(magic, establish, authority);
        if (established.Status != "resolved" || established.Snapshot is not { } nextMagic ||
            established.Activation is not null ||
            nextMagic.Occurrences.SingleOrDefault(x => x.Id == pending.Id) is not { Phase: NativeMagicEffectPhase.Pending })
            return Reject(established.Status == "resolved" ? "invalid-input" : established.Status,
                established.Reason ?? "Pending held payload establishment rejected.");
        // The cast ID identifies its historical reservation and the new
        // scoped magical creation receipt. Claim the terminal checkpoint,
        // not the historical cast identity, in the global receipt envelope.
        var combined = envelope with { Revisions = Array.AsReadOnly(envelope.Revisions.Concat(
            new NativeCombatExecutionRevision[] {
                new("casting", actor.ActorId, complete.ExpectedRevision, complete.ExpectedRevision + 1),
                new("magic", magic.ScopeId, magic.Revision, nextMagic.Revision)
            }).ToArray()) };
        var candidate = new NativeHeldReadyCastingPlan("ready-for-owner-commit",
            staged with { Envelope = combined, Magic = nextMagic }, casting, frozen);
        return authority.CanReceiveAtomically(catalog, current, r, candidate) ? candidate :
            Reject("owner-transaction-unavailable", "Cast, payment, materials, Ready Action, payload and event must receive atomically.");
    }

    private sealed class ExactCastingEvidence(NativeCastingEvidence evidence) : INativeCastingAuthority
    {
        public NativeCastingEvidence? Load(NativeCastingRequest request) =>
            request == evidence.Request ? evidence : null;
    }

    // The existing damage/condition/voluntary-end owner may stage an exact
    // termination now or may already have received it. In the latter case
    // validate the original event digest against the durable magic receipt;
    // never replay the termination or claim its receipt a second time.
    internal static NativeReadyExecutionPlan PlanMaintenanceLoss(NativeCatalogSnapshot catalog,
        NativeReadyExecutionState current, NativeReadyMaintenanceLossRequest request,
        INativeReadyMaintenanceLossAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Ready: { Preparation: { Kind: NativeReadyActivityKind.Spell,
                HeldSpell: { } held } preparation } ready, Activity: { } actor,
                Events: { } events, Magic: { } magic } ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeMagicalPersistence.Valid(magic) ||
            !NativeReadyResolution.ValidPreparation(preparation, actor.ActorId) ||
            ready.EncounterId != actor.EncounterId || ready.ActorId != actor.ActorId ||
            events.EncounterId != actor.EncounterId || events.Stack is null ||
            events.Revision is < 0 or long.MaxValue ||
            r.Expire is not { Operation: NativeReadyOperation.Expire, Timing: { Facts: { } facts } timing } expire ||
            r.Termination is not { } end || !Id(expire.EventId) || !Id(end.EventId) || !Id(end.EvidenceId) ||
            end.ActorId != actor.ActorId || end.TargetId != held.PendingOccurrenceId ||
            end.MaintenanceId != held.ConcentrationRequirementId ||
            !(end.Kind is NativeMagicLifecycleEventKind.Damage or NativeMagicLifecycleEventKind.Condition
                ? end.Disposition == NativeMagicDisposition.Terminate
                : end.Kind == NativeMagicLifecycleEventKind.VoluntaryEnd && end.Disposition is null) ||
            end.EventId == expire.EventId || end.EventId == end.EvidenceId ||
            new[] { preparation.Id, preparation.ActivityId, held.CastEventId, held.PendingOccurrenceId,
                held.ConcentrationRequirementId }.Contains(expire.EventId, StringComparer.Ordinal) ||
            new[] { preparation.Id, preparation.ActivityId, held.CastEventId, held.PendingOccurrenceId,
                held.ConcentrationRequirementId }.Contains(end.EventId, StringComparer.Ordinal))
            return Fail("invalid-input", "Exact held preparation and concentration termination required.");
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (expire.ExpectedRevision != ready.Revision || expire.ExpectedActivityRevision != actor.Revision ||
            r.ExpectedEventRevision != events.Revision || r.ExpectedMagicRevision != magic.Revision)
            return Fail("stale-revision", "Ready, activity, event or magic changed.");
        if (!facts.Any(x => x is not null && x.CriterionId == "ready-concentration" &&
                x.State == NativeEffectCriterionState.Satisfied && x.EvidenceId == end.EvidenceId) ||
            facts.Any(x => x is not null && x.CriterionId == NativeReadyResolution.DeadlineCriterion &&
                x.State == NativeEffectCriterionState.Satisfied))
            return Fail("invalid-timing", "Exact failed concentration evidence outside ordinary boundary expiry required.");
        var occurrence = magic.Occurrences.SingleOrDefault(x => x.Id == held.PendingOccurrenceId);
        if (occurrence is null || occurrence.CreationEventId != held.CastEventId ||
            occurrence.CasterId != actor.ActorId || occurrence.Trigger is null ||
            !occurrence.Maintenance.Any(x => x.Id == held.ConcentrationRequirementId &&
                x.Kind == NativeMagicMaintenanceKind.Concentration && x.ResponsibleActorId == actor.ActorId))
            return Fail("invalid-input", "Actual original held magical payload and commitment required.");
        if (magic.Receipts.Any(x => x.EventId == expire.EventId))
            return Fail("duplicate-event", "Ready expiry cannot reuse a magical receipt.");
        if (!authority.Authorizes(catalog, current, r))
            return Fail("unauthorized", "Actual concentration loss and complete consequences not verified.");
        var staged = NativeReadyResolution.Plan(ready, actor, expire, authority);
        if (staged.Status != "resolved" || staged.State is not { Preparation: null } nextReady ||
            staged.ActivityState != actor ||
            staged.MagicHandoff is not { Kind: NativeReadyMagicHandoffKind.EndHeldPayload } handoff ||
            handoff.CastEventId != held.CastEventId || handoff.PendingOccurrenceId != held.PendingOccurrenceId ||
            handoff.ConcentrationRequirementId != held.ConcentrationRequirementId)
            return Fail(staged.Status == "resolved" ? "invalid-input" : staged.Status,
                staged.Reason ?? "Exact Ready expiry rejected.");
        var nextMagic = magic;
        var receipts = new List<string> { expire.EventId };
        // Reuse the exact historical event (including its original tick) for
        // digest verification, or apply the same event to the live payload.
        var ended = NativeMagicalPersistence.Plan(magic, end, authority);
        if (occurrence.Phase == NativeMagicEffectPhase.Terminated)
        {
            if (ended.Status != "duplicate" || occurrence.EndReason != (end.Kind == NativeMagicLifecycleEventKind.VoluntaryEnd
                    ? "voluntary" : end.Kind.ToString()))
                return Fail(ended.Status is "resolved" or "duplicate" ? "invalid-input" : ended.Status,
                    "Exact historical concentration termination receipt required.");
        }
        else
        {
            if (occurrence.Phase != NativeMagicEffectPhase.Pending ||
                ended.Status != "resolved" || ended.Snapshot is not { } next ||
                next.Occurrences.Single(x => x.Id == occurrence.Id).Phase != NativeMagicEffectPhase.Terminated ||
                ended.Activation is not null)
                return Fail(ended.Status is "resolved" or "duplicate" ? "invalid-input" : ended.Status,
                    ended.Reason ?? "Held magical payload termination rejected.");
            nextMagic = next;
            receipts.Add(end.EventId);
        }
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, preparation.SourceId, preparation.Id,
            expire.EventId, end.EvidenceId!, Array.AsReadOnly(receipts.ToArray()),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("ready", actor.ActorId, ready.Revision, nextReady.Revision),
                new("events", events.EncounterId, events.Revision, events.Revision),
                new("magic", magic.ScopeId, magic.Revision, nextMagic.Revision)
            }));
        var candidate = new NativeReadyExecutionPlan("ready-for-owner-commit", envelope, staged, Magic: nextMagic);
        return authority.CanReceiveAtomically(catalog, current, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Ready expiry and its exact magical termination must receive atomically.");
    }

    internal static NativeReadyExecutionPlan PlanOrdinaryCompletion(NativeCatalogSnapshot catalog,
        NativeReadyExecutionState current, NativeReadyOrdinaryCompletionRequest request,
        INativeReadyOrdinaryCompletionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Ready: { Preparation: null } ready, Activity: { } actor,
                Events: { } events, Magic: { } magic } ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeMagicalPersistence.Valid(magic) ||
            ready.EncounterId != actor.EncounterId || ready.ActorId != actor.ActorId ||
            events.EncounterId != actor.EncounterId ||
            r.Preparation is not { } prepared || !NativeReadyResolution.ValidPreparation(prepared, actor.ActorId) ||
            prepared.Kind is not (NativeReadyActivityKind.Action or NativeReadyActivityKind.BonusActivity or NativeReadyActivityKind.Movement) ||
            r.Execution is not { } execution || execution.Kind != prepared.Kind ||
            execution.PreparationId != prepared.Id || execution.ActivityId != prepared.ActivityId ||
            !Id(execution.TriggerEventId) ||
            (prepared.Kind == NativeReadyActivityKind.Movement ? execution.MovementCost is not > 0 : execution.MovementCost is not null) ||
            r.PaidRelease is not { } paid || paid.EncounterId != actor.EncounterId ||
            paid.ActorId != actor.ActorId || paid.TargetId != actor.ActorId || paid.SourceId != prepared.SourceId ||
            paid.ActivityId != paid.OperationId || !Id(paid.ActivityId) || !Id(paid.CheckpointId) ||
            paid.ActivityId == paid.CheckpointId || paid.NewReceiptIds is not { Count: 2 } ||
            !paid.NewReceiptIds.Contains(paid.ActivityId, StringComparer.Ordinal) ||
            !paid.NewReceiptIds.Contains(paid.CheckpointId, StringComparer.Ordinal) ||
            paid.Revisions is null || !Id(r.PayloadDispositionReceiptId) || !Enum.IsDefined(r.PayloadOutcome) ||
            r.Checkpoint is not { } cp || cp.ActivityId != paid.ActivityId || cp.EncounterId != actor.EncounterId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) || cp.CommandId == cp.EvidenceId)
            return Fail("invalid-input", "Exact ordinary preparation, historically paid release and actual payload disposition required.");
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint ||
            paid.RulesetId != catalog.RulesetId || paid.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (ready.Revision != r.ExpectedReadyRevision || actor.Revision != r.ExpectedActivityRevision ||
            magic.Revision != r.ExpectedMagicRevision || events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Ready, activity, magic or event changed.");
        bool HistoricalRevision(string domain, string owner, long revision) =>
            paid.Revisions.Count(x => x is not null && x.Domain == domain && x.OwnerId == owner &&
                x.ExpectedRevision >= 0 && x.CandidateRevision > x.ExpectedRevision &&
                x.CandidateRevision <= revision) == 1;
        if (!HistoricalRevision("activity", actor.ActorId, actor.Revision) ||
            !HistoricalRevision("ready", actor.ActorId, ready.Revision) ||
            !HistoricalRevision("events", events.EncounterId, events.Revision))
            return Fail("invalid-input", "The historical release must have actually advanced Ready, payment and event owners.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != paid.ActivityId || opening.ActorId != actor.ActorId ||
            opening.SourceId != prepared.SourceId || opening.Kind != NativeCombatEventKind.Reaction ||
            opening.Trigger != NativeCombatTriggerKind.Event || opening.ParentId != execution.TriggerEventId ||
            opening.ResourceAuthorizationId != paid.ActivityId)
            return Fail("invalid-timing", "The exact active paid Ready Reaction is required.");
        var outcome = cp.Operation switch
        {
            NativeCombatEventOperation.Resolve => cp.Outcome,
            NativeCombatEventOperation.Close => frame.Outcome,
            NativeCombatEventOperation.Reevaluate => cp.Reevaluation switch
            {
                NativeCombatReevaluation.Delay => NativeCombatEventOutcome.Delayed,
                NativeCombatReevaluation.Fail => NativeCombatEventOutcome.Failed,
                NativeCombatReevaluation.Cancel => NativeCombatEventOutcome.Cancelled,
                _ => (NativeCombatEventOutcome?)null
            },
            _ => (NativeCombatEventOutcome?)null
        };
        if (outcome != r.PayloadOutcome)
            return Fail("invalid-input", "Terminal event outcome must match the actual payload disposition.");
        var references = new[] { prepared.Id, prepared.ActivityId, execution.TriggerEventId,
            paid.ActivityId, paid.CheckpointId, opening.EvidenceId, opening.TriggerEvidenceId,
            frame.ProvisionalEvidenceId, frame.ResolutionEvidenceId, frame.ReevaluationEvidenceId };
        var receipts = new[] { cp.CommandId, cp.EvidenceId! };
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, receipts) ||
            references.Contains(r.PayloadDispositionReceiptId, StringComparer.Ordinal) &&
                r.PayloadDispositionReceiptId != frame.ResolutionEvidenceId ||
            receipts.Any(id => references.Contains(id, StringComparer.Ordinal) ||
                id == r.PayloadDispositionReceiptId || magic.Receipts.Any(x => x.EventId == id)))
            return Fail("duplicate-event", "Terminal receipts must not replay preparation, release or payload evidence.");
        if (!authority.AuthorizesOrdinaryCompletion(catalog, current, r))
            return Fail("unauthorized", "Actual paid release, payload disposition or dependent consequences not verified.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Ready terminal checkpoint rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, prepared.SourceId, paid.ActivityId,
            cp.EvidenceId!, cp.CommandId, Array.AsReadOnly(receipts),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("ready", actor.ActorId, ready.Revision, ready.Revision),
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("magic", magic.ScopeId, magic.Revision, magic.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision)
            }));
        var candidate = new NativeReadyExecutionPlan("ready-for-owner-commit", envelope,
            Events: next, Magic: magic, ClosedEvent: advanced.ClosedEvent);
        return authority.CanReceiveOrdinaryCompletionAtomically(catalog, current, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Ready payload and terminal event require atomic receiving.");
    }

}
