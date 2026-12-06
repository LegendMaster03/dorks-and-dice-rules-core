using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeGrappleBoundaryState(NativeGrappleState Grapples,
    NativeConditionOccurrenceSnapshot Conditions);
public sealed record NativeGrappleBoundaryRequest(long ExpectedGrappleRevision, long ExpectedConditionRevision);
public sealed record NativeGrapplePinExpiryPlan(string Status, NativeGrappleState? Grapples = null,
    NativeConditionOccurrencePlan? Conditions = null, IReadOnlyList<string>? ExpiredHoldIds = null,
    string? ConditionReceiptId = null, string? Reason = null);

/// <summary>Receive the ordinary one-round Pin duration using the shared
/// game-world clock. No cost, no hold release, no new effect collection.
/// The actual owner verifies the live snapshots and timing and must commit
/// this candidate together with the scheduler boundary.</summary>
public static class NativeGrapplePinLifecycle
{
    private static NativeGrapplePinExpiryPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeGrapplePinExpiryPlan Plan(NativeCatalogSnapshot catalog,
        NativeGrappleBoundaryState current, NativeGrappleBoundaryRequest request,
        NativeTurnBoundaryCommand boundary, INativeEffectTimingAuthority timingAuthority,
        INativeConditionOccurrenceAuthority? conditionAuthority) =>
        PlanAtClock(catalog, current, request, boundary.EncounterId, boundary.EventId,
            boundary.ElapsedWorldSeconds, timingAuthority, conditionAuthority);

    // The non-boundary receiver uses the same duration and removal path;
    // it must independently verify the complete owner snapshot and clock.
    internal static NativeGrapplePinExpiryPlan PlanAtClock(NativeCatalogSnapshot catalog,
        NativeGrappleBoundaryState current, NativeGrappleBoundaryRequest request,
        string encounterId, string eventId, decimal elapsedWorldSeconds,
        INativeEffectTimingAuthority timingAuthority, INativeConditionOccurrenceAuthority? conditionAuthority)
    {
        if (current is not { Grapples: { } g, Conditions: { } conditions } ||
            !NativeGrappleResolution.Valid(g) || g.EncounterId != encounterId ||
            conditions.ScopeId != g.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null) || conditions.Roots.Distinct().Count() != conditions.Roots.Count)
            return Fail("invalid-input", "Exact live grapple and condition snapshots required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");
        if (request.ExpectedGrappleRevision != g.Revision || request.ExpectedConditionRevision != conditions.Revision)
            return Fail("stale-revision", "Grapple or condition owner revision changed.");
        var expected = g.Holds.SelectMany(h => h.Pinned
            ? new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id), new(h.HeldId, "condition.pinned", h.Id) }
            : new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id) }).ToHashSet();
        if (!expected.SetEquals(conditions.Roots.Where(x => x.ConditionId is "condition.grappled" or "condition.pinned")))
            return Fail("inconsistent-hold-evidence", "Live hold records and linked condition roots must agree.");
        var expired = new HashSet<string>(StringComparer.Ordinal);
        foreach (var h in g.Holds.Where(h => h.Pinned))
        {
            if (h.Pin is not { } activation)
                return Fail("evidence-required", "Pinned hold requires its actual original activation time.");
            var timing = new NativeEffectTimingOccurrence(h.Id, g.EncounterId, activation.SourceId,
                h.Id, h.HeldId, activation.EventId, activation.ActivatedAtSeconds,
                [new("pin-duration", NativeEffectCriterionKind.FixedRounds, Duration: 1)]);
            var result = NativeEffectTiming.Evaluate(timing,
                new(g.EncounterId, eventId, elapsedWorldSeconds, []), timingAuthority);
            if (result.Status is not ("retain" or "terminate"))
                return Fail(result.Status, result.Reason ?? "Pin timing unresolved.");
            if (result.Status == "terminate") expired.Add(h.Id);
        }
        if (expired.Count == 0) return new("resolved", g, ExpiredHoldIds: []);
        if (conditionAuthority is null)
            return Fail("receiver-required", "Exact linked Pin condition removal requires its owner.");
        var receipt = eventId + ":pins";
        var changes = g.Holds.Where(h => expired.Contains(h.Id))
            .Select(h => new NativeConditionOccurrenceChange(new(h.HeldId, "condition.pinned", h.Id), false)).ToArray();
        var received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
            new(receipt, g.EncounterId, conditions.Revision, changes), conditionAuthority);
        if (received.Status != "resolved" || received.Snapshot is null)
            return Fail(received.Status, received.Reason ?? "Pin expiration condition removal rejected.");
        if (received.OnApply is not { Count: 0 } || received.ConcentrationEnds is not { Count: 0 })
            return Fail("receiver-required", "Additional condition lifecycle consequences require their owner.");
        var next = g with { Revision = g.Revision + 1,
            Holds = Array.AsReadOnly(g.Holds.Select(h => expired.Contains(h.Id)
                ? h with { Pinned = false, Pin = null } : h).ToArray()) };
        return new("resolved", next, received,
            Array.AsReadOnly(expired.OrderBy(x => x, StringComparer.Ordinal).ToArray()), receipt);
    }
}
