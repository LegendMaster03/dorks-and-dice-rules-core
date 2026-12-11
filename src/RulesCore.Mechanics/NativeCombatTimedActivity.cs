using RulesCore.Content;

namespace RulesCore.Mechanics;

// The existing effect owner supplies the complete actual relevant occurrences
// at one verified commitment. No independent effect ledger or geometry store.
public sealed record NativeCombatTimedActivityScope(string RulesetId, string Fingerprint,
    string EffectOwnerId, long ExpectedEffectRevision,
    IReadOnlyList<NativeEquipmentTimedObservation> Effects);
public sealed record NativeCombatTimedMovementRequest(NativeCombatTimedActivityScope Scope,
    NativeCombatActivityCommand Movement, NativeCombatEventCommand Checkpoint,
    decimal ApplicableSpeed, NativeEquipmentMovementDeparture Departure, NativeMovementSpeedRequest? StructuredSpeed = null);
public sealed record NativeCombatTimedReactionRequest(NativeCombatTimedActivityScope Scope,
    NativeMovementInterruptionRequest Interruption, NativeMovementResponseGeometryRequest? Geometry = null);

// Shared actual Reaction commitment; the source owner verifies trigger,
// eligibility, resource grant and all source-specific consequences. No
// movement semantics or new Reaction is inferred by this receiver.
internal sealed record NativeCombatTimedReactionCommitmentRequest(NativeCombatTimedActivityScope Scope,
    NativeCombatActivityCommand Reaction, NativeCombatEventCommand Checkpoint);

internal interface INativeCombatTimedReactionCommitmentAuthority : INativeEquipmentTimedUseAuthority,
    INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    bool AuthorizesReaction(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, long effectRevision, NativeCombatTimedReactionCommitmentRequest request);
    bool CanReceiveReactionAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, long effectRevision, NativeCombatTimedReactionCommitmentRequest request,
        NativeCombatTimedActivityPlan candidate);
}

public sealed record NativeCombatTimedActivityPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatActivityState? Activity = null,
    NativeCombatEventState? Events = null, NativeEquipmentTimedUsePlan? Effects = null,
    NativeMovementAttackGrant? OrdinaryAttack = null, string? Reason = null,
    string? ConsumedGrantedReactionId = null, NativeMovementTripGrant? Trip = null);

public interface INativeCombatTimedActivityAuthority : INativeEquipmentTimedUseAuthority,
    INativeMovementContinuationAuthority, INativeMovementInterruptionAuthority
{
    // Verify complete applicable live timed occurrences, actual legal movement
    // cause, pre-equipment Speed, exact completed segment and original vacated
    // footprints, terrain cost, current limit including independently verified
    // Dash/other movement credits and specific procedures. Speed is the result
    // of the shared timed-use planner, not a supplied effective-limit assertion.
    // The operation is not a preview or a future movement path.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, long effectRevision, NativeCombatTimedMovementRequest request,
        decimal effectiveSpeed);

    // Verify exact current effect scope and ordinary Reaction entitlement,
    // movement trigger, non-replay and any actual source-specific prerequisites.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedReactionRequest request);

    // Verify complete revision/receipt set and actual owners can atomically
    // receive activity, event, position/effect changes and handoffs. Do not
    // persist inside this predicate; recheck originals and claim receipts
    // in the real owner transaction. No partial application.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, long effectRevision, NativeCombatTimedMovementRequest request,
        NativeCombatTimedActivityPlan candidate);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedReactionRequest request, NativeCombatTimedActivityPlan candidate);
}

