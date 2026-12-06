using RulesCore.Content;

namespace RulesCore.Mechanics;

// Historical typed evidence is loaded by the actual receipt owner, never
// supplied by a browser as permission to replay a timed check.
internal sealed record NativeManeuverHistoricalEvidence(NativeCombatTimedRollPlan? Contact = null,
    NativeCombatTimedContestPlan? Contest = null, NativeCombatTimedAbilityCheckPlan? Tumble = null,
    NativeManeuverPrecisionContactPlan? PrecisionContact = null,
    NativeMovementTripGrant? PaidTrip = null, NativeOverrunCommitment? PaidOverrun = null,
    NativeVerifiedCriticalAttackRequest? CriticalContact = null,
    NativeHistoricalContactAdjudication? ContactAdjudication = null,
    NativeContactReplacementCommitment? PaidReplacement = null,
    NativeHistoricalContactZero? ContactZero = null);

// Actual ordinary non-damage consequence receipt, not a preview or a
// specialized handoff. The owner must verify it was committed and that
// continuing the exact maneuver is still eligible. No automatic contest.
internal sealed record NativeHistoricalContactZero(NativePaidTripCriticalZeroRequest Request,
    NativeCombatTargetExecutionPlan Received);
internal interface INativeHistoricalContactZeroAuthority
{
    bool AuthorizesHistoricalContactZero(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeHistoricalContactZero zero);
}

// Actual owner-received GM consequence of the original failed contact.
// The receipt records the consequence, not a generated fumble table,
// extra roll or payment. The source owner verifies all applicable effects.
internal sealed record NativeHistoricalContactAdjudication(string CriticalEvidenceId,
    NativeCriticalChainResult Consequence, NativeCombatExecutionEnvelope Envelope,
    NativeCombatEventState Events, IReadOnlyList<string> ConsequenceReceiptIds);
internal interface INativeContactAdjudicationAuthority
{
    // Verify actual retained GM ruling, paid/authorized procedure, all
    // consequences and revisions, and that ordinary failed-contact
    // settlement remains applicable after reevaluation. No repeat costs.
    bool AuthorizesContactAdjudication(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events,
        NativeVerifiedCriticalAttackRequest critical, NativeHistoricalContactAdjudication adjudication);
}

// Historical successful paid contest and exact pending movement child.
// A retained candidate is not proof that the movement has completed.
internal sealed record NativeOverrunCommitment(NativeOverrunBypassReceipt Bypass,
    NativeCombatEventOpening Parent, NativePhysicalContestRequest Contest, string HistoricalRollReceiptId,
    string? GrantedActionId)
{
    internal bool Matches(NativeCombatActivityState actor, NativeCombatEventState events,
        NativePhysicalManeuverRequest maneuver, NativePassageManeuverEvidence? passage, string rollReceipt) =>
        Bypass is { PendingPassage: true } b && b.EncounterId == actor.EncounterId &&
        b.MoverId == actor.ActorId && b.ReactorId == maneuver.TargetId && b.TurnId == actor.TurnId &&
        b.PaidActivityRevision > 0 && b.PaidActivityRevision <= actor.Revision &&
        maneuver.Kind == NativePhysicalManeuverKind.Overrun && maneuver.Contest == Contest &&
        maneuver.SourceId == Parent.SourceId && maneuver.GrantedActionId is null &&
        maneuver.EventId == b.PassageEventId && rollReceipt == HistoricalRollReceiptId &&
        passage?.OverrunScope is { } scope && scope.MovementSequenceId == b.MovementSequenceId &&
        scope.EntryCheckpointId == b.EntryCheckpointId &&
        events.Stack is { Count: >= 2 } && events.Stack[^2].Opening == Parent &&
        events.Stack[^2].Phase == NativeCombatEventPhase.During &&
        events.Stack[^2].ProvisionalEvidenceId == rollReceipt &&
        events.Stack[^1].Opening is { Kind: NativeCombatEventKind.Activity } child &&
        child.ActivityId == b.PassageEventId && child.ParentId == b.OverrunEventId &&
        child.ActorId == actor.ActorId && child.SourceId == Parent.SourceId &&
        child.EvidenceId == b.PathEvidenceId && events.Stack[^1].Phase != NativeCombatEventPhase.After;
}
internal sealed record NativePhysicalManeuverExecutionRequest(NativeCombatTargetContext Target,
    NativePhysicalManeuverSettlementRequest Settlement, string HistoricalRollReceiptId,
    NativeManeuverPrecisionSource? Precision = null, NativeOverrunPassageScope? OverrunPreFollow = null);
