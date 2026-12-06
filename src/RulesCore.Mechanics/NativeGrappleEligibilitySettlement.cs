using RulesCore.Content;

namespace RulesCore.Mechanics;

// Actual physical facts at the before/after checkpoint of an existing
// source-authorized anatomy, size, reach or functional-limb transition.
// These are read from the owning systems, never inferred from a size
// label, a weapon name, or a new anatomical damage formula.
internal sealed record NativeGrappleEligibilityFacts(string HolderSizeId, string HeldSizeId,
    decimal DistanceFeet, decimal ApplicableReachFeet, bool ContactEligible,
    IReadOnlyList<string> FunctionalHolderLimbIds, bool VerifiedSizeException = false,
    bool? WeaponSourceSizeEligible = null, bool? WeaponGripContinues = null);
internal sealed record NativeGrappleEligibilityChange(string HoldId, string EvidenceId,
    NativeGrappleEligibilityFacts Before, NativeGrappleEligibilityFacts After,
    string? BreakEventId = null);
internal sealed record NativeGrappleEligibilityRequest(string EncounterId, string EventId,
    string SourceId, string TransitionEventId, string TransitionEvidenceId,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    IReadOnlyList<string> AffectedActorIds, IReadOnlyList<NativeGrappleEligibilityChange> Changes,
    string? ConditionEventId = null);
internal sealed record NativeGrappleEligibilityPlan(string Status,
    NativeGrappleState? Grapples = null, NativeConditionOccurrencePlan? Conditions = null,
    IReadOnlyList<string>? NewReceiptIds = null, IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null,
    string? Reason = null);

internal interface INativeGrappleEligibilityAuthority : INativeGrappleAuthority,
    INativeConditionOccurrenceAuthority
{
    // Verify the actual originating transition, its exact before/after
    // physical owner revisions and applicable source exceptions, all
    // affected actors/holds, complete live roots, functional anatomy,
    // actual geometry, and current activity snapshots. For a weapon hold
    // the equipment owner must certify actual retained grip and scoped
    // weapon-source size eligibility; loss of grip uses PlanLoss instead.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeGrappleEligibilityRequest request);

    // The originating owner commits the real physical transition and
    // every dependent hold/condition change or none. No new persistent
    // anatomy/position/relationship store or compensating mutations.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeGrappleEligibilityRequest request, NativeGrappleEligibilityPlan candidate);
}

internal static class NativeGrappleEligibilitySettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeGrappleEligibilityPlan Fail(string status, string reason) =>
        new(status, Reason: reason);
    private static bool ValidFacts(NativeGrappleEligibilityFacts? f) =>
        f is not null && NativeCombatSize.Index(f.HolderSizeId) is not null &&
        NativeCombatSize.Index(f.HeldSizeId) is not null &&
        f.DistanceFeet >= 0 && f.ApplicableReachFeet >= 0 &&
        f.FunctionalHolderLimbIds is { Count: <= 100 } &&
        f.FunctionalHolderLimbIds.All(Id) &&
        f.FunctionalHolderLimbIds.Distinct(StringComparer.Ordinal).Count() == f.FunctionalHolderLimbIds.Count;

    internal static NativeGrappleEligibilityPlan Plan(NativeCatalogSnapshot catalog,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities, NativeGrappleEligibilityRequest request,
        INativeGrappleEligibilityAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != r.EncounterId ||
            conditions.ScopeId != r.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(o => o is null || !Id(o.TargetId) || !Id(o.ConditionId) || !Id(o.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            !Id(r.EventId) || !Id(r.SourceId) || !Id(r.TransitionEventId) || !Id(r.TransitionEvidenceId) ||
            r.AffectedActorIds is not { Count: > 0 and <= 10000 } || !r.AffectedActorIds.All(Id) ||
            r.AffectedActorIds.Distinct(StringComparer.Ordinal).Count() != r.AffectedActorIds.Count ||
            r.Changes is null || r.Changes.Count > 10000 || r.Changes.Any(x => x is null ||
                !Id(x.HoldId) || !Id(x.EvidenceId) || !ValidFacts(x.Before) || !ValidFacts(x.After) ||
                x.BreakEventId is not null && !Id(x.BreakEventId)) ||
            r.Changes.Select(x => x.HoldId).Distinct(StringComparer.Ordinal).Count() != r.Changes.Count ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != r.EncounterId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count)
            return Fail("invalid-input", "Exact live physical transition, relationships and condition scope required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");
        if (r.ExpectedGrappleRevision != grapples.Revision || r.ExpectedConditionRevision != conditions.Revision)
            return Fail("stale-revision", "Relationship or condition owner revision changed.");

        var affectedActors = r.AffectedActorIds.ToHashSet(StringComparer.Ordinal);
        var affected = grapples.Holds.Where(h => affectedActors.Contains(h.HolderId) ||
            affectedActors.Contains(h.HeldId)).ToDictionary(h => h.Id, StringComparer.Ordinal);
        if (!affected.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.Changes.Select(x => x.HoldId)))
            return Fail("evidence-required", "Every affected independent hold requires exact transition evidence.");
        var roots = grapples.Holds.SelectMany(h => h.Pinned
            ? new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id),
                new(h.HeldId, "condition.pinned", h.Id) }
            : new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id) }).ToHashSet();
        if (!roots.SetEquals(conditions.Roots.Where(o => o.ConditionId is "condition.grappled" or "condition.pinned")))
            return Fail("inconsistent-hold-evidence", "Exact independent hold and Pin roots must agree.");
        if (!authority.Authorizes(catalog, grapples, conditions, activities, r))
            return Fail("unauthorized", "Actual physical transition and complete relationship evidence not verified.");

        var references = grapples.Holds.Select(h => h.Id)
            .Concat(grapples.Holds.Where(h => h.Pin is not null).Select(h => h.Pin!.EventId))
            .Concat(r.Changes.Select(x => x.EvidenceId))
            .Append(r.TransitionEventId).Append(r.TransitionEvidenceId).ToHashSet(StringComparer.Ordinal);
        var receipts = new List<string>();
        bool Claim(string id)
        {
            if (!Id(id) || !references.Add(id)) return false;
            receipts.Add(id);
            return true;
        }
        if (!Claim(r.EventId))
            return Fail("duplicate-event", "Transition observation must not alias historical evidence.");
        var byActor = activities.ToDictionary(a => a.ActorId, StringComparer.Ordinal);
        var due = new List<(NativeGrappleEligibilityChange Change, NativeGrappleBreakCause Cause)>();
        foreach (var item in r.Changes)
        {
            var h = affected[item.HoldId];
            bool WeaponFacts(NativeGrappleEligibilityFacts f) => h.Weapon is null
                ? f.WeaponSourceSizeEligible is null && f.WeaponGripContinues is null
                : !f.VerifiedSizeException && f.WeaponSourceSizeEligible is not null &&
                    f.WeaponGripContinues is not null;
            if (!WeaponFacts(item.Before) || !WeaponFacts(item.After))
                return Fail("evidence-required", "Use exact ordinary or equipment-specific source eligibility facts.");
            if (h.Weapon is not null && (item.Before.WeaponGripContinues != true ||
                item.After.WeaponGripContinues != true ||
                !NativeGrappleResolution.OccupiedLimbs(h).All(item.After.FunctionalHolderLimbIds.Contains)))
                return Fail("receiver-required", "Actual bound weapon grip loss requires the equipment owner receiving path.");
            bool? Eligible(NativeGrappleEligibilityFacts f)
            {
                var size = h.Weapon is null ? NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Grapple,
                    f.HolderSizeId, f.HeldSizeId, f.VerifiedSizeException) :
                    new NativeSpatialEligibility("resolved", f.WeaponSourceSizeEligible);
                var reach = NativeSpatialResolution.WithinReach(f.DistanceFeet, f.ApplicableReachFeet);
                return size.Status != "resolved" || reach.Status != "resolved" ? null :
                    size.Eligible == true && reach.Eligible == true && f.ContactEligible &&
                    NativeGrappleResolution.OccupiedLimbs(h).All(f.FunctionalHolderLimbIds.Contains);
            }
            var before = Eligible(item.Before);
            var after = Eligible(item.After);
            if (before != true || after is null)
                return Fail("adjudication-required", "Before state must establish actual live eligibility; after facts must resolve.");
            if (after == false)
            {
                if (item.BreakEventId is null || !Claim(item.BreakEventId) || !byActor.ContainsKey(h.HolderId))
                    return Fail("evidence-required", "Each affected break requires an exact distinct receipt and holder activity.");
                due.Add((item, item.After.DistanceFeet > item.After.ApplicableReachFeet
                    ? NativeGrappleBreakCause.BeyondReach : NativeGrappleBreakCause.ExplicitEffect));
            }
            else if (item.BreakEventId is not null)
                return Fail("invalid-input", "An eligible hold must remain active.");
        }
        if (due.Count > 0 ? r.ConditionEventId is null || !Claim(r.ConditionEventId) : r.ConditionEventId is not null)
            return Fail("invalid-input", "Receive exact condition removals only for actual breaks.");

        var next = grapples;
        var changes = new List<NativeConditionOccurrenceChange>();
        foreach (var (item, cause) in due)
        {
            var hold = affected[item.HoldId];
            var activity = byActor[hold.HolderId];
            var broken = NativeGrappleResolution.Plan(next, activity,
                new(item.BreakEventId!, next.Revision, activity.Revision, hold.HolderId, hold.HeldId,
                    r.SourceId, NativeGrappleOperation.Break, hold.Id, BreakCause: cause), authority);
            if (broken.Status != "resolved" || broken.State is null || broken.Conditions is null ||
                broken.ActivityState != activity || broken.Position is not null || broken.Succeeded != true)
                return Fail(broken.Status == "resolved" ? "invalid-input" : broken.Status,
                    broken.Reason ?? "Exact no-cost relationship break rejected.");
            changes.AddRange(broken.Conditions.Select(NativeConditionOccurrenceChange.From));
            next = broken.State;
        }
        NativeConditionOccurrencePlan? received = null;
        if (changes.Count > 0)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, r.EncounterId, conditions.Revision, changes), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Exact condition removal rejected.");
            if (received.OnApply is not { Count: 0 } || received.ConcentrationEnds is not { Count: 0 })
                return Fail("receiver-required", "Additional condition lifecycle consequences require their owner.");
        }
        var revisions = new List<NativeCombatExecutionRevision> {
            new("grapples", r.EncounterId, grapples.Revision, next.Revision),
            new("conditions", r.EncounterId, conditions.Revision, received?.Snapshot?.Revision ?? conditions.Revision)
        };
        revisions.AddRange(activities.Select(a => new NativeCombatExecutionRevision("activity", a.ActorId, a.Revision, a.Revision)));
        var candidate = new NativeGrappleEligibilityPlan("ready-for-owner-commit", next, received,
            Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        return authority.CanReceiveAtomically(catalog, grapples, conditions, activities, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Physical transition and all dependent breaks must receive atomically.");
    }
}
