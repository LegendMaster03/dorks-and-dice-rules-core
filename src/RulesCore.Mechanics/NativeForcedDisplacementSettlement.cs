using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Verified reach observation for one directional hold affected by
/// a single displacement segment. The geometry owner certifies that the
/// observation captures any reach exit along that segment, not just a
/// convenient final endpoint. A break receipt is required exactly on exit.</summary>
public sealed record NativeDisplacementHoldReach(string HoldId, decimal DistanceBefore,
    decimal ReachBefore, decimal DistanceAtCheckpoint, decimal ReachAtCheckpoint,
    string EvidenceId, string? BreakEventId = null);
public sealed record NativeForcedDisplacementRequest(string EncounterId, string EventId,
    string SourceActorId, string SourceId, string TargetId, string PathEvidenceId,
    decimal RequestedDistance, decimal ClearDistance, bool BlockedBySolidObstruction,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    IReadOnlyList<NativeDisplacementHoldReach> HoldReach,
    NativeCombatEventCommand Resolution, string? ConditionEventId = null);
public sealed record NativeForcedDisplacementPosition(string TargetId, string EventId,
    string PathEvidenceId, decimal Distance, NativeCombatMovementCause Cause);
public interface INativeForcedDisplacementAuthority : INativeGrappleAuthority,
    INativeConditionOccurrenceAuthority, INativeCombatEventAuthority
{
    /// <summary>Verify the actual paid/authorized originating procedure,
    /// allowed displacement, actual single-target path and clearance, complete
    /// live hold/condition coverage, distances from occupied spaces, reach at
    /// the first exit if any, current activity revisions, all authored
    /// responses/hazards and event receipts. Reject unsupported coupled
    /// movement or geometry changes. Commit position, condition and
    /// relationship candidates together with the existing owners.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities, NativeForcedDisplacementRequest request);
}
public sealed record NativeForcedDisplacementPlan(string Status,
    NativeForcedDisplacementPosition? Position = null, NativeGrappleState? Grapples = null,
    NativeConditionOccurrencePlan? Conditions = null, NativeCombatEventState? Events = null,
    IReadOnlyList<string>? BreakReceiptIds = null, bool StoppedByObstruction = false,
    string? Reason = null);

