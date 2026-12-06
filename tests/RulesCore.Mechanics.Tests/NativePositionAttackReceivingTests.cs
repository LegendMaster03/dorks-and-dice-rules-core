using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativePositionAttackReceivingTests
{
    private sealed class Authority(NativePositionAttackGeometry? geometry, bool receive = true,
        bool authorize = true) : INativePositionMissAuthority, INativeCombatAttackAuthority, INativeCombatActivityAuthority
    {
        public NativePositionAttackGeometry? Load(NativeCatalogSnapshot c, NativePositionAttackRequest r) => geometry;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool AuthorizesMiss(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativePositionMissRequest r,
            NativePositionAttackGeometry g) => authorize;
        public bool CanReceiveMissAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativePositionMissRequest r,
            NativePositionMissPlan p) => receive;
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
    private static NativeVerifiedCombatAttackRequest Attack(NativeCatalogSnapshot c) =>
        new("encounter", "attack", "actor", "target", "weapon", c.RulesetId, c.Fingerprint,
            "melee", "size.medium", "size.medium", new(NativeProficiencyPlaytest.PolicyId, [],
                NativeCombatAttackSourceKind.Weapon, 6, 0, NativeCombatWeaponQualification.Proficient),
            15, null, NativeDefenseProfile.Touch, new Dictionary<string, int>());
    private static NativePositionAttackGeometry Geometry() =>
        new("encounter", "attack", "actor", "target", "weapon", "positions", 5, "geometry",
            "selected", true, true, NativeCoverDegree.ThreeQuarters, true, true, false, false,
            5, 5, true, [new(new("ally", "target", 5, 5, true, "reach-ally"), true, "opposite"),
                new(new("ally-2", "target", 10, 10, true, "reach-ally-2"), true, "opposite-2")]);

    [Fact]
    public void PositionProjectionUsesActualReachPerceptionCoverAndSingleFlankBonus()
    {
        var c = Catalog();
        var attack = Attack(c);
        var request = new NativePositionAttackRequest(attack, "positions", 5, "selected");
        var geometry = Geometry();
        NativePositionAttackPlan Plan(NativePositionAttackGeometry? g, NativePositionAttackRequest? r = null) =>
            NativePositionAttackReceiving.Plan(c, r ?? request, new Authority(g));
        var resolved = Plan(geometry);
        Assert.Equal("resolved", resolved.Status);
        var projected = attack with { PositionFacts = resolved.PositionFacts };
        var defense = NativePositionDefense.Resolve(projected);
        Assert.Equal(5, defense.CoverBonus);
        Assert.Equal(2, defense.FlankBonus);
        Assert.Equal(0, NativePositionDefense.Resolve(attack with { PositionFacts = Plan(geometry with {
            Flanks = [geometry.Flanks![0] with { AllyThreat = geometry.Flanks[0].AllyThreat with { DistanceFeet = 6 } }]
        }).PositionFacts }).FlankBonus);
        Assert.Equal("total-cover", Plan(geometry with { EffectiveCover = NativeCoverDegree.Total }).Status);
        Assert.Equal("ineligible", Plan(geometry with { MeleeDistanceFeet = 6 }).Status);
        Assert.Equal("stale-revision", Plan(geometry with { PositionRevision = 6 }).Status);
        Assert.Equal("invalid-input", Plan(geometry with { SourceId = "other" }).Status);
        Assert.Equal("evidence-required", Plan(null).Status);
        Assert.Equal("evidence-required", Plan(geometry with { Flanks = null }).Status);
        Assert.Equal("invalid-input", Plan(geometry, request with { Attack = attack with {
            PositionFacts = new(QualifyingFlank: false) } }).Status);
        var ranged = request with { Attack = attack with { AttackKind = "ranged" } };
        var range = new NativePositionRange(35, 30, 60, [new("enemy", "actor", 5, 5, true, "threat")]);
        var facts = geometry with { MeleeDistanceFeet = null, ApplicableMeleeReachFeet = null,
            AttackerMeaningfullyThreatens = null, Flanks = null, Range = range,
            DefenderPerceivesAttacker = false };
        var rangedProjection = Plan(facts, ranged);
        Assert.Equal("resolved", rangedProjection.Status);
        defense = NativePositionDefense.Resolve(ranged.Attack with { PositionFacts = rangedProjection.PositionFacts });
        Assert.True(defense.AttackerDisadvantage);
        Assert.True(defense.AttackerAdvantage);
        Assert.Equal(0, defense.FlankBonus);
        Assert.Equal("ineligible", Plan(facts with { Range = range with { DistanceFeet = 61 } }, ranged).Status);
        var suppressed = Plan(facts with { Range = range with { DistanceFeet = 20,
            CloseRangeSuppressionGrantId = "verified-grant" } }, ranged);
        Assert.False(NativePositionDefense.Resolve(ranged.Attack with { PositionFacts = suppressed.PositionFacts }).AttackerDisadvantage);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualPaidWrongGuessCompletesWithoutHitRegardlessOfRecordedFace(string policy)
    {
        var c = Catalog();
        var geometry = Geometry() with { TargetLocationKnown = false, TargetOccupiesSelectedLocation = false,
            AttackerPerceivesTarget = false, Flanks = [] };
        var auth = new Authority(geometry);
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, "encounter", "actor", "turn",
            "initiative", NativeCombatActivityKind.StartTurn), auth).State!;
        a = NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, "encounter", "actor", "turn",
            "attack-action", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), auth).State!;
        a = NativeCombatActivityResolution.Plan(a, new("attack", a.Revision, "encounter", "actor", "turn",
            "weapon", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: "sequence"), auth).State!;
        Assert.False(a.PrimaryActionAvailable);
        Assert.Equal(0, Assert.Single(a.AttackSequences).Remaining);
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        e = NativeCombatEventResolution.Plan(e, new("open", e.Revision, "encounter", NativeCombatEventOperation.Open,
            "attack", new("attack", "actor", "weapon", NativeCombatEventKind.Activity, "opening")), auth).State!;
        e = NativeCombatEventResolution.Plan(e, new("roll", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
            "attack", EvidenceId: "historical-roll"), auth).State!;
        var attack = Attack(c) with { FirstDie = 20 };
        var r = new NativePositionMissRequest(new(attack, "positions", 5, "selected"), a.Revision, b.Revision,
            "paid-slot", new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "attack", EvidenceId: "location-miss", Outcome: NativeCombatEventOutcome.Completed), "historical-roll");
        NativePositionMissPlan Plan(NativePositionMissRequest request, Authority? authority = null,
            NativeCombatEventState? current = null) => NativePositionMissReceiving.Plan(c, a, b, current ?? e,
                request, authority ?? auth);
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal("paid-slot", result.ConsumedEntitlementReceiptId);
        Assert.Equal(NativeCombatEventOutcome.Completed, result.Events!.Stack[^1].Outcome);
        Assert.DoesNotContain("historical-roll", result.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("paid-slot", result.Envelope.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("activity", "actor", a.Revision, a.Revision),
            result.Envelope.Revisions);
        Assert.Equal("ineligible", Plan(r, new Authority(Geometry())).Status);
        Assert.Equal("stale-revision", Plan(r with { ExpectedAttackerRevision = a.Revision - 1 }).Status);
        Assert.Equal("invalid-timing", Plan(r with { HistoricalRollReceiptId = "other" }).Status);
        Assert.Equal("duplicate-event", Plan(r with { Completion = r.Completion with { EvidenceId = "historical-roll" } }).Status);
        Assert.Equal("unauthorized", Plan(r, new Authority(geometry, authorize: false)).Status);
        var denied = Plan(r, new Authority(geometry, receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Events);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.ConsumedEntitlementReceiptId);
        Assert.Equal("invalid-timing", Plan(r with { Completion = r.Completion with {
            ExpectedRevision = result.Events.Revision } }, current: result.Events).Status);
    }
}
