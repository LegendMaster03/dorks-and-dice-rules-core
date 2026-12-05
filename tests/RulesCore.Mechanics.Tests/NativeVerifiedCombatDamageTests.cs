using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeVerifiedCombatDamageTests
{
    private sealed class Authority(bool damage = true, bool attack = true, bool health = true) : INativeCombatDamageAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState state, NativeVerifiedDamageRequest request) => damage;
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
    public void ImmunityAndFractionalRoundingDoNotInventDamage()
    {
        using var f = new Fixture();
        var h = Health();
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            f.Request() with { DamageModificationPercent = 100 }, new Authority());
        Assert.Equal(0, result.Health!.HitPointsLost);
        Assert.Equal(h.TemporaryHitPoints, result.Health.State!.TemporaryHitPoints);
        Assert.False(result.Health.ReachedZero);
        var unresolved = NativeVerifiedCombatDamage.Plan(f.Catalog, h,
            f.Request(3) with { DamageModificationPercent = 50 }, new Authority());
        Assert.Equal("rounding-unresolved", unresolved.Status);
        Assert.Null(unresolved.Health);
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
}
