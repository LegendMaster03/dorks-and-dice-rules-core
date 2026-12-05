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
    string? Reason = null);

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
        var effects = NativeEquipmentTimedUse.Plan(observation, authority);
        if (effects.Status != "resolved" || effects.ExpiredOccurrenceIds is null || effects.ConsumedOccurrenceIds is null)
            return Fail(effects.Status, effects.Reason ?? "Reaction restrictions unresolved.");
        if (effects.ReactionsPrevented)
            return Fail("ineligible", "An applicable effect prevents Reactions.");
        if (prepared.Kind == NativeReadyActivityKind.Movement)
        {
            var speed = NativeEquipmentTimedUse.Plan(observation with { Kind = NativeEquipmentTimedUseKind.Speed,
                ApplicableSpeed = r.UnmodifiedSpeed }, authority);
            var guard = NativeEquipmentTimedUse.Plan(observation with { Kind = NativeEquipmentTimedUseKind.VoluntaryMovement }, authority);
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
        var references = new List<string> { prepared.Id, prepared.ActivityId, release.TriggerEventId! };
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
            references.Add(handoff.CastEventId);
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
        if (preparation.Kind == NativeReadyActivityKind.Spell)
            return Fail("receiver-required", "Held spell preparation requires actual casting and pending magical payload receiving.");
        if (!authority.Authorizes(catalog, ready, actor, events, r))
            return Fail("unauthorized", "Actual preparation eligibility and commitment not verified.");
        var staged = NativeReadyResolution.Plan(ready, actor, prepare, authority);
        if (staged.Status != "resolved" || staged.State is not { } nextReady ||
            staged.ActivityState is not { } nextActor)
            return Fail(staged.Status, staged.Reason ?? "Ready preparation rejected.");
        if (staged.MagicHandoff is not null || staged.Execution is not null || nextReady.Preparation != preparation)
            return Fail("invalid-input", "Ordinary preparation must not activate its payload.");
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
        var candidate = new NativeReadyExecutionPlan("ready-for-owner-commit", envelope, staged, nextEvents);
        return authority.CanReceiveAtomically(catalog, ready, actor, events, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Preparation, Action, event and receipts must receive atomically.");
    }
}
