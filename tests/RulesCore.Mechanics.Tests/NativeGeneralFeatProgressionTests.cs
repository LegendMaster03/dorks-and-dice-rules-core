using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGeneralFeatProgressionTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(dir.FullName, "data", "rulesets"), "first-party-001"));
    }

    private sealed class Owner(NativeRecipientFeatEvidence evidence, int level, int strength)
        : INativeRecipientFeatAcquisitionAuthority
    {
        public NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope) =>
            scope == evidence.Scope ? evidence : null;
        public bool AuthorizesAcquisition(NativeRecipientFeatEvidence current, NativeRecipientFeatCommand command) => true;
        public int? ReadEarnedCharacterLevel(NativeRecipientFeatScope scope) => level;
        public IReadOnlyDictionary<string, int>? ReadEffectiveAbilityScores(NativeRecipientFeatScope scope) =>
            new Dictionary<string, int> { ["strength"] = strength };
    }

    [Theory]
    [InlineData(3, "")]
    [InlineData(4, "4")]
    [InlineData(17, "4,8,12,16")]
    [InlineData(19, "4,8,12,16,19")]
    [InlineData(24, "4,8,12,16,19")]
    public void BandOneSegmentsGenerateOnlyAuthoredOpportunities(int total, string expected)
    {
        var catalog = Catalog();
        var earned = NativeGeneralFeatProgression.Earned(catalog, total);
        Assert.NotNull(earned);
        Assert.Equal(expected, string.Join(",", earned.Select(o => o.CharacterLevel)));
        Assert.Equal(earned.Count, earned.Select(o => o.Id).Distinct().Count());
    }

    [Fact]
    public void SingleClassAndMulticlassShowTheSameTotalLevelMilestone()
    {
        var catalog = Catalog();
        var scores = new Dictionary<string, int> { ["strength"] = 13, ["dexterity"] = 12,
            ["constitution"] = 14, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 };
        var single = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            scores, [new("class.bard", 4, "bard")]);
        var mixed = single with { Advancements = [new("class.bard", 3, "bard"), new("class.warlock", 1, "warlock")] };
        var projector = new NativeCharacterProjector(catalog);
        Assert.Equal(Assert.Single(projector.Project(single).GeneralFeatOpportunities!),
            Assert.Single(projector.Project(mixed).GeneralFeatOpportunities!));
    }

    [Fact]
    public void SharedAuthorityRejectsUnearnedAndDuplicateChoicesAndRestoresRepeatableAsi()
    {
        var catalog = Catalog();
        var scope = new NativeRecipientFeatScope(Guid.NewGuid(), Guid.NewGuid(), 0, catalog.RulesetId, catalog.Fingerprint);
        var empty = new NativeRecipientFeatEvidence(scope, [], [], []);
        const string slot4 = "general-feat:character-level:4";
        const string slot8 = "general-feat:character-level:8";
        var asi = new NativeRecipientFeatCommand(scope, "first", "feat.ability-score-improvement", slot4,
            NativeGeneralFeatProgression.RuleId, "strength,strength");
        Assert.Equal("ineligible", NativeRecipientFeatAcquisition.Plan(catalog, asi, new Owner(empty, 3, 12)).Status);
        var grappler = asi with { FeatId = "feat.grappler", AbilityAllocation = null };
        Assert.Equal("ineligible", NativeRecipientFeatAcquisition.Plan(catalog, grappler, new Owner(empty, 4, 12)).Status);
        Assert.Equal("ready-for-owner-commit", NativeRecipientFeatAcquisition.Plan(catalog, grappler, new Owner(empty, 4, 13)).Status);
        Assert.Equal("ineligible", NativeRecipientFeatAcquisition.Plan(catalog, asi with { AbilityAllocation = "hp,hp" }, new Owner(empty, 4, 20)).Status);
        Assert.Equal("unauthorized", NativeRecipientFeatAcquisition.Plan(catalog,
            asi with { Scope = scope with { CharacterRevision = 1 } }, new Owner(empty, 4, 20)).Status);
        var firstPlan = NativeRecipientFeatAcquisition.Plan(catalog, asi, new Owner(empty, 4, 20));
        Assert.Equal("ready-for-owner-commit", firstPlan.Status);
        Assert.False(firstPlan.Committed);
        var afterFirst = new NativeRecipientFeatEvidence(scope with { CharacterRevision = 1 },
            [firstPlan.Receipt!], ["first"], [slot4]);
        var next = asi with { Scope = afterFirst.Scope, EventId = "next", AbilityAllocation = "dexterity,strength" };
        Assert.Equal("duplicate-acquisition", NativeRecipientFeatAcquisition.Plan(catalog, next, new Owner(afterFirst, 8, 22)).Status);
        var secondPlan = NativeRecipientFeatAcquisition.Plan(catalog, next with { OpportunityId = slot8 },
            new Owner(afterFirst, 8, 22));
        Assert.Equal("ready-for-owner-commit", secondPlan.Status);
        var saved = new NativeRecipientFeatEvidence(scope with { CharacterRevision = 2 },
            [firstPlan.Receipt!, secondPlan.Receipt!], ["first", "next"], [slot4, slot8]);
        var restored = NativeRecipientFeatAcquisition.Restore(catalog, saved.Scope, new Owner(saved, 8, 23));
        Assert.Equal("resolved", restored.Status);
        var grants = restored.Restored!.Scopes.SelectMany(s => s.Acquisitions).SelectMany(a => a.Grants).ToArray();
        Assert.Equal(3, grants.Where(g => g.EffectId == "strength").Sum(g => g.Amount));
        Assert.Equal(1, grants.Where(g => g.EffectId == "dexterity").Sum(g => g.Amount));
        Assert.Equal(3, grants.Select(g => g.Identity).Distinct().Count());
        // Re-project from the persisted receipt data, not the staging result.
        // A legacy class ASI input must not apply on the new owner path.
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 20, ["dexterity"] = 12, ["constitution"] = 14,
                ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 },
            [new("class.bard", 8, "bard")], AbilityScoresAreBaseInputs: true,
            AbilityImprovements: new Dictionary<string, string> { ["bard:4"] = "strength,strength" });
        var projection = new NativeCharacterProjector(catalog).ProjectWithRestoredRecipients(input,
            saved.Scope.CharacterId, saved.Scope.CharacterRevision, [], restoredFeats: restored.Restored);
        Assert.NotNull(projection);
        Assert.Equal(23, projection.Values["ability.strength.score"].Value);
        Assert.Equal(13, projection.Values["ability.dexterity.score"].Value);
        Assert.DoesNotContain(projection.FeatureIds, id => id.StartsWith("class-feature.bard.ability-score-improvement"));
        Assert.Null(projection.AbilityImprovementChoices);

    }
}
