using RulesCore.Content;

namespace RulesCore.Mechanics;

// An actual non-boundary clock observation belonging to an existing owner
// operation. The observation receipt is fresh; ClockEvidenceId references
// the verified clock/checkpoint, not a second scheduler or action payment.
internal sealed record NativeGrapplePinObservationRequest(string EncounterId,
    string EventId, string ClockEvidenceId, decimal ElapsedWorldSeconds,
    long ExpectedGrappleRevision, long ExpectedConditionRevision);

internal sealed record NativeGrapplePinObservationPlan(string Status,
    NativeGrapplePinExpiryPlan? Pins = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null,
    IReadOnlyList<string>? NewReceiptIds = null, string? Reason = null);

internal interface INativeGrapplePinObservationAuthority : INativeEffectTimingAuthority,
    INativeConditionOccurrenceAuthority
{
    // Load the complete live hold/condition scope, actual game-world clock
    // and original activation evidence (including ordinary duration), and
    // verify the non-boundary observation and fresh receipt identities.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeGrappleBoundaryState current,
        NativeGrapplePinObservationRequest request);

    // Receive this candidate with the originating operation; recheck all
    // original revisions including unchanged dependencies and claim all
    // new receipts once. No independent clock progression is implied.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeGrappleBoundaryState current,
        NativeGrapplePinObservationRequest request, NativeGrapplePinObservationPlan candidate);
}

internal static class NativeGrapplePinObservation
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeGrapplePinObservationPlan Fail(string status, string reason) =>
        new(status, Reason: reason);

    internal static NativeGrapplePinObservationPlan Plan(NativeCatalogSnapshot catalog,
        NativeGrappleBoundaryState current, NativeGrapplePinObservationRequest request,
        INativeGrapplePinObservationAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Grapples: { } g, Conditions: { } c } ||
            !NativeGrappleResolution.Valid(g) || g.EncounterId != r.EncounterId ||
            c.ScopeId != r.EncounterId || c.Revision is < 0 or long.MaxValue ||
            c.Roots is null || c.Roots.Count > 10000 ||
            c.Roots.Any(o => o is null || string.IsNullOrWhiteSpace(o.TargetId) ||
                string.IsNullOrWhiteSpace(o.ConditionId) || string.IsNullOrWhiteSpace(o.SourceOccurrenceId)) ||
            c.Roots.Distinct().Count() != c.Roots.Count ||
            !Id(r.EventId) || !Id(r.ClockEvidenceId) || r.ElapsedWorldSeconds < 0)
            return Fail("invalid-input", "Exact non-boundary observation and live hold/condition scope required.");
        if (c.RulesetId != catalog.RulesetId || c.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");
        if (g.Revision != r.ExpectedGrappleRevision || c.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Grapple or condition owner revision changed.");
        var references = g.Holds.Select(h => h.Pin?.EventId).Append(r.ClockEvidenceId);
        if (references.Contains(r.EventId, StringComparer.Ordinal) ||
            references.Contains(r.EventId + ":pins", StringComparer.Ordinal))
            return Fail("duplicate-event", "Observation receipts must not alias clock or activation evidence.");
        if (!authority.Authorizes(catalog, current, r))
            return Fail("unauthorized", "Actual observation and complete live Pin evidence not verified.");
        var expiry = NativeGrapplePinLifecycle.PlanAtClock(catalog, current,
            new(r.ExpectedGrappleRevision, r.ExpectedConditionRevision), r.EncounterId,
            r.EventId, r.ElapsedWorldSeconds, authority, authority);
        if (expiry.Status != "resolved" || expiry.Grapples is null)
            return Fail(expiry.Status, expiry.Reason ?? "Ordinary Pin expiry rejected.");
        var revisions = new NativeCombatExecutionRevision[] {
            new("grapples", g.EncounterId, g.Revision, expiry.Grapples.Revision),
            new("conditions", c.ScopeId, c.Revision, expiry.Conditions?.Snapshot?.Revision ?? c.Revision)
        };
        var receipts = expiry.ConditionReceiptId is { } receipt
            ? new[] { r.EventId, receipt } : new[] { r.EventId };
        var candidate = new NativeGrapplePinObservationPlan("ready-for-owner-commit", expiry,
            Array.AsReadOnly(revisions), Array.AsReadOnly(receipts));
        return authority.CanReceiveAtomically(catalog, current, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Clock observation and all due Pin removals must be received atomically.");
    }
}
