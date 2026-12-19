using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeRestResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeRestAuthority
    {
        public bool Authorizes(NativeRestContext context, NativeRestCommand command) => allowed;
    }
    private static NativeRestContext Context(NativeRecoveryEvent rest = NativeRecoveryEvent.ShortRest)
    {
        NativeHitDieEntitlement warlock = new("warlock", "class.warlock", 8, 3);
        NativeHitDieEntitlement other = new("other", "class.other", 10, 2);
        return new("rest", rest,
            new("character", 5, 30, 6, new("temp", 4), false, false,
                [new(warlock, 2), new(other, 1)]),
            new(1, "first-party-001", "fixture", "partial",
                new Dictionary<string, NativeNumeric>
                {
                    ["hit-points.maximum"] = new("resolved", 30),
                    ["ability.constitution.modifier"] = new("resolved", 2)
                }, [], [new("resource.pact-magic", 2, 0, "short-or-long-rest"),
                    new("resource.example", 3, 1, "long-rest")], [], [],
                HitDieEntitlements: new("resolved", [warlock, other])));
    }

    private static NativeRestCommand Short() => new(5,
        new("test-short-policy", 0, false, []),
        [new("die1", "warlock", 4), new("die2", "other", 8)], []);

    [Fact]
    public void RestStagesMixedDiceHealingAndExistingResourceRecoveryTogether()
    {
        var context = Context();
        var result = NativeRestResolution.Resolve(context, Short(), new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(2, result.HitDiceSpent);
        Assert.Equal(16, result.HitPointsRegained);
        Assert.Equal(22, result.Health!.CurrentHitPoints);
        Assert.Equal(6L, result.Health.Revision);
        Assert.Equal(1, result.Health.HitDice[0].Remaining);
        Assert.Equal(0, result.Health.HitDice[1].Remaining);
        Assert.Equal(2, result.Resources!.Single(p => p.ResourceId == "resource.pact-magic").Current);
        Assert.Equal(1, result.Resources!.Single(p => p.ResourceId == "resource.example").Current);
        Assert.Equal(4, result.Health.TemporaryHitPoints!.Remaining);
        Assert.Equal(6, context.Health.CurrentHitPoints);
        Assert.Equal(2, context.Health.HitDice[0].Remaining);
    }

    [Fact]
    public void InvalidSecondSpendAndUnresolvedResourceReturnNoCommittableState()
    {
        var c = Context();
        var cmd = Short();
        var bad = NativeRestResolution.Resolve(c, cmd with
        { HitDieSpends = [cmd.HitDieSpends[0], new("bad", "other", 11)] }, new Authority());
        Assert.Equal("invalid-roll", bad.Status);
        Assert.Null(bad.Health);
        Assert.Null(bad.Resources);
        var unavailable = NativeRestResolution.Resolve(c with
        {
            Character = c.Character with { Resources = [new("resource.unknown", 2, 1, "unsupported")] }
        }, cmd, new Authority());
        Assert.Equal("resource-recovery-unresolved", unavailable.Status);
        Assert.Null(unavailable.Health);
        Assert.Equal("resource.unknown", Assert.Single(unavailable.UnresolvedResourceIds!));
        Assert.Equal("stale-revision", NativeRestResolution.Resolve(c,
            cmd with { ExpectedRevision = 4 }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeRestResolution.Resolve(c, cmd, new Authority(false)).Status);
        Assert.Equal("health-projection-unresolved", NativeRestResolution.Resolve(c with
        { Health = c.Health with { MaximumHitPoints = 40 } }, cmd, new Authority()).Status);
    }

    [Theory]
    [InlineData(NativeRecoveryEvent.ShortRest)]
    [InlineData(NativeRecoveryEvent.LongRest)]
    public void VerifiedOrdinaryRecoverySharesRestAndDoesNotRecoverLegacySlotsTwice(NativeRecoveryEvent rest)
    {
        var c = Context(rest);
        var ordinary = NativeOrdinaryCastingResourceProjection.Project(20,
            NativeOrdinaryCastingProfile.SpellPoints,
            new Dictionary<string, int> { ["resource.spell-points"] = 30 }, 1);
        c = c with { OrdinaryCasting = ordinary, Character = c.Character with
        {
            Resources = c.Character.Resources.Concat(new NativeResource[]
                { new("resource.spell-slot.1", 4, null, "unsupported") }).ToArray()
        }};
        var command = rest == NativeRecoveryEvent.ShortRest ? Short() :
            new NativeRestCommand(5, new("test-long-policy", 0, true, []), [], []);
        var result = NativeRestResolution.Resolve(c, command, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.DoesNotContain(result.Resources!, r => r.ResourceId == "resource.spell-slot.1");
        Assert.Equal(2, result.Resources!.Single(r => r.ResourceId == "resource.pact-magic").Current);
        var plan = Assert.IsType<NativeOrdinaryCastingResourcePlan>(result.OrdinaryCasting);
        if (rest == NativeRecoveryEvent.LongRest)
        {
            Assert.Equal(new NativeCastingResourceMutation("resource.spell-points", 30, 133),
                Assert.Single(plan.Mutations));
            Assert.Equal(new NativeCastingTierUsageMutation(1, 0), plan.TierUsage);
        }
        else
        {
            Assert.Empty(plan.Mutations);
            Assert.Null(plan.TierUsage);
        }
        var missing = NativeRestResolution.Resolve(c with { OrdinaryCasting = null }, command, new Authority());
        Assert.Equal("ordinary-casting-unresolved", missing.Status);
        Assert.Null(missing.Health);
        var bad = NativeRestResolution.Resolve(c with
            { OrdinaryCasting = ordinary with { HighTierMask = null } }, command, new Authority());
        Assert.Equal("ordinary-casting-unresolved", bad.Status);
        Assert.Null(bad.Resources);
        Assert.Null(bad.OrdinaryCasting);
        Assert.Equal("unauthorized", NativeRestResolution.Resolve(c, command, new Authority(false)).Status);
    }

    [Fact]
    public void VerifiedRestContributionUsesSharedHealingAndActualDieCount()
    {
        var c = Context();
        var contribution = new NativeRestHealingContribution(
            "benefit", "fixture.rest-benefit", "fixture.rest-benefit", 5, 2);
        var cmd = Short() with { HealingContributions = [contribution] };
        var result = NativeRestResolution.Resolve(c, cmd, new Authority());
        Assert.Equal(27, result.Health!.CurrentHitPoints);
        Assert.Equal(21, result.HitPointsRegained);
        Assert.Equal("invalid-rest-effects", NativeRestResolution.Resolve(c,
            cmd with { HitDieSpends = [] }, new Authority()).Status);
        Assert.Equal("invalid-rest-effects", NativeRestResolution.Resolve(c,
            cmd with { HealingContributions = [contribution, contribution with { EventId = "second-benefit" }] },
            new Authority()).Status);
    }

    [Fact]
    public void LongRestUsesExplicitAuthorizedPolicyAndNoAutomaticExtraRecovery()
    {
        var c = Context(NativeRecoveryEvent.LongRest);
        var cmd = new NativeRestCommand(5, new("test-long-policy", 0, true,
            [new("warlock", 1)], "temp"), [], []);
        var result = NativeRestResolution.Resolve(c, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(30, result.Health!.CurrentHitPoints);
        Assert.Equal(3, result.Health.HitDice[0].Remaining);
        Assert.Equal(1, result.Health.HitDice[1].Remaining);
        Assert.Null(result.Health.TemporaryHitPoints);
        Assert.All(result.Resources!, change => Assert.Equal(change.Maximum, change.Current));
        Assert.Equal("rest-policy-unresolved", NativeRestResolution.Resolve(Context(), cmd, new Authority()).Status);
        Assert.Equal("invalid-recovery", NativeRestResolution.Resolve(c, cmd with
        { Policy = cmd.Policy with { RecoverHitDice = [new("warlock", 2)] } }, new Authority()).Status);
    }
    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(5, 0, 2)]
    [InlineData(5, 4, 5)]
    [InlineData(5, 5, 5)]
    public void FirstPartyLongRestHealsFullyAndRecoversUpToHalfSpentDice(
        int earned, int remaining, int after)
    {
        var c = Context(NativeRecoveryEvent.LongRest);
        var pool = c.Health.HitDice[0].Entitlement with { Maximum = earned };
        c = c with { Health = c.Health with { HitDice = [new(pool, remaining)] },
            Character = c.Character with { HitDieEntitlements = new("resolved", [pool]) } };
        var cmd = new NativeRestCommand(5,
            new(NativeRestResolution.FirstPartyLongRestPolicyId, 0, true, []), [], []);
        var result = NativeRestResolution.Resolve(c, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(30, result.Health!.CurrentHitPoints);
        Assert.Equal(after, Assert.Single(result.Health.HitDice).Remaining);
        Assert.Equal(6, result.Health.Revision);
        Assert.Equal("rest-policy-unresolved", NativeRestResolution.Resolve(c, cmd with
            { Policy = cmd.Policy with { RecoverHitDice = [new(pool.OccurrenceId, 1)] } }, new Authority()).Status);
    }

    [Fact]
    public void FirstPartyLongRestUsesOneBudgetAcrossAllClassPools()
    {
        var c = Context(NativeRecoveryEvent.LongRest);
        c = c with { Health = c.Health with { HitDice = c.Health.HitDice
            .Select(pool => pool with { Remaining = 0 }).ToArray() } };
        var cmd = new NativeRestCommand(5,
            new(NativeRestResolution.FirstPartyLongRestPolicyId, 0, true, []), [], []);
        var result = NativeRestResolution.Resolve(c, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal([0, 2], result.Health!.HitDice.Select(p => p.Remaining).ToArray());
    }

}
