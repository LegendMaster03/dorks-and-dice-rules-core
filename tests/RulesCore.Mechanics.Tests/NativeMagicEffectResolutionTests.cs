using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicEffectResolutionTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Snapshot = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    });

    // Deliberately test-only authority, not a production provider.
    private sealed class FixtureAuthority(bool allow = true) : INativeMagicEffectAuthority, INativeHealthAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) => allow;
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => allow;
    }

    private static NativeCompletedMagicCast Cast(string spell, string definition, int tier = 0,
        int level = 1, int ability = 3) => new(Snapshot.Value.RulesetId, Snapshot.Value.Fingerprint,
            "cast-1", "caster", "grant", "source-occurrence", "spell." + spell, definition,
            tier, tier, level, null, ability, 5, 13);
    private static NativeMagicTarget Target(string id = "target", NativeMagicRoll? roll = null,
        string component = "damage", int[]? dice = null) => new(id, NativeMagicTargetKind.Creature,
            new(id, 5, 20, 9, null, false, false, []), false,
            new Dictionary<string, int> { ["armor"] = 5, ["dexterity"] = 2, ["dodge"] = 1 },
            [], null, roll, new Dictionary<NativeMagicSave, int> {
                [NativeMagicSave.Dexterity] = 2, [NativeMagicSave.Reflex] = 9 },
            NativeMagicResistance.None, dice is null ? new Dictionary<string, IReadOnlyList<int>>() :
                new Dictionary<string, IReadOnlyList<int>> { [component] = dice });
    private static NativeMagicEffectResult Resolve(NativeCompletedMagicCast cast,
        params NativeMagicTarget[] targets) => NativeMagicEffectResolution.Resolve(Snapshot.Value,
            cast, targets, new FixtureAuthority(), new FixtureAuthority());

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 2)]
    [InlineData(11, 3)]
    [InlineData(17, 4)]
    public void CantripScalesWithCharacterLevel(int level, int count)
    {
        var cast = Cast("fire-bolt", "effect.fire-bolt.srd52.creature.v1", level: level);
        var result = Resolve(cast, Target(roll: new(NativeRollMode.Normal, 15),
            dice: Enumerable.Repeat(4, count).ToArray()));
        Assert.Equal("resolved", result.Status);
        var target = Assert.Single(result.Targets!);
        Assert.Equal(18, target.Defense);
        Assert.Equal(4 * count, Assert.Single(target.Outcomes).Amount);
        Assert.Equal("srd-5.2.1", result.SourceRelease);
        Assert.Equal(132, result.SourcePage);
    }

    [Fact]
    public void CureWoundsUsesActualTierAndNativeHealthCapWithoutAttack()
    {
        var cast = Cast("cure-wounds", "effect.cure-wounds.srd52.v1", 2) with
            { EffectiveTier = 4, AscendantLevels = 2 };
        var target = Target(component: "heal", dice: [2, 3, 4, 5]);
        var result = Resolve(cast, target);
        Assert.Equal("resolved", result.Status);
        var outcome = Assert.Single(Assert.Single(result.Targets!).Outcomes);
        Assert.Equal(17, outcome.Amount);
        Assert.Equal(11, outcome.HealthResult!.HitPointsRegained);
        Assert.Equal(20, outcome.HealthResult.State!.CurrentHitPoints);
        Assert.Equal(6, outcome.HealthResult.State.Revision);
        Assert.Equal(9, target.Health!.CurrentHitPoints);
        Assert.Equal(5, target.Health.Revision);
        Assert.Null(Assert.Single(result.Targets!).SelectedRoll);
        Assert.Equal("cast-or-definition-invalid", Resolve(cast with
            { ActualTier = 0, EffectiveTier = 2 }, target).Reason);
    }

    [Fact]
    public void TemporaryHpUsesExistingReplacementChoiceAndSelfTarget()
    {
        var cast = Cast("false-life", "effect.false-life.srd52.v1", 2);
        var self = Target("caster", component: "temporary-hp", dice: [2, 3]) with
            { Kind = NativeMagicTargetKind.Self };
        self = self with { Health = self.Health! with { TemporaryHitPoints = new("old", 20) } };
        Assert.Equal("health-choice-required", Resolve(cast, self).Reason);
        var keep = Resolve(cast, self with { TemporaryChoice = NativeTemporaryHitPointChoice.KeepExisting });
        var accept = Resolve(cast, self with { TemporaryChoice = NativeTemporaryHitPointChoice.AcceptNew });
        Assert.Equal(20, Assert.Single(Assert.Single(keep.Targets!).Outcomes).HealthResult!.State!.TemporaryHitPoints!.Remaining);
        var outcome = Assert.Single(Assert.Single(accept.Targets!).Outcomes);
        Assert.Equal(14, outcome.Amount);
        Assert.Equal(14, outcome.HealthResult!.State!.TemporaryHitPoints!.Remaining);
        Assert.Equal("target-scope-invalid", Resolve(cast, self with { TargetId = "other" }).Reason);
    }

    [Fact]
    public void SaveUsesExactIdentityAndAscendantOnlyRaisesDc()
    {
        var cast = Cast("sacred-flame", "effect.sacred-flame.srd52.v1");
        var target = Target(roll: new(NativeRollMode.Normal, 11));
        Assert.Equal("negated", Assert.Single(Resolve(cast, target).Targets!).DeliveryOutcome);
        var higher = Resolve(cast with { AscendantLevels = 1, EffectiveTier = 1 },
            Target(roll: new(NativeRollMode.Normal, 11), dice: [6]));
        Assert.Equal("full", Assert.Single(higher.Targets!).DeliveryOutcome);
        Assert.Equal(14, Assert.Single(higher.Targets!).Defense);
        Assert.Equal(6, Assert.Single(Assert.Single(higher.Targets!).Outcomes).Amount);
        var wrong = target with { SaveModifiers = new Dictionary<NativeMagicSave, int> { [NativeMagicSave.Reflex] = 2 } };
        Assert.Equal("exact-save-modifier-required", Resolve(cast, wrong).Reason);
    }

    [Fact]
    public void ResistanceModesAreSeparateAndPenetrationHasNoDefaultFormula()
    {
        var cast = Cast("sacred-flame", "effect.sacred-flame.srd52.v1");
        var target = Target(roll: new(NativeRollMode.Advantage, 3, 14)) with
        {
            Resistance = NativeMagicResistance.SaveAdvantage,
            SaveModeBeforeResistance = NativeRollMode.Normal
        };
        Assert.Equal("negated", Assert.Single(Resolve(cast, target).Targets!).DeliveryOutcome);
        Assert.Equal("save-resistance-mode-unresolved", Resolve(cast, target with
            { DefenseRoll = new(NativeRollMode.Normal, 3) }).Reason);
        var cancelled = target with { SaveModeBeforeResistance = NativeRollMode.Disadvantage,
            DefenseRoll = new(NativeRollMode.Normal, 15) };
        Assert.Equal("resolved", Resolve(cast, cancelled).Status);
        var penetration = Target() with { Resistance = NativeMagicResistance.Penetration };
        Assert.Equal("penetration-adjudication-required", Resolve(cast, penetration).Reason);
        Assert.Equal("negated", Assert.Single(Resolve(cast, penetration with { Penetrated = false }).Targets!).DeliveryOutcome);
    }

    [Theory]
    [InlineData(NativeDefenseProfile.Normal, false, 18)]
    [InlineData(NativeDefenseProfile.Normal, true, 15)]
    [InlineData(NativeDefenseProfile.Touch, false, 13)]
    [InlineData(NativeDefenseProfile.Touch, true, 10)]
    [InlineData(NativeDefenseProfile.FlatFooted, false, 15)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, false, 10)]
    public void ExistingAcProfilesAreReused(NativeDefenseProfile profile, bool flat, int expected)
    {
        var cast = Cast("fire-bolt", "effect.fire-bolt.srd52.creature.v1");
        var definition = NativeMagicEffectCandidates.Find(cast.DefinitionId)! with { AttackProfile = profile };
        var result = NativeMagicEffectResolution.ResolveDefinition(Snapshot.Value, cast, definition,
            [Target(roll: new(NativeRollMode.Normal, 15), dice: [4]) with { FlatFooted = flat }],
            new FixtureAuthority(), new FixtureAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, Assert.Single(result.Targets!).Defense);
    }

    [Fact]
    public void PartialSaveAndConditionComponentsUseExplicitTriggers()
    {
        var cast = Cast("sacred-flame", "effect.sacred-flame.srd52.v1");
        var definition = NativeMagicEffectCandidates.Find(cast.DefinitionId)!;
        definition = definition with { SaveSuccess = NativeMagicSuccessEffect.Half,
            Components = [definition.Components[0] with { Trigger = NativeMagicTrigger.AnyDelivered },
                new("prone", NativeMagicOutcomeKind.ApplyCondition, NativeMagicTiming.Immediate,
                    NativeMagicTrigger.Full, PropertyId: "condition.prone"),
                new("remove", NativeMagicOutcomeKind.RemoveCondition, NativeMagicTiming.Immediate,
                    NativeMagicTrigger.Partial, PropertyId: "condition.blinded")] };
        var result = NativeMagicEffectResolution.ResolveDefinition(Snapshot.Value, cast, definition,
            [Target(roll: new(NativeRollMode.Normal, 15), dice: [7])], new FixtureAuthority(), new FixtureAuthority());
        Assert.Equal("resolved", result.Status);
        var target = Assert.Single(result.Targets!);
        Assert.Equal("partial", target.DeliveryOutcome);
        Assert.Equal(3, target.Outcomes[0].Amount);
        Assert.Equal(NativeMagicOutcomeKind.RemoveCondition, target.Outcomes[1].Kind);
        Assert.Equal(2, target.Outcomes.Count);
    }

    [Fact]
    public void BlessHandsOffFrozenPersistentComponentsWithoutRollingThem()
    {
        var cast = Cast("bless", "effect.bless.srd52.v1", 2) with
            { AscendantLevels = 1, EffectiveTier = 3 };
        var targets = Enumerable.Range(1, 4).Select(i => Target("t" + i)).ToArray();
        var result = Resolve(cast, targets);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(4, result.Persistent!.Count);
        foreach (var plan in result.Persistent)
        {
            Assert.Equal(60, plan.DurationSeconds);
            Assert.True(plan.Concentration);
            Assert.Equal(2, plan.ActualTier);
            Assert.Equal(3, plan.EffectiveTier);
            Assert.Equal(2, plan.Components.Count);
            Assert.Equal(4, plan.Components[0].Magnitude!.Faces);
            Assert.Equal(1, plan.Components[0].Magnitude!.Dice.Base);
        }
        Assert.All(result.Targets!, t => Assert.Empty(t.Outcomes));
        var five = targets.Append(Target("t5")).ToArray();
        Assert.Equal("target-scope-invalid", Resolve(cast, five).Reason);
        Assert.Equal("resolved", Resolve(cast with { TargetAdjustment = NativeMagicTargetAdjustment.ExpandedTargeting }, five).Status);
        Assert.Equal("target-scope-invalid", Resolve(cast, [targets[0], targets[0]]).Reason);
    }

    [Fact]
    public void FrozenPersistentModifiersApplyOnlyWhileActiveAndDoNotInferStacking()
    {
        var catalog = Snapshot.Value;
        var cast = Cast("bless", "effect.bless.srd52.v1", 1);
        var target = Target("caster");
        var persistent = Assert.Single(Resolve(cast, target).Persistent!);
        var occurrence = new NativeMagicEffectOccurrence("blessing", persistent.DefinitionId, "class.fixture",
            persistent.SourceOccurrenceId, "establish", "caster", ["caster"], 1, 1,
            NativeMagicEffectPhase.Active, 0, 60,
            [new("concentration", NativeMagicMaintenanceKind.Concentration, "caster", "fixture-policy")],
            null, null, []);
        var scope = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "caster", 1, 1,
            [occurrence], [], [new("establish", new string('a', 64), null)]);
        var binding = new NativeMagicPersistentBinding(occurrence.Id, "grant", occurrence.SourceId,
            "srd-5.2.1", 113, "base", persistent);
        var command = new NativeMagicModifierCommand("roll", 1, "caster", "saving-throw");
        NativeMagicModifierResult Evaluate(NativeMagicLifecycleSnapshot state,
            IReadOnlyList<NativeMagicPersistentBinding> payloads, NativeMagicModifierCommand input,
            bool approved = true) => NativeOngoingMagicModifiers.Evaluate(catalog, state, payloads, input,
                new ModifierAuthority(approved));
        var quote = Evaluate(scope, [binding], command);
        Assert.Equal("resolved", quote.Status);
        Assert.Equal(1, quote.Quote!.DiceCount);
        Assert.Equal(4, quote.Quote.Faces);
        Assert.Null(quote.Addition);
        Assert.Equal(3, Evaluate(scope, [binding], command with { Rolls = [3] }).Addition);
        Assert.Equal("invalid-input", Evaluate(scope, [binding], command with { Rolls = [5] }).Status);
        Assert.Equal(0, Evaluate(scope, [binding], command with { PropertyId = "ability-check" }).Addition);
        Assert.Equal("active-effect-payload-unavailable", Evaluate(scope, [], command).Reason);
        Assert.Equal("active-effect-review-unavailable", Evaluate(scope, [binding], command, false).Reason);
        var suppressed = occurrence with { Phase = NativeMagicEffectPhase.Suppressed, Suppressions = [new("suppression", null)] };
        Assert.Equal(0, Evaluate(scope with { Occurrences = [suppressed] }, [binding], command).Addition);
        var ended = occurrence with { Phase = NativeMagicEffectPhase.Terminated, EndReason = "expired" };
        Assert.Equal(0, Evaluate(scope with { Occurrences = [ended] }, [binding], command).Addition);
        var second = occurrence with { Id = "second", CreationEventId = "establish-2" };
        Assert.Equal("modifier-stacking-policy-unresolved", Evaluate(scope with {
            Occurrences = [occurrence, second], Receipts = [scope.Receipts[0], new("establish-2", new string('b', 64), null)] },
            [binding, binding with { OccurrenceId = second.Id }], command).Reason);
    }

    private sealed class ModifierAuthority(bool approved) : INativeOngoingMagicModifierAuthority
    {
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, IReadOnlyList<NativeMagicPersistentBinding> bindings,
            NativeMagicModifierCommand command) => true;
        public bool ApprovesDefinition(NativeMagicDefinition definition, string propertyId) => approved;
    }

    [Fact]
    public void InitialAdjustmentUsesIndependentRollAndNotEffectiveTier()
    {
        var cast = Cast("fire-bolt", "effect.fire-bolt.srd52.creature.v1") with
            { InitialAdjustment = new("target", "damage", true, true) };
        var result = Resolve(cast, Target(roll: new(NativeRollMode.Normal, 15), dice: [5]));
        Assert.Equal(12, Assert.Single(Assert.Single(result.Targets!).Outcomes).Amount);
        var max = Resolve(cast with { InitialAdjustment = new("target", "damage", false, true) },
            Target(roll: new(NativeRollMode.Normal, 15)));
        Assert.Equal(10, Assert.Single(Assert.Single(max.Targets!).Outcomes).Amount);
    }

    [Fact]
    public void UnsupportedUnauthorizedAndInvalidRollsReturnNoPlans()
    {
        var cast = Cast("fire-bolt", "effect.fire-bolt.srd52.creature.v1");
        var target = Target(roll: new(NativeRollMode.Normal, 15), dice: [11]);
        Assert.Equal("effect-rolls-invalid", Resolve(cast, target).Reason);
        Assert.Null(Resolve(cast, target).Targets);
        Assert.Equal("unsupported", Resolve(cast with { DefinitionId = "effect.missing" }, target).Status);
        Assert.Equal("unauthorized", NativeMagicEffectResolution.Resolve(Snapshot.Value,
            cast, [target], new FixtureAuthority(false), new FixtureAuthority()).Status);
        Assert.Equal("cast-or-definition-invalid", Resolve(cast with { Fingerprint = "stale" }, target).Reason);
        Assert.Equal("negated", Assert.Single(Resolve(cast, Target(roll: new(NativeRollMode.Normal, 3))).Targets!).DeliveryOutcome);
        Assert.Equal("extreme-attack-adjudication-required",
            Resolve(cast, Target(roll: new(NativeRollMode.Normal, 20), dice: [5])).Reason);
    }

    [Fact]
    public void CasterLevelRequiresExplicitRationaleAndNeverDefaultsToCharacterLevel()
    {
        var cast = Cast("cure-wounds", "effect.cure-wounds.srd52.v1", 1, 20);
        var value = new NativeMagicValue(2, Steps: [new(NativeMagicScalingAxis.CasterLevel, 5, 3)]);
        Assert.Null(NativeMagicEffectResolution.Scale(value, cast with { CasterLevel = 5 }, 1));
        value = value with { CasterLevelRationale = "test-only exceptional source" };
        Assert.Null(NativeMagicEffectResolution.Scale(value, cast, 1));
        Assert.Equal(2, NativeMagicEffectResolution.Scale(value, cast with { CasterLevel = 4 }, 1));
        Assert.Equal(5, NativeMagicEffectResolution.Scale(value, cast with { CasterLevel = 5 }, 1));
    }

    private sealed class RerollAuthority(NativeSpellTraitRerollBasis basis)
        : INativeSpellTraitRerollAuthority, INativeHealthAuthority
    {
        public NativeSpellTraitRerollBasis? Current { get; set; } = basis;
        public NativeOriginProfile? Verified { get; set; } = basis.Origin.Profile;
        public HashSet<string> Claimed { get; } = [];
        public bool Require { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) =>
            targets.SelectMany(t => t.DamageRerolls ?? []).All(r => !Claimed.Contains(r.ReceiptId));
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => true;
        public bool AuthorizesBaseline(string characterId, NativeOriginProfile profile) =>
            characterId == basis.CharacterId.ToString("D") && Verified == profile;
        public bool AuthorizesGrant(string characterId, NativeOriginProfile profile, NativeOriginEffectiveGrant grant) =>
            AuthorizesBaseline(characterId, profile) && Verified!.Underlying.InherentGrants.Contains(grant);
        public bool RequiresSpellTraitRerolls(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) => Require;
        public NativeSpellTraitRerollBasis? LoadSpellTraitRerolls(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) => Current;
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(10, 15)]
    public void OwnedFlamesRerollsOnlyOriginalFireSpellOnesAndRetainsReplacement(int replacement, int expected)
    {
        var catalog = Snapshot.Value;
        var origin = NativeOriginAbyssalPoisonPricingTests.Direct(catalog, "infernal");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var grant = Assert.Single(origin.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.flames-of-phlegethos");
        var cast = Cast("fire-bolt", "effect.fire-bolt.srd52.creature.v1", level: 11);
        var character = Guid.NewGuid();
        var read = new NativeCombatExecutionRevision("character", character.ToString("D"), 7, 7);
        var basis = new NativeSpellTraitRerollBasis(character, 7, cast.CasterId, cast.CastId,
            origin, [grant.Id], [read]);
        var owner = new RerollAuthority(basis);
        var original = Target(roll: new(NativeRollMode.Normal, 15), dice: [1, 1, 4]);
        var decision = new NativeSpellDamageReroll("damage", 0, replacement, "replacement-roll");
        var target = original with { DamageRerolls = [decision] };
        NativeMagicEffectResult Receive(NativeMagicTarget t, NativeCompletedMagicCast? c = null) =>
            NativeMagicEffectResolution.Resolve(catalog, c ?? cast, [t], owner, owner);
        var result = Receive(target);
        Assert.True(result.Status == "resolved", result.Status + ": " + result.Reason);
        Assert.Equal(expected, Assert.Single(Assert.Single(result.Targets!).Outcomes).Amount);
        Assert.Equal(new[] { 1, 1, 4 }, original.ComponentRolls["damage"]);
        Assert.Equal(grant.Id, result.DamageRerollEvidence!.GrantId);
        Assert.Equal(read, Assert.Single(result.DamageRerollEvidence.ReadRevisions));
        Assert.Equal(decision.ReceiptId, Assert.Single(result.DamageRerollEvidence.ReceiptIds));
        Assert.Equal(6, Assert.Single(Assert.Single(Receive(original).Targets!).Outcomes).Amount);
        Assert.Empty(Receive(original).DamageRerollEvidence!.ReceiptIds);
        Assert.NotEqual("resolved", Receive(target with { DamageRerolls = [decision, decision with
            { ReceiptId = "second-reroll" }] }).Status);
        Assert.NotEqual("resolved", Receive(target with { DamageRerolls = [decision with { DieIndex = 2 }] }).Status);
        Assert.NotEqual("resolved", Receive(target with { DamageRerolls = [decision with { ReplacementFace = 11 }] }).Status);
        Assert.NotEqual("resolved", Receive(target with { DamageRerolls = [decision with { ComponentId = "not-damage" }] }).Status);
        Assert.NotEqual("resolved", Receive(target with { DefenseRoll = new(NativeRollMode.Normal, 2),
            ComponentRolls = new Dictionary<string, IReadOnlyList<int>>() }).Status);
        owner.Current = basis with { ApplicableGrantIds = [] };
        Assert.NotEqual("resolved", Receive(target).Status);
        owner.Current = basis with { ReadRevisions = [] };
        Assert.NotEqual("resolved", Receive(target).Status);
        owner.Current = basis with { CasterId = "different-caster" };
        Assert.NotEqual("resolved", Receive(target).Status);
        owner.Current = null;
        Assert.NotEqual("resolved", Receive(original).Status);
        owner.Current = basis;
        owner.Verified = null;
        Assert.NotEqual("resolved", Receive(target).Status);
        owner.Verified = origin.Profile;
        owner.Require = false;
        Assert.NotEqual("resolved", Receive(target).Status);
        owner.Require = true;
        owner.Claimed.Add(decision.ReceiptId);
        Assert.NotEqual("resolved", Receive(target).Status);
        owner.Claimed.Clear();
        var sacred = Cast("sacred-flame", "effect.sacred-flame.srd52.v1", level: 11);
        Assert.NotEqual("resolved", Receive(target with { DefenseRoll = new(NativeRollMode.Normal, 2) }, sacred).Status);

        // The delivery merge receives source reads and replacement receipts,
        // not just the resulting sum. No new receipt can alias prior claims.
        var reads = new List<NativeCombatExecutionRevision> { new("health", "target", 5, 6) };
        var receipts = new List<string> { "delivery" };
        Assert.True(NativeSpellTraitRerolls.Merge(result.DamageRerollEvidence, reads, receipts, ["cast-1"]));
        Assert.Contains(read, reads);
        Assert.Contains(decision.ReceiptId, receipts);
        Assert.False(NativeSpellTraitRerolls.Merge(result.DamageRerollEvidence, reads, receipts, []));
        Assert.False(NativeSpellTraitRerolls.Merge(result.DamageRerollEvidence,
            [read with { ExpectedRevision = 6, CandidateRevision = 6 }], [], []));
        Assert.False(NativeSpellTraitRerolls.Merge(result.DamageRerollEvidence, [], [], [decision.ReceiptId]));
    }

}
