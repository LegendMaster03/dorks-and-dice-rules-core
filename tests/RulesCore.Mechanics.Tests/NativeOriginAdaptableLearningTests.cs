using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>
/// Preserve the actual Adaptable Learning selection and provenance while its
/// former rank benefit is retired. The current passive and proficiency readers
/// must not issue a replacement. The Human Origin Feat prerequisite is supplied
/// solely by an in-process test authority.
/// </summary>
public sealed class NativeOriginAdaptableLearningTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native",
                "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    private static NativeOriginProposal Human() =>
        new("human-ranks", NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [],
            SelectedSpeciesId: "species.human");

    private sealed class TestAuthority : INativeOriginAuthority
    {
        public bool Authorizes(NativeTableRuleDecision decision,
            NativeTableDecisionScope scope) =>
            decision.Authority.ActorId == "dm" &&
            decision.Authority.AuthorizationEvidenceId == "rank-test-only" &&
            scope.Kind == "campaign" && scope.Id == "human-rank-test";

        public bool AuthorizesCatalogChoice(string catalogId,
            string optionId, string evidenceId) =>
            evidenceId == "rank-test-only" &&
            ((catalogId == "any-native-skill" && optionId == "skill.intimidation") ||
             (catalogId == "feat:origin" && optionId == "feat.test-origin"));
    }

    private static NativeOriginConstructionResult SelectedDirectHuman(
        NativeCatalogSnapshot catalog)
    {
        var baseline = new NativeOriginConstructionEngine(catalog).Evaluate(
            new(Human(), AutoManifestDirectDefaults: true));
        var choices = baseline.EvaluatedProposal.Candidates;
        var size = Assert.Single(choices, x =>
            x.Identity.IntrinsicSlotId == "size");
        var skill = Assert.Single(choices, x =>
            x.Identity.MechanicalDefinitionId == "trait.skillful");
        var feat = Assert.Single(choices, x =>
            x.Identity.MechanicalDefinitionId == "trait.versatile");
        var adaptable = Assert.Single(choices, x =>
            x.Identity.MechanicalDefinitionId == "trait.adaptable-learning");
        Assert.Equal(NativeOriginEligibility.Eligible, adaptable.SelectionBasis.Eligibility);

        var manifestations = new NativeOriginManifestation[]
        {
            new("size", size.Id,
                Choices: [new(size.RequiredChoices!.Single().Id, ["medium"])]),
            new("skill", skill.Id, Choices:
                [new(skill.RequiredChoices!.Single().Id,
                    ["skill.intimidation"], "rank-test-only")]),
            new("feat", feat.Id, Choices:
                [new(feat.RequiredChoices!.Single().Id,
                    ["feat.test-origin"], "rank-test-only")])
        };
        return new NativeOriginConstructionEngine(catalog).Evaluate(
            new(Human() with { Manifestations = manifestations },
                TrustedScope: new("campaign", "human-rank-test"),
                AutoManifestDirectDefaults: true),
            new TestAuthority());
    }

    private static NativeOriginProposal Mixed(int humanDonors = 1) =>
        new("mixed-human-ranks", NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            new[] {
                new NativeOriginContributor("elf",
                    new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, "species.elf"))
            }.Concat(Enumerable.Range(0, humanDonors)
                .Select(i => new NativeOriginContributor("human-" + i,
                    new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, "species.human"))))
                .ToArray(), [], []);

    private static NativeOriginConstructionResult SelectedMixedHuman(
        NativeCatalogSnapshot catalog, int humanDonors = 1)
    {
        var baseProposal = Mixed(humanDonors);
        var offers = new NativeOriginConstructionEngine(catalog)
            .Evaluate(new(baseProposal)).EvaluatedProposal.Candidates;
        var foundation = offers.Where(x => x.ContributorId == "elf" &&
            x.Identity.IntrinsicSlotId is
                "creatureType" or "size" or "walkingSpeedFeet").ToArray();
        var ranks = offers.Where(x =>
            x.Identity.MechanicalDefinitionId == "trait.adaptable-learning").ToArray();
        Assert.Equal(3, foundation.Length);
        Assert.Equal(humanDonors, ranks.Length);
        Assert.All(ranks, x =>
            Assert.Equal(NativeOriginEligibility.Eligible,
                x.SelectionBasis.Eligibility));
        var manifest = foundation.Concat(ranks).Select((x, i) =>
            new NativeOriginManifestation("selected-" + i, x.Id,
                SelectedValue: x.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic
                    ? x.OfferedValue : null)).ToArray();
        var decisions = ranks.Select(x => new NativeTableRuleDecision(
            "allow-" + x.Id, new("dm", "rank-test-only"),
            new("campaign", "human-rank-test"),
            new("candidate", x.Id),
            JsonSerializer.SerializeToElement(new { eligibility = "eligible" }))).ToArray();

        return new NativeOriginConstructionEngine(catalog).Evaluate(
            new(baseProposal with
            {
                Manifestations = manifest, TableDecisions = decisions
            }, TrustedScope: new("campaign", "human-rank-test")),
            new TestAuthority());
    }

    private const string TraitId = "trait.adaptable-learning";

    private static NativeOriginEffectiveGrant CheckRetiredSelection(
        NativeCatalogSnapshot catalog, NativeOriginConstructionResult result, bool mixed)
    {
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);
        var grant = Assert.Single(result.Profile!.Underlying.InherentGrants,
            item => item.Identity.MechanicalDefinitionId == TraitId);
        Assert.True(catalog.TryGetById(TraitId, out var definition));
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, definition, out var canonical));
        Assert.True(JsonElement.DeepEquals(canonical, grant.EffectiveValue!.Value));
        Assert.True(canonical.GetProperty("retiredSkillRankBenefit").GetBoolean());
        Assert.False(canonical.TryGetProperty("additionalRanksAtCharacterLevel1", out _));
        Assert.False(canonical.TryGetProperty("additionalRanksPerSubsequentCharacterLevel", out _));
        var passives = mixed ? NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(catalog, result)
            : NativeOriginPassiveEntitlementProjector.Project(catalog, result);
        Assert.DoesNotContain(passives.Traits, item => item.DefinitionId == TraitId);
        var outside = Assert.Single(passives.OutsideScopeTraits, item => item.DefinitionId == TraitId);
        Assert.Equal(grant.Id, outside.GrantId);
        Assert.Equal(grant.SourceCandidateIds.OrderBy(x => x), outside.SourceCandidateIds.OrderBy(x => x));
        var skills = mixed ? NativeOriginSkillProficiencyProjector.ProjectApprovedMixed(catalog, result)
            : NativeOriginSkillProficiencyProjector.Project(catalog, result);
        Assert.DoesNotContain(skills.Proficiencies, item => item.DefinitionId == TraitId);
        return grant;
    }

    [Fact]
    public void RetiredHumanSelectionSurvivesRoundTripWithoutIssuingReplacement()
    {
        var catalog = Catalog();
        var result = SelectedDirectHuman(catalog);
        var grant = CheckRetiredSelection(catalog, result, false);
        var restored = JsonSerializer.Deserialize<NativeOriginProfile>(
            JsonSerializer.Serialize(result.Profile))!;
        Assert.Equal(grant.Id, CheckRetiredSelection(catalog, result with { Profile = restored }, false).Id);
    }

    [Fact]
    public void UnfinishedOrdinaryHumanCannotIssueAnyEntitlements()
    {
        var catalog = Catalog();
        var incomplete = new NativeOriginConstructionEngine(catalog)
            .Evaluate(new(Human(), AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Incomplete, incomplete.Status);
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector.Project(catalog, incomplete).Status);
        Assert.Contains(incomplete.Issues,
            issue => issue.Code == "required-origin-selection-missing");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void InheritedRetiredSelectionRetainsAllContributorsWithoutIssuingBenefits(int donors)
    {
        var catalog = Catalog();
        var selected = SelectedMixedHuman(catalog, donors);
        var grant = CheckRetiredSelection(catalog, selected, true);
        Assert.Equal(donors, grant.SourceCandidateIds.Count);
    }

    [Theory]
    [InlineData("""{"additionalRanksAtCharacterLevel1":1000,"additionalRanksPerSubsequentCharacterLevel":1000,"allocation":"player-choice","obeysNormalSkillRankLimits":false}""")]
    [InlineData("""{"id":"adaptable-learning","description":"omitted"}""")]
    public void ForgedFormerRatesOrStrippedPayloadCannotBecomeVerifiedPassives(string payload)
    {
        var catalog = Catalog();
        var selected = SelectedDirectHuman(catalog);
        var grant = Assert.Single(selected.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == TraitId);
        var changed = selected.Profile.Underlying with
        {
            InherentGrants = selected.Profile.Underlying.InherentGrants
                .Select(x => x.Id == grant.Id
                    ? x with { EffectiveValue = JsonSerializer.Deserialize<JsonElement>(payload) }
                    : x).ToArray()
        };
        var forged = selected with
        {
            Profile = selected.Profile with { Underlying = changed, Current = changed }
        };
        var withheld = NativeOriginPassiveEntitlementProjector.Project(catalog, forged);
        Assert.Equal("unresolved", withheld.Status);
        Assert.Contains("native-trait-definition-or-occurrence-unverified:" + TraitId,
            withheld.UnresolvedReasons);
        Assert.DoesNotContain(withheld.Traits, item => item.DefinitionId == TraitId);
    }

    [Fact]
    public void OtherSpeciesNeverAcquireHumanSelectionByDefault()
    {
        var catalog = Catalog();
        var elf = new NativeOriginConstructionEngine(catalog).Evaluate(
            new(new("elf", NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"), [], [], [],
                SelectedSpeciesId: "species.elf"),
                AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, elf.Status);
        Assert.DoesNotContain(elf.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == TraitId);
        var preview = NativeOriginPassiveEntitlementProjector.Project(catalog, elf);
        Assert.DoesNotContain(preview.OutsideScopeTraits, x => x.DefinitionId == TraitId);
        Assert.DoesNotContain(preview.Traits, x => x.DefinitionId == TraitId);
    }
}