internal sealed record NativePhysicalManeuverExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativePhysicalManeuverSettlementPlan? Settlement = null,
    string? Reason = null, NativeOverrunCommitment? OverrunCommitment = null);

internal interface INativePhysicalManeuverExecutionAuthority : INativePhysicalManeuverSettlementAuthority,
    INativeCombatTargetMappingAuthority
{
    // Load the actual committed contact/check receipts, including historical
    // selected dice and applicable consumed effects. Verify their provenance,
    // complete current eligibility, unconsumed attempt entitlement, and
    // absence of omitted movement, condition or other dependent consequences.
    NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState target,
        NativeCombatEventState events, NativePhysicalManeuverExecutionRequest request);

    // Verify all actual persistent revisions, historical receipts, resource
    // claims and legal position changes. Receive all staged consequences and
    // consume the attempt entitlement atomically, without claiming roll
    // receipts again. No production persistence in this predicate.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision,
        NativePhysicalManeuverExecutionRequest request, NativePhysicalManeuverExecutionPlan candidate);
}

internal static class NativePhysicalManeuverExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativePhysicalManeuverExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativePhysicalManeuverExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision,
        NativePhysicalManeuverExecutionRequest request, INativePhysicalManeuverExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.Settlement is not { Maneuver: { } m, Resolution: { } cp } settlement ||
            r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            m.ActorId != actor.ActorId || m.TargetId != target.ActorId ||
            binding.TargetId != m.TargetId || m.ActorSizeId != actorBinding.SizeId ||
            m.TargetSizeId != targetBinding.SizeId || !Id(r.HistoricalRollReceiptId) ||
            activities.Count > 10000 || activities.Any(a => a is null) ||
            activities.Select(a => a.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Count(a => a == actor) != 1 || activities.Count(a => a == target) != 1)
            return Fail("invalid-input", "Exact mapped creature, complete current activities and historical maneuver roll required.");
        if (cp.ExpectedRevision != events.Revision || m.ExpectedActivityRevision != actor.Revision ||
            settlement.ExpectedConditionRevision != conditions.Revision ||
            settlement.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current maneuver receiving state changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events,
            mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact current combatant mapping required.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != m.EventId || opening.ActorId != actor.ActorId ||
            opening.SourceId != m.SourceId || opening.Kind is not (NativeCombatEventKind.Activity or NativeCombatEventKind.Reaction) ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Actual current provisional maneuver roll required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted maneuver first.");
        var history = authority.Load(catalog, actor, target, events, r);
        if (history is null)
            return Fail("unauthorized", "Actual committed maneuver evidence unavailable.");
        var paidReplacement = history.PaidReplacement;
        if (paidReplacement is not null && (!paidReplacement.MatchesTrip(m) ||
            !paidReplacement.Matches(catalog, actor, target, events, m.EventId, m.SourceId) ||
            history.PaidTrip is not null || history.PaidOverrun is not null ||
            authority is not INativeContactReplacementAuthority replacementAuthority ||
            !replacementAuthority.AuthorizesHistoricalContactReplacement(catalog, actor, target, events, paidReplacement)))
            return Fail("invalid-input", "Exact verified historical Trip replacement required.");
        var paidOverrun = history.PaidOverrun;
        bool preFollow = r.OverrunPreFollow is not null;
        if (paidOverrun is not null && (preFollow || r.Precision is not null ||
            !paidOverrun.Matches(actor, events, m, settlement.Passage, r.HistoricalRollReceiptId)))
            return Fail("invalid-input", "Exact owner-loaded paid Overrun and pending passage required.");
        if (paidOverrun is null && (frame.Phase != NativeCombatEventPhase.During ||
            frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId))
            return Fail("invalid-timing", "Actual current provisional maneuver roll required.");
        var rollFrame = paidOverrun is null ? frame : events.Stack[^2];
        bool reaction = opening.Kind == NativeCombatEventKind.Reaction;
        if (reaction ? m.Kind != NativePhysicalManeuverKind.Trip || r.Precision is not null ||
            history.PaidTrip is not { } paid || !paid.Matches(actor, events, m.EventId, m.TargetId, m.SourceId)
            : history.PaidTrip is not null)
            return Fail("invalid-input", "Exact owner-loaded paid Trip Reaction evidence required.");
        var verified = NativeHistoricalManeuverRolls.Read(catalog, actor, target, events, rollFrame,
            rollFrame.Opening.ActivityId, m.SourceId, m.ActorSizeId, m.TargetSizeId, r.HistoricalRollReceiptId,
            m.Contact, m.Contest, m.Tumble, m.Kind == NativePhysicalManeuverKind.Trip, history, authority);
        if (verified.Status != "resolved" || verified.Receipts is not { } historical)
            return Fail(verified.Status, verified.Reason ?? "Historical roll evidence rejected.");
        if (r.Precision is { } precision)
        {
            if (m.Kind != NativePhysicalManeuverKind.Trip || m.Contact is null ||
                authority is not INativeManeuverPrecisionAuthority precisionAuthority ||
                history.PrecisionContact is not { Status: "ready-for-owner-commit", Envelope: { } receipt,
                    Contact: { } contact, Grant: { } grant } precise ||
                contact != history.Contact || precise.AttackSequenceId != m.AttackSequenceId ||
                precision.Precision?.Grants is not { Count: 1 } || precision.Precision.Grants[0] != grant ||
                receipt.RulesetId != catalog.RulesetId || receipt.Fingerprint != catalog.Fingerprint ||
                receipt.EncounterId != events.EncounterId || receipt.ActorId != actor.ActorId ||
                receipt.TargetId != target.ActorId || receipt.SourceId != m.SourceId ||
                receipt.ActivityId != m.EventId || receipt.OperationId != m.Contact.EventId ||
                receipt.CheckpointId != contact.Envelope?.CheckpointId ||
                receipt.NewReceiptIds is not { Count: 2 } ||
                !receipt.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { receipt.OperationId, receipt.CheckpointId }))
                return Fail("invalid-input", "Exact historical scoped Trip contact and original opportunity required.");
            var live = new NativeEquipmentQualifications(catalog).VerifyManeuverPrecision(actor, events, grapples,
                m.EventId, m.TargetId, precision, precisionAuthority, true);
            if (live.Status != "resolved") return Fail(live.Status, live.Reason ?? "Current scoped maneuver reach rejected.");
            historical.Add(grant.Use.EventId);
            historical.Add(grant.Use.OperationId.ToString("D"));
            historical.Add(grant.Use.HoldingId);
        }
        else if (history.PrecisionContact is not null)
            return Fail("invalid-input", "Historical scoped contact requires its exact precision source.");
        NativeOverrunCommitment? commitment = null;
        NativePhysicalManeuverSettlementPlan result;
        if (preFollow)
        {
            var scope = r.OverrunPreFollow!;
            if (reaction || m.Kind != NativePhysicalManeuverKind.Overrun || m.Contest is null ||
                m.Approach is not null || m.Follow is not null || r.Precision is not null ||
                settlement.ConditionEventId is not null || settlement.Displacement is not null ||
                settlement.Coupled is not null || settlement.Passage is not null ||
                !Id(scope.MovementSequenceId) || !Id(scope.EntryCheckpointId) ||
                cp.Operation != NativeCombatEventOperation.Open || cp.Opening is not { } child ||
                child.Kind != NativeCombatEventKind.Activity || child.ParentId != m.EventId ||
                child.ActorId != actor.ActorId || child.SourceId != m.SourceId ||
                child.Timing != NativeCombatEventPhase.During || !Id(child.ActivityId) || !Id(child.EvidenceId) ||
                !NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != actor.EncounterId ||
                conditions.ScopeId != actor.EncounterId || conditions.RulesetId != catalog.RulesetId ||
                conditions.Fingerprint != catalog.Fingerprint ||
                conditions.Revision < 0 || conditions.Roots is null ||
                activities.Any(a => !NativeCombatActivityResolution.Valid(a) ||
                    a.EncounterId != actor.EncounterId || a.Budget.PolicyId != actor.Budget.PolicyId))
                return Fail("invalid-input", "Exact Overrun contest, current owners and movement child required.");
            if (!authority.Authorizes(catalog, actor, grapples, conditions, events, activities, settlement))
                return Fail("unauthorized", "Actual Overrun commitment and passage scope not verified.");
            var prePaid = NativePhysicalManeuverResolution.PlanOverrunPreFollow(actor, m, authority);
            if (prePaid.Status != "resolved" || prePaid.ActivityState is null)
                return Fail(prePaid.Status, prePaid.Reason ?? "Overrun commitment rejected.");
            if (prePaid.Succeeded != true)
                return Fail("ineligible", "Settle unsuccessful Overrun through its ordinary failed-attempt receiver.");
            var opened = NativeCombatEventResolution.Plan(events, cp, authority);
            if (opened.Status != "resolved" || opened.State is null)
                return Fail(opened.Status, opened.Reason ?? "Overrun passage opening rejected.");
            var bypass = new NativeOverrunBypassReceipt(cp.CommandId, events.EncounterId, actor.ActorId,
                target.ActorId, actor.TurnId, scope.MovementSequenceId, scope.EntryCheckpointId,
                m.EventId, child.ActivityId, child.EvidenceId, prePaid.ActivityState.Revision, PendingPassage: true);
            commitment = new(bypass, opening, m.Contest, r.HistoricalRollReceiptId, m.GrantedActionId);
            result = new("resolved", prePaid, opened.State, grapples, OverrunBypass: bypass);
        }
        else result = reaction
            ? NativePhysicalManeuverSettlement.PlanPaidTrip(catalog, actor, grapples, conditions,
                events, activities, settlement, authority, history.PaidTrip!)
            : paidOverrun is not null
                ? NativePhysicalManeuverSettlement.PlanPaidOverrun(catalog, actor, grapples, conditions,
                    events, activities, settlement, authority, paidOverrun)
                : paidReplacement is not null
                    ? NativePhysicalManeuverSettlement.PlanPaidReplacementTrip(catalog, actor, grapples, conditions,
                        events, activities, settlement, authority, paidReplacement)
                    : NativePhysicalManeuverSettlement.Plan(catalog, actor, grapples, conditions,
                        events, activities, settlement, authority);
        if (result.Status != "resolved" || result.Maneuver is not { ActivityState: { } next } ||
            result.Events is not { } nextEvents || result.Grapples is not { } nextGrapples)
            return Fail(result.Status, result.Reason ?? "Maneuver settlement rejected.");
        // Claim only newly staged attempt/follow/condition/break and terminal
        // receipts. Historical contact and contest IDs are read dependencies.
        var references = new HashSet<string>(historical, StringComparer.Ordinal) { opening.EvidenceId };
        foreach (var id in new[] { opening.TriggerEvidenceId, frame.ReevaluationEvidenceId,
            m.AttackSequenceId, m.GrantedActionId })
            if (id is not null) references.Add(id);
        var receipts = new List<string> { cp.CommandId };
        if (preFollow)
        {
            var pending = commitment!.Bypass;
            references.Add(pending.MovementSequenceId);
            references.Add(pending.EntryCheckpointId);
            references.Add(pending.PathEvidenceId);
            receipts.Add(pending.PassageEventId);
        }
        else receipts.Add(cp.EvidenceId!);
        if (paidReplacement is not null) references.UnionWith(paidReplacement.Envelope.NewReceiptIds);
        if (m.Kind != NativePhysicalManeuverKind.Tumble && !reaction && paidOverrun is null && paidReplacement is null) receipts.Add(m.EventId);
        else references.Add(m.EventId);
        if (paidOverrun is not null)
        {
            references.Add(paidOverrun.Bypass.ReceiptId);
            references.Add(paidOverrun.Bypass.OverrunEventId);
            references.Add(paidOverrun.Bypass.MovementSequenceId);
            references.Add(paidOverrun.Bypass.EntryCheckpointId);
            references.Add(paidOverrun.Bypass.PathEvidenceId);
        }
        if (history.PaidTrip is { } paidTrip)
        {
            references.Add(paidTrip.MovementEventId);
            references.Add(paidTrip.Passage.EntryCheckpointId);
            references.Add(paidTrip.Passage.MovementSequenceId);
        }
        if (m.Follow is { } follow) receipts.Add(follow.EventId);
        foreach (var id in new[] { settlement.ConditionEventId, settlement.Displacement?.ConditionEventId,
            settlement.Coupled?.ConditionEventId, settlement.Passage?.ConditionEventId })
            if (id is not null) receipts.Add(id);
        receipts.AddRange(result.BreakReceiptIds ?? []);
        if (receipts.Any(id => !Id(id) || references.Contains(id)) ||
            receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count)
            return Fail("duplicate-event", "New maneuver receiving receipts must be distinct from all historical evidence.");
        var revisions = activities.Select(a => new NativeCombatExecutionRevision("activity", a.ActorId, a.Revision,
            a.ActorId == actor.ActorId ? next.Revision : a.Revision)).ToList();
        revisions.AddRange(new NativeCombatExecutionRevision[] {
            new("events", events.EncounterId, events.Revision, nextEvents.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, nextGrapples.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision,
                result.Conditions?.Snapshot?.Revision ?? conditions.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        });
        if (r.Precision is { } held)
            revisions.Add(new("equipment-holding", held.Item.HoldingId, held.Item.Revision, held.Item.Revision));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, target.ActorId, m.SourceId, m.EventId,
            m.EventId, cp.CommandId, Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativePhysicalManeuverExecutionPlan("ready-for-owner-commit", envelope, result,
            OverrunCommitment: commitment);
        return authority.CanReceiveAtomically(catalog, actor, target, grapples, conditions, events,
            activities, mappingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Maneuver payment, position, condition and relationship changes require atomic receiving.");
    }
}

