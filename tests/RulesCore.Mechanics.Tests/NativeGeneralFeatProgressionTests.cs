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
        public IReadOnlySet<string>? ReadTrainedSkillIds(NativeRecipientFeatScope scope) => new HashSet<string>(StringComparer.Ordinal) { "skill.arcana" };
        public IReadOnlyDictionary<string, int>? ReadEffectiveAbilityScores(NativeRecipientFeatScope scope) =>
            new Dictionary<string, int> { ["strength"] = strength };
    }

    [Fact]
    public void OneCatalogCanFilterFighterCombatFeatsWithoutMintingAnyCombatChoices()
    {
        var catalog = Catalog();
        var tagged = catalog.Search(category: "feat", limit: 100).Items
            .Where(feat => NativeGeneralFeatProgression.IsCombatFeat(catalog, feat.Id)).Select(f => f.Id)
            .Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "feat.archery", "feat.defense", "feat.grappler", "feat.great-weapon-fighting",
            "feat.savage-attacker" }, tagged);
        Assert.False(catalog.TryGetById("feat.two-weapon-fighting", out _));
        var scope = new NativeRecipientFeatScope(Guid.NewGuid(), Guid.NewGuid(), 4, catalog.RulesetId, catalog.Fingerprint);
        var owner = new Owner(new(scope, [], [], []), 4, 13);
        var selection = new NativeRecipientFeatCommand(scope, "fighting", "feat.savage-attacker",
            "general-feat:character-level:4", NativeGeneralFeatProgression.RuleId);
        var plan = NativeRecipientFeatAcquisition.Plan(catalog, selection, owner);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        var receipt = plan.Receipt!;
        var next = scope with { CharacterRevision = receipt.AcceptedRevision };
        var restored = NativeRecipientFeatAcquisition.Restore(catalog, next, new Owner(
            new(next, [receipt], [receipt.EventId], [receipt.OpportunityId]), 4, 13)).Restored;
        Assert.NotNull(restored);
        var grant = Assert.Single(Assert.Single(Assert.Single(restored.Scopes).Acquisitions).Grants);
        Assert.Equal("tabletop-procedure", grant.EffectKind);
        Assert.Null(grant.Amount);
        Assert.Null(grant.Executor);
    }

    [Fact]
    public void RestoredCombatFeatsOnlyChangeTheirOwningProfiles()
    {
        var catalog = Catalog();
        const string schedule = NativeGeneralFeatProgression.RuleId;
        var scope = new NativeRecipientFeatScope(Guid.NewGuid(), Guid.NewGuid(), 4, catalog.RulesetId, catalog.Fingerprint);
        var receipts = new[] {
            new NativeRecipientFeatReceipt("alert", "feat.alert", "general-feat:character-level:4", schedule, 1),
            new NativeRecipientFeatReceipt("archery", "feat.archery", "general-feat:character-level:8", schedule, 2),
            new NativeRecipientFeatReceipt("defense", "feat.defense", "general-feat:character-level:12", schedule, 3)
        };
        var owner = new Owner(new(scope, receipts, receipts.Select(r => r.EventId).ToArray(),
            receipts.Select(r => r.OpportunityId).ToArray()), 12, 13);
        var restored = NativeRecipientFeatAcquisition.Restore(catalog, scope, owner).Restored;
        Assert.NotNull(restored);
        var input = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 13, ["dexterity"] = 14,
                ["constitution"] = 14, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 },
            [new("class.warlock", 12, "warlock")], DefenseContributions: new Dictionary<string, int>(),
            InventoryOccurrences: [new("bow", "baseitem.light-crossbow", 1, true, true, false),
                new("javelin", "baseitem.javelin", 1, true, true, false),
                new("armor", "baseitem.leather-armor", 1, true, true, false, ArmorManufacturedSizeIndex: 0)],
            ArmorPreview: new("armor", 0, 0));
        var projector = new NativeCharacterProjector(catalog);
        var before = projector.Project(input);
        var after = projector.ProjectWithRestoredRecipients(input, scope.CharacterId, scope.CharacterRevision, [],
            restoredFeats: restored)!;
        Assert.Equal(before.Values["initiative"].Value + 2, after.Values["initiative"].Value);
        Assert.Equal(before.Values["ability.dexterity.modifier"].Value, after.Values["ability.dexterity.modifier"].Value);
        foreach (var key in new[] { "ac.normal", "ac.flat-footed" })
        {
            Assert.NotNull(before.Values[key].Value);
            Assert.Equal(before.Values[key].Value + 1, after.Values[key].Value);
        }
        foreach (var key in new[] { "ac.base", "ac.touch", "ac.touch-flat-footed" })
            Assert.Equal(before.Values[key].Value, after.Values[key].Value);
        var unarmored = input with { InventoryOccurrences = input.InventoryOccurrences!.Where(i => i.OccurrenceId != "armor").ToArray(),
            ArmorPreview = new() };
        var unarmoredBefore = projector.Project(unarmored);
        var unarmoredAfter = projector.ProjectWithRestoredRecipients(unarmored, scope.CharacterId, scope.CharacterRevision, [],
            restoredFeats: restored)!;
        Assert.Equal(unarmoredBefore.Values["ac.normal"].Value, unarmoredAfter.Values["ac.normal"].Value);
        NativeOrdinaryAttackOption[] Attacks(NativeCharacterProjection view) => view.ActionProjection!.Actions
            .SelectMany(action => action.OrdinaryAccuracy?.Options ?? []).ToArray();
        var first = Attacks(unarmoredBefore);
        var second = Attacks(unarmoredAfter);
        Assert.Contains(second, attack => attack.Delivery == "projectile");
        Assert.Contains(second, attack => attack.Delivery == "thrown");
        foreach (var row in second)
        {
            var prior = Assert.Single(first, a => a.ProfileId == row.ProfileId && a.Delivery == row.Delivery &&
                a.GoverningAbility == row.GoverningAbility);
            var bonus = row.Delivery == "projectile" ? 2 : 0;
            Assert.Equal(bonus, row.FeatAdjustment);
            Assert.Equal(prior.Modifier + bonus, row.Modifier);
        }
    }

    [Fact]
    public void SkilledGrantsThreeDistinctNativeTrainingChoicesAndRejectsExistingSkillProficiency()
    {
        var catalog = Catalog();
        var scope = new NativeRecipientFeatScope(Guid.NewGuid(), Guid.NewGuid(), 4, catalog.RulesetId, catalog.Fingerprint);
        var owner = new Owner(new(scope, [], [], []), 4, 13);
        var cmd = new NativeRecipientFeatCommand(scope, "skilled", "feat.skilled", "general-feat:character-level:4",
            NativeGeneralFeatProgression.RuleId);
        Assert.Equal("ineligible", NativeRecipientFeatAcquisition.Plan(catalog, cmd, owner).Status);
        Assert.Equal("ineligible", NativeRecipientFeatAcquisition.Plan(catalog,
            cmd with { TrainingAllocation = "skill.acrobatics,skill.acrobatics,competency.cooking" }, owner).Status);
        Assert.Equal("ineligible", NativeRecipientFeatAcquisition.Plan(catalog,
            cmd with { TrainingAllocation = "skill.arcana,competency.cooking,competency.brewing" }, owner).Status);
        var result = NativeRecipientFeatAcquisition.Plan(catalog,
            cmd with { TrainingAllocation = "skill.spot,competency.cooking,competency.brewing" }, owner);
        Assert.Equal("ready-for-owner-commit", result.Status);
        var next = scope with { CharacterRevision = 5 };
        var restored = NativeRecipientFeatAcquisition.Restore(catalog, next,
            new Owner(new(next, [result.Receipt!], ["skilled"], [cmd.OpportunityId]), 4, 13)).Restored;
        Assert.NotNull(restored);
        var grants = Assert.Single(Assert.Single(restored.Scopes).Acquisitions).Grants;
        Assert.Equal(3, grants.Count);
        Assert.Contains(grants, g => g.EffectKind == "skill-proficiency" && g.EffectId == "skill.spot");
        Assert.Equal(2, grants.Count(g => g.EffectKind == "competency-ranks" && g.Amount == 1));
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
