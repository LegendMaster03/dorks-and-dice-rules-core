using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeVerifiedCombatDamageTests
{
    private sealed class Authority(bool damage = true, bool attack = true, bool health = true) : INativeCoupDeGraceAuthority, INativeSavingThrowAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request) => attack;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState state, NativeVerifiedDamageRequest request) => damage;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState state, NativeCoupDeGraceRequest request) => damage && attack;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => attack;
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => health;
    }
    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "combat-damage-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public Fixture()
        {
            var pkg = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(pkg, "native"));
            File.WriteAllText(Path.Combine(pkg, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(pkg, "native", "conditions.json"), """{"conditions":[{"id":"condition.fixture","name":"Fixture","kind":"condition","effects":[]}]}""");
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        public NativeVerifiedDamageRequest Request(int damage = 20) =>
            new("encounter", "damage-event", "source", "target", "health-owner", 5,
                Catalog.RulesetId, Catalog.Fingerprint, NativeDamageOriginKind.Other, damage);
        public NativeVerifiedCombatAttackRequest Attack(int die) =>
            new("encounter", "attack-event", "attacker", "target", "source",
                Catalog.RulesetId, Catalog.Fingerprint, "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                    0, 0, NativeCombatWeaponQualification.Proficient),
                die, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        public void Dispose() => Directory.Delete(root, true);
    }

    private static NativeHealthState Health(int hp = 12, int temporary = 7) =>
        new("health-owner", 5, 30, hp, temporary > 0 ? new("temp-grant", temporary) : null,
            false, false, []);

    [Fact]
    public void VerifiedMitigationThenTemporaryHpThenOrdinaryHp()
    {
        using var f = new Fixture();
        var h = Health();
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            f.Request(30) with { DamageModificationPercent = 50, ApplicableDamageReduction = [2, 3] }, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(10, result.Mitigation!.FinalDamage);
        Assert.Null(result.Mitigation.ProposedHitPoints);
        Assert.Equal(7, result.Health!.TemporaryHitPointsLost);
        Assert.Equal(3, result.Health.HitPointsLost);
        Assert.Equal(9, result.Health.State!.CurrentHitPoints);
        Assert.Null(result.Health.State.TemporaryHitPoints);
        Assert.Equal(6L, result.Health.State.Revision);
        Assert.Equal(12, h.CurrentHitPoints);
        Assert.Equal(7, h.TemporaryHitPoints!.Remaining);
    }

    [Fact]
    public void ZeroHpTransitionAndExcessAreExplicitNotDeathOrPoolSpillover()
    {
        using var f = new Fixture();
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            f.Request(25), new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Health!.ReachedZero);
        Assert.False(result.Health.DamagedAtZero);
        Assert.Equal(6, result.Health.ExcessDamage);
        Assert.Equal(0, result.Health.State!.CurrentHitPoints);
        Assert.False(result.Health.State.Dead);
        result = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(0, 2), f.Request(5), new Authority());
        Assert.True(result.Health!.DamagedAtZero);
        Assert.False(result.Health.ReachedZero);
        Assert.Equal(3, result.Health.ExcessDamage);
    }

    [Fact]
    public void ImmunityAndIntegerDivisionPreserveDamageSettlement()
    {
        using var f = new Fixture();
        var h = Health();
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            f.Request() with { DamageModificationPercent = 100 }, new Authority());
        Assert.Equal(0, result.Health!.HitPointsLost);
        Assert.Equal(h.TemporaryHitPoints, result.Health.State!.TemporaryHitPoints);
        Assert.False(result.Health.ReachedZero);
        var fractional = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            f.Request(3) with { DamageModificationPercent = 50 }, new Authority());
        Assert.Equal("resolved", fractional.Status);
        Assert.Equal(1, fractional.Mitigation!.FinalDamage);
        Assert.Equal(1, fractional.Health!.TemporaryHitPointsLost);
        Assert.Equal(0, fractional.Health.HitPointsLost);
    }

    [Fact]
    public void OrdinaryMissCannotAuthorizeOrdinaryDamage()
    {
        using var f = new Fixture();
        var h = Health();
        var r = f.Request() with { Origin = NativeDamageOriginKind.Attack, Attack = f.Attack(5),
            AttackDisposition = NativeDamageAttackDisposition.OrdinaryMiss };
        Assert.Equal("miss", NativeVerifiedCombatDamage.Plan(f.Catalog, h, r, new Authority()).Status);
        var invalid = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            r with { AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit }, new Authority());
        Assert.Equal("invalid-input", invalid.Status);
        Assert.Null(invalid.Health);
        var hit = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            r with { Attack = f.Attack(15), AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit }, new Authority());
        Assert.Equal("resolved", hit.Status);
        Assert.Equal(0, hit.Health!.State!.CurrentHitPoints);
    }

    [Fact]
    public void CriticalCandidatesRequireSeparateVerifiedDisposition()
    {
        using var f = new Fixture();
        var r = f.Request() with { Origin = NativeDamageOriginKind.Attack, Attack = f.Attack(20),
            AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit };
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority());
        Assert.Equal("critical-resolution-required", result.Status);
        Assert.Null(result.Health);
        r = r with { AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
            CriticalEvidenceId = "verified-critical" };
        Assert.Equal("resolved", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority()).Status);
        Assert.Equal("unauthorized", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority(damage: false)).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { CriticalEvidenceId = null }, new Authority()).Status);
        Assert.Equal("critical-resolution-required", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { Attack = f.Attack(1) }, new Authority()).Status);
    }

    [Fact]
    public void StaleOwnerWrongAttackAndIndependentAuthorizationFailuresCannotMutateHealth()
    {
        using var f = new Fixture();
        var h = Health();
        var r = f.Request() with { Origin = NativeDamageOriginKind.Attack, Attack = f.Attack(15),
            AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit };
        Assert.Equal("stale-revision", NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            r with { ExpectedHealthRevision = 4 }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            r with { HealthOwnerId = "another" }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            r with { Attack = r.Attack! with { DefenderId = "other" } }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeVerifiedCombatDamage.Plan(f.Catalog, h, r, new Authority(attack: false)).Status);
        var denied = NativeVerifiedCombatDamage.Plan(f.Catalog, h, r, new Authority(health: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Health);
        Assert.Equal(12, h.CurrentHitPoints);
    }

    private static NativeVerifiedDamageRequest Coup(Fixture f, int amount = 12) =>
        f.Request(amount) with { Origin = NativeDamageOriginKind.AutomaticCriticalAttack,
            AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
            CriticalEvidenceId = "settled-critical-damage",
            AutomaticCriticalGrant = new("procedure", "encounter", "coup-attack", "attacker", "target", "source",
                NativeOffensiveFullTurnKind.CoupDeGrace) };

    [Fact]
    public void CoupDeGraceUsesAutomaticCriticalDamageAndMitigatedFortitudeDc()
    {
        using var f = new Fixture();
        var h = Health(25, 0);
        var damage = Coup(f) with { DamageModificationPercent = 50, ApplicableDamageReduction = [1] };
        var pending = NativeCoupDeGraceResolution.Plan(f.Catalog, h, new(damage), new Authority());
        Assert.Equal("fortitude-save-required", pending.Status);
        Assert.Equal(15, pending.FortitudeDc);
        Assert.Null(pending.Health);
        var success = NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(damage, new("save", 15)), new Authority());
        Assert.Equal("resolved", success.Status);
        Assert.True(success.FortitudeSucceeded);
        Assert.Equal(20, success.Health!.CurrentHitPoints);
        Assert.Null(success.Damage!.Attack);
        var failed = NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(damage, new("save", 14), "direct-zero"), new Authority());
        Assert.Equal("resolved", failed.Status);
        Assert.False(failed.FortitudeSucceeded);
        Assert.Equal(0, failed.Health!.CurrentHitPoints);
        Assert.False(failed.Health.Dead);
        Assert.True(failed.DirectZero!.ReachedZero);
        Assert.Null(failed.DirectZero.ExcessDamage);
        Assert.Equal(25, h.CurrentHitPoints);
    }

    [Fact]
    public void CoupDeGraceNeverRepeatsDirectZeroIfDamageAlreadyReachedZero()
    {
        using var f = new Fixture();
        var result = NativeCoupDeGraceResolution.Plan(f.Catalog, Health(5, 0),
            new(Coup(f), new("save", 5)), new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0, result.Health!.CurrentHitPoints);
        Assert.Null(result.DirectZero);
        Assert.False(result.Health.Dead);
        Assert.Equal("adjudication-required", NativeCoupDeGraceResolution.Plan(f.Catalog, Health(5, 0),
            new(Coup(f, 100), new("save", 5)), new Authority()).Status);
    }

    [Fact]
    public void CoupDeGraceRejectsUnverifiedCriticalAndUnresolvedExceptions()
    {
        using var f = new Fixture();
        var h = Health(25, 0);
        var d = Coup(f);
        Assert.Equal("invalid-input", NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(d with { CriticalEvidenceId = null }), new Authority()).Status);
        Assert.Equal("invalid-input", NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(d with { AutomaticCriticalGrant = d.AutomaticCriticalGrant! with { TargetId = "other" } }), new Authority()).Status);
        Assert.Equal("unauthorized", NativeCoupDeGraceResolution.Plan(f.Catalog, h, new(d), new Authority(attack: false)).Status);
        Assert.Equal("adjudication-required", NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(d with { DamageModificationPercent = 100 }), new Authority()).Status);
        var fractional = NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(Coup(f, 3) with { DamageModificationPercent = 50 }), new Authority());
        Assert.Equal("fortitude-save-required", fractional.Status);
        Assert.Equal(11, fractional.FortitudeDc);
        Assert.Equal("invalid-input", NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            new(d, new("save", 10)), new Authority()).Status);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(9)]
    public void DefensiveDamageGrantAppliesOnceAfterPercentageAndPreservesTarget(int reduction)
    {
        using var f = new Fixture();
        var r = f.Request(30) with { Origin = NativeDamageOriginKind.Attack, Attack = f.Attack(15),
            AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit,
            DamageModificationPercent = 50, ApplicableDamageReduction = [2] };
        var grant = new NativeDefensiveEffectGrant(r.EncounterId, "response", "ally",
            r.Attack!.AttackerId, r.TargetId, r.Attack.EventId, "shield-source", "shield-grant",
            NativeDefensiveEffectKind.FlatDamageReduction, reduction, "rolled", r.EventId, "shield");
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(25, 0),
            r with { DefensiveDamageGrant = grant }, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(13 - reduction, result.Mitigation!.FinalDamage);
        Assert.Equal(12 + reduction, result.Health!.State!.CurrentHitPoints);
        Assert.Equal("invalid-input", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { DefensiveDamageGrant = grant with { DamageEventId = "other-packet" } }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            f.Request() with { DefensiveDamageGrant = grant }, new Authority()).Status);
    }

    private sealed class SettlementAuthority(bool allowSettlement = true, bool allowMagic = true,
        bool allowZero = true, bool allowSave = true) : INativeCombatHealthSettlementAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => allowSave;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand c) =>
            c.Operation != NativeHealthOperation.RecordDamageAtZero || allowZero;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence e) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => allowMagic;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan d) => allowSettlement;
    }

    private static NativeMagicLifecycleSnapshot Magic(Fixture f, bool concentrating = false) =>
        new(f.Catalog.RulesetId, f.Catalog.Fingerprint, "magic-scope", 2, 1,
            concentrating ? [new("effect", "spell.fixture", "source", "grant", "create", "target", ["recipient"],
                2, 2, NativeMagicEffectPhase.Active, 0, 10,
                [new("commitment", NativeMagicMaintenanceKind.Concentration, "target", "fixture-maintenance")],
                null, null, [])] : [], [], []);

    private static NativeCombatHealthSettlementRequest Settlement(Fixture f, int damage) =>
        new(f.Request(damage), "magic-scope", 2, []);

    [Fact]
    public void SettlementStagesDamageAtZeroAndUnstableFailureTogether()
    {
        using var f = new Fixture();
        var health = Health(0, 2) with { StableAtZero = true };
        var magic = Magic(f);
        var command = Settlement(f, 5) with
            { AtZero = new("zero-event", NativeHealthResolution.OrdinaryDeathSavePolicy, false) };
        var result = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic, command, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0, result.Health!.CurrentHitPoints);
        Assert.Null(result.Health.TemporaryHitPoints);
        Assert.Equal(1, result.Health.DeathSaveFailures);
        Assert.False(result.Health.StableAtZero);
        Assert.Equal(health.Revision + 2, result.Health.Revision);
        Assert.Null(result.Condition);
        Assert.True(health.StableAtZero);
        Assert.Equal("adjudication-required", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { AtZero = null }, new SettlementAuthority()).Status);
        var absorbed = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Damage = command.Damage with { IncomingDamage = 1 } }, new SettlementAuthority());
        Assert.Equal("resolved", absorbed.Status);
        Assert.Equal(1, absorbed.Health!.DeathSaveFailures);
        Assert.False(absorbed.Health.StableAtZero);
        Assert.Equal(1, absorbed.Health.TemporaryHitPoints!.Remaining);
        Assert.Equal(0, absorbed.Damage!.Health!.ExcessDamage);
        var denied = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic, command,
            new SettlementAuthority(allowZero: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Health);
        Assert.Null(denied.Magic);
        Assert.Null(denied.Damage);
    }

    [Fact]
    public void ReachingZeroStagesExactConditionWithoutInventingDeathOrExtraFailure()
    {
        using var f = new Fixture();
        var health = Health(5, 0);
        var magic = Magic(f);
        var command = Settlement(f, 8) with { OrdinaryZeroPolicyId = NativeHealthResolution.OrdinaryDeathSavePolicy,
            ZeroConditionOccurrenceId = "zero-unconscious" };
        var result = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic, command, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0, result.Health!.CurrentHitPoints);
        Assert.False(result.Health.Dead);
        Assert.Equal(0, result.Health.DeathSaveFailures);
        Assert.Null(result.ZeroConsequence);
        Assert.Equal(new NativeHealthConditionChange("target", "condition.unconscious", "zero-unconscious", true), result.Condition);
        Assert.Equal("adjudication-required", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Damage = command.Damage with { IncomingDamage = 100 } }, new SettlementAuthority()).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DamageAndExactConcentrationSaveSettleThroughExistingMagicOwner(bool success)
    {
        using var f = new Fixture();
        var health = Health(25, 7);
        var magic = Magic(f, true);
        var policy = new NativeMagicConcentrationDamagePolicy("fixture-rule", "constitution", "fixture-mitigated", 2, 10, null);
        var evidence = new NativeMagicConcentrationDamageEvidence("concentration", "save-evidence", "effect", "commitment",
            "target", "damage-event", 10, policy, "save", "constitution", 10, success);
        var save = new NativeVerifiedSavingThrowRequest("encounter", "save", "target", policy.RuleId,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "constitution", 10,
            new("constitution", 1, 0, false, NativeProficiencyPlaytest.PolicyId, []),
            success ? 9 : 8, null, false, []);
        var command = Settlement(f, 30) with
        {
            Damage = f.Request(30) with { DamageModificationPercent = 50, ApplicableDamageReduction = [5] },
            Concentration = [new(NativeCombatDamageBasis.MitigatedDamage, evidence, save)]
        };
        var result = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic, command, new SettlementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(22, result.Health!.CurrentHitPoints);
        Assert.Equal(success ? NativeMagicEffectPhase.Active : NativeMagicEffectPhase.Terminated,
            Assert.Single(result.Magic!.Occurrences).Phase);
        Assert.Equal("concentration", Assert.Single(result.Magic.Receipts).EventId);
        Assert.Equal(NativeMagicEffectPhase.Active, Assert.Single(magic.Occurrences).Phase);
        var rejected = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic, command,
            new SettlementAuthority(allowMagic: false));
        Assert.Equal("unauthorized", rejected.Status);
        Assert.Null(rejected.Health);
        Assert.Null(rejected.Magic);
        Assert.Null(rejected.Damage);
        Assert.Equal("invalid-input", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Concentration = [new(NativeCombatDamageBasis.OrdinaryHpLost, evidence, save)] },
            new SettlementAuthority()).Status);
        Assert.Equal("invalid-input", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Concentration = [new(NativeCombatDamageBasis.MitigatedDamage, evidence with { DamageEventId = "other" }, save)] },
            new SettlementAuthority()).Status);
        Assert.Equal("stale-revision", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { ExpectedMagicRevision = 1 }, new SettlementAuthority()).Status);
        var contradiction = NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Concentration = [new(NativeCombatDamageBasis.MitigatedDamage,
                evidence with { SaveSucceeded = !success }, save)] }, new SettlementAuthority());
        Assert.Equal("invalid-input", contradiction.Status);
        Assert.Null(contradiction.Health);
        Assert.Null(contradiction.Magic);
        Assert.Equal("invalid-input", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Concentration = [new(NativeCombatDamageBasis.MitigatedDamage,
                evidence, save with { Dc = 9 })] }, new SettlementAuthority()).Status);
        Assert.Equal("unauthorized", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command, new SettlementAuthority(allowSave: false)).Status);
        Assert.Equal("critical-resolution-required", NativeCombatHealthSettlement.PlanDamage(f.Catalog, health, magic,
            command with { Concentration = [new(NativeCombatDamageBasis.MitigatedDamage, evidence,
                save with { FirstDie = 20, CriticalExtremesEnabled = true })] }, new SettlementAuthority()).Status);
    }

    private sealed class RecoveryAuthority(bool allow = true) : INativeCombatRecoveryAuthority
    {
        public bool Authorizes(NativeHealthState h, NativeHealthCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult outcome) => allow && (h.CurrentHitPoints != 0 || r.ZeroConditionOccurrenceId == "hp-unconscious");
    }

    private static NativeCombatRecoveryRequest Recovery(Fixture f, NativeHealthState h,
        NativeHealthOperation op, int amount = 0) =>
        new("encounter", "target", h.OwnerId, "source", f.Catalog.RulesetId, f.Catalog.Fingerprint,
            new("recovery", h.Revision, op, amount), h.CurrentHitPoints == 0 ? "hp-unconscious" : null);

    [Fact]
    public void DamageStabilizationAndHealingPreserveConditionProvenance()
    {
        using var f = new Fixture();
        var h = Health(5, 0);
        var damage = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, Magic(f),
            Settlement(f, 8) with { OrdinaryZeroPolicyId = NativeHealthResolution.OrdinaryDeathSavePolicy,
                ZeroConditionOccurrenceId = "hp-unconscious" }, new SettlementAuthority());
        Assert.Equal("resolved", damage.Status);
        Assert.True(damage.Condition!.Add);
        h = damage.Health!;
        var stabilize = NativeCombatRecoverySettlement.Plan(f.Catalog, h,
            Recovery(f, h, NativeHealthOperation.Stabilize), new RecoveryAuthority());
        Assert.Equal("resolved", stabilize.Status);
        Assert.True(stabilize.Health!.State!.StableAtZero);
        Assert.Null(stabilize.Condition);
        h = stabilize.Health.State;
        var heal = Recovery(f, h, NativeHealthOperation.Heal, 4);
        var rejected = NativeCombatRecoverySettlement.Plan(f.Catalog, h,
            heal with { ZeroConditionOccurrenceId = "independent-sleep" }, new RecoveryAuthority());
        Assert.Equal("unauthorized", rejected.Status);
        Assert.Null(rejected.Health);
        Assert.Null(rejected.Condition);
        var result = NativeCombatRecoverySettlement.Plan(f.Catalog, h, heal, new RecoveryAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(4, result.Health!.State!.CurrentHitPoints);
        Assert.False(result.Health.State.StableAtZero);
        Assert.Equal(damage.Condition with { Add = false }, result.Condition);
        Assert.Equal("stale-revision", NativeCombatRecoverySettlement.Plan(f.Catalog, result.Health.State,
            heal, new RecoveryAuthority()).Status);
    }

    [Theory]
    [InlineData(20, 0, 1, false, false)]
    [InlineData(1, 1, 0, true, false)]
    [InlineData(10, 0, 0, false, true)]
    public void DeathSaveUsesExactStartAndOnlyRealRecoveryEndsUnconsciousness(int face, int priorFailures,
        int hp, bool dead, bool stable)
    {
        using var f = new Fixture();
        var h = Health(0, 0) with { DeathSaveFailures = priorFailures, DeathSaveSuccesses = face == 10 ? 2 : 0 };
        var c = Recovery(f, h, NativeHealthOperation.DeathSave);
        c = c with { Health = c.Health with { DeathSavePolicyId = NativeHealthResolution.OrdinaryDeathSavePolicy,
                DeathSaveNaturalFace = face, DeathSaveTotal = face },
            DeathSaveBoundary = new("target", "logical-start", NativeEffectBoundaryPhase.Start),
            BoundaryReceiptId = "boundary-receipt" };
        var result = NativeCombatRecoverySettlement.Plan(f.Catalog, h, c, new RecoveryAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(hp, result.Health!.State!.CurrentHitPoints);
        Assert.Equal(dead, result.BecameDead);
        Assert.Equal(stable, result.Health.State.StableAtZero);
        if (hp > 0) Assert.Equal(new NativeHealthConditionChange("target", "condition.unconscious", "hp-unconscious", false), result.Condition);
        else Assert.Null(result.Condition);
        var wrong = NativeCombatRecoverySettlement.Plan(f.Catalog, h,
            c with { DeathSaveBoundary = c.DeathSaveBoundary! with { Phase = NativeEffectBoundaryPhase.End } },
            new RecoveryAuthority());
        Assert.Equal("invalid-timing", wrong.Status);
        Assert.Null(wrong.Health);
        Assert.Equal("unauthorized", NativeCombatRecoverySettlement.Plan(f.Catalog, h, c,
            new RecoveryAuthority(false)).Status);
    }

    [Fact]
    public void ZeroHealingDoesNotRemoveConditionAndDeadOwnerCannotRecover()
    {
        using var f = new Fixture();
        var h = Health(0, 0);
        var c = Recovery(f, h, NativeHealthOperation.Heal, 0);
        var result = NativeCombatRecoverySettlement.Plan(f.Catalog, h, c, new RecoveryAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.Condition);
        Assert.Equal("dead", NativeCombatRecoverySettlement.Plan(f.Catalog, h with { Dead = true }, c,
            new RecoveryAuthority()).Status);
    }

    [Theory]
    [InlineData(11, true)]
    [InlineData(10, false)]
    public void CoupDeGraceDerivesFortitudeFromSharedSaveAndExactMitigatedDc(int die, bool success)
    {
        using var f = new Fixture();
        var h = Health(25, 0);
        var damage = Coup(f) with { DamageModificationPercent = 50, ApplicableDamageReduction = [1] };
        var save = new NativeVerifiedSavingThrowRequest("encounter", "save", "target", damage.SourceId,
            f.Catalog.RulesetId, f.Catalog.Fingerprint, "fortitude", 15,
            new("constitution", 2, 0, ExtendedSaveModifier: 2), die, null, false, []);
        var request = new NativeCoupDeGraceRequest(damage, ZeroConsequenceEventId: success ? null : "direct-zero",
            VerifiedSave: save);
        var result = NativeCoupDeGraceResolution.Plan(f.Catalog, h, request, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(15, result.FortitudeDc);
        Assert.Equal(success, result.FortitudeSucceeded);
        Assert.Equal(success ? 20 : 0, result.Health!.CurrentHitPoints);
        Assert.Equal(25, h.CurrentHitPoints);
        var wrong = NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            request with { VerifiedSave = save with { Dc = 14 } }, new Authority());
        Assert.Equal("invalid-input", wrong.Status);
        Assert.Null(wrong.Health);
        Assert.Null(wrong.Damage);
        Assert.Equal("invalid-input", NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            request with { VerifiedSave = save with { SaveId = "constitution" } }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            request with { Save = new("other-save", 15) }, new Authority()).Status);
        var critical = NativeCoupDeGraceResolution.Plan(f.Catalog, h,
            request with { VerifiedSave = save with { FirstDie = 20, CriticalExtremesEnabled = true } }, new Authority());
        Assert.Equal("critical-resolution-required", critical.Status);
        Assert.Null(critical.Health);
        Assert.Null(critical.Damage);
    }

    private sealed class MovementAttackAuthority(bool allow = true) : INativeMovementAttackSettlementAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot m, NativeMagicConcentrationDamageEvidence e) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot m, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan d) => true;
        public bool Authorizes(NativeCombatEventState e, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeMovementAttackSettlementRequest r) => allow;
    }
    [Theory]
    [InlineData(15, true)]
    [InlineData(5, false)]
    public void MovementAttackSettlesExactChildWithoutAnotherAction(int die, bool hit)
    {
        using var f = new Fixture();
        var h = Health(12, 7);
        var m = Magic(f);
        var reactor = NativeCombatActivityResolution.Initialize("encounter", "attacker",
            NativeActionBudgetExperiment.Independent).State!;
        var mover = NativeCombatActivityResolution.Initialize("encounter", "target",
            NativeActionBudgetExperiment.Independent).State!;
        var e = new NativeCombatEventState("encounter", 5,
            [new(new("move", "target", "movement", NativeCombatEventKind.Activity, "path"),
                NativeCombatEventPhase.Before),
             new(new("reaction", "attacker", "source", NativeCombatEventKind.Reaction, "checkpoint",
                NativeCombatTriggerKind.Event, "move", NativeCombatEventPhase.Before, "trigger", "resource"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "reaction-open"),
             new(new("attack-event", "attacker", "source", NativeCombatEventKind.Activity, "attack-evidence",
                ParentId: "reaction", Timing: NativeCombatEventPhase.During), NativeCombatEventPhase.Before)]);
        var attack = f.Attack(die);
        var grant = new NativeMovementAttackGrant("encounter", "move", "checkpoint", "reaction",
            "attacker", "target", "source");
        var damage = Settlement(f, 10) with { Damage = f.Request(10) with
            { Origin = NativeDamageOriginKind.Attack, Attack = attack,
                AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit } };
        var command = new NativeMovementAttackSettlementRequest(grant, reactor.Revision, mover.Revision,
            attack, new("resolve-attack", e.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "attack-event", EvidenceId: "attack-result", Outcome: NativeCombatEventOutcome.Completed),
            hit ? damage : null);
        var result = NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, e, h, m, command,
            new MovementAttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(hit, result.Attack!.Attack!.Hit);
        Assert.Equal(grant, result.ConsumedGrant);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        if (hit)
        {
            Assert.Equal(9, result.Damage!.Health!.CurrentHitPoints);
            Assert.Null(result.Damage.Health.TemporaryHitPoints);
        }
        else Assert.Null(result.Damage);
        Assert.Equal(12, h.CurrentHitPoints);
        Assert.Equal(NativeCombatEventPhase.Before, e.Stack[^1].Phase);
        var denied = NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, e, h, m, command,
            new MovementAttackAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.ConsumedGrant);
        Assert.Null(denied.Events);
        Assert.Null(denied.Damage);
        Assert.Equal("invalid-input", NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, e, h, m,
            command with { Attack = attack with { DefenderId = "other" } }, new MovementAttackAuthority()).Status);
        Assert.Equal("stale-revision", NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, e, h, m,
            command with { ExpectedMoverRevision = mover.Revision + 1 }, new MovementAttackAuthority()).Status);
        Assert.Equal("invalid-input", NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, e, h, m,
            command with { Attack = attack with { AttackKind = "ranged" } }, new MovementAttackAuthority()).Status);
        Assert.Equal(hit ? "damage-required" : "invalid-input",
            NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, e, h, m,
                command with { Damage = hit ? null : damage }, new MovementAttackAuthority()).Status);
        void RejectAlias(NativeMovementAttackSettlementRequest request, NativeCombatEventState? state = null)
        {
            var rejected = NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, state ?? e, h, m,
                request, new MovementAttackAuthority());
            Assert.Equal("invalid-input", rejected.Status);
            Assert.Null(rejected.Events);
            Assert.Null(rejected.Damage);
            Assert.Null(rejected.ConsumedGrant);
        }
        RejectAlias(command with { Resolution = command.Resolution with { CommandId = grant.CheckpointId } });
        var aliasedAttack = attack with { EventId = grant.CheckpointId };
        var aliasedStack = e.Stack.Take(2).Append(e.Stack[^1] with
            { Opening = e.Stack[^1].Opening with { ActivityId = grant.CheckpointId } }).ToArray();
        RejectAlias(command with { Attack = aliasedAttack,
            Resolution = command.Resolution with { ActivityId = grant.CheckpointId },
            Damage = hit ? damage with { Damage = damage.Damage with { Attack = aliasedAttack } } : null },
            e with { Stack = aliasedStack });
        if (hit)
            RejectAlias(command with { Damage = damage with
                { Damage = damage.Damage with { EventId = grant.CheckpointId } } });
        Assert.Equal("invalid-timing", NativeMovementAttackSettlement.Plan(f.Catalog, reactor, mover, result.Events, h, m,
            command with { Resolution = command.Resolution with { ExpectedRevision = result.Events.Revision } },
            new MovementAttackAuthority()).Status);
    }
}
