using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeFeintResolutionTests
{
    private sealed class Authority(bool allow = true, bool hasGrant = true) : INativeFeintAuthority
    {
        public bool Authorizes(NativeFeintState s, NativeCombatActivityState a, NativeFeintCommand c) => allow;
        public NativeFeintCapabilityGrant? LoadCapability(NativeFeintState s, NativeCombatActivityState a,
            NativeFeintCommand c) => hasGrant ? Grant(s, a, c) : null;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
    }
    private static NativeFeintCapabilityGrant Grant(NativeFeintState s, NativeCombatActivityState a,
        NativeFeintCommand c) => new("fixture-acquired-feint", s.EncounterId, a.ActorId, c.TargetId,
            c.SourceId, c.EventId, s.Revision, a.Revision);

    [Fact]
    public void OrdinaryDeceptionCheckWithoutAcquiredFeintDoesNotAuthorizeAttempt()
    {
        var a = Activity();
        var s = NativeFeintResolution.Initialize("encounter", "actor");
        var denied = NativeFeintResolution.Plan(s, a, Attempt(s, a), new Authority(hasGrant: false));
        Assert.Equal("ineligible", denied.Status);
        Assert.Null(denied.State);
        Assert.Null(denied.ActivityState);
    }

    private static NativeCombatActivityState Activity(string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        return NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, a.EncounterId, a.ActorId,
            a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: [new("extra", 3)]), new Authority()).State!;
    }
    private static NativeFeintCommand Attempt(NativeFeintState s, NativeCombatActivityState a) =>
        new("feint-" + s.Revision, s.Revision, a.Revision, "feint-source", "target", NativeFeintOperation.Attempt,
            new("deception", 15, "insight", 10, "sequence", 0,
                new("actor", "next-turn", NativeEffectBoundaryPhase.End)));
    private static NativeFeintPlan Plan(NativeFeintState s, NativeCombatActivityState a, NativeFeintCommand c) =>
        NativeFeintResolution.Plan(s, a, c, new Authority());
    private static NativeEffectTimingObservation Timing(NativeFeintOccurrence o, bool expired) =>
        new("encounter", "observation", 1,
            [new("feint-next-end", expired ? NativeEffectCriterionState.Satisfied : NativeEffectCriterionState.Unsatisfied,
                "boundary-evidence", o.Deadline)]);

    [Fact]
    public void SuccessAndFailureConsumeOneAttackButTieIsUnresolved()
    {
        var s = NativeFeintResolution.Initialize("encounter", "actor"); var a = Activity();
        var c = Attempt(s, a);
        var r = Plan(s, a, c);
        Assert.True(r.Succeeded);
        Assert.Single(r.State!.Occurrences);
        Assert.Equal(2, r.ActivityState!.AttackSequences[0].Remaining);
        r = Plan(s, a, c with { Attempt = c.Attempt! with { DeceptionTotal = 5 } });
        Assert.False(r.Succeeded);
        Assert.Empty(r.State!.Occurrences);
        Assert.Equal(2, r.ActivityState!.AttackSequences[0].Remaining);
        Assert.Equal("adjudication-required", Plan(s, a, c with { Attempt = c.Attempt! with { DeceptionTotal = 10 } }).Status);
        Assert.Equal("unauthorized", NativeFeintResolution.Plan(s, a, c, new Authority(false)).Status);
    }

    [Fact]
    public void RepeatedFeintIsUnresolvedAndExactFirstMeleeAttemptConsumesOccurrence()
    {
        var s = NativeFeintResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = Plan(s, a, Attempt(s, a)); s = r.State!; a = r.ActivityState!;
        Assert.Equal("adjudication-required", Plan(s, a, Attempt(s, a)).Status);
        var o = Assert.Single(s.Occurrences);
        var c = new NativeFeintCommand("consume", s.Revision, a.Revision, o.SourceId, o.TargetId,
            NativeFeintOperation.Consume, OccurrenceId: o.Id, Timing: Timing(o, false),
            AttackEventId: "melee-attack", AttackKind: "melee");
        Assert.Equal("invalid-input", Plan(s, a, c with { AttackKind = "ranged" }).Status);
        Assert.Equal("unavailable", Plan(s, a, c with { TargetId = "other" }).Status);
        r = Plan(s, a, c);
        Assert.Equal("resolved", r.Status);
        Assert.Empty(r.State!.Occurrences);
        Assert.Equal("melee-attack", r.AttackGrant!.AttackEventId);
        Assert.Equal(a, r.ActivityState);
        Assert.Equal("unavailable", Plan(r.State!, a, c with { ExpectedRevision = r.State!.Revision }).Status);
    }

    [Fact]
    public void ExactNextEndExpiresAndMissingEvidenceDoesNotAuthorizeAttack()
    {
        var s = NativeFeintResolution.Initialize("encounter", "actor"); var a = Activity();
        var r = Plan(s, a, Attempt(s, a)); s = r.State!; a = r.ActivityState!;
        var o = Assert.Single(s.Occurrences);
        var expire = new NativeFeintCommand("expire", s.Revision, a.Revision, o.SourceId, o.TargetId,
            NativeFeintOperation.Expire, OccurrenceId: o.Id, Timing: Timing(o, true));
        Assert.Equal("not-expired", Plan(s, a, expire with { Timing = Timing(o, false) }).Status);
        Assert.Equal("evidence-required", Plan(s, a, expire with { Timing = Timing(o, false) with { Facts = [] } }).Status);
        r = Plan(s, a, expire);
        Assert.Empty(r.State!.Occurrences);
        Assert.Null(r.AttackGrant);
    }

    private sealed class ExecutionAuthority : INativeFeintExecutionAuthority
    {
        public NativeFeintChecksPlan? History { get; set; }
        public bool Receive { get; set; } = true;
        public bool Authorizes(NativeFeintState s, NativeCombatActivityState a, NativeFeintCommand c) => true;
        public NativeFeintCapabilityGrant? LoadCapability(NativeFeintState s, NativeCombatActivityState a,
            NativeFeintCommand c) => Grant(s, a, c);
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCombatEventState e, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long revision, NativeCombatTimedRollRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => true;
        public bool AuthorizesChecks(NativeCatalogSnapshot c, NativeFeintState f, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, long ar, long br, NativeFeintChecksRequest r) => true;
        public bool CanReceiveChecksAtomically(NativeCatalogSnapshot c, NativeFeintState f, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, long ar, long br, NativeFeintChecksRequest r,
            NativeFeintChecksPlan p) => Receive;
        public NativeFeintChecksPlan? Load(NativeCatalogSnapshot c, NativeFeintState f, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeFeintAttemptExecutionRequest r) => History;
        public bool CanReceiveAttemptAtomically(NativeCatalogSnapshot c, NativeFeintState f, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, NativeFeintAttemptExecutionRequest r,
            NativeFeintExecutionPlan p) => Receive;
        public bool AuthorizesAttack(NativeCatalogSnapshot c, NativeFeintState f, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, long rev, NativeFeintAttackExecutionRequest r) => true;
        public bool CanReceiveAttackAtomically(NativeCatalogSnapshot c, NativeFeintState f, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long mapping, long rev, NativeFeintAttackExecutionRequest r,
            NativeFeintExecutionPlan p) => Receive;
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
    [InlineData(NativeActionBudgetExperiment.Independent, 15, 15)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 15, 2)]
    [InlineData(NativeActionBudgetExperiment.Independent, 5, 0)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 5, 0)]
    [InlineData(NativeActionBudgetExperiment.Independent, 10, 0)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, 10, 0)]
    public void ActualOpposedSkillsAndFirstMeleeRollReceiveFeintExactlyOnce(string policy, int total, int attackDie)
    {
        var c = Catalog();
        var a = Activity(policy);
        var b = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var f = NativeFeintResolution.Initialize("encounter", "actor");
        var attempt = Attempt(f, a) with { Attempt = Attempt(f, a).Attempt! with { DeceptionTotal = total } };
        var e = new NativeCombatEventState("encounter", 1,
            [new(new(attempt.EventId, a.ActorId, attempt.SourceId, NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, "target", 0));
        var authority = new ExecutionAuthority();
        var checks = new NativeFeintChecksRequest(mapping, attempt,
            new(c.RulesetId, c.Fingerprint, "actor-effects", 0, []), new(c.RulesetId, c.Fingerprint, "target-effects", 0, []),
            new("actor", "charisma", total - 2, null, []), new("target", "wisdom", 8, null, []), 2, 2, "opposed-roll",
            new("provisional", e.Revision, "encounter", NativeCombatEventOperation.Provisional, attempt.EventId,
                EvidenceId: "opposed-roll"), b.Revision);
        NativeFeintChecksPlan Check(NativeFeintChecksRequest r) =>
            NativeFeintExecution.PlanChecks(c, f, a, b, e, 4, 0, 0, r, authority);
        Assert.Equal("invalid-input", Check(checks with { InsightModifier = 3 }).Status);
        authority.Receive = false;
        Assert.Null(Check(checks).Envelope);
        authority.Receive = true;
        var rolled = Check(checks);
        Assert.Equal("ready-for-owner-commit", rolled.Status);
        Assert.Contains("deception", rolled.Envelope!.NewReceiptIds);
        Assert.Contains("insight", rolled.Envelope.NewReceiptIds);
        authority.History = rolled;
        e = rolled.Events!;
        var r = new NativeFeintAttemptExecutionRequest(mapping, attempt, "opposed-roll",
            new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, attempt.EventId,
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed));
        NativeFeintExecutionPlan Settle(NativeFeintAttemptExecutionRequest request) =>
            NativeFeintExecution.PlanAttempt(c, f, a, b, e, 4, request, authority);
        if (total == 10)
        {
            Assert.Equal("adjudication-required", Settle(r).Status);
            Assert.Null(Settle(r).Envelope);
            Assert.Equal(3, a.AttackSequences[0].Remaining);
            return;
        }
        Assert.Equal("duplicate-event", Settle(r with { Checkpoint = r.Checkpoint with { CommandId = "insight" } }).Status);
        authority.Receive = false;
        Assert.Null(Settle(r).Feint);
        authority.Receive = true;
        var settled = Settle(r);
        Assert.Equal("ready-for-owner-commit", settled.Status);
        Assert.Equal(total > 10, settled.Feint!.Succeeded);
        Assert.Equal(2, settled.Feint.ActivityState!.AttackSequences[0].Remaining);
        Assert.DoesNotContain("deception", settled.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("insight", settled.Envelope.NewReceiptIds);
        if (total < 10)
        {
            Assert.Empty(settled.Feint.State!.Occurrences);
            return;
        }
        f = settled.Feint.State!;
        a = settled.Feint.ActivityState!;
        var occurrence = Assert.Single(f.Occurrences);
        // Independent actual attack payment precedes the roll. Consuming
        // Feint does not pay another slot.
        a = NativeCombatActivityResolution.Plan(a,
            new("attack-event", a.Revision, a.EncounterId, a.ActorId, a.TurnId, "weapon",
                NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot, AttackSequenceId: "sequence"),
            authority).State!;
        e = new NativeCombatEventState("encounter", settled.Events!.Revision + 1,
            [new(new("attack-event", a.ActorId, "weapon", NativeCombatEventKind.Activity, "attack-opening"), NativeCombatEventPhase.Before)]);
        var consume = new NativeFeintCommand("consume", f.Revision, a.Revision, occurrence.SourceId,
            occurrence.TargetId, NativeFeintOperation.Consume, OccurrenceId: occurrence.Id, Timing: Timing(occurrence, false),
            AttackEventId: "attack-event", AttackKind: "melee");
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack-event", "actor", "target", "weapon",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 0, 0,
                NativeCombatWeaponQualification.Proficient), attackDie, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int> { ["dexterity"] = 3, ["dodge"] = 2 });
        var req = new NativeFeintAttackExecutionRequest(mapping, consume,
            new("actor-effects", 0, "attack-roll", new("encounter", "attack-roll", "actor",
                NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target"),
                new("roll-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "attack-event",
                    EvidenceId: "attack-roll"), a.Revision, Attack: attack));
        NativeFeintExecutionPlan Attack(NativeFeintAttackExecutionRequest request) =>
            NativeFeintExecution.PlanAttack(c, f, a, b, e, 4, 0, request, authority);
        Assert.Equal("expired", Attack(req with { Consume = consume with { Timing = Timing(occurrence, true) } }).Status);
        Assert.Equal("invalid-input", Attack(req with { Roll = req.Roll with { Attack = attack with { AttackKind = "ranged" } } }).Status);
        authority.Receive = false;
        var denied = Attack(req);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Feint);
        Assert.Null(denied.Roll);
        authority.Receive = true;
        var committed = Attack(req);
        Assert.Equal("ready-for-owner-commit", committed.Status);
        Assert.Empty(committed.Feint!.State!.Occurrences);
        Assert.Same(a, committed.Feint.ActivityState);
        Assert.Equal(1, a.AttackSequences[0].Remaining);
        Assert.Equal(attackDie == 15, committed.Roll!.Attack!.Attack!.Hit);
        Assert.Equal(10, committed.Roll.Attack.Attack.ArmorClass);
        Assert.Equal(occurrence.Id, committed.Roll.CommittedAttack!.FeintGrant!.OccurrenceId);
        Assert.Contains("consume", committed.Envelope!.NewReceiptIds);
        Assert.DoesNotContain(occurrence.Id, committed.Envelope.NewReceiptIds);
        Assert.DoesNotContain("attack-event", committed.Envelope.NewReceiptIds);
        Assert.Equal("invalid-timing", NativeFeintExecution.PlanAttack(c, committed.Feint.State, a, b,
            committed.Events!, 4, 0, req with { Consume = consume with { ExpectedRevision = committed.Feint.State.Revision } },
            authority).Status);
    }
}
