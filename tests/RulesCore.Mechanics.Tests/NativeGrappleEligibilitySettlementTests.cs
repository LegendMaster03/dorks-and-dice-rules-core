using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGrappleEligibilitySettlementTests
{
    private sealed class Authority(bool allow = true, bool conditions = true, bool receive = true) :
        INativeGrappleEligibilityAuthority, INativeGrappleEquipmentAuthority
    {
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativePhysicalContestRequest c) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand command, NativeConditionOccurrencePlan p) => conditions;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> a, NativeGrappleEligibilityRequest r) => allow;
        public bool Authorizes(NativeGrappleState state, NativeGrappleEquipmentUse request) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState state,
            NativeConditionOccurrenceSnapshot s, NativeCombatActivityState holder,
            NativeGrappleEquipmentLossRequest request) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> a, NativeGrappleEligibilityRequest r, NativeGrappleEligibilityPlan p) => receive;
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

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualPhysicalChangesRemoveOnlyIneligibleHoldsWithoutSpendingActivity(string policy)
    {
        var c = Catalog();
        var g = new NativeGrappleState("encounter", 2, [
            new("limb", "a", "b", "hand", true, Pin: new("pin", "grapple", 2)),
            new("size", "b", "a", "hand"),
            new("reach", "d", "a", "hand"),
            new("retained", "a", "e", "other"),
            new("unrelated", "e", "f", "hand")]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 3,
            [new("b", "condition.grappled", "limb"), new("b", "condition.pinned", "limb"),
             new("a", "condition.grappled", "size"), new("a", "condition.grappled", "reach"),
             new("e", "condition.grappled", "retained"), new("f", "condition.grappled", "unrelated")]);
        var activities = new[] { "a", "b", "d" }.Select(id =>
            NativeCombatActivityResolution.Initialize("encounter", id, policy).State!).ToArray();
        var before = new NativeGrappleEligibilityFacts("size.medium", "size.medium", 5, 5, true, ["hand", "other"]);
        var limb = new NativeGrappleEligibilityChange("limb", "e1", before,
            before with { HolderSizeId = "size.huge", FunctionalHolderLimbIds = ["other"] }, "break-limb");
        var size = new NativeGrappleEligibilityChange("size", "e2", before,
            before with { HeldSizeId = "size.huge" }, "break-size");
        var reach = new NativeGrappleEligibilityChange("reach", "e3", before,
            before with { HeldSizeId = "size.huge", VerifiedSizeException = true, ApplicableReachFeet = 2 }, "break-reach");
        var kept = new NativeGrappleEligibilityChange("retained", "e4", before,
            before with { HolderSizeId = "size.huge", FunctionalHolderLimbIds = ["other"] });
        var r = new NativeGrappleEligibilityRequest("encounter", "observe", "source", "actual-transition", "physical-evidence",
            2, 3, ["a"], [limb, size, reach, kept], "conditions");
        NativeGrappleEligibilityPlan Plan(NativeGrappleEligibilityRequest q, Authority? authority = null) =>
            NativeGrappleEligibilitySettlement.Plan(c, g, roots, activities, q, authority ?? new());
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(new[] { "retained", "unrelated" }, result.Grapples!.Holds.Select(h => h.Id));
        Assert.Equal(5, result.Grapples.Revision);
        Assert.DoesNotContain(result.Conditions!.Snapshot!.Roots, x => x.SourceOccurrenceId == "limb");
        Assert.Contains(new NativeConditionOccurrence("e", "condition.grappled", "retained"), result.Conditions.Snapshot.Roots);
        Assert.Contains(new NativeConditionOccurrence("f", "condition.grappled", "unrelated"), result.Conditions.Snapshot.Roots);
        Assert.All(activities, a => Assert.Contains(new NativeCombatExecutionRevision("activity", a.ActorId,
            a.Revision, a.Revision), result.Revisions!));
        Assert.Equal("evidence-required", Plan(r with { Changes = [limb, size, kept] }).Status);
        Assert.Equal("stale-revision", Plan(r with { ExpectedGrappleRevision = 1 }).Status);
        Assert.Equal("invalid-input", Plan(r with { Changes = [limb, size, reach, kept with { BreakEventId = "extra" }] }).Status);
        Assert.Equal("unauthorized", Plan(r, new Authority(conditions: false)).Status);
        var denied = Plan(r, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.NewReceiptIds);
        Assert.True(g.Holds[0].Pinned);
    }

    [Fact]
    public void LosingGripAndLaterRegainingAnatomyDoesNotRestoreTheOldWeaponHold()
    {
        var c = Catalog();
        var weapon = new NativeGrappleWeaponBinding("weapon", 3, "melee", "trait.equipment.skewer", ["left", "right"]);
        var g = new NativeGrappleState("encounter", 4, [
            new("weapon-hold", "holder", "target", null, Weapon: weapon),
            new("tail-hold", "holder", "other", "tail"),
            new("independent", "bystander", "target", "left")]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 2, [
            new("target", "condition.grappled", "weapon-hold"),
            new("other", "condition.grappled", "tail-hold"),
            new("target", "condition.grappled", "independent"),
            new("target", "condition.blinded", "unrelated-effect")]);
        var holder = NativeCombatActivityResolution.Initialize(
            "encounter", "holder", NativeActionBudgetExperiment.Independent).State!;
        var authority = new Authority();
        var grip = new NativeGrappleEquipmentGrip("weapon", 5, "holder", ["left", "right"]);
        // The owner reports a grip change, not an item transfer or drop.
        var loss = new NativeGrappleEquipmentLossRequest("encounter", "entry-grip", "form",
            g.Revision, roots.Revision, grip, grip with { Revision = 6, HandIds = ["left"] },
            "break-weapon-hold", "remove-weapon-roots");

        var inconsistent = roots with
        {
            Roots = [.. roots.Roots, new("wrong-target", "condition.grappled", "weapon-hold")]
        };
        var rejected = NativeGrappleEquipmentSettlement.PlanLoss(c, g, inconsistent, holder, loss, authority);
        Assert.Equal("invalid-input", rejected.Status);
        Assert.Null(rejected.Grapples);
        Assert.Null(rejected.Conditions);

        var entry = NativeGrappleEquipmentSettlement.PlanLoss(c, g, roots, holder, loss, authority);
        Assert.Equal("resolved", entry.Status);
        Assert.Equal(new[] { "tail-hold", "independent" }, entry.Grapples!.Holds.Select(h => h.Id));
        var survivingRoots = entry.Conditions!.Snapshot!;
        Assert.DoesNotContain(survivingRoots.Roots, o => o.SourceOccurrenceId == "weapon-hold");
        Assert.Contains(new NativeConditionOccurrence("target", "condition.grappled", "independent"), survivingRoots.Roots);
        Assert.Contains(new NativeConditionOccurrence("target", "condition.blinded", "unrelated-effect"), survivingRoots.Roots);

        var before = new NativeGrappleEligibilityFacts("size.medium", "size.medium", 5, 5, true, ["left", "tail"]);
        var expiry = new NativeGrappleEligibilityRequest("encounter", "observe-expiry", "form",
            "actual-expiry", "expiry-evidence", entry.Grapples.Revision, survivingRoots.Revision,
            ["holder"], [new("tail-hold", "tail-evidence", before,
                before with { FunctionalHolderLimbIds = ["left", "right", "tail"] })]);
        var reverted = NativeGrappleEligibilitySettlement.Plan(
            c, entry.Grapples, survivingRoots, [holder], expiry, authority);
        Assert.Equal("ready-for-owner-commit", reverted.Status);
        Assert.Equal(entry.Grapples, reverted.Grapples);
        Assert.Null(reverted.Conditions);
        Assert.DoesNotContain(reverted.Grapples!.Holds, h => h.Id == "weapon-hold");
        Assert.Equal(g.Revision + 1, reverted.Grapples.Revision);
    }
}
