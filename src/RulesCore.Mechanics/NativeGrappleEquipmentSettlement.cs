using RulesCore.Content;

namespace RulesCore.Mechanics;

// Owner-facing eligibility check. The actual action owner supplies every
// required hand/limb and holding, and binds this check to its own receipt.
// No independent permission to attack, stow, reload or use an item.
internal sealed record NativeGrappleEquipmentUse(string EncounterId, string EventId,
    string ActorId, long ExpectedGrappleRevision, IReadOnlyList<string> HoldingIds,
    IReadOnlyList<string> LimbIds);

// An observed involuntary transition of one exact holding, not a request
// to release/stow it. Empty hands means no longer gripped. A changed
// revision alone is not evidence of loss of the weapon or required grip.
internal sealed record NativeGrappleEquipmentGrip(string HoldingId, long Revision,
    string? HolderId, IReadOnlyList<string> HandIds);
internal sealed record NativeGrappleEquipmentLossRequest(string EncounterId, string EventId,
    string SourceId, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    NativeGrappleEquipmentGrip Before, NativeGrappleEquipmentGrip After,
    string? BreakEventId = null, string? ConditionEventId = null);

internal interface INativeGrappleEquipmentAuthority : INativeGrappleAuthority,
    INativeConditionOccurrenceAuthority
{
    // Verify exact live relationship snapshot and the complete occupied
    // limb/equipment requirements for the owning action. Commit the action
    // against the same revision or reevaluate; no trusted-client bypass.
    bool Authorizes(NativeGrappleState state, NativeGrappleEquipmentUse request);

    // Verify actual involuntary equipment/anatomy transition, before/after
    // owner, gripping hands and monotonic revision; exact source and event,
    // current activity, complete hold/condition roots and non-replay.
    // This must not authorize voluntary stowing or reuse of occupied gear.
    // Commit the actual holding transition and dependent break together.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeGrappleState state,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatActivityState holder,
        NativeGrappleEquipmentLossRequest request);
}
internal sealed record NativeGrappleEquipmentUsePlan(string Status,
    IReadOnlyList<string>? BlockingHoldIds = null, string? Reason = null);
internal sealed record NativeGrappleEquipmentLossPlan(string Status,
    NativeGrappleState? Grapples = null, NativeConditionOccurrencePlan? Conditions = null,
    string? BreakReceiptId = null, string? Reason = null);

internal static class NativeGrappleEquipmentSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static bool Ids(IReadOnlyList<string>? ids) => ids is not null && ids.Count <= 100 &&
        ids.All(Id) && ids.Distinct(StringComparer.Ordinal).Count() == ids.Count;
    private static bool ValidGrip(NativeGrappleEquipmentGrip? g) => g is not null &&
        Id(g.HoldingId) && g.Revision >= 0 && (g.HolderId is null || Id(g.HolderId)) &&
        Ids(g.HandIds) && (g.HolderId is not null || g.HandIds.Count == 0);

    internal static NativeGrappleEquipmentUsePlan CheckUse(NativeGrappleState state,
        NativeGrappleEquipmentUse request, INativeGrappleEquipmentAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeGrappleResolution.Valid(state) || r.EncounterId != state.EncounterId ||
            !Id(r.ActorId) || !Id(r.EventId) || !Ids(r.HoldingIds) || !Ids(r.LimbIds) ||
            r.HoldingIds.Count + r.LimbIds.Count == 0)
            return new("invalid-input", Reason: "Exact current action equipment and limb requirements needed.");
        if (r.ExpectedGrappleRevision != state.Revision)
            return new("stale-revision", Reason: "Current relationship state changed.");
        if (!authority.Authorizes(state, r))
            return new("unauthorized", Reason: "Actual action and complete occupation evidence not verified.");
        var blocked = state.Holds.Where(h => h.HolderId == r.ActorId &&
            (h.Weapon is { } w && r.HoldingIds.Contains(w.HoldingId, StringComparer.Ordinal) ||
             NativeGrappleResolution.OccupiedLimbs(h).Intersect(r.LimbIds, StringComparer.Ordinal).Any()))
            .Select(h => h.Id).ToArray();
        return blocked.Length == 0 ? new("resolved", []) :
            new("unavailable", Array.AsReadOnly(blocked), "Release the occupied hold before unrelated use.");
    }

    internal static NativeGrappleEquipmentLossPlan PlanLoss(NativeCatalogSnapshot catalog,
        NativeGrappleState state, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatActivityState holder, NativeGrappleEquipmentLossRequest request,
        INativeGrappleEquipmentAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeGrappleEquipmentLossPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeGrappleResolution.Valid(state) || !NativeCombatActivityResolution.Valid(holder) ||
            r.EncounterId != state.EncounterId || holder.EncounterId != state.EncounterId ||
            conditions.ScopeId != state.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || !Id(x.TargetId) || !Id(x.ConditionId) || !Id(x.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            !Id(r.EventId) || !Id(r.SourceId) || !ValidGrip(r.Before) || !ValidGrip(r.After) ||
            r.Before.HolderId != holder.ActorId || r.Before.HoldingId != r.After.HoldingId ||
            r.After.Revision <= r.Before.Revision)
            return Fail("invalid-input", "Exact involuntary holding transition and current encounter evidence required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (state.Revision != r.ExpectedGrappleRevision || conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Relationship or condition state changed.");
        var hold = state.Holds.SingleOrDefault(h => h.HolderId == holder.ActorId &&
            h.Weapon?.HoldingId == r.Before.HoldingId);
        if (hold?.Weapon is { } weapon && (r.Before.Revision < weapon.HoldingRevision ||
            !weapon.HandIds.All(hand => r.Before.HandIds.Contains(hand, StringComparer.Ordinal))))
            return Fail("invalid-input", "Before state must retain the exact established holding and required grip.");
        bool due = hold?.Weapon is { } bound && (r.After.HolderId != holder.ActorId ||
            !bound.HandIds.All(hand => r.After.HandIds.Contains(hand, StringComparer.Ordinal)));
        if (due ? !Id(r.BreakEventId) || !Id(r.ConditionEventId) ||
            new[] { r.EventId, r.BreakEventId, r.ConditionEventId }.Distinct(StringComparer.Ordinal).Count() != 3
            : r.BreakEventId is not null || r.ConditionEventId is not null)
            return Fail("invalid-input", "Receive exactly the due break and distinct condition receipts.");
        // Both physical-transition receivers need the same exact hold roots.
        // Checking only the expected targets would allow a stale extra root
        // for a hold to survive the transaction and keep a target Grappled.
        var expectedRoots = state.Holds.SelectMany(h => h.Pinned
            ? new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id),
                new(h.HeldId, "condition.pinned", h.Id) }
            : new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id) }).ToHashSet();
        if (!expectedRoots.SetEquals(conditions.Roots.Where(
                root => root.ConditionId is "condition.grappled" or "condition.pinned")))
            return Fail("invalid-input", "Current hold and exact condition roots disagree.");
        if (!authority.Authorizes(catalog, state, conditions, holder, r))
            return Fail("unauthorized", "Actual equipment transition and complete consequences not verified.");
        if (!due)
            return new("resolved", state);

        var broken = NativeGrappleResolution.Plan(state, holder,
            new(r.BreakEventId!, state.Revision, holder.Revision, holder.ActorId, hold!.HeldId,
                r.SourceId, NativeGrappleOperation.Break, hold.Id,
                BreakCause: NativeGrappleBreakCause.ExplicitEffect), authority);
        if (broken.Status != "resolved" || broken.State is null || broken.Conditions is null ||
            broken.ActivityState != holder || broken.Position is not null || broken.Succeeded != true)
            return Fail(broken.Status == "resolved" ? "invalid-input" : broken.Status,
                broken.Reason ?? "Automatic break rejected.");
        var changes = broken.Conditions.Select(NativeConditionOccurrenceChange.From).ToArray();
        var received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
            new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision, changes), authority);
        if (received.Status != "resolved" || received.Snapshot is null)
            return Fail(received.Status, received.Reason ?? "Exact hold condition removal rejected.");
        return new("resolved", broken.State, received, r.BreakEventId);
    }
}
