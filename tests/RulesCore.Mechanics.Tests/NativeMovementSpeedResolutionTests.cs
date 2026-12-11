using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMovementSpeedResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeMovementSpeedAuthority
    {
        public bool AuthorizesSpeed(NativeCatalogSnapshot c, NativeCombatActivityState a, long revision,
            NativeMovementSpeedRequest r) => allow;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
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
    private static NativeEquipmentTimedObservation Effect(string id, bool hamstring = false)
    {
        var trait = hamstring ? "trait.equipment.hamstring" : "trait.equipment.slow";
        var boundary = new NativeEffectBoundary("wielder", "next", NativeEffectBoundaryPhase.Start);
        var use = new NativeEquipmentMasteryUse(Guid.NewGuid(), "wielder", "turn", trait,
            "apply-" + id, "weapon", 3, "origin-" + id, !hamstring, !hamstring,
            ParentActivationOperationId: hamstring ? Guid.NewGuid() : null, ConstituentStepIndex: hamstring ? 0 : null);
        var timing = new NativeEffectTimingOccurrence(id, "encounter", trait, use.EventId,
            "actor", use.EventId, 0, [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: boundary)]);
        return new(new(use, hamstring ? NativeEquipmentMasteryEffect.HalfSpeed : NativeEquipmentMasteryEffect.SpeedReduction,
                "actor", null, hamstring ? null : 10, timing),
            new("encounter", "path", 1, [new("mastery-deadline", NativeEffectCriterionState.Unsatisfied, "boundary", boundary)]));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualTimedSpeedAndCanonicalConditionsComposeAfterAllAdditiveTerms(string policy)
    {
        var c = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var scope = new NativeCombatTimedActivityScope(c.RulesetId, c.Fingerprint, "effects", 3,
            [Effect("slow"), Effect("slow-again"), Effect("half", true), Effect("half-again", true)]);
        var add = new NativeMovementSpeedAdjustment("feature.bonus-speed", "bonus", NativeMovementSpeedOperation.Add, 10);
        var factor = new NativeMovementSpeedAdjustment("feature.speed-multiplier", "factor", NativeMovementSpeedOperation.Multiply, 2);
        var cap = new NativeMovementSpeedAdjustment("feature.speed-cap", "cap", NativeMovementSpeedOperation.Cap, 12);
        var r = new NativeMovementSpeedRequest("encounter", "actor", "path", "movement.walk", a.Revision, scope,
            30, [add, factor], ["condition.blinded"]);
        NativeMovementSpeedPlan Plan(NativeMovementSpeedRequest q, Authority? auth = null) =>
            NativeMovementSpeedResolution.Plan(c, a, 3, q, auth ?? new());
        var result = Plan(r);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(40m, result.BeforeTimedSpeed);
        Assert.Equal(15m, result.Timed!.Speed);
        Assert.Equal(15m, result.EffectiveSpeed);
        Assert.Empty(result.Timed.ConsumedOccurrenceIds!);
        Assert.Equal(12m, Plan(r with { Adjustments = [add, factor, cap] }).EffectiveSpeed);
        // A second source of the same already-active canonical trait does
        // not stack with equipment. Existing timing/receipt ownership is retained.
        var dependency = new NativeCombatExecutionRevision("effect-source", "other-owner", 7, 7);
        var otherSlow = new NativeMovementSpeedTraitOccurrence(NativeMovementSpeedTrait.Slow,
            "fixture.effect-source", "other-slow", [dependency]);
        var otherHalf = new NativeMovementSpeedTraitOccurrence(NativeMovementSpeedTrait.Hamstring,
            "fixture.effect-source", "other-half", [dependency]);
        var shared = Plan(r with { TraitSpeedEffects = [otherSlow, otherHalf] });
        Assert.Equal("resolved", shared.Status);
        Assert.Equal(result.EffectiveSpeed, shared.EffectiveSpeed);
        Assert.Equal(dependency, Assert.Single(shared.TraitReadRevisions!));
        Assert.Empty(shared.Timed!.ConsumedOccurrenceIds!);
        Assert.Equal("invalid-input", Plan(r with { TraitSpeedEffects = [otherSlow with
            { ReadRevisions = [] }] }).Status);
        Assert.Equal("invalid-input", Plan(r with { TraitSpeedEffects = [otherSlow with
            { ReadRevisions = [dependency with { CandidateRevision = 8 }] }] }).Status);
        Assert.Equal("stale-revision", Plan(r with { TraitSpeedEffects = [otherSlow, otherHalf with
            { ReadRevisions = [dependency with { ExpectedRevision = 8, CandidateRevision = 8 }] }] }).Status);
        var noEquipment = Plan(r with { Scope = scope with { Effects = [] },
            TraitSpeedEffects = [otherSlow, otherHalf] });
        Assert.Equal(result.EffectiveSpeed, noEquipment.EffectiveSpeed);
        Assert.Equal("invalid-input", Plan(r with { TraitSpeedEffects = [otherSlow, otherSlow] }).Status);
        Assert.Equal("invalid-input", Plan(r with { TraitSpeedEffects = [otherSlow with
            { OccurrenceId = "slow" }] }).Status);
        Assert.Equal("unsupported", Plan(r with { TraitSpeedEffects = [otherSlow with
            { TraitId = "trait.equipment.cleave" }] }).Status);
        Assert.Equal("unauthorized", Plan(r with { TraitSpeedEffects = [otherSlow] },
            new Authority(false)).Status);
        Assert.Equal(0m, Plan(r with { EffectiveConditionIds = ["condition.grappled", "condition.blinded"] }).EffectiveSpeed);
        Assert.Equal(7.5m, Plan(r with { EffectiveConditionIds = ["condition.blinded", "condition.exhaustion"],
            ExhaustionLevel = 2 }).EffectiveSpeed);
        Assert.Equal(0m, Plan(r with { EffectiveConditionIds = ["condition.exhaustion"], ExhaustionLevel = 5 }).EffectiveSpeed);
        Assert.Equal("evidence-required", Plan(r with { EffectiveConditionIds = ["condition.entangled"] }).Status);
        Assert.Equal(0m, Plan(r with { EffectiveConditionIds = ["condition.entangled"],
            ConditionFacts = new(Flags: new Dictionary<string, bool> { ["anchored"] = true }) }).EffectiveSpeed);
        Assert.Equal("evidence-required", Plan(r with { EffectiveConditionIds = ["condition.exhaustion"] }).Status);
        Assert.Equal("invalid-input", Plan(r with { Adjustments = [add, add] }).Status);
        Assert.Equal("invalid-input", Plan(r with { Adjustments = [add with { SourceId = "trait.equipment.slow" }] }).Status);
        Assert.Equal("stale-revision", Plan(r with { Scope = scope with { ExpectedEffectRevision = 2 } }).Status);
        Assert.Equal("unauthorized", Plan(r, new Authority(false)).Status);
        Assert.Equal(0m, a.MovementSpent);
    }
}
