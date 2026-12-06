using RulesCore.Content;

namespace RulesCore.Mechanics;

// The actual position owner verifies complete paths, arrival and support
// changes. For Shake Off, only completed falls with no additional damage
// or other unreceived consequence are supported by this bounded receiver.
internal sealed record NativeMountedPath(string RiderId, string RelationshipId, string EvidenceId,
    bool Moved, NativeCombatMovementCause Cause, string? FallingReceiptId = null);
internal sealed record NativeMountedPositionEvidence(string OwnerId, long ExpectedRevision,
    IReadOnlyList<NativeMountedPath> Paths, IReadOnlyList<NativeDisplacementHoldReach> HoldReach,
    string? ReachConditionEventId = null);
internal sealed record NativeMountedExecutionRequest(NativeMountedEventRequest Event,
    IReadOnlyList<NativeCombatTargetContext> Mappings, long ExpectedConditionRevision,
    long ExpectedGrappleRevision, NativeMountedPositionEvidence? Position = null, string? ConditionEventId = null,
    IReadOnlyList<NativeMountedBraceDeparture>? BraceDepartures = null);
// A distinct post-save, actual path observation of the original support.
// The pre-save brace remains effective for the Shake Off save.
internal sealed record NativeMountedBraceDeparture(string RiderId, string RelationshipId,
    string SupportId, string PathEvidenceId, NativeBraceCommand Observation);
internal sealed record NativeMountedExecutionPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeMountedEventPlan? Mounted = null, NativeConditionOccurrencePlan? Conditions = null,
    NativeGrappleState? Grapples = null, NativeConditionOccurrencePlan? ReachConditions = null,
    NativeMountedPositionEvidence? Position = null, string? Reason = null);

internal interface INativeMountedExecutionAuthority : INativeMountedEventAuthority,
    INativeCombatTargetMappingAuthority, INativeGrappleAuthority, INativeConditionOccurrenceAuthority
{
    // Verify all actual live participant/brace/position snapshots, all
    // relevant source and movement effects, exact mount anatomy/locations,
    // paths and falls (including no additional unresolved damage), support
    // departure and complete consequence coverage. Verify actual post-save
    // brace observations, including support identity and path facts.
    // Unsupported carried/nested motion or extra falling consequences must refuse.
    bool AuthorizesExecution(NativeCatalogSnapshot catalog, NativeMountedState mounted,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long mappingRevision, NativeMountedExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeMountedState mounted,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long mappingRevision, NativeMountedExecutionRequest request, NativeMountedExecutionPlan candidate);
}

