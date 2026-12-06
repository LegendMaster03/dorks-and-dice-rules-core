using RulesCore.Content;

namespace RulesCore.Mechanics;

// The actual originating procedure verifies physical loss of support.
// No inferred fall merely from mount type, condition, size or HP.
internal sealed record NativeMountedSupportObservation(string RelationshipId, string RiderId,
    string MountId, string EvidenceId, bool SupportLost, bool RiderMoved,
    string? CompletedLandingReceiptId = null, NativeMountedFallSource? PendingConsequence = null);
internal sealed record NativeMountedFallSource(string ProcedureId, string SourceOccurrenceId);
internal sealed record NativeMountedSupportLossRequest(string EncounterId, string EventId,
    string SourceId, string TransitionEventId, string TransitionEvidenceId,
    string PositionOwnerId, long ExpectedPositionRevision, long ExpectedMountedRevision,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    IReadOnlyList<string> AffectedActorIds, IReadOnlyList<string> ActuallyMovedActorIds,
    IReadOnlyList<NativeMountedSupportObservation> Observations,
    IReadOnlyList<NativeDisplacementHoldReach> HoldReach, string? ReachConditionEventId = null,
    IReadOnlyList<NativeMountedSupportBrace>? Braces = null);
internal sealed record NativeMountedSupportBrace(NativeBraceState Before, NativeBraceCommand Observation,
    string PathEvidenceId);
internal sealed record NativeMountedFallHandoff(string EncounterId, string EventId, string TransitionEventId,
    string SourceId, string RelationshipId, string RiderId, string MountId, string EvidenceId,
    string PositionOwnerId, long ExpectedPositionRevision, long ExpectedMountedRevision,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    string ProcedureId, string SourceOccurrenceId);
internal sealed record NativeMountedSupportLossPlan(string Status, NativeMountedState? Mounted = null,
    NativeGrappleState? Grapples = null, NativeConditionOccurrencePlan? Conditions = null,
    IReadOnlyList<NativeBraceState>? Braces = null, IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null,
    IReadOnlyList<string>? NewReceiptIds = null, IReadOnlyList<NativeMountedFallHandoff>? PendingConsequences = null,
    string? Reason = null);
internal interface INativeMountedSupportLossAuthority : INativeGrappleAuthority, INativeConditionOccurrenceAuthority,
    INativeBraceAuthority
{
    // Verify actual source-authorized loss/continuity of support, complete
    // affected relationship and brace scope (including absence), positions,
    // all actual carried/landing paths and completed prior consequences.
    // Any damage, Prone or other fall outcome must come from its actual
    // approved procedure; no universal formula or automatic dismount cause.
    bool AuthorizesSupportLoss(NativeCatalogSnapshot catalog, NativeMountedState mounted, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long positionRevision, NativeMountedSupportLossRequest request);
    bool CanReceiveSupportLossAtomically(NativeCatalogSnapshot catalog, NativeMountedState mounted, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        long positionRevision, NativeMountedSupportLossRequest request, NativeMountedSupportLossPlan candidate);
}

