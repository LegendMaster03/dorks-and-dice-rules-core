using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>
/// Approved Abyssal Tiefling Fortitude, Poison Tolerance, and Potent Venom.
/// Direct-Origin tests verify native grant/pricing and read-only HP/passive
/// interpretation; actual damage receiving is exercised in the resistance overlap suite.
/// </summary>
public sealed class NativeOriginAbyssalPoisonPricingTests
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
        throw new InvalidOperationException("Native ruleset missing.");
    }

    internal static NativeOriginConstructionResult Direct(
        NativeCatalogSnapshot catalog, string ancestry)
    {
        var proposal = new NativeOriginProposal("abyssal-poison-" + ancestry,
            NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [],
            SelectedAncestryId: "ancestry.tiefling." + ancestry);
        var engine = new NativeOriginConstructionEngine(catalog);
        var offered = engine.Evaluate(new(proposal,
            AutoManifestDirectDefaults: true)).EvaluatedProposal.Candidates;
        var size = Assert.Single(offered, x =>
            x.Identity.IntrinsicSlotId == "size");
        var spellAbility = Assert.Single(offered, x =>
            x.Identity.IntrinsicSlotId == "spellcastingAbility");

        return engine.Evaluate(new(proposal with
        {
            Manifestations =
            [
                new("size", size.Id, Choices: [
                    new(Assert.Single(size.RequiredChoices!).Id, ["medium"])
                ]),
                new("spellcasting-ability", spellAbility.Id, Choices: [
                    new(Assert.Single(spellAbility.RequiredChoices!).Id,
                        ["charisma"])
                ])
            ]
        }, AutoManifestDirectDefaults: true,
            RequireCreationAllocation: true,
            CreationAllocationPolicy:
                NativeOriginFirstPartyBiologicalPricing.Create()));
    }

    [Theory]
    [InlineData("abyssal", 18, "poison")]
    [InlineData("chthonic", 17, "necrotic")]
    [InlineData("infernal", 18, "fire")]
    public void TieflingAncestryAllocationIncludesOnlyItsOwnSpecializations(
        string ancestry, int expectedPoints, string damageType)
    {
        var result = Direct(Catalog(), ancestry);
        Assert.True(result.Status == NativeOriginConstructionStatus.Authorized,
            string.Join(" | ", result.Issues.Select(x => x.Code + ": " + x.Detail)));
        Assert.Equal("within-allowance", result.CreationAllocation!.Status);
        Assert.Equal(expectedPoints, result.CreationAllocation.CommittedLoad);
        Assert.Equal("ancestry.tiefling." + ancestry,
            result.EvaluatedProposal.SelectedAncestryId);

        var grants = result.Profile!.Underlying.InherentGrants;
        Assert.Single(grants, x => x.Identity.MechanicalDefinitionId == "trait.low-light-vision");
        Assert.Single(grants, x => x.Identity.MechanicalDefinitionId == "trait.otherworldly-presence");
        var resistance = Assert.Single(grants, x =>
            x.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        Assert.Equal(damageType, resistance.Parameters!["damageType"].GetString());

        // All specializations share this creation-allocation contract.
        foreach (var (owner, id, load) in new[]
        {
            ("abyssal", "trait.abyssal-fortitude", 2),
            ("abyssal", "trait.poison-tolerance", 1),
            ("abyssal", "trait.potent-venom", 2),
            ("chthonic", "trait.chthonic-life-siphon", 4),
            ("infernal", "trait.flames-of-phlegethos", 4)
        })
        {
            var matches = grants.Where(x => x.Identity.MechanicalDefinitionId == id);
            if (owner != ancestry)
            {
                Assert.Empty(matches);
                continue;
            }
            var grant = Assert.Single(matches);
            Assert.Equal("ancestry.tiefling." + owner, grant.Identity.Occurrence.Source.Id);
            Assert.Equal(load, Assert.Single(result.CreationAllocation.Charges,
                x => x.CharacteristicKeys.Contains("trait:" + id)).Load);
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(9, 4)]
    [InlineData(20, 10)]
    public void AbyssalFortitudeProjectsOneTotalHalfLevelHpBonus(
        int level, int expectedBonus)
    {
        var catalog = Catalog();
        var result = Direct(catalog, "abyssal");
        var projected = NativeOriginHitPointProgressionProjector.Project(
            catalog, result, level);
        Assert.Equal("resolved", projected.Status);
        Assert.Equal(expectedBonus, projected.MaximumHitPointBonus);
        Assert.Null(projected.PerLevelBonus);
        Assert.Null(projected.CombinedMaximumHitPoints);
        var contribution = NativeOriginHitPointProgressionProjector.Describe(catalog, result);
        Assert.NotNull(contribution);
        Assert.Equal("half-character-level-minimum-one", contribution.Formula);
        Assert.True(NativeOriginPrimaryProjectionCoverage.Project(catalog, result).MaximumHitPoints);
        Assert.Equal(expectedBonus, NativeOriginHitPointProgressionProjector.EvaluateBonus(contribution, level));
        Assert.Equal("trait.abyssal-fortitude",
            Assert.Single(result.Profile!.Underlying.InherentGrants,
                x => x.Id == projected.GrantId)
                .Identity.MechanicalDefinitionId);
    }

    [Fact]
    public void ChthonicHealingDoesNotWithholdPrimaryMaximumHp()
    {
        var catalog = Catalog();
        var result = Direct(catalog, "chthonic");
        var coverage = NativeOriginPrimaryProjectionCoverage.Project(catalog, result);
        Assert.Equal("resolved", coverage.Status);
        Assert.True(coverage.MaximumHitPoints);
        Assert.True(coverage.AbilityScores);
        Assert.Null(NativeOriginHitPointProgressionProjector.Describe(catalog, result));
    }

    [Fact]
    public void PoisonToleranceOnlyAddsAdvantageAgainstPoisonedCondition()
    {
        var catalog = Catalog();
        var result = Direct(catalog, "abyssal");
        var view = NativeOriginPassiveEntitlementProjector.Project(catalog, result);
        Assert.Equal("resolved", view.Status);
        var tolerance = Assert.Single(view.Traits, x =>
            x.DefinitionId == "trait.poison-tolerance");
        Assert.Equal(new[] { "condition.poisoned" },
            tolerance.SavingThrows!.Against);
        Assert.Empty(tolerance.SavingThrows.Abilities);
        Assert.Empty(tolerance.SkillBonuses);
        Assert.Null(tolerance.SavingThrows.Scope);
    }

    [Fact]
    public void PotentVenomUsesPercentagePointsAndPreservesImmunity()
    {
        var catalog = Catalog();
        Assert.True(catalog.TryGetById("trait.potent-venom", out var entity));
        var trait = entity!.Definition.GetProperty("trait");
        var reduction = trait.GetProperty("damageResistanceReduction");
        Assert.Equal("poison", reduction.GetProperty("damageType").GetString());
        Assert.Equal("damage-you-deal", reduction.GetProperty("scope").GetString());
        Assert.Equal("per-damage-instance",
            reduction.GetProperty("timing").GetString());
        Assert.Equal(25,
            reduction.GetProperty("reductionPercentagePoints").GetInt32());
        Assert.Equal(0,
            reduction.GetProperty("minimumResistancePercent").GetInt32());
        Assert.Equal(100,
            reduction.GetProperty("preserveImmunityAtOrAbovePercent").GetInt32());
        Assert.False(reduction.GetProperty("stacksWithSelf").GetBoolean());
        Assert.False(reduction.GetProperty("createsVulnerability").GetBoolean());
    }

}