internal static class NativeCombatTimedActivity
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTimedActivityPlan Fail(string status, string reason) => new(status, Reason: reason);

    private static bool ValidScope(NativeCombatTimedActivityScope? scope, long effectRevision) =>
        scope is not null && Id(scope.EffectOwnerId) && effectRevision is >= 0 and < long.MaxValue &&
        scope.Effects is not null && scope.Effects.Count <= 4096;

    private static NativeCombatExecutionEnvelope Envelope(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState next, NativeCombatEventState events,
        NativeCombatEventState nextEvents, NativeCombatTimedActivityScope scope, long effectRevision,
        string target, string source, string activity, string operation, string checkpoint,
        NativeEquipmentTimedUsePlan effects, NativeCombatActivityState? other = null)
    {
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, next.Revision),
            new("events", events.EncounterId, events.Revision, nextEvents.Revision),
            new("timed-effects", scope.EffectOwnerId, effectRevision,
                effects.ConsumedOccurrenceIds!.Count != 0 || effects.ExpiredOccurrenceIds!.Count != 0
                    ? effectRevision + 1 : effectRevision)
        };
        if (other is not null)
            revisions.Add(new("activity", other.ActorId, other.Revision, other.Revision));
        return new(catalog.RulesetId, catalog.Fingerprint, actor.EncounterId, actor.ActorId, target,
            source, activity, operation, checkpoint, Array.AsReadOnly(new[] { operation, checkpoint }),
            Array.AsReadOnly(revisions.ToArray()));
    }

    // Merge read-only dependencies into an existing execution envelope.
    // The receiving owner may already advance that aggregate; its original
    // revision must still agree. Never manufacture a second write.
    internal static IReadOnlyList<NativeCombatExecutionRevision>? MergeMovementReads(
        IEnumerable<NativeCombatExecutionRevision> existing,
        IEnumerable<NativeCombatExecutionRevision> reads)
    {
        var merged = existing.ToList();
        foreach (var read in reads)
        {
            var matches = merged.Where(v => v.Domain == read.Domain && v.OwnerId == read.OwnerId).ToArray();
            if (read.CandidateRevision != read.ExpectedRevision || matches.Length > 1 ||
                matches.Length == 1 && matches[0].ExpectedRevision != read.ExpectedRevision)
                return null;
            if (matches.Length == 0) merged.Add(read);
        }
        return Array.AsReadOnly(merged.ToArray());
    }

    internal static NativeCombatTimedActivityPlan PlanMovement(NativeCatalogSnapshot catalog,
        NativeCombatActivityState mover, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedMovementRequest request, INativeCombatTimedActivityAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!ValidScope(r.Scope, effectRevision) || !NativeCombatActivityResolution.Valid(mover) ||
            mover.EncounterId != events.EncounterId ||
            r.Movement is not { Kind: NativeCombatActivityKind.Move, Payment: NativeCombatPayment.None } move ||
            move.ActorId != mover.ActorId || move.EncounterId != mover.EncounterId ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional, EvidenceId: { } operation } cp ||
            cp.EncounterId != mover.EncounterId || cp.ActivityId != move.EventId ||
            !Id(move.EventId) || !Id(move.SourceId) || !Id(operation) || !Id(cp.CommandId) ||
            new[] { move.EventId, operation, cp.CommandId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.Departure is not { } departure || departure.EvidenceId != operation ||
            departure.Cause is not (NativeCombatMovementCause.OwnMovementOrAction or
                NativeCombatMovementCause.CompelledUsingOwnMovementOrAction) ||
            r.ApplicableSpeed is < 0 or > 1000000)
            return Fail("invalid-input", "Exact completed ordinary movement segment and effect scope required.");
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (effectRevision != r.Scope.ExpectedEffectRevision || move.ExpectedRevision != mover.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current movement, event or effect scope changed.");
        if (events.Stack?.LastOrDefault() is not { } parent || parent.Opening.ActivityId != move.EventId ||
            parent.Opening.ActorId != mover.ActorId || parent.Opening.SourceId != move.SourceId ||
            parent.Opening.Kind != NativeCombatEventKind.Activity || parent.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved movement activity required.");
        if (parent.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted movement before committing departure.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, operation, cp.CommandId))
            return Fail("duplicate-event", "New checkpoint receipts must not alias active event history.");

        var observation = new NativeEquipmentTimedUseRequest(mover.EncounterId, operation, mover.ActorId,
            NativeEquipmentTimedUseKind.Speed, r.Scope.Effects, ApplicableSpeed: r.ApplicableSpeed);
        NativeEquipmentTimedUsePlan speed;
        decimal effectiveSpeed;
        IReadOnlyList<NativeCombatExecutionRevision> traitReads = [];
        if (r.StructuredSpeed is null && authority is INativePersonalTraitMovementAuthority personal &&
            personal.RequiresPersonalTraitMovement(catalog, mover, operation))
            return Fail("personal-trait-movement-required", "Current personal trait movement requires structured Speed.");
        if (r.StructuredSpeed is { } structured)
        {
            if (structured.Scope != r.Scope || structured.EventId != operation ||
                structured.BaseSpeed != r.ApplicableSpeed || structured.ActorId != mover.ActorId ||
                structured.EncounterId != mover.EncounterId)
                return Fail("invalid-input", "Structured Speed must match the exact movement and current effect scope.");
            if (authority is not INativeMovementSpeedAuthority speedAuthority)
                return Fail("evidence-required", "Verified structured Speed authority required.");
            var composed = NativeMovementSpeedResolution.Plan(catalog, mover, effectRevision, structured, speedAuthority);
            if (composed.Status != "resolved" || composed.EffectiveSpeed is not decimal actual || composed.Timed is not { } timed)
                return Fail(composed.Status, composed.Reason ?? "Structured movement Speed unresolved.");
            speed = timed;
            effectiveSpeed = actual;
            traitReads = composed.TraitReadRevisions ?? [];
        }
        else
        {
            // Existing callers retain the verified pre-equipment input.
            speed = NativeEquipmentTimedUse.Plan(observation, authority, catalog);
            if (speed.Status != "resolved" || speed.Speed is not decimal legacySpeed)
                return Fail(speed.Status, speed.Reason ?? "Effective movement Speed unresolved.");
            effectiveSpeed = legacySpeed;
        }

        var guard = NativeEquipmentTimedUse.Plan(observation with { Kind = NativeEquipmentTimedUseKind.VoluntaryMovement,
            ApplicableSpeed = null }, authority, catalog);
        if (guard.Status != "resolved")
            return Fail(guard.Status, guard.Reason ?? "Movement restriction unresolved.");
        if (guard.VoluntaryMovementPrevented && departure.Cause == NativeCombatMovementCause.OwnMovementOrAction)
            return Fail("ineligible", "An applicable effect prevents voluntary movement.");

        // Plain ordinary movement uses its effective Speed. Special movement
        // credit/Charge and verified nonordinary ceilings remain with the
        // existing source/geometry authority; do not invent a Dash formula.
        if (mover.DashCount == 0 && mover.OffensiveFullTurn is null && move.MovementLimit != effectiveSpeed)
            return Fail("invalid-input", "Ordinary movement ceiling must match the effective Speed.");
        if (!authority.Authorizes(catalog, mover, events, effectRevision, r, effectiveSpeed))
            return Fail("unauthorized", "Actual movement, effective ceiling and departure not verified.");

        var departed = NativeEquipmentTimedUse.Plan(observation with { Kind = NativeEquipmentTimedUseKind.MovementDeparture,
            ApplicableSpeed = null, Departure = departure }, authority);
        if (departed.Status != "resolved" || departed.ConsumedOccurrenceIds is null ||
            departed.ExpiredOccurrenceIds is null || speed.ExpiredOccurrenceIds is null ||
            guard.ExpiredOccurrenceIds is null)
            return Fail(departed.Status, departed.Reason ?? "Movement departure unresolved.");
        if (!speed.ExpiredOccurrenceIds.ToHashSet(StringComparer.Ordinal).SetEquals(departed.ExpiredOccurrenceIds) ||
            !guard.ExpiredOccurrenceIds.ToHashSet(StringComparer.Ordinal).SetEquals(departed.ExpiredOccurrenceIds))
            return Fail("invalid-input", "Effect observations at one checkpoint must agree on expiry.");

        var committed = NativeMovementContinuation.Commit(mover, events, move, cp, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Movement checkpoint rejected.");
        var effects = departed with { Speed = effectiveSpeed,
            VoluntaryMovementPrevented = guard.VoluntaryMovementPrevented };
        var envelope = Envelope(catalog, mover, committed.Activity, events, committed.Events, r.Scope,
            effectRevision, mover.ActorId, move.SourceId, move.EventId, operation, cp.CommandId, effects);
        var revisions = MergeMovementReads(envelope.Revisions, traitReads);
        if (revisions is null)
            return Fail("stale-revision", "Personal movement dependency conflicts with the receiving read set.");
        envelope = envelope with { Revisions = revisions };
        var candidate = new NativeCombatTimedActivityPlan("ready-for-owner-commit", envelope,
            committed.Activity, committed.Events, effects);
        return authority.CanReceiveAtomically(catalog, mover, events, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Movement, position and effect changes require atomic receiving.");
    }

    internal static NativeCombatTimedActivityPlan PlanMovementReaction(NativeCatalogSnapshot catalog,
        NativeCombatActivityState mover, NativeCombatActivityState reactor, NativeCombatEventState events,
        long effectRevision, NativeCombatTimedReactionRequest request, INativeCombatTimedActivityAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(mover);
        ArgumentNullException.ThrowIfNull(reactor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!ValidScope(r.Scope, effectRevision) || !NativeCombatActivityResolution.Valid(mover) ||
            !NativeCombatActivityResolution.Valid(reactor) || mover.ActorId == reactor.ActorId ||
            mover.EncounterId != events.EncounterId || reactor.EncounterId != events.EncounterId ||
            r.Interruption is not { Response: { } response, Reaction: { } pay, Opening: { } cp } ||
            pay.Kind != NativeCombatActivityKind.Reaction || pay.Payment != NativeCombatPayment.Reaction ||
            pay.ActorId != reactor.ActorId || pay.EncounterId != events.EncounterId ||
            cp.EncounterId != events.EncounterId || cp.ActivityId != pay.EventId ||
            !Id(pay.EventId) || !Id(pay.SourceId) || !Id(cp.CommandId) ||
            new[] { pay.EventId, cp.CommandId, response.MovementEventId }.Distinct(StringComparer.Ordinal).Count() != 3)
            return Fail("invalid-input", "Exact ordinary movement Reaction and effect scope required.");
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.Scope.ExpectedEffectRevision != effectRevision || pay.ExpectedRevision != reactor.Revision ||
            r.Interruption.ExpectedMoverRevision != mover.Revision || cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current actor, movement, event or effect scope changed.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, pay.EventId, cp.CommandId))
            return Fail("duplicate-event", "New Reaction receipts must not alias active event history.");
        NativeCombatExecutionRevision? positionRead = null;
        if (r.Geometry is { } geometry)
        {
            if (geometry.Response != response)
                return Fail("invalid-input", "Geometry must describe the exact requested movement response.");
            if (authority is not INativeMovementResponseGeometryAuthority spatial)
                return Fail("evidence-required", "Verified movement geometry authority required.");
            var projected = NativeMovementResponseGeometryReceiving.Plan(mover, reactor, events, geometry, spatial);
            if (projected.Status != "eligible" || projected.Response is null || projected.PositionRead is null)
                return Fail(projected.Status, projected.Reason ?? "Actual movement geometry unresolved.");
            positionRead = projected.PositionRead;
            r = r with { Interruption = r.Interruption with { Response = projected.Response } };
        }
        if (!authority.Authorizes(catalog, mover, reactor, events, effectRevision, r))
            return Fail("unauthorized", "Actual movement Reaction and current effects not verified.");
        var effects = NativeEquipmentTimedUse.Plan(new(reactor.EncounterId, pay.EventId, reactor.ActorId,
            NativeEquipmentTimedUseKind.Reaction, r.Scope.Effects), authority, catalog);
        if (effects.Status != "resolved" || effects.ConsumedOccurrenceIds is null || effects.ExpiredOccurrenceIds is null)
            return Fail(effects.Status, effects.Reason ?? "Reaction restrictions unresolved.");
        if (effects.ReactionsPrevented)
            return Fail("ineligible", "An applicable effect prevents Reactions.");
        var committed = NativeMovementInterruptionResolution.Begin(mover, reactor, events, r.Interruption, authority);
        if (committed.Status != "resolved" || committed.Reactor is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Movement Reaction rejected.");
        var envelope = Envelope(catalog, reactor, committed.Reactor, events, committed.Events, r.Scope,
            effectRevision, mover.ActorId, pay.SourceId, pay.EventId, pay.EventId, cp.CommandId, effects, mover);
        if (positionRead is not null)
            envelope = envelope with { Revisions = Array.AsReadOnly(envelope.Revisions.Append(positionRead).ToArray()) };
        var candidate = new NativeCombatTimedActivityPlan("ready-for-owner-commit", envelope,
            committed.Reactor, committed.Events, effects, committed.OrdinaryAttack, Trip: committed.Trip);
        return authority.CanReceiveAtomically(catalog, mover, reactor, events, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Reaction payment, event and effect changes require atomic receiving.");
    }

    // The ordinary and explicitly granted payment paths share timing and
    // restriction observation. Later commitment is allowed only at an
    // independently authorized checkpoint of the exact Reaction event.
    internal static NativeCombatTimedActivityPlan PlanReaction(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedReactionCommitmentRequest request, INativeCombatTimedReactionCommitmentAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!ValidScope(r.Scope, effectRevision) || !NativeCombatActivityResolution.Valid(actor) ||
            r.Reaction is not { } pay || r.Checkpoint is not { } cp ||
            pay.Kind != NativeCombatActivityKind.Reaction ||
            pay.Payment is not (NativeCombatPayment.Reaction or NativeCombatPayment.GrantedReaction) ||
            actor.EncounterId != events.EncounterId || pay.EncounterId != events.EncounterId ||
            cp.EncounterId != events.EncounterId || pay.ActorId != actor.ActorId ||
            cp.ActivityId != pay.EventId || !Id(pay.EventId) || !Id(pay.SourceId) || !Id(cp.CommandId) ||
            pay.EventId == cp.CommandId ||
            cp.EvidenceId is { } evidence && (!Id(evidence) || evidence == pay.EventId || evidence == cp.CommandId))
            return Fail("invalid-input", "Exact Reaction, commitment checkpoint and effect scope required.");
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != cp.ExpectedRevision ||
            effectRevision != r.Scope.ExpectedEffectRevision)
            return Fail("stale-revision", "Reaction, event or effect scope changed.");
        var checkpointReceipts = cp.EvidenceId is { } freshEvidence
            ? new[] { cp.CommandId, freshEvidence } : new[] { cp.CommandId };
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, checkpointReceipts) ||
            cp.Operation == NativeCombatEventOperation.Open &&
                !NativeCombatEventResolution.FreshCheckpointReceipts(events, pay.EventId))
            return Fail("duplicate-event", "New Reaction receipts must not alias active event history.");
        if (!authority.AuthorizesReaction(catalog, actor, events, effectRevision, r))
            return Fail("unauthorized", "Actual trigger, applicable payment, restrictions or effects not verified.");
        var effects = NativeEquipmentTimedUse.Plan(new(actor.EncounterId, pay.EventId, actor.ActorId,
            NativeEquipmentTimedUseKind.Reaction, r.Scope.Effects), authority, catalog);
        if (effects.Status != "resolved" || effects.ConsumedOccurrenceIds is null || effects.ExpiredOccurrenceIds is null)
            return Fail(effects.Status, effects.Reason ?? "Reaction restrictions unresolved.");
        if (effects.ReactionsPrevented)
            return Fail("ineligible", "An applicable effect prevents Reactions.");
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, cp, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is not { } next || committed.Events is not { } nextEvents)
            return Fail(committed.Status, committed.Reason ?? "Reaction commitment rejected.");
        var receipts = cp.EvidenceId is { } checkpointEvidence
            ? new[] { pay.EventId, cp.CommandId, checkpointEvidence } : new[] { pay.EventId, cp.CommandId };
        var envelope = Envelope(catalog, actor, next, events, nextEvents, r.Scope,
            effectRevision, actor.ActorId, pay.SourceId, pay.EventId, pay.EventId, cp.CommandId, effects)
            with { NewReceiptIds = Array.AsReadOnly(receipts) };
        var candidate = new NativeCombatTimedActivityPlan("ready-for-owner-commit", envelope,
            next, nextEvents, effects, ConsumedGrantedReactionId: committed.ConsumedGrantedReactionId);
        return authority.CanReceiveReactionAtomically(catalog, actor, events, effectRevision, r, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Reaction payment, event, grant and effect changes require atomic receiving.");
    }

}
