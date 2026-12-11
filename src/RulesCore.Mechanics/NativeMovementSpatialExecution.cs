using RulesCore.Content;

namespace RulesCore.Mechanics;

// The position owner subdivides an actual completed path wherever terrain,
// clearance or passage eligibility changes. Ordinary cost precedes both
// independent terrain multipliers. No coordinate model is assumed.
public sealed record NativeMovementSqueezeFacts(string AccommodatedSizeId, bool PhysicallyPossible,
    bool VerifiedNarrowerException = false);
public sealed record NativeMovementOccupantFacts(string ActorId, string SizeId, NativeSpatialOccupant Occupant,
    bool PhysicallyPossible, bool VerifiedPassageCapability = false);
public sealed record NativeMovementSegment(string EvidenceId, decimal DistanceFeet, decimal OrdinaryCost,
    bool ClearanceVerified, IReadOnlyList<string> DifficultTerrainSourceIds,
    NativeMovementSqueezeFacts? Squeeze = null, IReadOnlyList<NativeMovementOccupantFacts>? Occupants = null);
public sealed record NativeMovementEndOccupant(string ActorId, string SizeId, bool PhysicallyPossible,
    bool VerifiedMountedOrOtherException = false);
public sealed record NativeCarriedMovementPath(string RelationshipId, string RiderId,
    string MountId, string EvidenceId, bool Moved);
public sealed record NativeMovementSpatialRequest(string PositionOwnerId, long ExpectedPositionRevision,
    long ExpectedMountedRevision, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    string MoverSizeId, NativeCombatTimedMovementRequest TimedMovement,
    IReadOnlyList<NativeMovementSegment> Segments, bool EndsMovement,
    IReadOnlyList<NativeMovementEndOccupant> EndOccupants,
    IReadOnlyList<NativeCarriedMovementPath> CarriedPaths,
    IReadOnlyList<NativeDisplacementHoldReach> HoldReach, string? ReachConditionEventId = null);
public sealed record NativeMovementSpatialPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatTimedActivityPlan? Movement = null, NativeGrappleState? Grapples = null,
    NativeConditionOccurrencePlan? Conditions = null,
    IReadOnlyList<NativeCarriedMovementPath>? CarriedPaths = null,
    decimal? DistanceFeet = null, decimal? MovementCost = null, string? Reason = null);

public interface INativeMovementSpatialAuthority : INativeCombatTimedActivityAuthority,
    INativeGrappleAuthority, INativeConditionOccurrenceAuthority
{
    // Verify exact geometry, revisions, ordinary per-mode path cost, all
    // terrain/squeeze/occupancy facts and source exceptions, pre-equipment
    // Speed, complete mounted/hold dependencies and all carried positions.
    // Refuse unresolved falling, support departure, other timed effects or
    // unreceived consequences. No geometry derived from arbitrary adjacency.
    bool AuthorizesSpatial(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeMountedState mounted, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long positionRevision, long effectRevision, NativeMovementSpatialRequest request);

    bool CanReceiveSpatialAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeMountedState mounted, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long positionRevision, long effectRevision, NativeMovementSpatialRequest request,
        NativeMovementSpatialPlan candidate);
}