internal sealed record NativeHistoricalManeuverRollResult(string Status, string? Reason = null,
    HashSet<string>? Receipts = null);

// Shared receipt verification only. The procedure owner still decides the
// eligible contact/check combination, and independently verifies provenance,
// exact historical evidence and non-replay; this never runs a timed roll.
internal static class NativeHistoricalManeuverRolls
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    internal static NativeHistoricalManeuverRollResult Read(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        NativeCombatEventFrame frame, string activityId, string sourceId,
        string actorSizeId, string targetSizeId, string? rollReceiptId,
        NativeGrappleContact? contact, NativePhysicalContestRequest? contest,
        NativeManeuverTumbleCheck? tumble, bool contactEligible, NativeManeuverHistoricalEvidence history,
        object? authority = null)
    {
        var opening = frame.Opening;
        var historical = new HashSet<string>(StringComparer.Ordinal);
        bool ReadReceipt(NativeCombatExecutionEnvelope? e, NativeCombatEventState? prior,
            string receipt, string? additional = null)
        {
            if (e is null || prior is null || e.RulesetId != catalog.RulesetId || e.Fingerprint != catalog.Fingerprint ||
                e.EncounterId != events.EncounterId || e.ActorId != actor.ActorId || e.TargetId != target.ActorId ||
                e.SourceId != sourceId || e.ActivityId != activityId || e.OperationId != receipt ||
                prior.EncounterId != events.EncounterId || prior.Revision > events.Revision ||
                prior.Stack?.LastOrDefault() is not { } old || old.Opening != opening ||
                old.Phase != NativeCombatEventPhase.During || old.ProvisionalEvidenceId != receipt ||
                e.NewReceiptIds is null || e.NewReceiptIds.Count != (additional is null ? 2 : 3) ||
                !e.NewReceiptIds.Contains(receipt, StringComparer.Ordinal) ||
                !e.NewReceiptIds.Contains(e.CheckpointId, StringComparer.Ordinal) ||
                additional is not null && !e.NewReceiptIds.Contains(additional, StringComparer.Ordinal))
                return false;
            return e.NewReceiptIds.All(id => Id(id) && id != activityId && historical.Add(id));
        }
        string? last = null;
        long? zeroRevision = null;
        if (contact is not null)
        {
            if (!contactEligible ||
                history.Contact is not { Status: "ready-for-owner-commit", CommittedAttack: { } attack,
                    Attack: { Status: "resolved" or "critical-resolution-required", Attack: { Hit: bool hit } } } actual ||
                attack.EventId != activityId || attack.AttackerId != actor.ActorId ||
                attack.DefenderId != target.ActorId || attack.SourceId != sourceId ||
                attack.AttackerSizeId != actorSizeId || attack.DefenderSizeId != targetSizeId ||
                attack.AttackKind != "melee" ||
                attack.DefenseProfile is not (NativeDefenseProfile.Touch or NativeDefenseProfile.TouchFlatFooted) ||
                actual.PaidReplacement != history.PaidReplacement ||
                hit != contact.Hit || !ReadReceipt(actual.Envelope, actual.Events, contact.EventId))
                return new("invalid-input", "Exact historical melee Touch contact required.");
            last = contact.EventId;
            if (actual.Attack.Status == "critical-resolution-required")
            {
                if (history.CriticalContact is not { } critical || critical.Attack != attack)
                    return new("critical-resolution-required", "Exact historical critical contact evidence required.");
                if (!Id(critical.CriticalEvidenceId) || critical.CriticalEvidenceId == activityId ||
                    !historical.Add(critical.CriticalEvidenceId))
                    return new("invalid-input", "Critical contact must have a distinct historical receipt.");
                if (authority is not INativeCriticalAttackEvidenceAuthority criticalAuthority)
                    return new("receiver-required", "Verified critical contact authority required.");
                var settled = NativeVerifiedCriticalAttack.Resolve(catalog, critical, criticalAuthority);
                if (settled.Status != "resolved" || settled.Consequence is not { } consequence)
                    return new(settled.Status, settled.Reason ?? "Critical contact unresolved.");
                // Successful nondamaging contact has no originating dice.
                // A failed contact with an actual GM consequence may settle
                // as the original miss only after the owner verifies it.
                // Triple zero remains a distinct health receiver.
                if (consequence.Tier == 3 &&
                    consequence.Outcome is NativeCriticalOutcome.ReduceActorToZero or NativeCriticalOutcome.ReduceTargetToZero)
                {
                    if (history.ContactZero is not { } zero)
                        return new("receiver-required", "Actual committed direct-zero contact consequence required.");
                    if (history.ContactAdjudication is not null ||
                        zero.Request is not { Ordinary: { Recovery: { Health.Operation: NativeHealthOperation.ReduceToZero,
                            DirectZero: { } evidence } recovery, Checkpoint: { } cp } } original ||
                        original.Critical != critical || original.Contact != actual ||
                        original.PaidTrip != history.PaidTrip || original.Replacement != history.PaidReplacement ||
                        (original.PaidTrip is null) == (original.Replacement is null) || original.Specialized is not null ||
                        evidence.Attack != attack || evidence.CriticalChain != critical.Chain ||
                        evidence.EvidenceId != critical.CriticalEvidenceId || evidence.SourceActivityId != activityId ||
                        recovery.TargetId != consequence.ZeroHpOwnerId || recovery.SourceId != sourceId ||
                        zero.Received is not { Status: "ready-for-owner-commit",
                            Ordinary: { Status: "ready-for-owner-commit", Envelope: { } received,
                                Events: { } after, Health: { }, Mitigation: null, DamageTriggers: null } } ||
                        cp.Operation != NativeCombatEventOperation.Provisional || cp.ActivityId != activityId ||
                        cp.EncounterId != events.EncounterId || !Id(cp.EvidenceId) ||
                        cp.ExpectedRevision < actual.Events!.Revision || cp.ExpectedRevision == long.MaxValue ||
                        after.Revision != cp.ExpectedRevision + 1 || after.Revision > events.Revision ||
                        after.EncounterId != events.EncounterId ||
                        after.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } zeroFrame ||
                        zeroFrame.Opening != opening || zeroFrame.ProvisionalEvidenceId != cp.EvidenceId ||
                        received.RulesetId != catalog.RulesetId || received.Fingerprint != catalog.Fingerprint ||
                        received.EncounterId != events.EncounterId || received.ActorId != actor.ActorId ||
                        received.TargetId != recovery.TargetId || received.SourceId != sourceId ||
                        received.ActivityId != activityId || received.OperationId != recovery.Health.EventId ||
                        received.CheckpointId != cp.CommandId || received.NewReceiptIds is not { Count: >= 2 and <= 4096 } zeroReceipts ||
                        !zeroReceipts.Contains(received.OperationId, StringComparer.Ordinal) ||
                        !zeroReceipts.Contains(received.CheckpointId, StringComparer.Ordinal) ||
                        !zeroReceipts.All(id => Id(id) && id != activityId && historical.Add(id)) ||
                        !zeroReceipts.Contains(cp.EvidenceId, StringComparer.Ordinal) && !historical.Add(cp.EvidenceId))
                        return new("invalid-input", "Exact committed non-damage consequence and distinct receipt history required.");
                    if (authority is not INativeHistoricalContactZeroAuthority zeroAuthority ||
                        !zeroAuthority.AuthorizesHistoricalContactZero(catalog, actor, target, events, zero))
                        return new("unauthorized", "Actual committed zero consequence or continued maneuver eligibility not verified.");
                    last = cp.EvidenceId;
                    zeroRevision = after.Revision;
                }
                else if (!hit && consequence.Direction == NativeCriticalDirection.Failure &&
                    consequence.Tier is 1 or 2 &&
                    consequence.Outcome is NativeCriticalOutcome.OrdinaryCritical or NativeCriticalOutcome.GmAdjudication)
                {
                    if (history.ContactZero is not null)
                        return new("invalid-input", "Unrelated direct-zero receipt on non-triple critical.");
                    if (history.ContactAdjudication is not { } gm)
                        return new("receiver-required", "Actual GM contact consequence required.");
                    if (gm.CriticalEvidenceId != critical.CriticalEvidenceId || gm.Consequence != consequence ||
                        gm.Envelope is not { } received || gm.Events is not { } gmEvents ||
                        gmEvents.Revision <= actual.Events!.Revision || received.OperationId == received.CheckpointId ||
                        gm.ConsequenceReceiptIds is not { Count: <= 4096 } effects ||
                        effects.Any(id => !Id(id)) || effects.Distinct(StringComparer.Ordinal).Count() != effects.Count ||
                        !ReadReceipt(received, gmEvents, received.OperationId) ||
                        effects.Any(id => id == activityId || !historical.Add(id)) ||
                        contest is not null || tumble is not null)
                        return new("invalid-input", "Exact distinct GM adjudication and consequence receipts required.");
                    if (authority is not INativeContactAdjudicationAuthority gmAuthority ||
                        !gmAuthority.AuthorizesContactAdjudication(catalog, actor, target, events, critical, gm))
                        return new("unauthorized", "Actual GM consequence or continued failed-contact settlement not verified.");
                    last = received.OperationId;
                }
                else
                {
                    if (history.ContactAdjudication is not null || history.ContactZero is not null)
                        return new("invalid-input", "Exceptional receipt belongs only to its applicable critical consequence.");
                    if (!hit || consequence.Direction != NativeCriticalDirection.Success ||
                        consequence.Outcome is not (NativeCriticalOutcome.OrdinaryCritical or NativeCriticalOutcome.BaseDiceDamage))
                        return new("receiver-required", "Actual exceptional critical contact consequences require their procedure owner.");
                }
            }
            else if (history.CriticalContact is not null || history.ContactAdjudication is not null || history.ContactZero is not null)
                return new("invalid-input", "Unrelated critical evidence on ordinary contact.");
        }
        else if (history.Contact is not null || history.CriticalContact is not null || history.ContactAdjudication is not null || history.PaidReplacement is not null || history.ContactZero is not null)
            return new("invalid-input", "Unrelated contact receipt.");
        if (contest is not null)
        {
            if (history.Contest is not { Status: "ready-for-owner-commit", CommittedContest: { } actual,
                    Contest: { Status: "resolved" or "adjudication-required" } } recorded ||
                actual != contest || actual.Initiator?.ActorId != actor.ActorId || actual.Opponent?.ActorId != target.ActorId ||
                actual.Initiator.SizeId != actorSizeId || actual.Opponent.SizeId != targetSizeId || recorded.Envelope is not { } ce ||
                !ReadReceipt(ce, recorded.Events, ce.OperationId, contest.EventId) ||
                history.Contact is { Events: { } contactEvents } && recorded.Events!.Revision <= contactEvents.Revision ||
                zeroRevision is long receivedZeroRevision && recorded.Events!.Revision <= receivedZeroRevision)
                return new("invalid-input", "Exact historical opposed checks required.");
            last = ce.OperationId;
        }
        else if (history.Contest is not null)
            return new("invalid-input", "Unrelated opposed check receipt.");
        if (tumble is not null)
        {
            if (history.Tumble is not { Status: "ready-for-owner-commit", Tumble: { } actual,
                    PassageCheck: { Status: "resolved" } } recorded || actual != tumble ||
                !ReadReceipt(recorded.Envelope, recorded.Events, tumble.EventId))
                return new("invalid-input", "Exact historical Tumble check required.");
            last = tumble.EventId;
        }
        else if (history.Tumble is not null)
            return new("invalid-input", "Unrelated Tumble receipt.");
        if (last != rollReceiptId)
            return new("invalid-input", "Latest provisional roll does not match this maneuver.");
        return new("resolved", Receipts: historical);
    }
}
