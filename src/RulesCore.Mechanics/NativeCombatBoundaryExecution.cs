using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCombatBoundaryExecutionState(NativeCombatActivityState Activity,
    NativeReadyState Ready, NativeDelayState Delay, NativeCombatEventState Events,
    NativeMagicLifecycleSnapshot Magic, NativeGrappleBoundaryState? Grapples = null);

public sealed record NativeCombatBoundaryExecutionRequest(string RulesetId, string Fingerprint,
    NativeDelayInitiativeMode InitiativeMode, string ScheduleOwnerId, long ExpectedScheduleRevision,
    long ExpectedEventRevision, string EffectOwnerId, long ExpectedEffectRevision, long ExpectedMagicRevision,
    NativeTurnBoundaryCommand Boundary, NativeMagicLifecycleEvent? EndHeldPayload = null,
    NativeGrappleBoundaryRequest? Grapples = null,
    NativeCreatureRegenerationRequest? Regeneration = null,
    NativeCreatureBreathRechargeRequest? BreathRecharge = null);

public sealed record NativeCombatBoundaryExecutionPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeTurnBoundaryPlan? Boundary = null, NativeMagicLifecycleSnapshot? Magic = null, string? Reason = null,
    NativeGrapplePinExpiryPlan? Pins = null,
    NativeHealthState? RegeneratedHealth = null,
    IReadOnlyList<NativeCreatureRegenerationOutcome>? RegenerationOutcomes = null,
    IReadOnlyList<NativeCreatureBreathRechargeOutcome>? BreathRechargeOutcomes = null);

public interface INativeCombatBoundaryExecutionAuthority : INativeCombatTurnBoundaryAuthority,
    INativeMagicalLifecycleAuthority
{
    // Verify actual scheduler boundary, selected initiative mode, complete
    // current effect coverage and due recurrence/expiry facts, all owner
    // snapshots, exact held cast/payload and non-replay. Verify complete
    // live Grapple/Pin coverage (including absence if scope omitted), exact
    // game-world clock and ordinary Pin duration eligibility. At End verify
    // actual terminal parent histories, including older activity snapshots
    // without stored original capacity. No second scheduler.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState current,
        long scheduleRevision, long effectRevision, NativeCombatBoundaryExecutionRequest request);

    // The actual owners must receive all staged changes, receipts, due
    // recurrence processing and scheduler progression together. The
    // schedule and open-event stack are read dependencies here, not
    // invented replacement states. Return false for any unreceived part.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState current,
        long scheduleRevision, long effectRevision, NativeCombatBoundaryExecutionRequest request,
        NativeCombatBoundaryExecutionPlan candidate);
}

