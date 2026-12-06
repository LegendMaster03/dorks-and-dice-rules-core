using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMountedSupportLossTests
{
    private sealed class Authority(bool receive = true, bool allow = true) : INativeMountedSupportLossAuthority
    {
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => allow;
        public bool Authorizes(NativePhysicalContestRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => allow;
        public bool Authorizes(NativeBraceState s, NativeCombatActivityState a, NativeBraceCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
        public bool AuthorizesSupportLoss(NativeCatalogSnapshot c, NativeMountedState m, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a, long position,
            NativeMountedSupportLossRequest r) => allow;
        public bool CanReceiveSupportLossAtomically(NativeCatalogSnapshot c, NativeMountedState m, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a, long position,
            NativeMountedSupportLossRequest r, NativeMountedSupportLossPlan p) => receive;
    }
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualSupportLossRetainsOtherRidersAndSettlesBraceAndHoldWithoutActivityDebit(string policy)
    {
        var c = Catalog();
        var mounted = new NativeMountedState("encounter", 3, [
            new("lost", "rider", "mount", NativeMountType.Unwilling),
            new("retained", "other", "mount", NativeMountType.Controlled)]);
        var g = new NativeGrappleState("encounter", 4, [
            new("hold", "rider", "mount", "hand", true, Pin: new("pin", "grapple", 0))]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 6,
            [new("mount", "condition.grappled", "hold"), new("mount", "condition.pinned", "hold")]);
        var activities = new[] { "mount", "rider", "other" }.Select(id =>
            NativeCombatActivityResolution.Initialize("encounter", id, policy).State!).ToArray();
        var rider = activities.Single(a => a.ActorId == "rider");
        var brace = new NativeBraceState("encounter", "rider", 2,
            new("brace", "brace-source", "mount", NativeBraceSupportKind.Creature, 0,
                new("rider", "next", NativeEffectBoundaryPhase.Start)));
        var observation = new NativeMountedSupportObservation("lost", "rider", "mount",
            "rider-path", true, true, "completed-fall");
        var retained = new NativeMountedSupportObservation("retained", "other", "mount", "other-path", false, false);
        var departure = new NativeMountedSupportBrace(brace,
            new("brace-depart", 2, rider.Revision, "brace-source", NativeBraceOperation.Observe,
                Observation: new("encounter", "brace-depart", 1,
                    [new("brace-left-support", NativeEffectCriterionState.Satisfied, "rider-path"),
                     new("brace-next-start", NativeEffectCriterionState.Unsatisfied, "boundary", brace.Occurrence!.Deadline),
                     new("brace-incapacitated", NativeEffectCriterionState.Unsatisfied, "condition")])), "rider-path");
        var r = new NativeMountedSupportLossRequest("encounter", "receive-support", "source", "transition", "transition-evidence",
            "positions", 8, 3, 4, 6, ["mount", "rider"], ["rider"],
            [observation, retained], [new("hold", 5, 5, 10, 5, "reach", "break")],
            "remove-condition", [departure]);
        NativeMountedSupportLossPlan Plan(NativeMountedSupportLossRequest q, Authority? a = null) =>
            NativeMountedSupportLoss.Plan(c, mounted, g, roots, activities, 8, q, a ?? new());
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal("retained", Assert.Single(result.Mounted!.Relationships).Id);
        Assert.Empty(result.Grapples!.Holds);
        Assert.Empty(result.Conditions!.Snapshot!.Roots);
        Assert.Null(Assert.Single(result.Braces!).Occurrence);
        Assert.All(activities, a => Assert.Contains(new NativeCombatExecutionRevision("activity",
            a.ActorId, a.Revision, a.Revision), result.Revisions!));
        Assert.DoesNotContain("completed-fall", result.NewReceiptIds!);
        Assert.Contains("brace-depart", result.NewReceiptIds!);
        Assert.Contains("break", result.NewReceiptIds!);
        var pending = Plan(r with { Observations = [observation with { CompletedLandingReceiptId = null,
            PendingConsequence = new("verified-fall", "support-source") }, retained] });
        Assert.Equal("receiver-required", pending.Status);
        var handoff = Assert.Single(pending.PendingConsequences!);
        Assert.Equal("verified-fall", handoff.ProcedureId);
        Assert.Equal("lost", handoff.RelationshipId);
        Assert.Equal("rider-path", handoff.EvidenceId);
        Assert.Null(pending.Mounted);
        Assert.Null(pending.NewReceiptIds);
        Assert.Equal("evidence-required", Plan(r with { Observations = [observation] }).Status);
        Assert.Equal("stale-revision", Plan(r with { ExpectedMountedRevision = 2 }).Status);
        Assert.Equal("evidence-required", Plan(r with { ActuallyMovedActorIds = [] }).Status);
        Assert.Equal("unauthorized", Plan(r, new Authority(allow: false)).Status);
        var refused = Plan(r, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Mounted);
        Assert.Null(refused.Grapples);
        Assert.Null(refused.Braces);
        Assert.Null(refused.NewReceiptIds);
        Assert.Equal(2, mounted.Relationships.Count);
    }
}