/// <summary>Receive one verified forced movement segment, using existing
/// spatial, condition, Grapple and event planners. No map engine, new
/// displacement entitlement, ordinary movement debit, damage or Prone.</summary>
public static class NativeForcedDisplacementSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeForcedDisplacementPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeForcedDisplacementPlan Plan(NativeCatalogSnapshot catalog,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, IReadOnlyList<NativeCombatActivityState> activities,
        NativeForcedDisplacementRequest request, INativeForcedDisplacementAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeGrappleResolution.Valid(grapples) || r.EncounterId != grapples.EncounterId ||
            r.EncounterId != conditions.ScopeId || r.EncounterId != events.EncounterId ||
            !Id(r.EventId) || !Id(r.SourceActorId) || !Id(r.SourceId) || !Id(r.TargetId) || !Id(r.PathEvidenceId) ||
            conditions.Revision is < 0 or long.MaxValue || conditions.Roots is null ||
            conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || !Id(x.TargetId) || !Id(x.ConditionId) || !Id(x.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            r.Resolution is not { } resolve || resolve.EncounterId != r.EncounterId ||
            resolve.ActivityId != r.EventId || resolve.CommandId == r.EventId ||
            resolve.Operation != NativeCombatEventOperation.Resolve ||
            resolve.Outcome != NativeCombatEventOutcome.Completed ||
            resolve.EvidenceId != r.PathEvidenceId ||
            r.HoldReach is null || r.HoldReach.Count > 10000 ||
            r.HoldReach.Any(x => x is null || !Id(x.HoldId) || !Id(x.EvidenceId) ||
                x.BreakEventId is not null && !Id(x.BreakEventId)) ||
            r.HoldReach.Select(x => x.HoldId).Distinct(StringComparer.Ordinal).Count() != r.HoldReach.Count ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != r.EncounterId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count)
            return Fail("invalid-input", "Exact displacement, encounter, condition and relationship evidence required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current condition catalog required.");
        if (r.ExpectedGrappleRevision != grapples.Revision || r.ExpectedConditionRevision != conditions.Revision ||
            resolve.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Displacement receiving state changed.");
        if (events.Stack?.LastOrDefault() is not { } current || current.Opening.ActivityId != r.EventId ||
            current.Opening.SourceId != r.SourceId || current.Opening.ActorId != r.SourceActorId ||
            current.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact unresolved displacement event must be current.");
        if (current.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted displacement first.");
        var distance = NativeSpatialResolution.ForcedDisplacement(r.RequestedDistance, r.ClearDistance,
            r.BlockedBySolidObstruction);
        if (distance.Status != "resolved" || distance.Distance is not decimal moved)
            return Fail(distance.Status, distance.Reason ?? "Displacement path unresolved.");

        if (!authority.Authorizes(catalog, grapples, conditions, events, activities, r))
            return Fail("unauthorized", "Actual displacement and complete consequence evidence not verified.");
        var receipts = new HashSet<string>(StringComparer.Ordinal)
            { r.EventId, resolve.CommandId, r.PathEvidenceId, current.Opening.EvidenceId };
        foreach (var id in new[] { current.Opening.TriggerEvidenceId, current.ProvisionalEvidenceId,
            current.ReevaluationEvidenceId })
            if (id is not null) receipts.Add(id);
        var reach = PlanReachBreaks(catalog, grapples, conditions, activities,
            new HashSet<string>(StringComparer.Ordinal) { r.TargetId }, moved > 0,
            r.SourceId, r.HoldReach, r.ConditionEventId, receipts, authority, authority);
        if (reach.Status != "resolved" || reach.Grapples is null)
            return Fail(reach.Status, reach.Reason ?? "Reach-dependent settlement rejected.");
        var settled = NativeCombatEventResolution.Plan(events, resolve, authority);
        if (settled.Status != "resolved" || settled.State is null)
            return Fail(settled.Status, settled.Reason ?? "Displacement completion rejected.");
        return new("resolved", new(r.TargetId, r.EventId, r.PathEvidenceId, moved,
            NativeCombatMovementCause.ForcedDisplacement), reach.Grapples, reach.Conditions, settled.State,
            reach.Receipts, distance.StoppedByObstruction);
    }

    // Shared internal receiving kernel. Callers verify their full event,
    // source, scope, paths and actor/relationship snapshots first.
    internal sealed record ReachBreakPlan(string Status, NativeGrappleState? Grapples = null,
        NativeConditionOccurrencePlan? Conditions = null, IReadOnlyList<string>? Receipts = null,
        string? Reason = null);
    internal static ReachBreakPlan PlanReachBreaks(NativeCatalogSnapshot catalog,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, IReadOnlySet<string> movedActors,
        bool actuallyMoved, string sourceId, IReadOnlyList<NativeDisplacementHoldReach> holdReach,
        string? conditionEventId, HashSet<string> receipts, INativeGrappleAuthority grappleAuthority,
        INativeConditionOccurrenceAuthority conditionAuthority)
    {
        static ReachBreakPlan Reject(string status, string reason) => new(status, Reason: reason);
        if (holdReach is null || holdReach.Count > 10000 ||
            holdReach.Any(x => x is null || !Id(x.HoldId) || !Id(x.EvidenceId) ||
                x.BreakEventId is not null && !Id(x.BreakEventId)) ||
            holdReach.Select(x => x.HoldId).Distinct(StringComparer.Ordinal).Count() != holdReach.Count)
            return Reject("invalid-input", "Exact distinct reach evidence required.");
        var affected = grapples.Holds.Where(h => movedActors.Contains(h.HolderId) || movedActors.Contains(h.HeldId))
            .ToDictionary(h => h.Id, StringComparer.Ordinal);
        if (!affected.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(holdReach.Select(x => x.HoldId)))
            return Reject("adjudication-required", "Every affected hold requires verified reach coverage.");
        var roots = conditions.Roots.ToHashSet();
        var activityByActor = activities.ToDictionary(x => x.ActorId, StringComparer.Ordinal);
        var due = new List<NativeDisplacementHoldReach>();
        // Hold identities and path observations are references, never new
        // condition or automatic-break receipt claims. Protect all of them
        // before examining any individual break, independent of input order.
        receipts.UnionWith(grapples.Holds.Select(h => h.Id));
        receipts.UnionWith(holdReach.Select(h => h.EvidenceId));
        if (conditionEventId is not null && (!Id(conditionEventId) || !receipts.Add(conditionEventId)))
            return Reject("invalid-input", "Condition receiving requires a distinct event receipt.");
        foreach (var evidence in holdReach)
        {
            var hold = affected[evidence.HoldId];
            var root = new NativeConditionOccurrence(hold.HeldId, "condition.grappled", hold.Id);
            if (!roots.Contains(root) || roots.Contains(root with { ConditionId = "condition.pinned" }) != hold.Pinned)
                return Reject("invalid-input", "Live hold and condition roots disagree.");
            var before = NativeSpatialResolution.WithinReach(evidence.DistanceBefore, evidence.ReachBefore);
            var checkpoint = NativeSpatialResolution.WithinReach(evidence.DistanceAtCheckpoint, evidence.ReachAtCheckpoint);
            if (before.Status != "resolved" || checkpoint.Status != "resolved" || before.Eligible != true)
                return Reject("adjudication-required", "Current hold must begin within verified reach.");
            bool breaks = checkpoint.Eligible == false;
            if (breaks != (evidence.BreakEventId is not null) ||
                breaks && (!actuallyMoved || !receipts.Add(evidence.BreakEventId!) ||
                    !activityByActor.ContainsKey(hold.HolderId)))
                return Reject("invalid-input", "Reach exit requires actual movement and a distinct verified break receipt.");
            if (breaks) due.Add(evidence);
        }
        if ((conditionEventId is not null) != (due.Count > 0))
            return Reject("invalid-input", "Condition receiving is required exactly when holds break.");

        var next = grapples;
        var changes = new List<NativeConditionOccurrenceChange>();
        foreach (var evidence in due)
        {
            var hold = affected[evidence.HoldId];
            var activity = activityByActor[hold.HolderId];
            var broken = NativeGrappleResolution.Plan(next, activity,
                new(evidence.BreakEventId!, next.Revision, activity.Revision, hold.HolderId, hold.HeldId,
                    sourceId, NativeGrappleOperation.Break, hold.Id,
                    BreakCause: NativeGrappleBreakCause.BeyondReach), grappleAuthority);
            if (broken.Status != "resolved" || broken.State is not { } candidate ||
                broken.Conditions is null || broken.Succeeded != true)
                return Reject(broken.Status, broken.Reason ?? "Reach-dependent break rejected.");
            if (broken.ActivityState != activity || broken.Position is not null)
                return Reject("invalid-input", "Automatic break must not spend activity or move another creature.");
            changes.AddRange(broken.Conditions.Select(NativeConditionOccurrenceChange.From));
            next = candidate;
        }

        NativeConditionOccurrencePlan? received = null;
        if (changes.Count > 0)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(conditionEventId!, conditions.ScopeId, conditions.Revision, changes), conditionAuthority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Reject(received.Status, received.Reason ?? "Exact hold condition removals rejected.");
        }
        return new("resolved", next, received, Array.AsReadOnly(due.Select(x => x.BreakEventId!).ToArray()));
    }
}
