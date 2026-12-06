using RulesCore.Content;

namespace RulesCore.Mechanics;

// One ordinary Grapple-family procedure. Existing weapon hold bindings,
// resource rules and condition provenance are retained; no alternate store.
internal sealed record NativeGrappleExecutionRequest(NativeCombatTargetContext Target,
    NativeGrappleCommand Command, NativeCombatEventCommand Checkpoint, long ExpectedConditionRevision,
    string? HistoricalRollReceiptId = null, string? ConditionEventId = null,
    NativeGrapplePositionEvidence? Position = null);

// Actual position owner and one jointly verified checkpoint. Throw moves
// only the held creature; held movement observes both endpoints together.
internal sealed record NativeGrapplePositionEvidence(string PositionOwnerId, long ExpectedPositionRevision,
    string TargetPathEvidenceId, decimal ActualDistance, string? ActorPathEvidenceId,
    IReadOnlyList<NativeDisplacementHoldReach> HoldReach, string? ReachConditionEventId = null);
internal sealed record NativeGrapplePositionReceiving(NativeGrapplePositionChange Movement,
    string TargetPathEvidenceId, string? ActorPathEvidenceId,
    NativeCombatMovementCause TargetCause = NativeCombatMovementCause.ForcedDisplacement,
    NativeCombatMovementCause? ActorCause = null);
internal sealed record NativeGrappleExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeGrapplePlan? Grapple = null,
    NativeConditionOccurrencePlan? Conditions = null, NativeCombatEventState? Events = null,
    string? Reason = null, NativeGrapplePositionReceiving? Position = null,
    IReadOnlyList<string>? BreakReceiptIds = null,
    NativeConditionOccurrencePlan? PrimaryConditions = null);

internal interface INativeGrappleExecutionAuthority : INativeGrappleAuthority,
    INativeConditionOccurrenceAuthority, INativeCombatEventAuthority, INativeCombatTargetMappingAuthority
{
    // Verify complete actual state, source/limb/weapon eligibility and exact
    // unconsumed attempt entitlement. Load the actual committed roll records
    // (including a verified empty record for roll-free release).
    NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision, NativeGrappleExecutionRequest request);

    // Receive exact hold, resource, condition and terminal event changes
    // together, with all applicable source-specific consequences and new
    // receipt claims. Recheck the complete original persistent read set.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision,
        NativeGrappleExecutionRequest request, NativeGrappleExecutionPlan candidate);
}

internal interface INativeGrapplePositionExecutionAuthority : INativeGrappleExecutionAuthority
{
    // Verify the actual current position root revision and exact legal
    // completed paths, movement causes, terrain/Speed and restrictions,
    // all affected holds (including the originating hold), interruptions,
    // departure effects and any other required movement consequences.
    // Final owner gate must receive all of them or refuse; no inferred
    // geometry, hazard or permission to ignore an equipment effect.
    bool AuthorizesPosition(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        NativeGrappleExecutionRequest request, NativeGrapplePlan procedure);
}