internal static class NativeMountedExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeMountedExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeMountedExecutionPlan Plan(NativeCatalogSnapshot catalog, NativeMountedState mounted,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long mappingRevision, NativeMountedExecutionRequest r, INativeMountedExecutionAuthority authority)
    {
        if (r.Event is not { Command: { } command, Resolution: { } cp, Saves: { } saves } ev ||
            !NativeMountedResolution.Valid(mounted) || !NativeGrappleResolution.Valid(grapples) ||
            mounted.EncounterId != events.EncounterId || grapples.EncounterId != events.EncounterId ||
            conditions.ScopeId != events.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != events.EncounterId || x.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Count(x => x == actor) != 1 || r.Mappings is null || r.Mappings.Count > 10000 ||
            r.Mappings.Any(x => x?.Target is not { Kind: NativeCombatTargetKind.Creature }) ||
            r.Mappings.Select(x => x.Target.TargetId).Distinct(StringComparer.Ordinal).Count() != r.Mappings.Count)
            return Fail("invalid-input", "Exact encounter, mounted relationships, participants and condition roots required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedConditionRevision != conditions.Revision || r.ExpectedGrappleRevision != grapples.Revision ||
            command.ExpectedRevision != mounted.Revision || command.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current mounted, activity, event or consequence scope changed.");
        bool shake = command.Operation == NativeMountedOperation.ShakeOff;
        var required = shake ? mounted.Relationships.Where(x => x.MountId == actor.ActorId &&
            x.Type == NativeMountType.Unwilling).Select(x => x.RiderId).ToArray() :
            new[] { command.Operation == NativeMountedOperation.Mount ? command.MountId :
                mounted.Relationships.SingleOrDefault(x => x.Id == command.RelationshipId)?.MountId };
        if (required.Any(x => !Id(x)) || !required.ToHashSet(StringComparer.Ordinal).SetEquals(r.Mappings.Select(x => x.Target.TargetId)) ||
            r.Mappings.Select(x => x.MappingOwnerId).Distinct(StringComparer.Ordinal).Count() != 1)
            return Fail("invalid-input", "Exact mapping for every affected rider or mount required.");
        foreach (var mapping in r.Mappings)
        {
            var target = activities.SingleOrDefault(x => x.ActorId == mapping.Target.TargetId);
            if (target is null) return Fail("invalid-input", "Current mapped participant unavailable.");
            var status = NativeCombatTargetExecution.Validate(catalog, mapping, actor, target, events, mappingRevision, authority);
            if (status is not null) return Fail(status, "Exact current mapped participant required.");
            if (!shake && (command.Movement is not { } m || m.RiderSizeId != mapping.Actor.SizeId ||
                m.MountSizeId != mapping.TargetCombatant.SizeId))
                return Fail("invalid-input", "Actual mapped rider and mount sizes required.");
        }
        if (saves.Count > 10000 || saves.Any(x => x is null || x.Save is null || x.Brace is null ||
            x.RiderActivity is null || !activities.Contains(x.RiderActivity)))
            return Fail("invalid-input", "Each save must bind the current actual rider activity.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != command.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != command.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.Before)
            return Fail("invalid-timing", "Exact unresolved mounted activity before its combined settlement required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted mounted activity first.");
        var refs = new HashSet<string>(StringComparer.Ordinal) { frame.Opening.EvidenceId };
        refs.UnionWith(mounted.Relationships.Select(x => x.Id));
        refs.UnionWith(grapples.Holds.Select(x => x.Id));
        if (command.RelationshipId is { } relation) refs.Add(relation);
        if (command.GrantedActionId is { } granted) refs.Add(granted);
        if (frame.ReevaluationEvidenceId is { } reevaluation) refs.Add(reevaluation);
        foreach (var entry in saves)
            if (entry.Brace.Occurrence is { } brace) refs.Add(brace.Id);
        var fresh = new List<string> { command.EventId, cp.CommandId, cp.EvidenceId! };
        foreach (var entry in saves)
        {
            fresh.Add(entry.Save.EventId);
            if (entry.BraceObservation is { } observation) fresh.Add(observation.EventId);
        }
        if (fresh.Any(x => !Id(x) || refs.Contains(x)) || fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "New mounted receipts must not alias historical relationships or evidence.");
        if (!authority.AuthorizesExecution(catalog, mounted, actor, events, grapples, conditions, activities, mappingRevision, r))
            return Fail("unauthorized", "Complete actual mounted procedure and consequences not verified.");
        var planned = NativeMountedEventSettlement.Plan(catalog, mounted, actor, events, ev, authority);
        if (planned.Status != "resolved" || planned.Mounted is not { State: { } nextMounted, ActivityState: { } paid,
            Removed: { } removed } || planned.Events is not { } nextEvents || planned.Conditions is not { } changes)
            return Fail(planned.Status, planned.Reason ?? "Mounted procedure rejected.");
        var paths = r.Position?.Paths;
        var expectedPaths = shake ? removed.Select(x => (x.RiderId, x.RelationshipId)).ToArray() :
            new[] { (actor.ActorId, command.RelationshipId!) };
        if (expectedPaths.Length != 0 && r.Position is null)
            return Fail("receiver-required", "Exact completed mounted path and applicable fall receiving required.");
        if (expectedPaths.Length == 0 && r.Position is not null)
            return Fail("invalid-input", "No unrelated position changes on retained riders.");
        if (r.Position is { } position)
        {
            if (!Id(position.OwnerId) || position.ExpectedRevision is < 0 or long.MaxValue ||
                paths is null || paths.Count != expectedPaths.Length ||
                paths.Any(x => x is null || !Id(x.EvidenceId) || !Enum.IsDefined(x.Cause) ||
                    x.Cause != (shake ? NativeCombatMovementCause.ForcedDisplacement : NativeCombatMovementCause.OwnMovementOrAction) ||
                    (shake ? !Id(x.FallingReceiptId) : x.FallingReceiptId is not null)) ||
                !expectedPaths.ToHashSet().SetEquals(paths.Select(x => (x.RiderId, x.RelationshipId))))
                return Fail("invalid-input", "Exact path and applicable completed falling evaluation required for each rider.");
            foreach (var path in paths)
            {
                fresh.Add(path.EvidenceId);
                if (path.FallingReceiptId is { } fall) fresh.Add(fall);
            }
        }
        if ((changes.Count != 0) != (r.ConditionEventId is not null))
            return Fail("invalid-input", "Receive exactly the resulting Prone occurrences.");
        if (r.ConditionEventId is { } cr) fresh.Add(cr);
        if (fresh.Any(x => !Id(x) || refs.Contains(x)) || fresh.Distinct(StringComparer.Ordinal).Count() != fresh.Count)
            return Fail("duplicate-event", "Position, fall and condition receipts must be distinct.");
        NativeConditionOccurrencePlan? received = null;
        if (changes.Count != 0)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision, changes), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Exact mounted condition receiving rejected.");
            if (received.OnApply is not { Count: 0 } || received.ConcentrationEnds is not { Count: 0 })
                return Fail("receiver-required", "Additional condition consequences require their owning receiver.");
        }
        // The pre-save brace determines the save grant; observe the actual
        // post-fall support against that staged revision, not the original.
        var dueBraces = removed.Where(x => planned.Braces!.Any(b =>
            b.ActorId == x.RiderId && b.Occurrence is not null)).ToArray();
        var departures = r.BraceDepartures ?? [];
        if (departures.Count > 10000 || departures.Any(x => x is null || x.Observation is null ||
            !Id(x.RiderId) || !Id(x.RelationshipId) || !Id(x.SupportId) || !Id(x.PathEvidenceId)) ||
            departures.Select(x => x.RiderId).Distinct(StringComparer.Ordinal).Count() != departures.Count)
            return Fail("invalid-input", "Distinct exact post-departure brace observations required.");
        if (!dueBraces.Select(x => (x.RiderId, x.RelationshipId)).ToHashSet()
            .SetEquals(departures.Select(x => (x.RiderId, x.RelationshipId))))
            return Fail("receiver-required", "Every falling rider with a retained brace requires exact post-departure receiving.");
        if (departures.Count != 0)
        {
            var braces = planned.Braces!.ToArray();
            foreach (var departure in departures)
            {
                var index = Array.FindIndex(braces, b => b.ActorId == departure.RiderId);
                var before = braces[index];
                var path = paths!.Single(x => x.RiderId == departure.RiderId && x.RelationshipId == departure.RelationshipId);
                var save = saves.Single(x => x.RiderActivity.ActorId == departure.RiderId);
                var observation = departure.Observation;
                if (before.Occurrence is not { } occurrence || occurrence.SupportId != departure.SupportId ||
                    path.EvidenceId != departure.PathEvidenceId || observation.Operation != NativeBraceOperation.Observe ||
                    observation.SourceId != occurrence.SourceId || observation.Observation is not { } timing ||
                    timing.EventId != observation.EventId || timing.ScopeId != events.EncounterId ||
                    timing.Facts is null || timing.Facts.Count(x => x is not null && x.CriterionId == "brace-left-support" &&
                        x.State != NativeEffectCriterionState.Unknown && x.EvidenceId == path.EvidenceId) != 1 ||
                    save.BraceObservation?.Observation is not { } preTiming ||
                    timing.ElapsedWorldSeconds < preTiming.ElapsedWorldSeconds)
                    return Fail("invalid-input", "Post-save brace observation must bind the exact support and completed path.");
                if (!Id(observation.EventId) || refs.Contains(observation.EventId) || fresh.Contains(observation.EventId))
                    return Fail("duplicate-event", "Post-departure observation requires a distinct receipt.");
                var updated = NativeBraceResolution.Plan(before, save.RiderActivity, observation, authority);
                if (updated.Status != "resolved" || updated.State is not { } after ||
                    updated.ActivityState != save.RiderActivity)
                    return Fail(updated.Status == "resolved" ? "invalid-input" : updated.Status,
                        updated.Reason ?? "Post-departure brace observation rejected.");
                braces[index] = after;
                fresh.Add(observation.EventId);
            }
            planned = planned with { Braces = Array.AsReadOnly(braces) };
        }
        var nextGrapples = grapples;
        NativeConditionOccurrencePlan? reachConditions = null;
        if (r.Position is { } pos)
        {
            var claims = fresh.ToHashSet(StringComparer.Ordinal);
            claims.UnionWith(refs);
            var movedActors = pos.Paths.Select(x => x.RiderId).ToHashSet(StringComparer.Ordinal);
            var reach = NativeForcedDisplacementSettlement.PlanReachBreaks(catalog, grapples,
                received?.Snapshot ?? conditions, activities.Select(x => x.ActorId == actor.ActorId ? paid : x).ToArray(),
                movedActors, pos.Paths.Any(x => x.Moved), command.SourceId, pos.HoldReach,
                pos.ReachConditionEventId, claims, authority, authority);
            if (reach.Status != "resolved" || reach.Grapples is not { } after || reach.Receipts is null)
                return Fail(reach.Status, reach.Reason ?? "Mounted path reach consequences unresolved.");
            if (reach.Conditions is { } rc && (rc.OnApply is not { Count: 0 } || rc.ConcentrationEnds is not { Count: 0 }))
                return Fail("receiver-required", "Additional reach condition consequences require their owning receiver.");
            nextGrapples = after;
            reachConditions = reach.Conditions;
            if (pos.ReachConditionEventId is { } rr) fresh.Add(rr);
            fresh.AddRange(reach.Receipts);
        }
        var revisions = activities.Select(x => new NativeCombatExecutionRevision("activity", x.ActorId, x.Revision,
            x.ActorId == actor.ActorId ? paid.Revision : x.Revision)).ToList();
        revisions.AddRange(new NativeCombatExecutionRevision[] {
            new("events", events.EncounterId, events.Revision, nextEvents.Revision),
            new("mounted", mounted.EncounterId, mounted.Revision, nextMounted.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, nextGrapples.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision,
                reachConditions?.Snapshot?.Revision ?? received?.Snapshot?.Revision ?? conditions.Revision),
            new("target-mapping", r.Mappings[0].MappingOwnerId, mappingRevision, mappingRevision)
        });
        foreach (var save in saves)
            revisions.Add(new("brace", save.Brace.ActorId, save.Brace.Revision,
                planned.Braces!.SingleOrDefault(x => x.ActorId == save.Brace.ActorId)?.Revision ?? save.Brace.Revision));
        if (r.Position is { } p)
            revisions.Add(new("position", p.OwnerId, p.ExpectedRevision, p.ExpectedRevision + 1));
        // Shake Off targets the actor's entire relationship scope; each
        // rider has its exact mapping and save in the candidate.
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            actor.ActorId, shake ? actor.ActorId : required[0]!, command.SourceId, command.EventId, command.EventId,
            cp.CommandId, Array.AsReadOnly(fresh.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeMountedExecutionPlan("ready-for-owner-commit", envelope, planned, received,
            nextGrapples, reachConditions, r.Position);
        return authority.CanReceiveAtomically(catalog, mounted, actor, events, grapples, conditions, activities,
            mappingRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "All mounted, position, brace, condition and event consequences require atomic receiving.");
    }
}
