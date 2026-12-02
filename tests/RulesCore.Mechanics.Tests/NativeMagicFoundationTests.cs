using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;
using static RulesCore.Mechanics.NativeStandardSpellResources;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicFoundationTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native",
                "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(
                    NativeRulesetLayout.Resolve(root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Fact]
    public void PublishedStructuredFactsSupportDerivedMethodCompatibility()
    {
        var catalog = Catalog();
        var facts = new List<NativeSpellFacts>();
        for (int offset = 0; ; offset += 100)
        {
            var page = catalog.Search(category: "spell", offset: offset, limit: 100);
            foreach (var item in page.Items)
            {
                var result = NativeSpellCompatibility.Read(catalog, item.Id);
                Assert.True(result.Status == "resolved", item.Id + ": " + result.Reason);
                facts.Add(Assert.IsType<NativeSpellFacts>(result.Facts));
            }
            if (offset + page.Items.Length >= page.Total) break;
        }
        Assert.NotEmpty(facts);
        // Check the predicate on actual canonical structured data, without
        // pinning the growing corpus size or treating compatibility as access.
        foreach (var spell in facts)
        {
            Assert.Equal(spell.Verbal && !spell.Material, Compatible(spell, NativeCastingMethod.Vocal));
            Assert.Equal(spell.Somatic && spell.HasInscriptionCompatibleTime, Compatible(spell, NativeCastingMethod.Inscribed));
            Assert.Equal(spell.Material, Compatible(spell, NativeCastingMethod.Material));
        }
        var fireball = Assert.Single(facts.Where(x => x.SpellId == "spell.fireball"));
        Assert.False(Compatible(fireball, NativeCastingMethod.Vocal));
        Assert.True(Compatible(fireball, NativeCastingMethod.Material));
        var shield = Assert.Single(facts.Where(x => x.SpellId == "spell.shield"));
        Assert.False(Compatible(shield, NativeCastingMethod.Inscribed));
        var identify = Assert.Single(facts.Where(x => x.SpellId == "spell.identify"));
        Assert.Equal("compatible", NativeSpellCompatibility.Evaluate(identify,
            NativeCastingMethod.Ritual, NativeCastingMethod.Inscribed).Status);
        Assert.Equal("incompatible", NativeSpellCompatibility.Evaluate(identify,
            NativeCastingMethod.Ritual, NativeCastingMethod.Vocal).Status);
    }

    [Fact]
    public void SourceScopedAccessDoesNotAuthorizeExecutionOrHigherAccess()
    {
        var catalog = Catalog();
        // Hypothetical already-scoped repertoire for the evaluator; not a
        // new Warlock feature or a claim of ownership.
        var grant = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
            "fixture-grant", "class.warlock", "fixture-source", 1, "charisma",
            ["spell.shield", "spell.fireball"], [NativeCastingMethod.Component]);
        var access = NativeSpellAccess.Evaluate(catalog, grant, "spell.shield");
        Assert.Equal("eligible", access.Status);
        Assert.False(access.Executable);
        Assert.Equal("fixture-grant", access.GrantId);
        Assert.Equal("spell-access-level", NativeSpellAccess.Evaluate(catalog, grant,
            "spell.fireball").Reason);
        Assert.Equal("spell-outside-grant", NativeSpellAccess.Evaluate(catalog, grant,
            "spell.identify").Reason);
        Assert.Equal("ruleset-version-mismatch", NativeSpellAccess.Evaluate(catalog,
            grant with { Fingerprint = "stale" }, "spell.shield").Reason);
        var second = NativeSpellAccess.Evaluate(catalog,
            grant with { GrantId = "another", OccurrenceId = "other" }, "spell.shield");
        Assert.NotEqual(access.GrantId, second.GrantId);
        Assert.Equal(access.SpellId, second.SpellId);
    }

    [Theory]
    [InlineData(5, 27, 3)]
    [InlineData(11, 73, 6)]
    [InlineData(20, 133, 9)]
    public void StandardProgressionRetainsHistoricalBudget(int level, int points, int tier)
    {
        var projection = Assert.IsType<StandardProgression>(Progression(level));
        Assert.Equal(points, projection.PointMaximum);
        Assert.Equal(tier, projection.MaximumTier);
        Assert.Equal(points, projection.SlotsByTier.Select((count, i) =>
            count * Cost(i + 1)!.Value).Sum());
    }

    [Fact]
    public void MulticlassUsesExplicitContributionAndRejectsDuplicateTracks()
    {
        Assert.Equal(4, Combine([new("full", 3, Contribution.Full),
            new("half", 3, Contribution.HalfDown)])!.EffectiveLevel);
        Assert.Equal(5, Combine([new("full", 3, Contribution.Full),
            new("half", 3, Contribution.HalfUp)])!.EffectiveLevel);
        Assert.Null(Combine([new("same", 3, Contribution.Full),
            new("same", 3, Contribution.Full)]));
        Assert.Null(Progression(21));
    }

    [Fact]
    public void PointSpendCombinesBalanceAndHighTierUseInOnePreview()
    {
        var first = SpendPoints(20, 133, 0, 6);
        Assert.Equal("resolved", first.Status);
        Assert.Equal(124, first.Remaining);
        Assert.Equal(1, first.HighTierMask);
        var repeated = SpendPoints(20, first.Remaining!.Value, first.HighTierMask!.Value, 6);
        Assert.Equal("high-tier-limit", repeated.Reason);
        Assert.Equal(first.Remaining, repeated.Remaining);
        var second = SpendPoints(20, first.Remaining.Value, first.HighTierMask.Value, 7);
        Assert.Equal(114, second.Remaining);
        Assert.Equal(3, second.HighTierMask);
        Assert.Equal("unavailable-tier", SpendPoints(5, 27, 0, 4).Reason);
        Assert.Equal("insufficient-points", SpendPoints(5, 1, 0, 1).Reason);
        Assert.Equal("invalid", SpendPoints(5, 27, 1, 1).Status);
    }

    private static bool Compatible(NativeSpellFacts facts, NativeCastingMethod method) =>
        NativeSpellCompatibility.Evaluate(facts, method).Status == "compatible";
}