public static class NativeCombatBoundaryExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeCombatBoundaryExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCombatBoundaryExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatBoundaryExecutionState current, long scheduleRevision, long effectRevision,
        NativeCombatBoundaryExecutionRequest request, INativeCombatBoundaryExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Activity: { } actor, Ready: { } ready, Delay: { } delay, Events: { } events, Magic: { } magic } ||
            r.Boundary is not { Boundary: { } boundary } command ||
            !NativeMagicalPersistence.Valid(magic) || !Enum.IsDefined(r.InitiativeMode) ||
            !Id(r.ScheduleOwnerId) || !Id(r.EffectOwnerId) ||
            scheduleRevision is < 0 or long.MaxValue || effectRevision is < 0 or long.MaxValue ||
            events.Revision < 0 || events.Stack is null || events.EncounterId != command.EncounterId ||
            command.DelayOperation is not null && delay.Occurrence?.Declaration.Mode != r.InitiativeMode)
            return Fail("invalid-input", "Exact scheduler, owner snapshots and logical boundary required.");
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedScheduleRevision != scheduleRevision || r.ExpectedEventRevision != events.Revision ||
            r.ExpectedEffectRevision != effectRevision || r.ExpectedMagicRevision != magic.Revision)
            return Fail("stale-revision", "Scheduler, events, effects or magic changed.");
        if (events.Stack.Count != 0)
            return Fail("invalid-timing", "Close or settle the active event before a logical turn boundary.");
        if (boundary.Phase == NativeEffectBoundaryPhase.End && actor.Budget.OnTurn &&
            actor.AttackSequences is { } sequences &&
            sequences.Any(s => s is { InitialCapacity: not null, Resolved: false }))
            return Fail("incomplete-procedure", "Receive actual ordinary Attack Action dispositions before the turn resets its opportunities.");
        if (!authority.Authorizes(catalog, current, scheduleRevision, effectRevision, r))
            return Fail("unauthorized", "Exact scheduler boundary and complete owner coverage not verified.");

        var staged = NativeCombatTurnBoundaryResolution.Plan(actor, ready, delay, command, authority);
        if (staged.Status != "resolved" || staged.Activity is null || staged.Ready is null ||
            staged.Delay is null || staged.Effects is null || !Id(staged.EffectReceiptId))
            return Fail(staged.Status, staged.Reason ?? "Logical boundary rejected.");
        var receipts = new List<string> { command.EventId, staged.EffectReceiptId! };
        if (ready.Preparation is { } preparation && preparation.Deadline == boundary)
            receipts.Add(command.EventId + ":ready");
        if (actor.DefensePosture?.Deadline == boundary) receipts.Add(command.EventId + ":posture");
        if (actor.ChargeExposure?.Deadline == boundary) receipts.Add(command.EventId + ":charge");
        var nextMagic = magic;
        if ((staged.MagicHandoff is null) != (r.EndHeldPayload is null))
            return Fail("receiver-required", "Receive the exact expired held spell with the boundary.");
        if (staged.MagicHandoff is { } handoff && r.EndHeldPayload is { } end)
        {
            var occurrence = magic.Occurrences.SingleOrDefault(x => x.Id == handoff.PendingOccurrenceId);
            if (handoff.Kind != NativeReadyMagicHandoffKind.EndHeldPayload ||
                occurrence is not { Phase: NativeMagicEffectPhase.Pending } ||
                occurrence.CreationEventId != handoff.CastEventId || occurrence.CasterId != actor.ActorId ||
                !occurrence.Maintenance.Any(x => x.Id == handoff.ConcentrationRequirementId &&
                    x.Kind == NativeMagicMaintenanceKind.Concentration && x.ResponsibleActorId == actor.ActorId) ||
                end.Kind != NativeMagicLifecycleEventKind.Expire || end.TargetId != occurrence.Id ||
                end.ActorId != actor.ActorId || end.EvidenceId != command.EventId ||
                end.ExpectedRevision != magic.Revision || end.Tick != magic.Tick)
                return Fail("invalid-input", "Exact original pending cast, concentration and authorized expiry event required.");
            receipts.Add(end.EventId);
            var ended = NativeMagicalPersistence.Plan(magic, end, authority);
            if (ended.Status != "resolved" || ended.Snapshot is null)
                return Fail(ended.Status, ended.Reason ?? "Held magical payload expiry rejected.");
            nextMagic = ended.Snapshot;
        }
        NativeGrapplePinExpiryPlan? pins = null;
        if ((current.Grapples is null) != (r.Grapples is null))
            return Fail("receiver-required", "Receive exact current grapple scope and revisions together.");
        if (current.Grapples is { } grappleScope && r.Grapples is { } grappleRequest)
        {
            pins = NativeGrapplePinLifecycle.Plan(catalog, grappleScope, grappleRequest, command,
                authority, authority as INativeConditionOccurrenceAuthority);
            if (pins.Status != "resolved" || pins.Grapples is null)
                return Fail(pins.Status, pins.Reason ?? "Pin lifecycle receiving rejected.");
            if (pins.ConditionReceiptId is { } pinReceipt) receipts.Add(pinReceipt);
        }
        var regeneration = NativeCreatureRegenerationReceiving.Receive(catalog, current, r, authority);
        if (regeneration.Status != "resolved")
            return Fail(regeneration.Status, regeneration.Reason ?? "Regeneration receiving rejected.");
        receipts.AddRange(regeneration.ReceiptIds ?? []);
        var recharge = NativeCreatureBreathRechargeReceiving.Receive(catalog, current, r, authority);
        if (recharge.Status != "resolved")
            return Fail(recharge.Status, recharge.Reason ?? "Creature recharge rejected.");
        receipts.AddRange(recharge.ReceiptIds ?? []);
        if (receipts.Any(id => !Id(id)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            magic.Receipts.Any(x => receipts.Contains(x.EventId, StringComparer.Ordinal)) ||
            receipts.Contains(boundary.OccurrenceId, StringComparer.Ordinal))
            return Fail("duplicate-event", "Boundary and dependent receipts must be distinct and fresh.");
        var revisions = new NativeCombatExecutionRevision[] {
            new("activity", actor.ActorId, actor.Revision, staged.Activity.Revision),
            new("ready", actor.ActorId, ready.Revision, staged.Ready.Revision),
            new("delay", actor.ActorId, delay.Revision, staged.Delay.Revision),
            new("events", events.EncounterId, events.Revision, events.Revision),
            new("schedule", r.ScheduleOwnerId, scheduleRevision, scheduleRevision),
            new("timed-effects", r.EffectOwnerId, effectRevision,
                staged.Effects.Any(x => x.Timing.Status == "terminate") ? effectRevision + 1 : effectRevision),
            new("magic", magic.ScopeId, magic.Revision, nextMagic.Revision)
        };
        if (current.Grapples is { } oldScope && pins is { Grapples: { } nextHolds })
            revisions = revisions.Concat(new NativeCombatExecutionRevision[] {
                new("grapples", oldScope.Grapples.EncounterId, oldScope.Grapples.Revision, nextHolds.Revision),
                new("conditions", oldScope.Conditions.ScopeId, oldScope.Conditions.Revision,
                    pins.Conditions?.Snapshot?.Revision ?? oldScope.Conditions.Revision)
            }).ToArray();
        foreach (var read in regeneration.Revisions ?? [])
        {
            var prior = revisions.SingleOrDefault(x => x.Domain == read.Domain && x.OwnerId == read.OwnerId);
            if (prior is null) revisions = revisions.Append(read).ToArray();
            else if (prior.ExpectedRevision != read.ExpectedRevision || read.CandidateRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Regeneration dependency conflicts with the boundary read set.");
        }
        foreach (var read in recharge.Revisions ?? [])
        {
            var prior = revisions.SingleOrDefault(x => x.Domain == read.Domain && x.OwnerId == read.OwnerId);
            if (prior is null) revisions = revisions.Append(read).ToArray();
            else if (prior.ExpectedRevision != read.ExpectedRevision ||
                read.CandidateRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Recharge dependency conflicts with the boundary read set.");
        }
        // The logical turn is the existing activity reference; the actual
        // boundary operation and its due-effect receipt are new claims.
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            command.EncounterId, actor.ActorId, actor.ActorId, command.SourceId, boundary.OccurrenceId,
            command.EventId, staged.EffectReceiptId!, Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions));
        var candidate = new NativeCombatBoundaryExecutionPlan("ready-for-owner-commit", envelope, staged, nextMagic,
            Pins: pins, RegeneratedHealth: regeneration.Health, RegenerationOutcomes: regeneration.Outcomes,
            BreathRechargeOutcomes: recharge.Outcomes);
        return authority.CanReceiveAtomically(catalog, current, scheduleRevision, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Boundary, effects, held magic and scheduler receiving must be atomic.");
    }
}
