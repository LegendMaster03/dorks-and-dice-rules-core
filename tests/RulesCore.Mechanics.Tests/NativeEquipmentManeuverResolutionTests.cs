using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEquipmentManeuverResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeEquipmentManeuverAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeEquipmentManeuverRequest c) => allow;
    }
    private static NativeCombatActivityState Activity(string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        return NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, a.EncounterId, a.ActorId,
            a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), new Authority()).State!;
    }
    private static NativeEquipmentManeuverRoll Weapon(string id, int first, int? second = null) =>
        new(id, first, second, Training: new(NativeProficiencyPlaytest.PolicyId, [new("class", 12)],
            NativeCombatAttackSourceKind.Weapon, 2, 0, NativeCombatWeaponQualification.Proficient));
    private static NativeEquipmentManeuverRequest Disarm(NativeCombatActivityState a) =>
        new("attempt", a.Revision, a.EncounterId, a.ActorId, "target", "item", "source", "sequence",
            NativeEquipmentManeuverKind.Disarm, Weapon("attacker-roll", 15), Weapon("defender-roll", 10),
            Disposition: NativeDisarmDisposition.Drop);
    private static NativeEquipmentManeuverPlan Plan(NativeCombatActivityState a, NativeEquipmentManeuverRequest c) =>
        NativeEquipmentManeuverResolution.Plan(a, c, new Authority());

    [Fact]
    public void DisarmUsesWeaponTrainingAndChangesOnlyExactPossession()
    {
        var a = Activity(); var c = Disarm(a);
        var r = Plan(a, c);
        Assert.Equal("resolved", r.Status);
        Assert.Equal(20, r.AttackTotal);
        Assert.Equal(15, r.DefenseTotal);
        Assert.Equal("item", r.Possession!.ItemOccurrenceId);
        Assert.Null(r.Possession.NewHolderId);
        Assert.Null(r.Damage);
        Assert.Equal(0, r.ActivityState!.AttackSequences[0].Remaining);
        var take = Plan(a, c with { AttackerUnarmed = true, CanTakePossession = true,
            Attack = new("unarmed", 15, null, VerifiedOtherAttackBonus: 5), Disposition = NativeDisarmDisposition.Take });
        Assert.Equal("actor", take.Possession!.NewHolderId);
        Assert.Equal("invalid-input", Plan(a, c with { Disposition = NativeDisarmDisposition.Take }).Status);
    }

    [Fact]
    public void GripGrantsCombineWithIndependentRollModeGrants()
    {
        var a = Activity(); var c = Disarm(a);
        var r = Plan(a, c with { Grip = NativeHeldItemGrip.TwoHanded, Defense = Weapon("defender-roll", 10, 18),
            Disposition = null });
        Assert.False(r.Succeeded);
        Assert.Null(r.Possession);
        Assert.Equal(0, r.ActivityState!.AttackSequences[0].Remaining);
        r = Plan(a, c with { Grip = NativeHeldItemGrip.Loose, Defense = Weapon("defender-roll", 10, 18) });
        Assert.True(r.Succeeded);
        r = Plan(a, c with { Grip = NativeHeldItemGrip.TwoHanded,
            Defense = Weapon("defender-roll", 10) with { DisadvantageGranted = true } });
        Assert.True(r.Succeeded);
    }

    [Fact]
    public void DisarmResolvesTiesAndExtremeFacesByTotalsAndRetainsSecuringGate()
    {
        var a = Activity(); var c = Disarm(a);
        var tie = Plan(a, c with { Defense = Weapon("defender-roll", 15), Disposition = null });
        Assert.Equal("resolved", tie.Status);
        Assert.False(tie.Succeeded);
        Assert.Null(tie.Possession);
        Assert.Equal(0, tie.ActivityState!.AttackSequences[0].Remaining);
        Assert.True(Plan(a, c with { Attack = Weapon("attacker-roll", 20) }).Succeeded);
        Assert.False(Plan(a, c with { Attack = Weapon("attacker-roll", 20),
            Defense = new("defender-roll", 10, null, VerifiedOtherAttackBonus: 20),
            Disposition = null }).Succeeded);
        Assert.True(Plan(a, c with { Attack = new("attacker-roll", 1, null, VerifiedOtherAttackBonus: 25) }).Succeeded);
        Assert.True(Plan(a, c with { Attack = new("attacker-roll", 15, null, VerifiedOtherAttackBonus: 20),
            Defense = Weapon("defender-roll", 20) }).Succeeded);
        Assert.False(Plan(a, c with { Defense = new("defender-roll", 1, null, VerifiedOtherAttackBonus: 25),
            Disposition = null }).Succeeded);
        Assert.True(Plan(a, c with { Attack = Weapon("attacker-roll", 19) with { CriticalThreatMinimum = 19 } }).Succeeded);
        Assert.Equal("adjudication-required", Plan(a, c with { Secured = true }).Status);
        Assert.Equal("ineligible", Plan(a, c with { TargetIsNaturalOrIntegrated = true }).Status);
        Assert.Equal("unauthorized", NativeEquipmentManeuverResolution.Plan(a, c, new Authority(false)).Status);
    }

    [Fact]
    public void SunderUsesItemAcAndSharedMitigationWithoutCreatureHp()
    {
        var a = Activity();
        var c = Disarm(a) with { Kind = NativeEquipmentManeuverKind.Sunder, Defense = null,
            Disposition = null, ObjectArmorClass = 18, ObjectDamage = new("damage", "item", 7, 20, 50, [3]) };
        var r = Plan(a, c);
        Assert.Equal("resolved", r.Status);
        Assert.Equal(7, r.Damage!.FinalDamage);
        Assert.Equal(7L, r.Damage.ExpectedObjectRevision);
        Assert.Equal("item", r.Damage.ItemOccurrenceId);
        Assert.Null(r.Possession);
        var miss = Plan(a, c with { ObjectArmorClass = 25, ObjectDamage = null });
        Assert.False(miss.Succeeded);
        Assert.Null(miss.Damage);
        Assert.Equal("invalid-input", Plan(a, c with { ObjectDamage = c.ObjectDamage! with { ObjectOccurrenceId = "other" } }).Status);
        var rounded = Plan(a, c with { ObjectDamage = c.ObjectDamage! with { IncomingDamage = 3 } });
        Assert.Equal("resolved", rounded.Status);
        Assert.Equal(0, rounded.Damage!.FinalDamage);
        Assert.Equal("critical-resolution-required", Plan(a, c with { Attack = Weapon("attacker-roll", 20) }).Status);
        Assert.Equal("resolved", Plan(a, c with { Attack = Weapon("attacker-roll", 20),
            ObjectDamage = c.ObjectDamage! with { CriticalEvidenceId = "critical" } }).Status);
    }

    private sealed class ExecutionAuthority : INativeDisarmExecutionAuthority, INativeActiveTraitRollAuthority
    {
        public Func<NativeActiveTraitRollScope, NativeActiveTraitRollEvidence?> ActiveEffects { get; set; } =
            scope => new(scope, []);
        public NativeActiveTraitRollEvidence? LoadActiveTraitRoll(NativeActiveTraitRollScope scope) => ActiveEffects(scope);
        public NativeDisarmRollPlan? History { get; set; }
        public bool Receive { get; set; } = true;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatActivityState a, NativeEquipmentManeuverRequest c) => true;
        public bool Authorizes(NativeCombatEventState e, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long revision, NativeCombatEventState e) => true;
        public bool Authorizes(NativeGrappleState g, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeGrappleState g, NativeGrappleEquipmentUse r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatActivityState holder, NativeGrappleEquipmentLossRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool AuthorizesRolls(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long mapping, long holding, long ar, long br, NativeDisarmRollRequest r) => true;
        public bool CanReceiveRollsAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long mapping, long holding, long ar, long br, NativeDisarmRollRequest r,
            NativeDisarmRollPlan p) => Receive;
        public NativeDisarmRollPlan? Load(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, NativeCombatEventState e, long mapping,
            long holding, NativeDisarmExecutionRequest r) => History;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, NativeCombatEventState e, long mapping,
            long holding, NativeDisarmExecutionRequest r, NativeDisarmExecutionPlan p) => Receive;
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
    [InlineData(NativeActionBudgetExperiment.Independent, "drop")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "drop")]
    [InlineData(NativeActionBudgetExperiment.Independent, "take")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "take")]
    [InlineData(NativeActionBudgetExperiment.Independent, "lose")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "lose")]
    [InlineData(NativeActionBudgetExperiment.Independent, "tie")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "tie")]
    public void ActualDisarmReceivesExactItemCustodyAndDependentHold(string policy, string scenario)
    {
        var c = Catalog();
        var a = Activity(policy);
        var b = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        bool win = scenario is "drop" or "take";
        bool take = scenario == "take";
        var m = Disarm(a) with { Grip = scenario == "lose" ? NativeHeldItemGrip.TwoHanded : NativeHeldItemGrip.Ordinary,
            Defense = scenario == "lose" ? Weapon("defender-roll", 10, 18) :
                Weapon("defender-roll", scenario == "tie" ? 15 : 10),
            Disposition = win ? take ? NativeDisarmDisposition.Take : NativeDisarmDisposition.Drop : null,
            AttackerUnarmed = take, CanTakePossession = take,
            Attack = take ? new("attacker-roll", 15, null, VerifiedOtherAttackBonus: 5) : Weapon("attacker-roll", 15) };
        var holding = new NativeDisarmingTargetHolding("item", "target", 7, m.Grip);
        var g = new NativeGrappleState("encounter", 0, [
            new("weapon-hold", "target", "actor", null, Weapon: new("item", 7, "profile", "trait.equipment.wrap", ["hand"])),
            new("independent", "actor", "target", "other-hand")]);
        var s = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, [
            new("actor", "condition.grappled", "weapon-hold"), new("target", "condition.grappled", "independent")]);
        var events = new NativeCombatEventState("encounter", 1, [
            new(new(m.EventId, a.ActorId, m.SourceId, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 3,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, "target", 0));
        var authority = new ExecutionAuthority();
        var roll = new NativeDisarmRollRequest(mapping, m, holding,
            new(c.RulesetId, c.Fingerprint, "actor-effects", 0, []), new(c.RulesetId, c.Fingerprint, "target-effects", 0, []),
            "opposed-roll", new("provisional", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                m.EventId, EvidenceId: "opposed-roll"), b.Revision);
        NativeDisarmRollPlan Roll(NativeDisarmRollRequest r) =>
            NativeDisarmExecution.PlanRolls(c, a, b, events, 3, 7, 0, 0, r, authority);
        authority.Receive = false;
        Assert.Null(Roll(roll).Envelope);
        authority.Receive = true;
        Assert.Equal("adjudication-required", Roll(roll with { Holding = holding with { Secured = true },
            Maneuver = m with { Secured = true } }).Status);
        NativeActiveTraitRollEvidence Active(NativeActiveTraitRollScope scope, bool alias = false)
        {
            // Opposed grants cancel without changing the original dice.
            // This fixture is restricted to the ordinary-grip tie case.
            NativeActiveTraitRollObservation Entry(string trait, string id, string? target = null) =>
                new(trait, new(id, "encounter", "feature.fixture", "source", scope.Roll.ActorId,
                    "activation", 0, [new("deadline", NativeEffectCriterionKind.FixedTime, Duration: 12)]),
                    new("encounter", scope.Roll.EventId, 6, []), RestrictedTargetId: target);
            var prefix = alias ? "alias" : scope.Roll.ActorId;
            return new(scope, [Entry("trait.equipment.sap", prefix + "-sap"),
                Entry("trait.equipment.vex", prefix + "-vex", scope.Roll.AttackTargetId)]);
        }
        if (scenario == "tie")
        {
            authority.ActiveEffects = scope => Active(scope);
            var mixed = Roll(roll);
            Assert.Equal("ready-for-owner-commit", mixed.Status);
            Assert.Equal(new[] { "actor-sap", "actor-vex" }, mixed.AttackerEffects!.ConsumedOccurrenceIds);
            Assert.Equal(new[] { "target-sap", "target-vex" }, mixed.DefenderEffects!.ConsumedOccurrenceIds);
            Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "actor-effects", 0, 1),
                mixed.Envelope!.Revisions);
            Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "target-effects", 0, 1),
                mixed.Envelope.Revisions);
            authority.ActiveEffects = scope => Active(scope, true);
            Assert.Equal("invalid-input", Roll(roll with { DefenderScope = roll.DefenderScope with
                { EffectOwnerId = "actor-effects" } }).Status);
            authority.ActiveEffects = _ => null;
            Assert.Equal("active-trait-roll-evidence-required", Roll(roll).Status);
            authority.ActiveEffects = scope => new(scope, []);
        }
        var recorded = Roll(roll);
        Assert.Equal("ready-for-owner-commit", recorded.Status);
        authority.History = recorded;
        events = recorded.Events!;
        var cp = new NativeCombatEventCommand("complete", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
            m.EventId, EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed);
        var loss = win ? new NativeGrappleEquipmentLossRequest("encounter", "possession", m.SourceId, 0, 0,
            new("item", 7, "target", ["hand"]),
            new("item", 8, take ? "actor" : null, take ? ["free-hand"] : []),
            "break-hold", "remove-condition") : null;
        var request = new NativeDisarmExecutionRequest(mapping, recorded.Maneuver!, holding, "opposed-roll", cp, 0, 0, loss);
        NativeDisarmExecutionPlan Settle(NativeDisarmExecutionRequest r, long revision = 7) =>
            NativeDisarmExecution.Plan(c, a, b, g, s, events, 3, revision, r, authority);
        Assert.Equal("stale-revision", Settle(request, 8).Status);
        Assert.Equal("duplicate-event", Settle(request with { Checkpoint = cp with { CommandId = "provisional" } }).Status);
        authority.Receive = false;
        var denied = Settle(request);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Possession);
        Assert.Null(denied.Loss);
        Assert.Null(denied.Maneuver);
        authority.Receive = true;
        var settled = Settle(request);
        Assert.Equal("ready-for-owner-commit", settled.Status);
        Assert.Equal(win, settled.Maneuver!.Succeeded);
        Assert.Equal(0, settled.Maneuver.ActivityState!.AttackSequences[0].Remaining);
        Assert.Null(settled.Maneuver.Damage);
        Assert.DoesNotContain("attacker-roll", settled.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("defender-roll", settled.Envelope.NewReceiptIds);
        Assert.DoesNotContain("opposed-roll", settled.Envelope.NewReceiptIds);
        Assert.Equal(NativeCombatEventPhase.After, settled.Events!.Stack[^1].Phase);
        if (win)
        {
            Assert.Equal(take ? "actor" : null, settled.Possession!.Change.NewHolderId);
            Assert.Equal(7L, settled.Possession.ExpectedHoldingRevision);
            Assert.Equal("independent", Assert.Single(settled.Loss!.Grapples!.Holds).Id);
            Assert.Equal("independent", Assert.Single(settled.Loss.Conditions!.Snapshot!.Roots).SourceOccurrenceId);
            Assert.Contains("break-hold", settled.Envelope.NewReceiptIds);
            Assert.Contains(settled.Envelope.Revisions, x => x == new NativeCombatExecutionRevision("holding", "item", 7, 8));
            Assert.Equal("invalid-input", Settle(request with { Loss = null }).Status);
            Assert.Equal("duplicate-event", Settle(request with { Loss = loss! with { BreakEventId = "defender-roll" } }).Status);
            Assert.Equal("invalid-input", Settle(request with { Loss = loss! with { BreakEventId = null } }).Status);
        }
        else
        {
            Assert.Null(settled.Possession);
            Assert.Null(settled.Loss);
            Assert.Contains(settled.Envelope.Revisions, x => x == new NativeCombatExecutionRevision("holding", "item", 7, 7));
        }
        Assert.Equal(2, g.Holds.Count);
    }
}