internal static class NativeMovementSpatialExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeMovementSpatialPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeMovementSpatialPlan Plan(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeMountedState mounted, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long positionRevision, long effectRevision, NativeMovementSpatialRequest r,
        INativeMovementSpatialAuthority authority)
    {
        if (!NativeCombatActivityResolution.Valid(mover) || !NativeMountedResolution.Valid(mounted) ||
            !NativeGrappleResolution.Valid(grapples) || mover.EncounterId != events.EncounterId ||
            mounted.EncounterId != events.EncounterId || grapples.EncounterId != events.EncounterId ||
            conditions.ScopeId != events.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            !Id(r.PositionOwnerId) || positionRevision is < 0 or long.MaxValue ||
            NativeCombatSize.Index(r.MoverSizeId) is null ||
            r.TimedMovement is not { Movement: { } move, Checkpoint: { EvidenceId: { } path } cp } ||
            r.Segments is not { Count: > 0 and <= 4096 } ||
            r.Segments.Any(x => x is null || !Id(x.EvidenceId) || !x.ClearanceVerified ||
                x.DistanceFeet is <= 0 or > 1000000 || x.OrdinaryCost is <= 0 or > 1000000 ||
                x.DifficultTerrainSourceIds is null || x.DifficultTerrainSourceIds.Count > 100 ||
                x.DifficultTerrainSourceIds.Any(id => !Id(id)) ||
                x.DifficultTerrainSourceIds.Distinct(StringComparer.Ordinal).Count() != x.DifficultTerrainSourceIds.Count ||
                x.Occupants is { Count: > 10000 }) ||
            r.Segments.Select(x => x.EvidenceId).Distinct(StringComparer.Ordinal).Count() != r.Segments.Count ||
            r.EndOccupants is null || r.EndOccupants.Count > 10000 ||
            r.EndOccupants.Any(x => x is null || !Id(x.ActorId) || x.ActorId == mover.ActorId) ||
            r.EndOccupants.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != r.EndOccupants.Count ||
            !r.EndsMovement && r.EndOccupants.Count != 0 ||
            r.CarriedPaths is null || r.CarriedPaths.Count > 10000 ||
            r.CarriedPaths.Any(x => x is null || !Id(x.RelationshipId) || !Id(x.RiderId) ||
                !Id(x.MountId) || !Id(x.EvidenceId)) ||
            r.CarriedPaths.Select(x => x.RelationshipId).Distinct(StringComparer.Ordinal).Count() != r.CarriedPaths.Count ||
            r.HoldReach is null || r.HoldReach.Count > 10000 || activities.Count > 10000 ||
            activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != events.EncounterId || x.Budget.PolicyId != mover.Budget.PolicyId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Count(x => x == mover) != 1)
            return Fail("invalid-input", "Exact completed movement geometry and current owner snapshots required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedPositionRevision != positionRevision || r.ExpectedMountedRevision != mounted.Revision ||
            r.ExpectedGrappleRevision != grapples.Revision || r.ExpectedConditionRevision != conditions.Revision ||
            cp.ExpectedRevision != events.Revision || move.ExpectedRevision != mover.Revision)
            return Fail("stale-revision", "Current spatial receiving state changed.");
        if (mounted.Relationships.Any(x => x.RiderId == mover.ActorId))
            return Fail("receiver-required", "Use the actual mounted traversal or dismount procedure for a mounted mover.");
        var roots = grapples.Holds.SelectMany(h => h.Pinned
            ? new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id),
                new(h.HeldId, "condition.pinned", h.Id) }
            : new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id) }).ToHashSet();
        if (!roots.SetEquals(conditions.Roots.Where(o => o.ConditionId is "condition.grappled" or "condition.pinned")))
            return Fail("inconsistent-hold-evidence", "Exact independent relationship roots required.");

        // Include every direct and nested rider, without debiting their own
        // movement. Carried paths are not ordinary reach-exit triggers.
        var affected = new HashSet<string>(StringComparer.Ordinal) { mover.ActorId };
        var carried = new Dictionary<string, NativeMountedRelationship>(StringComparer.Ordinal);
        var pending = new Queue<string>(); pending.Enqueue(mover.ActorId);
        var children = mounted.Relationships.ToLookup(x => x.MountId, StringComparer.Ordinal);
        while (pending.TryDequeue(out var carrier))
            foreach (var relation in children[carrier])
            {
                carried.Add(relation.Id, relation);
                affected.Add(relation.RiderId);
                pending.Enqueue(relation.RiderId);
            }
        if (!carried.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.CarriedPaths.Select(x => x.RelationshipId)) ||
            r.CarriedPaths.Any(x => carried[x.RelationshipId].RiderId != x.RiderId ||
                carried[x.RelationshipId].MountId != x.MountId) ||
            !affected.IsSubsetOf(activities.Select(x => x.ActorId)))
            return Fail("evidence-required", "Every carried rider requires its exact current relationship, path and activity.");

        decimal cost = 0, distance = 0;
        foreach (var segment in r.Segments)
        {
            bool difficult = segment.DifficultTerrainSourceIds.Count != 0;
            var occupants = segment.Occupants ?? [];
            if (occupants.Any(x => x is null || !Id(x.ActorId) || x.ActorId == mover.ActorId) ||
                occupants.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != occupants.Count)
                return Fail("invalid-input", "Exact distinct passage occupants required.");
            foreach (var o in occupants)
            {
                var passage = NativeSpatialResolution.Passage(r.MoverSizeId, o.SizeId, o.Occupant,
                    o.PhysicallyPossible, o.VerifiedPassageCapability);
                if (passage.Status != "resolved" || passage.Eligible != true)
                    return Fail(passage.Status == "resolved" ? "ineligible" : passage.Status,
                        passage.Reason ?? "Actual passage is not eligible.");
                difficult |= passage.DifficultTerrain;
            }
            decimal segmentCost = segment.OrdinaryCost * (difficult ? 2 : 1);
            if (segment.Squeeze is { } squeeze)
            {
                var squeezed = NativeSpatialResolution.Squeeze(r.MoverSizeId, squeeze.AccommodatedSizeId,
                    squeeze.PhysicallyPossible, segment.OrdinaryCost, squeeze.VerifiedNarrowerException, difficult);
                if (squeezed.Status != "resolved" || squeezed.MovementCost is not decimal actual)
                    return Fail(squeezed.Status, squeezed.Reason ?? "Actual squeeze is not eligible.");
                segmentCost = actual;
            }
            cost += segmentCost; distance += segment.DistanceFeet;
        }
        foreach (var o in r.EndOccupants)
        {
            var end = NativeSpatialResolution.EndInOccupiedSpace(r.MoverSizeId, o.SizeId,
                o.PhysicallyPossible, o.VerifiedMountedOrOtherException);
            if (end.Status != "resolved" || end.Eligible != true)
                return Fail(end.Status == "resolved" ? "ineligible" : end.Status,
                    "Actual endpoint occupation is not eligible.");
        }
        if (cost != move.MovementCost)
            return Fail("invalid-input", "Movement expenditure must match the actual path and independent terrain costs.");
        if (!authority.AuthorizesSpatial(catalog, mover, events, mounted, grapples, conditions, activities,
            positionRevision, effectRevision, r))
            return Fail("unauthorized", "Actual spatial path, carried positions and complete consequences not verified.");
        var timed = NativeCombatTimedActivity.PlanMovement(catalog, mover, events, effectRevision, r.TimedMovement, authority);
        if (timed.Status != "ready-for-owner-commit" || timed.Envelope is not { } envelope || timed.Activity is not { } paid)
            return Fail(timed.Status, timed.Reason ?? "Timed movement receiving rejected.");

        var refs = envelope.NewReceiptIds.Append(move.EventId).Concat(mounted.Relationships.Select(x => x.Id))
            .Concat(r.Segments.Select(x => x.EvidenceId)).Concat(r.CarriedPaths.Select(x => x.EvidenceId))
            .Concat(grapples.Holds.Where(h => h.Pin is not null).Select(h => h.Pin!.EventId))
            .ToHashSet(StringComparer.Ordinal);
        var moved = r.CarriedPaths.Where(x => x.Moved).Select(x => x.RiderId).Append(mover.ActorId)
            .ToHashSet(StringComparer.Ordinal);
        var byHold = grapples.Holds.ToDictionary(h => h.Id, StringComparer.Ordinal);
        if (r.HoldReach.Any(x => x is null || x.BreakEventId is not null &&
            (!byHold.TryGetValue(x.HoldId, out var h) || !moved.Contains(h.HolderId) && !moved.Contains(h.HeldId))))
            return Fail("invalid-input", "A reach break must correspond to actual movement of a hold endpoint.");
        var reach = NativeForcedDisplacementSettlement.PlanReachBreaks(catalog, grapples, conditions,
            activities.Select(a => a.ActorId == mover.ActorId ? paid : a).ToArray(), affected, true,
            move.SourceId, r.HoldReach, r.ReachConditionEventId, refs, authority, authority);
        if (reach.Status != "resolved" || reach.Grapples is not { } next || reach.Receipts is null)
            return Fail(reach.Status, reach.Reason ?? "Actual hold reach receiving rejected.");
        if (reach.Conditions is { } rc && (rc.OnApply is not { Count: 0 } || rc.ConcentrationEnds is not { Count: 0 }))
            return Fail("receiver-required", "Additional condition consequences require their owning receiver.");
        var revisions = new NativeCombatExecutionRevision[] {
            new("position", r.PositionOwnerId, positionRevision, positionRevision + 1),
            new("mounted", mounted.EncounterId, mounted.Revision, mounted.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, next.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, reach.Conditions?.Snapshot?.Revision ?? conditions.Revision)
        }.Concat(activities.Where(a => a.ActorId != mover.ActorId).Select(a =>
            new NativeCombatExecutionRevision("activity", a.ActorId, a.Revision, a.Revision))).ToArray();
        var baseKeys = revisions.Select(v => (v.Domain, v.OwnerId)).ToHashSet();
        var combined = NativeCombatTimedActivity.MergeMovementReads(
            envelope.Revisions.Where(v => !baseKeys.Contains((v.Domain, v.OwnerId))).Concat(revisions),
            envelope.Revisions.Where(v => baseKeys.Contains((v.Domain, v.OwnerId))));
        if (combined is null)
            return Fail("stale-revision", "Movement dependency conflicts with the spatial receiving read set.");
        var receipts = envelope.NewReceiptIds.Concat(reach.Receipts)
            .Concat(r.ReachConditionEventId is { } cr ? new[] { cr } : Array.Empty<string>()).ToArray();
        var candidate = new NativeMovementSpatialPlan("ready-for-owner-commit", envelope with {
            Revisions = combined, NewReceiptIds = Array.AsReadOnly(receipts)
        }, timed, next, reach.Conditions, r.CarriedPaths, distance, cost);
        return authority.CanReceiveSpatialAtomically(catalog, mover, events, mounted, grapples, conditions,
            activities, positionRevision, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Actual movement, carried paths and all hold consequences must receive atomically.");
    }
}