internal static class NativeGrappleExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeGrappleExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeGrappleExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities, long mappingRevision,
        NativeGrappleExecutionRequest request, INativeGrappleExecutionAuthority authority)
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
        if (r.Command is not { } command ||
            r.Target is not { Actor: { } ab, TargetCombatant: { } tb, Target: { Kind: NativeCombatTargetKind.Creature } binding } ||
            command.ActorId != actor.ActorId || command.TargetId != target.ActorId || binding.TargetId != command.TargetId ||
            !Id(command.EventId) || !Id(command.SourceId) || !Id(command.HoldId) ||
            !NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != events.EncounterId ||
            conditions.ScopeId != events.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null ||
                !Id(x.TargetId) || !Id(x.ConditionId) || !Id(x.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            activities.Count > 10000 || activities.Any(a => a is null || !NativeCombatActivityResolution.Valid(a) ||
                a.EncounterId != events.EncounterId || a.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(a => a.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Count(a => a == actor) != 1 || activities.Count(a => a == target) != 1 ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.ActivityId != command.EventId || cp.EncounterId != events.EncounterId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            r.ConditionEventId is not null && !Id(r.ConditionEventId))
            return Fail("invalid-input", "Exact current Grapple-family procedure, participants, roots and terminal event required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (command.ExpectedRevision != grapples.Revision || command.ExpectedActivityRevision != actor.Revision ||
            r.ExpectedConditionRevision != conditions.Revision || cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current grapple, activity, condition or event changed.");
        if (command.Operation == NativeGrappleOperation.Break)
            return Fail("receiver-required", "Automatic break requires its exact originating consequence receiver.");
        bool moveHeld = command.Operation == NativeGrappleOperation.MoveHeld;
        if (moveHeld && (command.Movement is not { } movement ||
                movement.HolderSizeId != ab.SizeId || movement.HeldSizeId != tb.SizeId))
            return Fail("invalid-input", "Held movement must use the actual mapped participant sizes.");
        if (moveHeld && r.Position is null)
            return Fail("receiver-required", "Held movement requires exact coupled path receiving.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact current combatant mapping required.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != command.EventId || opening.ActorId != command.ActorId ||
            opening.SourceId != command.SourceId || opening.Kind != NativeCombatEventKind.Activity ||
            (command.Operation == NativeGrappleOperation.Release || moveHeld ?
                frame.Phase != NativeCombatEventPhase.Before || r.HistoricalRollReceiptId is not null :
                frame.Phase != NativeCombatEventPhase.During || !Id(r.HistoricalRollReceiptId) ||
                frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId))
            return Fail("invalid-timing", "Exact current unresolved grapple attempt or roll-free release required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted grapple procedure first.");
        // Independent roots must agree with all live directional holds.
        // Do not collapse unrelated conditions or reciprocal holds.
        var roots = conditions.Roots.ToHashSet();
        bool MatchRoots(NativeGrappleState state, HashSet<NativeConditionOccurrence> live)
        {
            foreach (var h in state.Holds)
            {
                var root = new NativeConditionOccurrence(h.HeldId, "condition.grappled", h.Id);
                if (!live.Contains(root) || live.Contains(root with { ConditionId = "condition.pinned" }) != h.Pinned ||
                    live.Any(x => x.SourceOccurrenceId == h.Id &&
                        x.ConditionId is "condition.grappled" or "condition.pinned" && x.TargetId != h.HeldId))
                    return false;
            }
            return true;
        }
        if (!MatchRoots(grapples, roots))
            return Fail("invalid-input", "Current directional hold and condition roots disagree.");
        var history = authority.Load(catalog, actor, target, grapples, conditions, events, activities, mappingRevision, r);
        if (history is null)
            return Fail("unauthorized", "Actual attempt entitlement and historical roll evidence unavailable.");
        var paidReplacement = history.PaidReplacement;
        if (paidReplacement is not null && (!paidReplacement.MatchesGrapple(command) ||
            !paidReplacement.Matches(catalog, actor, target, events, command.EventId, command.SourceId) ||
            authority is not INativeContactReplacementAuthority replacementAuthority ||
            !replacementAuthority.AuthorizesHistoricalContactReplacement(catalog, actor, target, events, paidReplacement)))
            return Fail("invalid-input", "Exact verified historical Grapple replacement required.");
        var verified = NativeHistoricalManeuverRolls.Read(catalog, actor, target, events, frame,
            command.EventId, command.SourceId, ab.SizeId, tb.SizeId, r.HistoricalRollReceiptId,
            command.Contact, command.Contest, null, command.Operation == NativeGrappleOperation.Initiate, history, authority);
        if (verified.Status != "resolved" || verified.Receipts is not { } historical)
            return Fail(verified.Status, verified.Reason ?? "Historical grapple evidence rejected.");
        var planned = NativeGrappleResolution.PlanWithPositionReceiving(grapples, actor, command, authority,
            moveHeld && r.Position is not null && authority is INativeGrapplePositionExecutionAuthority,
            paidContactReplacement: paidReplacement is not null);
        if (planned.Status != "resolved" || planned.State is not { } next || planned.ActivityState is not { } nextActor ||
            planned.Conditions is not { } changes || planned.Succeeded is null)
            return Fail(planned.Status, planned.Reason ?? "Grapple procedure rejected.");
        if (planned.Position is not null && (r.Position is null || authority is not INativeGrapplePositionExecutionAuthority))
            return Fail("receiver-required", "Successful Throw or held movement requires exact path and reach settlement.");
        if (planned.Position is null && r.Position is not null)
            return Fail("invalid-input", "A non-moving or failed procedure cannot authorize position receiving.");
        if ((changes.Count != 0) != (r.ConditionEventId is not null))
            return Fail("invalid-input", "Receive exactly the procedure's condition changes.");
        var receipts = new List<string> { cp.CommandId, cp.EvidenceId! };
        if (paidReplacement is null) receipts.Insert(0, command.EventId);
        if (r.ConditionEventId is { } conditionReceipt) receipts.Add(conditionReceipt);
        var references = new HashSet<string>(historical, StringComparer.Ordinal) { opening.EvidenceId, command.HoldId };
        references.UnionWith(grapples.Holds.Select(h => h.Id));
        if (paidReplacement is not null) references.UnionWith(paidReplacement.Envelope.NewReceiptIds);
        foreach (var id in new[] { opening.TriggerEvidenceId, frame.ReevaluationEvidenceId,
            command.AttackSequenceId, command.GrantedActionId })
            if (id is not null) references.Add(id);
        if (receipts.Any(id => references.Contains(id)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count)
            return Fail("duplicate-event", "New grapple receipts must be distinct from prior rolls, hold and activity evidence.");
        NativeConditionOccurrencePlan? received = null;
        if (changes.Count != 0)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision,
                    changes.Select(NativeConditionOccurrenceChange.From).ToArray()), authority);
            if (received.Status != "resolved" || received.Snapshot is not { } afterConditions)
                return Fail(received.Status, received.Reason ?? "Exact grapple condition receiving rejected.");
            if (received.OnApply is not { Count: 0 } || received.ConcentrationEnds is not { Count: 0 })
                return Fail("receiver-required", "New applicable on-apply or maintenance consequences require their exact receiver.");
            if (!MatchRoots(next, afterConditions.Roots.ToHashSet()))
                return Fail("invalid-input", "Resulting directional holds and condition roots disagree.");
        }
        NativeGrapplePositionReceiving? position = null;
        NativeConditionOccurrencePlan? primary = null;
        IReadOnlyList<string>? breakReceipts = null;
        if (planned.Position is { } moved && r.Position is { } path &&
            authority is INativeGrapplePositionExecutionAuthority positionAuthority)
        {
            if (!Id(path.PositionOwnerId) || path.ExpectedPositionRevision is < 0 or long.MaxValue ||
                !Id(path.TargetPathEvidenceId) || path.TargetPathEvidenceId != cp.EvidenceId ||
                moved.MoverId != actor.ActorId || moved.TargetId != target.ActorId ||
                moved.MoveTogether != moveHeld || moved.Distance != path.ActualDistance ||
                path.ActualDistance < 0 || path.HoldReach is null ||
                (moveHeld ? !Id(path.ActorPathEvidenceId) ||
                    path.ActorPathEvidenceId == path.TargetPathEvidenceId || moved.Distance <= 0 :
                    path.ActorPathEvidenceId is not null) ||
                path.ActorPathEvidenceId is { } actorPath &&
                    (references.Contains(actorPath) || receipts.Contains(actorPath, StringComparer.Ordinal)))
                return Fail("invalid-input", "Exact legal target and applicable coupled actor path required.");
            // These are actual path observations, not inferred movement
            // entitlement. Check the originating procedure before its
            // selected hold is removed; then settle other live reach.
            if (!positionAuthority.AuthorizesPosition(catalog, actor, target, grapples, conditions, events, r, planned))
                return Fail("unauthorized", "Actual position revision, paths and complete movement consequences not verified.");
            if (moveHeld && path.HoldReach.Any(x => x is not null &&
                x.BreakEventId is not null))
                return Fail("reevaluation-required", "Settle conflicting holds before continuing held movement.");
            if (path.ActorPathEvidenceId is { } ap) receipts.Add(ap);
            var allClaims = receipts.ToHashSet(StringComparer.Ordinal);
            // Seed the reach planner with both fresh and historical IDs to
            // prevent aliasing. Its own new condition/break claims must be
            // distinct even from the prior selected hold and contact roll.
            allClaims.UnionWith(references);
            allClaims.UnionWith(grapples.Holds.Select(h => h.Id));
            var currentConditions = received?.Snapshot ?? conditions;
            var stagedActivities = activities.Select(a => a.ActorId == actor.ActorId ? nextActor : a).ToArray();
            var movedActors = new HashSet<string>(StringComparer.Ordinal) { target.ActorId };
            if (moveHeld) movedActors.Add(actor.ActorId);
            var reach = NativeForcedDisplacementSettlement.PlanReachBreaks(catalog, next, currentConditions,
                stagedActivities, movedActors, moved.Distance > 0, command.SourceId, path.HoldReach,
                path.ReachConditionEventId, allClaims, authority, authority);
            if (reach.Status != "resolved" || reach.Grapples is not { } afterReach || reach.Receipts is null)
                return Fail(reach.Status, reach.Reason ?? "Dependent hold reach settlement rejected.");
            if (moveHeld && afterReach.Holds.Count != next.Holds.Count)
                return Fail("reevaluation-required", "Held movement must preserve every applicable hold.");
            if (reach.Conditions is { } reachConditions)
            {
                if (reachConditions.Snapshot is null || reachConditions.OnApply is not { Count: 0 } ||
                    reachConditions.ConcentrationEnds is not { Count: 0 } ||
                    !MatchRoots(afterReach, reachConditions.Snapshot.Roots.ToHashSet()))
                    return Fail("receiver-required", "Exact complete reach condition consequences required.");
                primary = received;
                received = reachConditions;
            }
            if (path.ReachConditionEventId is { } reachReceipt) receipts.Add(reachReceipt);
            receipts.AddRange(reach.Receipts);
            breakReceipts = reach.Receipts;
            // Retain the originating procedure's changes and exact dependent
            // removals in the final grapple candidate. The condition result
            // is the final snapshot, with the intermediate plan available
            // when two distinct condition receipts were required.
            var broken = next.Holds.Where(h => !afterReach.Holds.Any(x => x.Id == h.Id));
            var dependent = broken.SelectMany(h => h.Pinned ?
                new[] { new NativeGrappleConditionChange(h.HeldId, "condition.pinned", h.Id, false),
                    new NativeGrappleConditionChange(h.HeldId, "condition.grappled", h.Id, false) } :
                new[] { new NativeGrappleConditionChange(h.HeldId, "condition.grappled", h.Id, false) });
            planned = planned with { State = afterReach, Conditions = Array.AsReadOnly(changes.Concat(dependent).ToArray()) };
            next = afterReach;
            position = new(moved, path.TargetPathEvidenceId, path.ActorPathEvidenceId,
                ActorCause: moveHeld ? NativeCombatMovementCause.OwnMovementOrAction : null);
        }
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } nextEvents)
            return Fail(advanced.Status, advanced.Reason ?? "Grapple terminal checkpoint rejected.");
        var revisions = activities.Select(a => new NativeCombatExecutionRevision("activity", a.ActorId, a.Revision,
            a.ActorId == actor.ActorId ? nextActor.Revision : a.Revision)).ToList();
        revisions.AddRange(new NativeCombatExecutionRevision[] {
            new("events", events.EncounterId, events.Revision, nextEvents.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, next.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, received?.Snapshot?.Revision ?? conditions.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        });
        if (r.Position is { } pos)
            revisions.Add(new("position", pos.PositionOwnerId, pos.ExpectedPositionRevision,
                pos.ExpectedPositionRevision + (pos.ActualDistance > 0 ? 1 : 0)));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, target.ActorId, command.SourceId, command.EventId,
            command.EventId, cp.CommandId, Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeGrappleExecutionPlan("ready-for-owner-commit", envelope, planned, received, nextEvents,
            Position: position, BreakReceiptIds: breakReceipts, PrimaryConditions: primary);
        return authority.CanReceiveAtomically(catalog, actor, target, grapples, conditions, events,
            activities, mappingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "All exact grapple, activity, condition and event changes require atomic receiving.");
    }
}
