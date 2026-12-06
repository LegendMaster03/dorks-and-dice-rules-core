using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGrapplePinObservationTests
{
    private sealed class Authority(bool observation = true, bool timing = true,
        bool conditions = true, bool receive = true) : INativeGrapplePinObservationAuthority
    {
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => timing;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand command, NativeConditionOccurrencePlan p) => conditions;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState s,
            NativeGrapplePinObservationRequest r) => observation;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeGrappleBoundaryState s,
            NativeGrapplePinObservationRequest r, NativeGrapplePinObservationPlan p) => receive;
    }

    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog not found.");
    }

    [Fact]
    public void NonBoundaryClockExpiresOnlyDuePinAndPreservesIndependentHolds()
    {
        var catalog = Catalog();
        var g = new NativeGrappleState("encounter", 2, [
            new("due", "a", "held", "hand", true, Pin: new("pin-a", "grapple", 54)),
            new("later", "b", "held", "hand", true, Pin: new("pin-b", "grapple", 55)),
            new("ordinary", "c", "held", "hand")]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 3,
            [new("held", "condition.grappled", "due"), new("held", "condition.pinned", "due"),
             new("held", "condition.grappled", "later"), new("held", "condition.pinned", "later"),
             new("held", "condition.grappled", "ordinary"), new("held", "condition.prone", "independent")]);
        var state = new NativeGrappleBoundaryState(g, roots);
        var request = new NativeGrapplePinObservationRequest("encounter", "observation", "clock", 60, 2, 3);
        NativeGrapplePinObservationPlan Plan(NativeGrapplePinObservationRequest r, Authority? a = null,
            NativeGrappleBoundaryState? s = null) =>
            NativeGrapplePinObservation.Plan(catalog, s ?? state, r, a ?? new());
        var early = Plan(request with { ElapsedWorldSeconds = 59.99m });
        Assert.Equal("ready-for-owner-commit", early.Status);
        Assert.Same(g, early.Pins!.Grapples);
        Assert.Empty(early.Pins.ExpiredHoldIds!);
        Assert.Equal("observation", Assert.Single(early.NewReceiptIds!));
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal("due", Assert.Single(result.Pins!.ExpiredHoldIds!));
        var next = result.Pins.Grapples!;
        Assert.Equal(3, next.Holds.Count);
        Assert.False(next.Holds[0].Pinned);
        Assert.Null(next.Holds[0].Pin);
        Assert.True(next.Holds[1].Pinned);
        Assert.Equal(g.Holds[2], next.Holds[2]);
        Assert.Equal(roots.Roots.Where(o => o != new NativeConditionOccurrence("held", "condition.pinned", "due"))
                .OrderBy(o => o.TargetId, StringComparer.Ordinal).ThenBy(o => o.ConditionId, StringComparer.Ordinal)
                .ThenBy(o => o.SourceOccurrenceId, StringComparer.Ordinal),
            result.Pins.Conditions!.Snapshot!.Roots);
        Assert.Contains(new NativeCombatExecutionRevision("grapples", "encounter", 2, 3), result.Revisions!);
        Assert.Contains(new NativeCombatExecutionRevision("conditions", "encounter", 3, 4), result.Revisions!);
        Assert.Contains("observation:pins", result.NewReceiptIds!);
        Assert.Equal("stale-revision", Plan(request, s: new(next, result.Pins.Conditions.Snapshot!)).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedConditionRevision = 1 }).Status);
        Assert.Equal("duplicate-event", Plan(request with { EventId = "pin-a" }).Status);
        Assert.Equal("duplicate-event", Plan(request with { ClockEvidenceId = "observation:pins" }).Status);
        Assert.Equal("invalid-input", Plan(request with { EncounterId = "other" }).Status);
        Assert.Equal("evidence-required", Plan(request, s: state with { Grapples = g with {
            Holds = [g.Holds[0] with { Pin = null }, g.Holds[1], g.Holds[2]] } }).Status);
        Assert.Equal("inconsistent-hold-evidence", Plan(request, s: state with { Conditions = roots with {
            Roots = roots.Roots.Where(o => o.SourceOccurrenceId != "due").ToArray() } }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(observation: false)).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(timing: false)).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(conditions: false)).Status);
        var denied = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Pins);
        Assert.Null(denied.Revisions);
        Assert.Null(denied.NewReceiptIds);
        Assert.True(g.Holds[0].Pinned);
    }
}
