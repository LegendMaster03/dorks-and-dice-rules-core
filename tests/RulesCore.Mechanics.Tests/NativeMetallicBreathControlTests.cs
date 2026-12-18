using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMetallicBreathControlTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(dir.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    private sealed class Owner(bool allow = true, bool allowSuppression = false) :
        INativeCreatureBreathControlAuthority, INativeConditionOccurrenceAuthority, INativeMovementSpeedAuthority
    {
        public bool AuthorizesBreath(NativeCatalogSnapshot c, NativeCreatureBreathRequest r, NativeCreatureLevelAbility a) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool AuthorizesControlTarget(NativeCatalogSnapshot c, NativeCreatureBreathRequest r,
            NativeCreatureLevelAbility a, NativeCreatureBreathTarget t, NativeCreatureBreathControlEvidence e) =>
            allow && (!e.Suppressed || allowSuppression);
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool AuthorizesSpeed(NativeCatalogSnapshot c, NativeCombatActivityState a, long revision,
            NativeMovementSpeedRequest r) => true;
    }

    private static NativeCreatureBreathRequest Request(string species, int level = 7)
    {
        var c = Catalog.Value;
        string id = "monster.dragon-" + species;
        var ability = new NativeCreatureProjector(c).ProjectAtLevel(id, level).LevelAbilities!.Single(a => a.Id == "secondary-breath");
        var save = new NativeVerifiedSavingThrowRequest("encounter", "breath", "target",
            "creature-ability.secondary-breath", c.RulesetId, c.Fingerprint, ability.SaveId, ability.SaveDc,
            new(ability.SaveId == "will" ? "wisdom" : "constitution", 0, 0, ExtendedSaveModifier: 0), 3, null, false, []);
        return new("encounter", "breath", "cone", ability.Id,
            new(c.RulesetId, c.Fingerprint, id, "dragon", [], CreatureLevel: level),
            "action", "shared-breath", 1, 0, [],
            [new("target", save, ControlEvidence: new("control", new("target", "next-end", NativeEffectBoundaryPhase.End))),
             new("saved", save with { ActorId = "saved", FirstDie = 20 })], 100m);
    }

    [Theory]
    [InlineData("brass", "condition.unconscious")]
    [InlineData("copper", null)]
    [InlineData("gold", null)]
    [InlineData("silver", "condition.paralyzed")]
    public void EachControlBreathProducesOnlyItsVerifiedFailedSaveConsequence(string species, string? conditionId)
    {
        var c = Catalog.Value;
        var owner = new Owner();
        var request = Request(species);
        var plan = NativeCreatureBreathResolution.Plan(c, request, owner);
        Assert.True(plan.Status == "planned", plan.Reason);
        Assert.Equal("dragon-breath", plan.UsageGroupId);
        Assert.Equal(1, plan.NextSpent);
        var failed = plan.Targets!.First();
        var control = Assert.IsType<NativeCreatureBreathControlPlan>(failed.Control);
        var timing = Assert.IsType<NativeEffectTimingOccurrence>(control.Timing);
        Assert.Equal("target", timing.TargetId);
        Assert.Null(plan.Targets![1].Control);
        Assert.Null(failed.Damage);
        Assert.Null(failed.Displacement);

        var deadline = Assert.Single(timing.Criteria, c => c.Id == "target-next-end");
        Assert.Equal("next-end", deadline.Boundary!.OccurrenceId);
        Assert.Equal(NativeEffectBoundaryPhase.End, deadline.Boundary.Phase);
        Assert.Equal("invalid-input", NativeEffectTiming.Evaluate(timing, new("encounter", "wrong-end", 105m,
            [new(deadline.Id, NativeEffectCriterionState.Satisfied, "wrong", deadline.Boundary with { OccurrenceId = "different" })]), owner).Status);
        Assert.Equal("terminate", NativeEffectTiming.Evaluate(timing, new("encounter", "next-end", 106m,
            [new(deadline.Id, NativeEffectCriterionState.Satisfied, "boundary", deadline.Boundary)]), owner).Status);

        if (conditionId is not null)
        {
            var change = Assert.IsType<NativeConditionOccurrenceChange>(control.Condition);
            Assert.Equal(conditionId, change.Occurrence.ConditionId);
            Assert.Equal(timing.Id, change.Occurrence.SourceOccurrenceId);
            var state = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
            var applied = NativeConditionOccurrenceResolution.Plan(c, state,
                new("apply", "encounter", 0, [change]), owner);
            Assert.Equal("resolved", applied.Status);
            Assert.Contains(applied.Contributions!, x => x.EffectiveConditionId == conditionId);
            if (species == "brass")
            {
                Assert.Contains(applied.OnApply!, x => x.EventKind == "drop-held-objects");
                var separate = new NativeConditionOccurrenceChange(new("target", "condition.unconscious", "other-source"), true);
                state = new("encounter", c.RulesetId, c.Fingerprint, 0, [separate.Occurrence]);
                var sleep = NativeConditionOccurrenceResolution.Plan(c, state,
                    new("apply-sleep", "encounter", 0, [change]), owner);
                Assert.Equal("terminate", NativeEffectTiming.Evaluate(timing, new("encounter", "damage", 101m,
                    [new("damage-wakes", NativeEffectCriterionState.Satisfied, "damage-receipt")]), owner).Status);
                Assert.Equal("terminate", NativeEffectTiming.Evaluate(timing, new("encounter", "wake", 101m,
                    [new("action-wakes", NativeEffectCriterionState.Satisfied, "wake-receipt")]), owner).Status);
                var woke = NativeConditionOccurrenceResolution.Plan(c, sleep.Snapshot!,
                    new("end-sleep", "encounter", 1, [change with { Add = false }]), owner);
                Assert.Equal("resolved", woke.Status);
                Assert.Contains(separate.Occurrence, woke.Snapshot!.Roots);
                Assert.Contains(change.Occurrence with { ConditionId = "condition.prone" }, woke.Snapshot.Roots);
                Assert.DoesNotContain(change.Occurrence, woke.Snapshot.Roots);
            }
        }
        else if (species == "copper")
        {
            Assert.Null(control.Condition);
            var speed = Assert.IsType<NativeMovementSpeedAdjustment>(control.Speed);
            var actor = NativeCombatActivityResolution.Initialize("encounter", "target",
                NativeActionBudgetExperiment.Independent).State!;
            var scope = new NativeCombatTimedActivityScope(c.RulesetId, c.Fingerprint, "effects", 0, []);
            foreach (var mode in new[] { "walk", "fly", "swim" })
                Assert.Equal(15m, NativeMovementSpeedResolution.Plan(c, actor, 0,
                    new("encounter", "target", "move", mode, actor.Revision, scope, 30m, [speed], []), owner).EffectiveSpeed);
        }
        else
        {
            Assert.Null(control.Condition);
            var roll = Assert.IsType<NativeBreathControlRollGrant>(control.Roll);
            Assert.Equal(NativeRollMode.Disadvantage, roll.Mode);
            Assert.True(roll.AppliesTo(NativeCombatAttackSourceKind.Weapon, "strength"));
            Assert.False(roll.AppliesTo(NativeCombatAttackSourceKind.Weapon, "dexterity"));
            Assert.False(roll.AppliesTo(NativeCombatAttackSourceKind.Spell, "strength"));
            Assert.False(roll.AppliesTo(NativeCombatAttackSourceKind.Natural, "strength"));
        }
    }

    [Theory]
    [InlineData("brass")]
    [InlineData("bronze")]
    [InlineData("copper")]
    [InlineData("gold")]
    [InlineData("silver")]
    public void EarlySignatureBreathCanAffectOneTargetWithoutAddingAUse(string species)
    {
        var c = Catalog.Value;
        var request = Request(species, 3);
        var owner = new Owner();
        if (species == "bronze")
        {
            request = request with { ControlActivatedAtSeconds = null,
                Targets = [request.Targets[0] with { ControlEvidence = null, ClearPushFeet = 5 }, request.Targets[1]] };
        }
        var two = NativeCreatureBreathResolution.Plan(c, request, owner);
        Assert.Equal("target-limit-exceeded", two.Status);
        Assert.Null(two.NextSpent);
        Assert.Null(two.Targets);
        var one = NativeCreatureBreathResolution.Plan(c, request with { Targets = [request.Targets[0]] }, owner);
        Assert.True(one.Status == "planned", one.Reason);
        Assert.Equal(1, one.NextSpent);
        Assert.Equal("dragon-breath", one.UsageGroupId);
        var affected = Assert.Single(one.Targets!);
        if (species == "bronze") Assert.Equal(5m, affected.Displacement!.Distance);
        else Assert.Equal("planned", affected.Control!.Status);
        var primary = new NativeCreatureProjector(c).ProjectAtLevel(request.Creature.DefinitionId, 3)
            .LevelAbilities!.Single(a => a.Id == "primary-breath");
        Assert.Equal(primary.UsageGroupId, one.UsageGroupId);
        Assert.Equal("usage-exhausted", NativeCreatureBreathResolution.Plan(c,
            request with { AbilityId = primary.Id, PreviouslySpent = 1, Targets = [] }, owner).Status);
    }

    [Fact]
    public void AnUnverifiedSecondTargetWithholdsTheWholeCandidateAndTheSharedSpend()
    {
        var r = Request("silver");
        var failed = r.Targets[0];
        var second = failed with { TargetId = "second", Save = failed.Save with { ActorId = "second" }, ControlEvidence = null };
        var plan = NativeCreatureBreathResolution.Plan(Catalog.Value, r with { Targets = [failed, second] }, new Owner());
        Assert.Equal("control-evidence-required", plan.Status);
        Assert.Null(plan.Targets);
        Assert.Null(plan.NextSpent);
        Assert.Equal("control-evidence-required",
            NativeCreatureBreathResolution.Plan(Catalog.Value, r, new Owner(allow: false)).Status);
        var suppressed = failed with { ControlEvidence = new(Suppressed: true) };
        Assert.Equal("control-evidence-required", NativeCreatureBreathResolution.Plan(Catalog.Value,
            r with { Targets = [suppressed] }, new Owner()).Status);
        var immune = NativeCreatureBreathResolution.Plan(Catalog.Value,
            r with { Targets = [suppressed] }, new Owner(allowSuppression: true));
        Assert.Equal("suppressed", Assert.Single(immune.Targets!).Control!.Status);
        Assert.Null(Assert.Single(immune.Targets!).Control!.Timing);
        Assert.Equal(1, immune.NextSpent);
        Assert.Equal("usage-exhausted", NativeCreatureBreathResolution.Plan(Catalog.Value,
            r with { PreviouslySpent = 1 }, new Owner()).Status);
    }
}
