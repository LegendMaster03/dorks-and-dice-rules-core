using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardSharedFeaturesTests
{
    private sealed class Authority(bool allowed = true) : INativeBardSharedFeatureAuthority
    {
        public bool AuthorizesRestoration(NativeBardRestorationContext context,
            NativeBardRestorationCommand command) => allowed;
        public bool AuthorizesKnowledge(NativeBardKnowledgeContext context) => allowed;
        public bool AuthorizesCountercharm(NativeBardCountercharmContext context,
            NativeBardCountercharmCommand command) => allowed;
    }

    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "bard-artistic-expressions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native Bard rules unavailable.");
    }

    private static NativeBardSharedFeatureSource Source(int level, NativeCatalogSnapshot? catalog = null)
    {
        var features = new List<string>();
        if (level >= 1) features.Add("class-feature.bard.bardic-knowledge");
        if (level >= 2) features.Add("class-feature.bard.restorative-expression");
        if (level >= 6) features.Add("class-feature.bard.countercharm-level-6");
        return new("bard", level, new(1, catalog?.RulesetId ?? "fixture",
            catalog?.Fingerprint ?? "fixture", "partial", new Dictionary<string, NativeNumeric>(),
            features, [], [], []));
    }

    [Theory]
    [InlineData(2, 6)]
    [InlineData(9, 8)]
    [InlineData(13, 10)]
    [InlineData(17, 12)]
    public void RestorativeContributionScalesOncePerRecipientNotPerDie(int level, int faces)
    {
        var c = new NativeBardRestorationContext(Source(level), "bard", "rest", 5,
            NativeRecoveryEvent.ShortRest, 3, true, true, false);
        var cmd = new NativeBardRestorationCommand("benefit", 5, faces);
        var result = NativeBardSharedFeatures.Restore(c, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(faces, result.HealingContribution);
        Assert.Equal(6L, result.NextRevision);
        Assert.Equal("already-benefited", NativeBardSharedFeatures.Restore(
            c with { AlreadyBenefited = true }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-rest", NativeBardSharedFeatures.Restore(
            c with { HitDiceSpent = 0 }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-rest", NativeBardSharedFeatures.Restore(
            c with { Rest = NativeRecoveryEvent.LongRest }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-rest", NativeBardSharedFeatures.Restore(
            c with { HealingEligible = false }, cmd, new Authority()).Status);
        Assert.Equal("invalid-roll", NativeBardSharedFeatures.Restore(
            c, cmd with { HealingRoll = faces + 1 }, new Authority()).Status);
        Assert.Equal("stale-revision", NativeBardSharedFeatures.Restore(
            c, cmd with { ExpectedRevision = 4 }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardSharedFeatures.Restore(c, cmd, new Authority(false)).Status);
        Assert.Equal("feature-unavailable", NativeBardSharedFeatures.Restore(
            c with { Source = Source(1) }, cmd, new Authority()).Status);
    }

    private sealed class RestAuthority : INativeRestAuthority
    {
        public bool Authorizes(NativeRestContext context, NativeRestCommand command) => true;
    }

    [Theory]
    [InlineData(4, NativeRecoveryEvent.ShortRest, 1, 1)]
    [InlineData(5, NativeRecoveryEvent.ShortRest, 3, 1)]
    [InlineData(5, NativeRecoveryEvent.LongRest, 3, 5)]
    public void BardContributionsAndResourcesComposeWithMergedRestAndOrdinaryCasting(
        int level, NativeRecoveryEvent rest, int inspiration, int initiations)
    {
        var die = new NativeHitDieEntitlement("bard-track", "class.bard", 8, level);
        var health = new NativeHealthState("bard", 5, 40, 10, null, false, false,
            [new(die, level)]);
        var character = Source(level).Character with
        {
            Values = new Dictionary<string, NativeNumeric>
            {
                ["hit-points.maximum"] = new("resolved", 40),
                ["ability.constitution.modifier"] = new("resolved", 2)
            },
            Resources = [
                new(NativeBardInspiration.ResourceId, 3, 1,
                    NativeBardIndependentMechanics.InspirationRecoversOnShortRest(level)
                        ? "short-or-long-rest" : "long-rest"),
                new(NativeBardSinging.ResourceId, level, 1, "long-rest")
            ],
            HitDieEntitlements = new("resolved", [die])
        };
        // Independent fixture ordinary pool, not a grant of Bard spellcasting.
        var ordinary = NativeOrdinaryCastingResourceProjection.Project(3,
            NativeOrdinaryCastingProfile.SpellPoints,
            new Dictionary<string, int> { ["resource.spell-points"] = 2 }, 0);
        var context = new NativeRestContext("rest", rest, health, character, ordinary);
        var benefit = NativeBardSharedFeatures.PlanRestHealing(
            new(Source(level), "bard", "rest", 5, rest,
                rest == NativeRecoveryEvent.ShortRest ? 1 : 0, true, true, false),
            new("benefit", 5, 4), new Authority());
        var command = rest == NativeRecoveryEvent.ShortRest
            ? new NativeRestCommand(5, new("fixture", 0, false, []),
                [new("die", "bard-track", 3)], [benefit!])
            : new NativeRestCommand(5, new("fixture", 0, true, []), [], []);
        if (rest == NativeRecoveryEvent.ShortRest) Assert.NotNull(benefit);
        else Assert.Null(benefit);
        var result = NativeRestResolution.Resolve(context, command, new RestAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(rest == NativeRecoveryEvent.ShortRest ? 19 : 40, result.Health!.CurrentHitPoints);
        Assert.Equal(inspiration, result.Resources!.Single(r => r.ResourceId == NativeBardInspiration.ResourceId).Current);
        Assert.Equal(initiations, result.Resources!.Single(r => r.ResourceId == NativeBardSinging.ResourceId).Current);
        Assert.NotNull(result.OrdinaryCasting);
        if (rest == NativeRecoveryEvent.ShortRest)
            Assert.Empty(result.OrdinaryCasting!.Mutations);
        else
            Assert.Equal(new NativeCastingResourceMutation("resource.spell-points", 2, 14),
                Assert.Single(result.OrdinaryCasting!.Mutations));
    }

    [Fact]
    public void KnowledgeAppliesOnlyToAuthorizedRecallCheckAndUsesSharedCancellation()
    {
        var catalog = Catalog();
        var c = new NativeBardKnowledgeContext(Source(1, catalog), "check", "skill.history",
            new("ability-check", "affected-creature", "intelligence"), NativeBardLoreTopic.Legends, true, []);
        Assert.Equal(NativeRollMode.Advantage, NativeBardSharedFeatures.ResolveKnowledge(catalog, c, new Authority()).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeBardSharedFeatures.ResolveKnowledge(catalog,
            c with { OtherDisadvantage = true, OtherAdvantage = true }, new Authority()).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeBardSharedFeatures.ResolveKnowledge(catalog,
            c with { ConditionIds = ["condition.poisoned"] }, new Authority()).Mode);
        Assert.Equal("ineligible-check", NativeBardSharedFeatures.ResolveKnowledge(catalog,
            c with { IsEligibleRecallCheck = false }, new Authority()).Status);
        Assert.Equal("ineligible-check", NativeBardSharedFeatures.ResolveKnowledge(catalog,
            c with { SkillId = "competency.painting" }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardSharedFeatures.ResolveKnowledge(catalog, c, new Authority(false)).Status);
    }

    [Theory]
    [InlineData(NativeBardCountercharmTrigger.Fear)]
    [InlineData(NativeBardCountercharmTrigger.Charm)]
    public void CountercharmAuthorizesOneRerollOfExactFailedSave(NativeBardCountercharmTrigger trigger)
    {
        var catalog = Catalog();
        var c = new NativeBardCountercharmContext(Source(6, catalog), "ally", "failed-save", 5,
            trigger, true, true, true, 30, true, false,
            new("saving-throw", "affected-creature", "wisdom"), []);
        var cmd = new NativeBardCountercharmCommand("reaction", 5);
        var result = NativeBardSharedFeatures.ResolveCountercharm(catalog, c, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeRollMode.Advantage, result.Mode);
        Assert.Equal("failed-save", result.FailedSaveEventId);
        Assert.Equal(6L, result.NextRevision);
        Assert.Equal(NativeRollMode.Normal, NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c with { OtherDisadvantage = true }, cmd, new Authority()).Mode);
        Assert.Equal("already-countercharmed", NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c with { AlreadyCountercharmed = true }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-save", NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c with { DistanceFeet = 31 }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-save", NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c with { ReactionAvailable = false }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-save", NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c with { FailedEligibleSave = false }, cmd, new Authority()).Status);
        Assert.Equal("feature-unavailable", NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c with { Source = Source(5, catalog) }, cmd, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardSharedFeatures.ResolveCountercharm(catalog,
            c, cmd, new Authority(false)).Status);
    }
}