internal static class NativeMountedSupportLoss
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeMountedSupportLossPlan Fail(string status, string reason) => new(status, Reason: reason);
    internal static NativeMountedSupportLossPlan Plan(NativeCatalogSnapshot catalog, NativeMountedState mounted,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, long positionRevision,
        NativeMountedSupportLossRequest r, INativeMountedSupportLossAuthority authority)
    {
        if (!NativeMountedResolution.Valid(mounted) || !NativeGrappleResolution.Valid(grapples) ||
            mounted.EncounterId != r.EncounterId || grapples.EncounterId != r.EncounterId ||
            conditions.ScopeId != r.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            !Id(r.EventId) || !Id(r.SourceId) || !Id(r.TransitionEventId) || !Id(r.TransitionEvidenceId) ||
            !Id(r.PositionOwnerId) || positionRevision is < 0 or long.MaxValue ||
            r.AffectedActorIds is not { Count: > 0 and <= 10000 } || !r.AffectedActorIds.All(Id) ||
            r.AffectedActorIds.Distinct(StringComparer.Ordinal).Count() != r.AffectedActorIds.Count ||
            r.ActuallyMovedActorIds is null || r.ActuallyMovedActorIds.Count > 10000 || !r.ActuallyMovedActorIds.All(Id) ||
            r.ActuallyMovedActorIds.Distinct(StringComparer.Ordinal).Count() != r.ActuallyMovedActorIds.Count ||
            r.Observations is null || r.Observations.Count > 10000 ||
            r.Observations.Any(x => x is null || !Id(x.RelationshipId) || !Id(x.RiderId) || !Id(x.MountId) ||
                !Id(x.EvidenceId) || (x.SupportLost
                    ? (x.CompletedLandingReceiptId is null) == (x.PendingConsequence is null)
                    : x.CompletedLandingReceiptId is not null || x.PendingConsequence is not null) ||
                x.CompletedLandingReceiptId is not null && !Id(x.CompletedLandingReceiptId) ||
                x.PendingConsequence is { } p && (!Id(p.ProcedureId) || !Id(p.SourceOccurrenceId))) ||
            r.Observations.Select(x => x.RelationshipId).Distinct(StringComparer.Ordinal).Count() != r.Observations.Count ||
            r.HoldReach is null || r.HoldReach.Count > 10000 ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != r.EncounterId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count)
            return Fail("invalid-input", "Exact actual support transition and complete current relationship evidence required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (positionRevision != r.ExpectedPositionRevision || mounted.Revision != r.ExpectedMountedRevision ||
            grapples.Revision != r.ExpectedGrappleRevision || conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Current support or dependent owner revision changed.");
        var affected = r.AffectedActorIds.ToHashSet(StringComparer.Ordinal);
        var related = mounted.Relationships.Where(x => affected.Contains(x.RiderId) || affected.Contains(x.MountId))
            .ToDictionary(x => x.Id, StringComparer.Ordinal);
        var byActor = activities.ToDictionary(x => x.ActorId, StringComparer.Ordinal);
        if (!related.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.Observations.Select(x => x.RelationshipId)) ||
            r.Observations.Any(x => related[x.RelationshipId].RiderId != x.RiderId ||
                related[x.RelationshipId].MountId != x.MountId || !byActor.ContainsKey(x.RiderId) ||
                !byActor.ContainsKey(x.MountId)))
            return Fail("evidence-required", "Every affected mounted relationship requires its exact support observation.");
        var roots = grapples.Holds.SelectMany(h => h.Pinned
            ? new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id),
                new(h.HeldId, "condition.pinned", h.Id) }
            : new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id) }).ToHashSet();
        if (!roots.SetEquals(conditions.Roots.Where(o => o.ConditionId is "condition.grappled" or "condition.pinned")))
            return Fail("inconsistent-hold-evidence", "Exact independent hold roots required.");
        if (!authority.AuthorizesSupportLoss(catalog, mounted, grapples, conditions, activities, positionRevision, r))
            return Fail("unauthorized", "Actual support loss and complete consequences not verified.");

        // Until the source-authorized falling/landing procedure is received,
        // return exact handoffs only. Do not clear relationships, apply
        // damage, debit activity, or prematurely claim a landing receipt.
        var pending = r.Observations.Where(x => x.PendingConsequence is not null)
            .Select(x => new NativeMountedFallHandoff(r.EncounterId, r.EventId, r.TransitionEventId,
                r.SourceId, x.RelationshipId, x.RiderId, x.MountId, x.EvidenceId, r.PositionOwnerId,
                positionRevision, mounted.Revision, grapples.Revision, conditions.Revision,
                x.PendingConsequence!.ProcedureId, x.PendingConsequence.SourceOccurrenceId)).ToArray();
        if (pending.Length != 0)
            return new("receiver-required", PendingConsequences: Array.AsReadOnly(pending),
                Reason: "Receive each actual source-authorized landing or hazard consequence atomically.");

        var lost = r.Observations.Where(x => x.SupportLost).Select(x => x.RelationshipId).ToHashSet(StringComparer.Ordinal);
        var moved = r.ActuallyMovedActorIds.ToHashSet(StringComparer.Ordinal);
        // All actual moved actors must be in the verified transition scope.
        if (!moved.IsSubsetOf(affected) || r.Observations.Any(x => x.RiderMoved != moved.Contains(x.RiderId)))
            return Fail("evidence-required", "Include every actually displaced rider in the transition scope.");
        var nextMounted = lost.Count == 0 ? mounted : mounted with {
            Revision = mounted.Revision + 1,
            Relationships = Array.AsReadOnly(mounted.Relationships.Where(x => !lost.Contains(x.Id)).ToArray()) };
        var historical = mounted.Relationships.Select(x => x.Id)
            .Concat(grapples.Holds.Select(x => x.Id))
            .Concat(grapples.Holds.Where(h => h.Pin is not null).Select(h => h.Pin!.EventId))
            .Concat(r.Observations.Select(x => x.EvidenceId))
            .Concat(r.Observations.Where(x => x.CompletedLandingReceiptId is not null).Select(x => x.CompletedLandingReceiptId!))
            .Append(r.TransitionEventId).Append(r.TransitionEvidenceId).ToHashSet(StringComparer.Ordinal);
        if (!historical.Add(r.EventId))
            return Fail("duplicate-event", "Support receiving receipt must be distinct from prior transition and landing evidence.");
        var receipts = new List<string> { r.EventId };
        var braceRequests = r.Braces ?? [];
        if (braceRequests.Count > 10000 || braceRequests.Any(x => x is null || x.Before is null ||
            x.Observation is null || !Id(x.PathEvidenceId)) ||
            braceRequests.Select(x => x.Before.ActorId).Distinct(StringComparer.Ordinal).Count() != braceRequests.Count)
            return Fail("invalid-input", "Exact distinct post-transition brace observations required.");
        var braces = new List<NativeBraceState>();
        var revisions = new List<NativeCombatExecutionRevision>();
        foreach (var item in braceRequests)
        {
            var before = item.Before;
            var observation = item.Observation;
            if (!NativeBraceResolution.Valid(before) || before.EncounterId != r.EncounterId ||
                !byActor.TryGetValue(before.ActorId, out var activity) ||
                before.Occurrence is not { } brace ||
                !affected.Contains(before.ActorId) && !affected.Contains(brace.SupportId) ||
                observation.Operation != NativeBraceOperation.Observe ||
                observation.Observation is not { } timing || timing.EventId != observation.EventId ||
                timing.ScopeId != r.EncounterId || timing.Facts is null ||
                timing.Facts.Count(x => x is not null && x.CriterionId == "brace-left-support" &&
                    x.State != NativeEffectCriterionState.Unknown && x.EvidenceId == item.PathEvidenceId) != 1 ||
                !Id(observation.EventId) || !historical.Add(observation.EventId))
                return Fail("invalid-input", "Exact brace support and post-transition path observation required.");
            var plan = NativeBraceResolution.Plan(before, activity, observation, authority);
            if (plan.Status != "resolved" || plan.State is not { } after || plan.ActivityState != activity)
                return Fail(plan.Status == "resolved" ? "invalid-input" : plan.Status,
                    plan.Reason ?? "Support-dependent brace observation rejected.");
            braces.Add(after);
            receipts.Add(observation.EventId);
            revisions.Add(new("brace", before.ActorId, before.Revision, after.Revision));
        }
        // The source transition may move a carrier as well as its riders;
        // the authority verifies the exact affected paths, not a global
        // inference from the loss of a single mounted relationship.
        var holds = grapples.Holds.ToDictionary(h => h.Id, StringComparer.Ordinal);
        if (r.HoldReach.Any(x => x is null || x.BreakEventId is not null &&
            (!holds.TryGetValue(x.HoldId, out var h) || !moved.Contains(h.HolderId) && !moved.Contains(h.HeldId))))
            return Fail("invalid-input", "Reach exit requires actual movement of a hold endpoint.");
        var reach = NativeForcedDisplacementSettlement.PlanReachBreaks(catalog, grapples, conditions,
            activities, affected, moved.Count != 0, r.SourceId, r.HoldReach, r.ReachConditionEventId,
            historical, authority, authority);
        if (reach.Status != "resolved" || reach.Grapples is not { } nextGrapples || reach.Receipts is null)
            return Fail(reach.Status, reach.Reason ?? "Actual support-dependent hold receiving rejected.");
        if (reach.Conditions is { } rc && (rc.OnApply is not { Count: 0 } || rc.ConcentrationEnds is not { Count: 0 }))
            return Fail("receiver-required", "Additional condition consequences require their actual owner.");
        receipts.AddRange(reach.Receipts);
        if (r.ReachConditionEventId is { } conditionReceipt) receipts.Add(conditionReceipt);
        revisions.AddRange(new NativeCombatExecutionRevision[] {
            new("position", r.PositionOwnerId, positionRevision, positionRevision + 1),
            new("mounted", mounted.EncounterId, mounted.Revision, nextMounted.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, nextGrapples.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, reach.Conditions?.Snapshot?.Revision ?? conditions.Revision)
        });
        revisions.AddRange(activities.Select(a => new NativeCombatExecutionRevision("activity", a.ActorId, a.Revision, a.Revision)));
        var candidate = new NativeMountedSupportLossPlan("ready-for-owner-commit", nextMounted, nextGrapples,
            reach.Conditions, Array.AsReadOnly(braces.ToArray()), Array.AsReadOnly(revisions.ToArray()),
            Array.AsReadOnly(receipts.ToArray()));
        return authority.CanReceiveSupportLossAtomically(catalog, mounted, grapples, conditions, activities,
            positionRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Actual physical transition and all support-dependent changes must receive atomically.");
    }
}
