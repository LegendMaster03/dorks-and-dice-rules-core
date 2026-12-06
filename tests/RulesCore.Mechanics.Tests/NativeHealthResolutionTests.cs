using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeHealthResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => allowed;
    }

    private static NativeHealthState State() => new("character", 5, 30, 12, null,
        false, false, [new(new("warlock", "class.warlock", 8, 3), 2),
            new(new("other", "class.other", 10, 2), 1)]);
    private static NativeHealthCommand Command(NativeHealthOperation operation, int amount = 0) =>
        new("event", 5, operation, amount);
    private static NativeHealthResult Apply(NativeHealthState state, NativeHealthCommand command) =>
        NativeHealthResolution.Apply(state, command, new Authority());

    [Fact]
    public void HealingCapsAtMaximumAndNeverChangesTemporaryHitPointsOrDice()
    {
        var state = State() with { TemporaryHitPoints = new("grant", 7) };
        var result = Apply(state, Command(NativeHealthOperation.Heal, 50));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(18, result.HitPointsRegained);
        Assert.Equal(30, result.State!.CurrentHitPoints);
        Assert.Equal(7, result.State.TemporaryHitPoints!.Remaining);
        Assert.Equal(2, result.State.HitDice[0].Remaining);
        Assert.Equal(12, state.CurrentHitPoints);
        Assert.Equal(6L, result.State.Revision);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void HitDieSpendIsAtomicAndUsesSelectedDieAndExplicitMinimum(int minimum, int expected)
    {
        var state = State();
        var cmd = Command(NativeHealthOperation.SpendHitDie) with
        {
            HitDieOccurrenceId = "warlock", DieRoll = 1,
            ConstitutionModifier = -3, MinimumDieHealing = minimum
        };
        var result = Apply(state, cmd);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.HitPointsRegained);
        Assert.Equal(1, result.State!.HitDice[0].Remaining);
        Assert.Equal(1, result.State.HitDice[1].Remaining);
        Assert.Equal(2, state.HitDice[0].Remaining);
        Assert.Equal("invalid-roll", Apply(state, cmd with { DieRoll = 9 }).Status);
        Assert.Equal("insufficient-resource", Apply(state with { HitDice =
            [state.HitDice[0] with { Remaining = 0 }] }, cmd).Status);
        Assert.Equal("stale-revision", Apply(result.State, cmd).Status);
    }

    [Fact]
    public void TemporaryHitPointsNeverStackAndExpirationIsSourceSpecific()
    {
        var state = State() with { TemporaryHitPoints = new("old", 7) };
        var cmd = Command(NativeHealthOperation.GrantTemporaryHitPoints, 4) with { TemporaryGrantId = "new" };
        Assert.Equal("choice-required", Apply(state, cmd).Status);
        var kept = Apply(state, cmd with { TemporaryChoice = NativeTemporaryHitPointChoice.KeepExisting });
        Assert.Equal(7, kept.State!.TemporaryHitPoints!.Remaining);
        var accepted = Apply(state, cmd with { TemporaryChoice = NativeTemporaryHitPointChoice.AcceptNew });
        Assert.Equal(new NativeTemporaryHitPoints("new", 4), accepted.State!.TemporaryHitPoints);
        var expire = Command(NativeHealthOperation.ExpireTemporaryHitPoints) with { ExpectedRevision = 6, TemporaryGrantId = "old" };
        Assert.Equal("temporary-grant-mismatch", Apply(accepted.State, expire).Status);
        Assert.Null(Apply(accepted.State, expire with { TemporaryGrantId = "new" }).State!.TemporaryHitPoints);
        Assert.Equal(12, accepted.State.CurrentHitPoints);
    }

    [Fact]
    public void StabilizationDoesNotHealOrReviveAndZeroRecoveryIsExplicit()
    {
        var zero = State() with { CurrentHitPoints = 0 };
        var stabilized = Apply(zero, Command(NativeHealthOperation.Stabilize));
        Assert.True(stabilized.State!.StableAtZero);
        Assert.Equal(0, stabilized.State.CurrentHitPoints);
        var healed = Apply(stabilized.State, Command(NativeHealthOperation.Heal, 3) with { ExpectedRevision = 6 });
        Assert.True(healed.RecoveredFromZero);
        Assert.False(healed.State!.StableAtZero);
        var dead = zero with { Dead = true };
        Assert.Equal("dead", Apply(dead, Command(NativeHealthOperation.Heal, 3)).Status);
        Assert.Equal("dead", Apply(dead, Command(NativeHealthOperation.Stabilize)).Status);
    }

    [Fact]
    public void RecoveryRequiresAuthorizedBoundedAllocationsAndDoesNotHeal()
    {
        var state = State();
        var cmd = Command(NativeHealthOperation.RecoverHitDice) with { HitDieRecovery = [new("warlock", 1)] };
        var result = Apply(state, cmd);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3, result.State!.HitDice[0].Remaining);
        Assert.Equal(1, result.State.HitDice[1].Remaining);
        Assert.Equal(12, result.State.CurrentHitPoints);
        Assert.Equal("invalid-recovery", Apply(state, cmd with { HitDieRecovery = [new("warlock", 2)] }).Status);
        Assert.Equal("unauthorized", NativeHealthResolution.Apply(state, cmd, new Authority(false)).Status);
    }

    [Fact]
    public void PublishedBardAndWarlockRetainIndependentClassHitDicePools()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (!File.Exists(Path.Combine(root, "first-party-001", "native", "classes", "base", "warlock", "warlock.json"))) continue;
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var request = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string, int>(), [new("class.warlock", 3, "warlock")]);
            var result = NativeHitDieEntitlements.Project(catalog, request);
            Assert.Equal("resolved", result.Status);
            Assert.Equal(new NativeHitDieEntitlement("warlock", "class.warlock", 8, 3), Assert.Single(result.Pools));
            var bard = NativeHitDieEntitlements.Project(catalog,
                request with { Advancements = [new("class.bard", 3, "bard")] });
            Assert.Equal("resolved", bard.Status);
            Assert.Equal(new NativeHitDieEntitlement("bard", "class.bard", 8, 3), Assert.Single(bard.Pools));
            var multiclass = NativeHitDieEntitlements.Project(catalog,
                request with { Advancements = [new("class.bard", 3, "bard"), new("class.warlock", 3, "warlock")] });
            Assert.Equal("resolved", multiclass.Status);
            Assert.Equal(2, multiclass.Pools.Count);
            Assert.Contains(bard.Pools[0], multiclass.Pools);
            Assert.Contains(result.Pools[0], multiclass.Pools);
            return;
        }
        throw new InvalidOperationException("Native rules unavailable.");
    }

    private static NativeHealthCommand DeathSave(NativeHealthState state, int face, int? total = null) =>
        new("death-save-" + state.Revision, state.Revision, NativeHealthOperation.DeathSave,
            DeathSavePolicyId: NativeHealthResolution.OrdinaryDeathSavePolicy,
            DeathSaveNaturalFace: face, DeathSaveTotal: total ?? face);

    [Fact]
    public void OrdinaryDeathSaveCountsNonconsecutiveSuccessesAndFailuresAndResetsOnStability()
    {
        var s = State() with { CurrentHitPoints = 0 };
        foreach (var face in new[] { 10, 4, 14, 6 })
        {
            var r = Apply(s, DeathSave(s, face));
            Assert.Equal("resolved", r.Status);
            s = r.State!;
        }
        Assert.Equal(2, s.DeathSaveSuccesses);
        Assert.Equal(2, s.DeathSaveFailures);
        var stable = Apply(s, DeathSave(s, 10)).State!;
        Assert.True(stable.StableAtZero);
        Assert.Equal(0, stable.DeathSaveSuccesses);
        Assert.Equal(0, stable.DeathSaveFailures);
        Assert.Equal("ineligible", Apply(stable, DeathSave(stable, 20)).Status);
    }

    [Fact]
    public void NaturalOneAndTwentyHaveTheirOrdinaryDeathSaveEffects()
    {
        var s = State() with { CurrentHitPoints = 0, DeathSaveFailures = 1, DeathSaveSuccesses = 1 };
        var dead = Apply(s, DeathSave(s, 1, 30));
        Assert.True(dead.State!.Dead);
        Assert.Equal(3, dead.State.DeathSaveFailures);
        Assert.False(dead.State.StableAtZero);
        var recovered = Apply(s, DeathSave(s, 20, 1));
        Assert.True(recovered.RecoveredFromZero);
        Assert.Equal(1, recovered.State!.CurrentHitPoints);
        Assert.Equal(0, recovered.State.DeathSaveFailures);
        Assert.Equal(0, recovered.State.DeathSaveSuccesses);
        Assert.Equal("dead", Apply(dead.State, DeathSave(dead.State, 20)).Status);
    }

    [Fact]
    public void DeathSaveUsesVerifiedTotalAndExactApplicablePolicy()
    {
        var s = State() with { CurrentHitPoints = 0 };
        Assert.Equal(1, Apply(s, DeathSave(s, 9, 10)).State!.DeathSaveSuccesses);
        Assert.Equal("unsupported-policy", Apply(s, DeathSave(s, 10) with { DeathSavePolicyId = null }).Status);
        Assert.Equal("invalid-input", Apply(s, DeathSave(s, 21)).Status);
        Assert.Equal("unauthorized", NativeHealthResolution.Apply(s, DeathSave(s, 10), new Authority(false)).Status);
        Assert.Equal("ineligible", Apply(State(), DeathSave(State(), 10)).Status);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void VerifiedDamageAtZeroEndsStabilityAndRecordsApplicableFailures(bool critical, int count)
    {
        var s = State() with { CurrentHitPoints = 0, StableAtZero = true };
        var c = new NativeHealthCommand("damage-consequence", s.Revision,
            NativeHealthOperation.RecordDamageAtZero, 5,
            DeathSavePolicyId: NativeHealthResolution.OrdinaryDeathSavePolicy, CriticalDamageAtZero: critical);
        var result = Apply(s, c);
        Assert.Equal("resolved", result.Status);
        Assert.False(result.State!.StableAtZero);
        Assert.Equal(count, result.State.DeathSaveFailures);
        Assert.Equal("stale-revision", Apply(result.State, c).Status);
        Assert.Equal("adjudication-required", Apply(s, c with { Amount = 30 }).Status);
        Assert.Equal("invalid-input", Apply(s, c with { Amount = 0 }).Status);
    }

    [Fact]
    public void HealingAndExplicitStabilizationResetDeathSaveCounters()
    {
        var s = State() with { CurrentHitPoints = 0, DeathSaveFailures = 2, DeathSaveSuccesses = 1 };
        var heal = Apply(s, Command(NativeHealthOperation.Heal, 2));
        Assert.Equal(0, heal.State!.DeathSaveFailures);
        Assert.Equal(0, heal.State.DeathSaveSuccesses);
        var stabilize = Apply(s, Command(NativeHealthOperation.Stabilize));
        Assert.True(stabilize.State!.StableAtZero);
        Assert.Equal(0, stabilize.State.DeathSaveFailures);
        Assert.Equal(0, stabilize.State.DeathSaveSuccesses);
    }

    [Fact]
    public void AuthorizedDirectZeroConsequenceIsNotDamageOrDeath()
    {
        var s = State();
        var c = Command(NativeHealthOperation.ReduceToZero);
        var r = Apply(s, c);
        Assert.Equal("resolved", r.Status);
        Assert.True(r.ReachedZero);
        Assert.Equal(0, r.State!.CurrentHitPoints);
        Assert.False(r.State.Dead);
        Assert.False(r.DamagedAtZero);
        Assert.Null(r.ExcessDamage);
        Assert.Equal("unauthorized", NativeHealthResolution.Apply(s, c, new Authority(false)).Status);
        var withTemporary = Apply(s with { TemporaryHitPoints = new("grant", 4) }, c);
        Assert.Equal("resolved", withTemporary.Status);
        Assert.Equal(0, withTemporary.State!.CurrentHitPoints);
        Assert.Equal(new NativeTemporaryHitPoints("grant", 4), withTemporary.State.TemporaryHitPoints);
        Assert.True(withTemporary.ReachedZero);
        Assert.False(withTemporary.State.Dead);
        Assert.False(withTemporary.DamagedAtZero);
        Assert.Null(withTemporary.TemporaryHitPointsLost);
        Assert.Null(withTemporary.ExcessDamage);
        Assert.Equal("invalid-input", Apply(s, c with { Amount = 12 }).Status);
    }
}
