using System.Text.Json;
using System.Text.Json.Nodes;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>
/// Real first-party saving-throw and skill bonus definitions. These tests
/// exercise only read-only Origin inspection, never a save/check executor or
/// a substitute for native construction and scoped table authorization.
/// </summary>
public sealed class NativeOriginPassiveEntitlementProjectorTests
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
        throw new InvalidOperationException("First-party native catalog is missing.");
    }

    private static NativeOriginConstructionResult Direct(
        NativeCatalogSnapshot catalog, string speciesId) =>
        new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(
            new NativeOriginProposal("passive-" + speciesId,
                NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"),
                [], [], [], SelectedSpeciesId: speciesId));

    private sealed class TestAuthority : INativeOriginAuthority
    {
        public bool Authorizes(NativeTableRuleDecision decision,
            NativeTableDecisionScope scope) =>
            scope.Kind == "campaign" && scope.Id == "passive-projection" &&
            decision.Authority.ActorId == "dm" &&
            decision.Authority.AuthorizationEvidenceId == "passive-test-only";

        public bool AuthorizesCatalogChoice(string catalogId, string optionId,
            string evidenceId) => false;
    }

    private static NativeOriginConstructionResult Mixed(
        NativeCatalogSnapshot catalog, params string[] selectedTraits) =>
        MixedWithSources(catalog, "species.elf", "species.dwarf", selectedTraits);

    private static NativeOriginConstructionResult MixedWithSources(
        NativeCatalogSnapshot catalog, string firstSource, string secondSource,
        params string[] selectedTraits)
    {
        var proposal = new NativeOriginProposal("mixed-passive",
            NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [
                new("elf", new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, firstSource)),
                new("second", new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, secondSource))
            ], [], []);
        var engine = new NativeOriginConstructionEngine(catalog);
        var offers = engine.Evaluate(new(proposal)).EvaluatedProposal.Candidates;
        var foundation = offers.Where(x => x.ContributorId == "elf" &&
            x.Identity.IntrinsicSlotId is
                "creatureType" or "size" or "walkingSpeedFeet").ToArray();
        Assert.Equal(3, foundation.Length);

        var chosen = selectedTraits.Select(id =>
            Assert.Single(offers, x => x.Identity.MechanicalDefinitionId == id)).ToArray();
        var permits = chosen.Where(x =>
            x.SelectionBasis.Eligibility != NativeOriginEligibility.Eligible)
            .Select((x, i) => new NativeTableRuleDecision(
                "permit-" + i, new("dm", "passive-test-only"),
                new("campaign", "passive-projection"), new("candidate", x.Id),
                JsonSerializer.SerializeToElement(new { eligibility = "eligible" })))
            .ToArray();

        var manifestations = foundation.Select((x, i) =>
            new NativeOriginManifestation("foundation-" + i, x.Id,
                SelectedValue: x.OfferedValue))
            .Concat(chosen.Select((x, i) =>
                new NativeOriginManifestation("selected-" + i, x.Id)))
            .ToArray();
        return engine.Evaluate(new(proposal with
        {
            Manifestations = manifestations,
            TableDecisions = permits
        }, TrustedScope: new("campaign", "passive-projection")),
            new TestAuthority());
    }

    private static NativeOriginConstructionResult WithGrant(
        NativeOriginConstructionResult result, NativeOriginEffectiveGrant replacement)
    {
        var configuration = result.Profile!.Underlying with
        {
            InherentGrants = result.Profile.Underlying.InherentGrants
                .Select(x => x.Id == replacement.Id ? replacement : x).ToArray()
        };
        return result with
        {
            Profile = result.Profile with
            {
                Underlying = configuration,
                Current = configuration
            }
        };
    }

    [Theory]
    [InlineData("species.halfling")]
    [InlineData("species.gnome")]
    public void ScopedOriginActionsDoNotWithholdStaticPrimaryNumbers(string species)
    {
        var catalog = Catalog();
        var origin = Direct(catalog, species);
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var coverage = NativeOriginPrimaryProjectionCoverage.Project(catalog, origin);
        Assert.Equal("resolved", coverage.Status);
        Assert.True(coverage.AbilityScores);
        Assert.True(coverage.SavingThrows);
        Assert.True(coverage.Initiative);
        Assert.True(coverage.MaximumHitPoints);
        Assert.True(coverage.TrainingTotals);
        // Origin coverage does not supply a size modifier or execute a roll.
        Assert.True(coverage.Defenses);
        if (species == "species.halfling")
            Assert.Contains(NativeOriginPassiveEntitlementProjector.Project(catalog, origin).Traits,
                trait => trait.SkillBonuses.Any(bonus => bonus.SkillId == "skill.listen" && bonus.Amount == 2));
    }

    [Theory]
    [InlineData(1, 2, 10)]
    [InlineData(5, 3, 34)]
    public void OrcWarlockProjectsNativePrimaryNumbersAtLevel(int level, int proficiency, int hp)
    {
        var catalog = Catalog();
        var origin = Direct(catalog, "species.orc");
        var coverage = NativeOriginPrimaryProjectionCoverage.Project(catalog, origin);
        Assert.True(coverage.AbilityScores);
        Assert.True(coverage.MaximumHitPoints);
        // This is the independently supplied primary score baseline; it does
        // not establish an ASI or claim that class choice grants were applied.
        var gains = Enumerable.Range(1, level).ToDictionary(i => "warlock:" + i, i => i == 1 ? 8 : 4);
        var character = new NativeCharacterProjector(catalog).Project(new(
            catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int>
            {
                ["strength"] = 14, ["dexterity"] = 12, ["constitution"] = 14,
                ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16
            },
            [new("class.warlock", level, "warlock")],
            HitPointGains: gains, BaseWalkSpeed: NativeOriginIntrinsicProjector.Project(origin).WalkingSpeedFeet!.Value,
            ConditionIds: ["condition.wet"]));
        Assert.Equal(2, character.Values["ability.strength.modifier"].Value);
        Assert.Equal(proficiency, character.Values["proficiency.bonus"].Value);
        Assert.Equal(1, character.Values["initiative"].Value);
        Assert.Equal(hp, character.Values["hit-points.maximum"].Value);
        Assert.Equal(30, character.Values["movement.walk"].Value);
        // Warlock uses the reconciled 3.5e base save schedule, with the
        // governing ability applied once, independently of ability saves.
        Assert.Equal(2 + level / 3, character.Values["save.fortitude"].Value);
        Assert.Equal(1 + level / 3, character.Values["save.reflex"].Value);
        Assert.Equal(3 + level / 2, character.Values["save.will"].Value);
        Assert.Equal(1 + proficiency, character.Values["save.wisdom"].Value);
        var raw = new NativeCharacterProjector(catalog).Project(new(
            catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int>
            {
                ["strength"] = 14, ["dexterity"] = 12, ["constitution"] = 14,
                ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16
            }, [new("class.warlock", level, "warlock")], HitPointGains: gains,
            BaseWalkSpeed: 30, AbilityScoresAreBaseInputs: true));
        Assert.Equal(level == 5 ? "unsupported" : "resolved", raw.Values["ability.strength.score"].Status);
        Assert.Equal(level == 5 ? "unsupported" : "resolved", raw.Values["hit-points.maximum"].Status);
        Assert.Equal(proficiency, raw.Values["proficiency.bonus"].Value);
        Assert.Equal(30, raw.Values["movement.walk"].Value);
        Assert.Equal(level == 5, raw.Issues.Any(x => x.Code == "ability-improvement-allocation-unresolved"));
    }

    [Fact]
    public void WarlockAbilityImprovementsApplyOnlyEarnedNativeOccurrences()
    {
        var catalog = Catalog();
        var projector = new NativeCharacterProjector(catalog);
        var request = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int>
            {
                ["strength"] = 14, ["dexterity"] = 12, ["constitution"] = 14,
                ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 19
            }, [new("class.warlock", 5, "warlock")],
            HitPointGains: Enumerable.Range(1, 5).ToDictionary(i => "warlock:" + i, i => i == 1 ? 8 : 4),
            AbilityScoresAreBaseInputs: true);
        var incomplete = projector.Project(request);
        var choice = Assert.Single(incomplete.AbilityImprovementChoices!);
        Assert.Equal("warlock:4", choice.Key);
        Assert.DoesNotContain(choice.Options, option => option.Value == "charisma,charisma");
        Assert.Equal("unsupported", incomplete.Values["hit-points.maximum"].Status);
        var provisional = projector.Project(request with { IncludeProvisionalAbilityValues = true });
        Assert.Equal("provisional", provisional.Values["hit-points.maximum"].Status);
        Assert.Equal(34, provisional.Values["hit-points.maximum"].Value);
        Assert.Equal("provisional", provisional.Values["ability.constitution.score"].Status);
        Assert.Equal(14, provisional.Values["ability.constitution.score"].Value);
        Assert.Equal("resolved", provisional.Values["proficiency.bonus"].Status);
        Assert.Equal("incomplete", Assert.Single(provisional.AbilityImprovementChoices!).Status);
        var applied = projector.Project(request with
        {
            AbilityImprovements = new Dictionary<string, string> { ["warlock:4"] = "constitution,constitution" }
        });
        Assert.Equal("resolved", Assert.Single(applied.AbilityImprovementChoices!).Status);
        Assert.Equal(16, applied.Values["ability.constitution.score"].Value);
        Assert.Equal(39, applied.Values["hit-points.maximum"].Value);
        Assert.Equal(3, applied.Values["proficiency.bonus"].Value);
        var invalid = projector.Project(request with
        {
            AbilityImprovements = new Dictionary<string, string> { ["warlock:4"] = "charisma,charisma" }
        });
        Assert.Equal("invalid", Assert.Single(invalid.AbilityImprovementChoices!).Status);
        Assert.Equal("unsupported", invalid.Values["hit-points.maximum"].Status);
        var stale = projector.Project(request with
        {
            Advancements = [new("class.warlock", 1, "warlock")],
            HitPointGains = new Dictionary<string, int> { ["warlock:1"] = 8 },
            AbilityImprovements = new Dictionary<string, string> { ["warlock:4"] = "constitution,constitution" }
        });
        Assert.Empty(stale.AbilityImprovementChoices!);
        Assert.Equal(14, stale.Values["ability.constitution.score"].Value);
        Assert.Equal(10, stale.Values["hit-points.maximum"].Value);
    }

    [Fact]
    public void VerifiedOrcOriginDoesNotSuppressIndependentPrimaryTotals()
    {
        var catalog = Catalog();
        var origin = Direct(catalog, "species.orc");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var coverage = NativeOriginPrimaryProjectionCoverage.Project(catalog, origin);
        Assert.Equal("resolved", coverage.Status);
        Assert.True(coverage.PreviewOnly);
        Assert.True(coverage.AbilityScores);
        Assert.True(coverage.SavingThrows);
        Assert.True(coverage.Initiative);
        Assert.True(coverage.MaximumHitPoints);
        Assert.True(coverage.TrainingTotals);
        // Removing evidence invalidates coverage; a trait ID alone proves nothing.
        var forged = origin with
        {
            EvaluatedProposal = origin.EvaluatedProposal with { Manifestations = [] }
        };
        Assert.False(NativeOriginPrimaryProjectionCoverage.Project(catalog, forged).AbilityScores);
    }

    [Fact]
    public void ElfProjectsTwoSkillBonusesAndScopedFeySavingThrowAdvantage()
    {
        var catalog = Catalog();
        var completed = Direct(catalog, "species.elf");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, completed.Status);
        var view = NativeOriginPassiveEntitlementProjector.Project(catalog, completed);

        Assert.Equal("resolved", view.Status);
        Assert.True(view.PreviewOnly);
        Assert.Empty(view.UnresolvedReasons);
        var keen = Assert.Single(view.Traits, x =>
            x.DefinitionId == "trait.keen-senses");
        Assert.Equal("species.elf", keen.SourceId);
        Assert.StartsWith("grant:", keen.GrantId);
        Assert.StartsWith("/traits/", keen.OccurrencePath);
        Assert.Single(keen.SourceCandidateIds);
        Assert.Null(keen.SavingThrows);
        Assert.Equal(new[] { "skill.listen", "skill.spot" },
            keen.SkillBonuses.Select(x => x.SkillId));
        Assert.All(keen.SkillBonuses, x => Assert.Equal(2, x.Amount));
        Assert.True(NativeOriginPrimaryProjectionCoverage.Project(catalog, completed).TrainingTotals);

        var fey = Assert.Single(view.Traits, x =>
            x.DefinitionId == "trait.fey-ancestry");
        Assert.Empty(fey.SkillBonuses);
        Assert.Equal(new[] { "condition.charmed" }, fey.SavingThrows!.Against);
        Assert.Empty(fey.SavingThrows.Abilities);
        Assert.Null(fey.SavingThrows.Scope);
        Assert.Equal("fey-ancestry",
            fey.CompleteEffect.GetProperty("id").GetString());
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector
                .ProjectApprovedMixed(catalog, completed).Status);
    }

    [Fact]
    public void DwarfKeepsWholeResistanceTraitWithoutProjectingDamageExecution()
    {
        var catalog = Catalog();
        var completed = Direct(catalog, "species.dwarf");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, completed.Status);
        var view = NativeOriginPassiveEntitlementProjector.Project(catalog, completed);
        var resilience = Assert.Single(view.Traits);
        Assert.Equal("trait.poison-resilience", resilience.DefinitionId);
        Assert.Equal(new[] { "poison-effects" }, resilience.SavingThrows!.Against);
        Assert.Equal(50, resilience.CompleteEffect.GetProperty("damageResistance")
            .GetProperty("poison").GetInt32());
        Assert.Empty(resilience.SkillBonuses);
    }

    [Fact]
    public void GnomeMagicOnlyScopeAndHalflingFixedSkillBonusStayDistinct()
    {
        var catalog = Catalog();
        var gnome = Direct(catalog, "species.gnome");
        var halfling = MixedWithSources(catalog, "species.elf",
            "species.halfling", "trait.keen-hearing");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, gnome.Status);
        Assert.Equal(NativeOriginConstructionStatus.Authorized, halfling.Status);

        var cunning = Assert.Single(
            NativeOriginPassiveEntitlementProjector.Project(catalog, gnome).Traits);
        Assert.Equal(new[] { "intelligence", "wisdom", "charisma" },
            cunning.SavingThrows!.Abilities);
        Assert.Equal("magic-only", cunning.SavingThrows.Scope);
        Assert.Empty(cunning.SavingThrows.Against);

        var hearing = Assert.Single(NativeOriginPassiveEntitlementProjector
            .ProjectApprovedMixed(catalog, halfling).Traits);
        Assert.Equal("trait.keen-hearing", hearing.DefinitionId);
        var bonus = Assert.Single(hearing.SkillBonuses);
        Assert.Equal("skill.listen", bonus.SkillId);
        Assert.Equal(2, bonus.Amount);
    }

    [Fact]
    public void ConventionalHalflingProjectsVerifiedHearingAndRetainsOtherEffects()
    {
        var catalog = Catalog();
        var halfling = Direct(catalog, "species.halfling");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, halfling.Status);
        var view = NativeOriginPassiveEntitlementProjector.Project(catalog, halfling);
        Assert.Equal("resolved", view.Status);
        var hearing = Assert.Single(view.Traits);
        Assert.Equal("trait.keen-hearing", hearing.DefinitionId);
        Assert.Equal("skill.listen", Assert.Single(hearing.SkillBonuses).SkillId);
        Assert.Equal(2, Assert.Single(hearing.SkillBonuses).Amount);
        Assert.Contains(view.OutsideScopeTraits, x =>
            x.DefinitionId == "trait.luck-reroll");
        Assert.Contains(view.OutsideScopeTraits, x =>
            x.DefinitionId == "trait.brave");
    }

    [Fact]
    public void SelectedMixedSourcesStaySeparateAcrossSerialization()
    {
        var catalog = Catalog();
        var mixed = Mixed(catalog, "trait.keen-senses",
            "trait.poison-resilience");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, mixed.Status);
        var direct = NativeOriginPassiveEntitlementProjector.Project(catalog, mixed);
        Assert.Equal("unresolved", direct.Status);
        Assert.Empty(direct.Traits);

        var saved = JsonSerializer.Deserialize<NativeOriginProfile>(
            JsonSerializer.Serialize(mixed.Profile));
        Assert.NotNull(saved);
        var projection = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, mixed with { Profile = saved });
        Assert.Equal("resolved", projection.Status);
        Assert.Equal(2, projection.Traits.Count);
        Assert.Contains(projection.Traits, x =>
            x.SourceId == "species.elf" &&
            x.DefinitionId == "trait.keen-senses");
        Assert.Contains(projection.Traits, x =>
            x.SourceId == "species.dwarf" &&
            x.DefinitionId == "trait.poison-resilience");
        Assert.All(projection.Traits, x => Assert.Single(x.SourceCandidateIds));
        Assert.Empty(projection.UnresolvedReasons);
    }

    [Fact]
    public void UnselectedMixedTraitsDoNotBecomeInheritedPassives()
    {
        var catalog = Catalog();
        var mixed = Mixed(catalog, "trait.keen-senses");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, mixed.Status);
        var view = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, mixed);
        Assert.Equal("resolved", view.Status);
        Assert.Single(view.Traits);
        Assert.DoesNotContain(view.Traits, x =>
            x.DefinitionId == "trait.poison-resilience");
    }

    [Fact]
    public void ModifiedPayloadAndFabricatedSourceEvidenceFailClosed()
    {
        var catalog = Catalog();
        var completed = Direct(catalog, "species.elf");
        var keen = Assert.Single(completed.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.keen-senses");
        var changed = JsonNode.Parse(keen.EffectiveValue!.Value.GetRawText())!;
        changed["skillBonuses"]!["skill.listen"] = 100;
        var altered = WithGrant(completed, keen with
        {
            EffectiveValue = JsonSerializer.SerializeToElement(changed)
        });
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, altered).Status);

        var fakeSource = WithGrant(completed, keen with
        {
            SourceCandidateIds = ["fabricated-offer"]
        });
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, fakeSource).Status);

        var fakeDefinition = WithGrant(completed, keen with
        {
            Identity = keen.Identity with
            {
                MechanicalDefinitionId = "trait.nonexistent.fake"
            }
        });
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, fakeDefinition).Status);

        var missingSelection = completed with
        {
            EvaluatedProposal = completed.EvaluatedProposal with
            {
                Manifestations = completed.EvaluatedProposal.Manifestations
                    .Where(x => !keen.SourceCandidateIds.Contains(
                        x.CandidateId, StringComparer.Ordinal)).ToArray()
            }
        };
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, missingSelection).Status);

        var fey = Assert.Single(completed.Profile.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.fey-ancestry");
        var forgedScope = JsonNode.Parse(fey.EffectiveValue!.Value.GetRawText())!;
        forgedScope["savingThrows"]!["scope"] = "all-threats";
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector.Project(
            catalog, WithGrant(completed, fey with
            {
                EffectiveValue = JsonSerializer.SerializeToElement(forgedScope)
            })).Status);
    }

    [Fact]
    public void UnsupportedParametersPoolsAndMissingManifestationFailClosed()
    {
        var catalog = Catalog();
        var completed = Direct(catalog, "species.elf");
        var keen = Assert.Single(completed.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.keen-senses");

        var parameter = WithGrant(completed, keen with
        {
            Parameters = new Dictionary<string, JsonElement>
            {
                ["skill"] = JsonSerializer.SerializeToElement("skill.stealth")
            }
        });
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, parameter).Status);

        var pool = WithGrant(completed, keen with
        {
            ResourceOwners = new Dictionary<string, string>
            {
                ["uses"] = "grant:imaginary-resource"
            }
        });
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, pool).Status);

        var parameterSource = WithGrant(completed, keen with
        {
            ParameterSources = new Dictionary<string, string>
            {
                ["skill"] = "invented-contributor"
            }
        });
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector
            .Project(catalog, parameterSource).Status);

        var incomplete = completed with
        {
            Status = NativeOriginConstructionStatus.Incomplete
        };
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, incomplete).Status);
    }

    [Fact]
    public void MissingCanonicalDefinitionAndAlteredOccurrenceCanNotDisappear()
    {
        var catalog = Catalog();
        var completed = Direct(catalog, "species.elf");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, completed.Status);
        var keen = Assert.Single(completed.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.keen-senses");

        // A payload without savingThrows/skillBonuses is still a native trait,
        // not evidence that there are no projected entitlements.
        var unknown = WithGrant(completed, keen with
        {
            Identity = keen.Identity with
            {
                MechanicalDefinitionId = "trait.missing.unrecognized"
            },
            EffectiveValue = JsonSerializer.SerializeToElement(new
            {
                id = "unknown-native", description = "not a recognized passive"
            })
        });
        Assert.Equal("unresolved",
            NativeOriginPassiveEntitlementProjector.Project(catalog, unknown).Status);

        foreach (var altered in new[]
        {
            keen with { Identity = keen.Identity with
                { Occurrence = keen.Identity.Occurrence with
                    { OccurrencePath = "/traits/2" } } },
            keen with { Identity = keen.Identity with
                { Occurrence = keen.Identity.Occurrence with
                    { OccurrencePath = "/traits/01" } } },
            keen with { Identity = keen.Identity with
                { Occurrence = keen.Identity.Occurrence with
                    { Source = new(NativeOriginSourceKind.Native, "species.gnome") } } },
            keen with { Identity = keen.Identity with
                { IntrinsicSlotId = "darkvisionFeet" } },
            keen with { Identity = keen.Identity with
                { Kind = NativeOriginCharacteristicKind.Other } },
            keen with { Identity = keen.Identity with
                {
                    Kind = NativeOriginCharacteristicKind.Intrinsic,
                    MechanicalDefinitionId = "trait.unknown.reclassified"
                } },
            keen with { ManifestationId = "fabricated-manifestation" },
        })
        {
            var result = NativeOriginPassiveEntitlementProjector.Project(
                catalog, WithGrant(completed, altered));
            Assert.Equal("unresolved", result.Status);
            Assert.Empty(result.Traits);
        }
    }

    [Fact]
    public void MissingCanonicalDefinitionOfAnUnrelatedTraitIsNotAnAllClear()
    {
        var catalog = Catalog();
        var orc = Direct(catalog, "species.orc");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, orc.Status);
        var baseline = NativeOriginPassiveEntitlementProjector.Project(catalog, orc);
        Assert.Equal("none", baseline.Status);
        Assert.Contains(baseline.OutsideScopeTraits, x =>
            x.DefinitionId == "trait.adrenaline-rush");
        Assert.Empty(baseline.Traits);

        var rush = Assert.Single(orc.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.adrenaline-rush");
        var edited = WithGrant(orc, rush with
        {
            Identity = rush.Identity with
            {
                MechanicalDefinitionId = "trait.unknown.action"
            }
        });
        var view = NativeOriginPassiveEntitlementProjector.Project(catalog, edited);
        Assert.Equal("unresolved", view.Status);
        Assert.Empty(view.Traits);
        Assert.Empty(view.OutsideScopeTraits);
    }

    [Fact]
    public void MultipleNativeParentsRetainOneTraitWithEveryContributingCandidate()
    {
        var catalog = Catalog();
        var proposal = new NativeOriginProposal("twin-keen-senses",
            NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [
                new("first", new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, "species.elf")),
                new("second", new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, "species.elf"))
            ], [], []);
        var engine = new NativeOriginConstructionEngine(catalog);
        var offers = engine.Evaluate(new(proposal)).EvaluatedProposal.Candidates;
        var keen = offers.Where(x =>
            x.Identity.MechanicalDefinitionId == "trait.keen-senses")
            .ToArray();
        Assert.Equal(2, keen.Length);
        var foundation = offers.Where(x => x.ContributorId == "first" &&
            x.Identity.IntrinsicSlotId is "creatureType" or "size" or "walkingSpeedFeet")
            .ToArray();
        Assert.Equal(3, foundation.Length);
        var permits = keen.Where(x =>
            x.SelectionBasis.Eligibility != NativeOriginEligibility.Eligible)
            .Select((x, i) => new NativeTableRuleDecision("permit-keen-" + i,
                new("dm", "passive-test-only"), new("campaign", "passive-projection"),
                new("candidate", x.Id),
                JsonSerializer.SerializeToElement(new { eligibility = "eligible" })))
            .ToArray();
        var manifests = foundation.Select((x, i) =>
            new NativeOriginManifestation("foundation-" + i, x.Id,
                SelectedValue: x.OfferedValue))
            .Concat(keen.Select((x, i) =>
                new NativeOriginManifestation("keen-" + i, x.Id))).ToArray();
        var result = engine.Evaluate(new(proposal with
        {
            Manifestations = manifests, TableDecisions = permits
        }, TrustedScope: new("campaign", "passive-projection")),
            new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);
        var projected = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, result);
        Assert.Equal("resolved", projected.Status);
        var trait = Assert.Single(projected.Traits);
        Assert.Equal("trait.keen-senses", trait.DefinitionId);
        Assert.Equal(2, trait.SourceCandidateIds.Count);
        Assert.Equal(keen.Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal),
            trait.SourceCandidateIds);

        var restored = result with
        {
            Profile = JsonSerializer.Deserialize<NativeOriginProfile>(
                JsonSerializer.Serialize(result.Profile))
        };
        var another = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, restored);
        Assert.Equal(JsonSerializer.Serialize(projected),
            JsonSerializer.Serialize(another));
    }

    [Fact]
    public void OrcOutsideScopeTraitRequiresExactSelectionAndManifestation()
    {
        var catalog = Catalog();
        var orc = Direct(catalog, "species.orc");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, orc.Status);
        var rush = Assert.Single(orc.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.adrenaline-rush");
        var baseline = NativeOriginPassiveEntitlementProjector.Project(catalog, orc);
        Assert.Equal("none", baseline.Status);
        Assert.Empty(baseline.Traits);
        var opaque = Assert.Single(baseline.OutsideScopeTraits, x =>
            x.DefinitionId == "trait.adrenaline-rush");
        Assert.Equal(rush.Id, opaque.GrantId);
        Assert.Equal(rush.ManifestationId, opaque.ManifestationId);
        Assert.Equal(rush.SourceCandidateIds, opaque.SourceCandidateIds);
        Assert.Equal("species.orc", opaque.SourceId);
        Assert.True(JsonElement.DeepEquals(rush.EffectiveValue!.Value,
            opaque.CompleteEffect));

        var other = Assert.Single(orc.Profile.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.savage-attacks");
        var forged = new[]
        {
            rush with { SourceCandidateIds = ["fabricated-candidate"] },
            rush with { SourceCandidateIds = [] },
            rush with { SourceCandidateIds =
                [rush.SourceCandidateIds[0], rush.SourceCandidateIds[0]] },
            rush with { SourceCandidateIds = [other.SourceCandidateIds[0]] },
            rush with { SourceCandidateIds =
                [rush.SourceCandidateIds[0], other.SourceCandidateIds[0]] },
            rush with { ManifestationId = "fabricated-manifestation" },
            rush with { Authorization = new NativeOriginDecisionBasis(
                NativeOriginAdjudication.Supported, "species.elf") },
            rush with { Authorization = null }
        };

        foreach (var modified in forged)
        {
            var view = NativeOriginPassiveEntitlementProjector.Project(
                catalog, WithGrant(orc, modified));
            Assert.Equal("unresolved", view.Status);
            Assert.Empty(view.Traits);
            Assert.Empty(view.OutsideScopeTraits);
        }

        var removedManifestation = orc with
        {
            EvaluatedProposal = orc.EvaluatedProposal with
            {
                Manifestations = orc.EvaluatedProposal.Manifestations
                    .Where(x => x.Id != rush.ManifestationId).ToArray()
            }
        };
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector
            .Project(catalog, removedManifestation).Status);

        var forgedManifestationIdentity = orc with
        {
            EvaluatedProposal = orc.EvaluatedProposal with
            {
                Manifestations = orc.EvaluatedProposal.Manifestations
                    .Select(x => x.Id == rush.ManifestationId
                        ? x with { CandidateId = other.SourceCandidateIds[0] }
                        : x).ToArray()
            }
        };
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector
            .Project(catalog, forgedManifestationIdentity).Status);

        var changedCandidateIdentity = orc with
        {
            EvaluatedProposal = orc.EvaluatedProposal with
            {
                Candidates = orc.EvaluatedProposal.Candidates
                    .Select(x => x.Id == rush.SourceCandidateIds[0]
                        ? x with { Identity = other.Identity }
                        : x).ToArray()
            }
        };
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector
            .Project(catalog, changedCandidateIdentity).Status);
    }

    [Fact]
    public void MixedOrcOutsideScopeTraitRequiresContributorAuthorization()
    {
        var catalog = Catalog();
        var mixed = MixedWithSources(catalog, "species.elf", "species.orc",
            "trait.adrenaline-rush", "trait.keen-senses");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, mixed.Status);
        var baseline = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, mixed);
        Assert.Equal("resolved", baseline.Status);
        Assert.Single(baseline.Traits);
        var rush = Assert.Single(mixed.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.adrenaline-rush");
        var opaque = Assert.Single(baseline.OutsideScopeTraits, x =>
            x.DefinitionId == "trait.adrenaline-rush");
        Assert.Equal(rush.ManifestationId, opaque.ManifestationId);
        Assert.Equal(rush.SourceCandidateIds, opaque.SourceCandidateIds);

        var elf = Assert.Single(mixed.Profile.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.keen-senses");
        foreach (var forged in new[]
        {
            rush with { SourceCandidateIds = ["invented-parent"] },
            rush with { SourceCandidateIds =
                [rush.SourceCandidateIds[0], rush.SourceCandidateIds[0]] },
            rush with { SourceCandidateIds =
                [rush.SourceCandidateIds[0], elf.SourceCandidateIds[0]] },
            rush with { Authorization = new NativeOriginDecisionBasis(
                NativeOriginAdjudication.Supported, "species.orc") },
            rush with { ManifestationId = elf.ManifestationId }
        })
        {
            var result = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
                catalog, WithGrant(mixed, forged));
            Assert.Equal("unresolved", result.Status);
            Assert.Empty(result.Traits);
            Assert.Empty(result.OutsideScopeTraits);
        }

        var altered = mixed with
        {
            EvaluatedProposal = mixed.EvaluatedProposal with
            {
                Manifestations = mixed.EvaluatedProposal.Manifestations
                    .Where(x => x.Id != rush.ManifestationId).ToArray()
            }
        };
        Assert.Equal("unresolved", NativeOriginPassiveEntitlementProjector
            .ProjectApprovedMixed(catalog, altered).Status);
        var roundTrip = mixed with
        {
            Profile = JsonSerializer.Deserialize<NativeOriginProfile>(
                JsonSerializer.Serialize(mixed.Profile))
        };
        var replay = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, roundTrip);
        Assert.Equal(JsonSerializer.Serialize(baseline),
            JsonSerializer.Serialize(replay));

        var unresolved = mixed with
        {
            Status = NativeOriginConstructionStatus.Incomplete
        };
        var denied = NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(
            catalog, unresolved);
        Assert.Equal("unresolved", denied.Status);
        Assert.Empty(denied.Traits);
        Assert.Empty(denied.OutsideScopeTraits);
    }

    [Fact]
    public void ReusedManifestationDoesNotManufactureSecondOpaqueOrTypedTrait()
    {
        var catalog = Catalog();

        // The two profiles below are constructed legitimately first. Alter
        // only the serialized effective grant list, retaining a valid source,
        // candidate, occurrence and manifestation in each individual entry.
        // Per-grant validation alone must not count one selected grant twice.
        var orc = Direct(catalog, "species.orc");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, orc.Status);
        var rush = Assert.Single(orc.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.adrenaline-rush");
        var duplicateOpaque = rush with { Id = "grant:replayed-orc-rush" };
        var appendedOrc = orc.Profile.Underlying with
        {
            InherentGrants = orc.Profile.Underlying.InherentGrants
                .Append(duplicateOpaque).ToArray()
        };
        var forgedOrc = orc with
        {
            Profile = orc.Profile with
            {
                Underlying = appendedOrc,
                Current = appendedOrc
            }
        };
        var opaqueProjection = NativeOriginPassiveEntitlementProjector
            .Project(catalog, forgedOrc);
        Assert.Equal("unresolved", opaqueProjection.Status);
        Assert.Empty(opaqueProjection.Traits);
        Assert.Empty(opaqueProjection.OutsideScopeTraits);

        var elf = Direct(catalog, "species.elf");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, elf.Status);
        var keen = Assert.Single(elf.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.keen-senses");
        var duplicateTyped = keen with { Id = "grant:replayed-elf-keen-senses" };
        var appendedElf = elf.Profile.Underlying with
        {
            InherentGrants = elf.Profile.Underlying.InherentGrants
                .Append(duplicateTyped).ToArray()
        };
        var forgedElf = elf with
        {
            Profile = elf.Profile with
            {
                Underlying = appendedElf,
                Current = appendedElf
            }
        };
        var typedProjection = NativeOriginPassiveEntitlementProjector
            .Project(catalog, forgedElf);
        Assert.Equal("unresolved", typedProjection.Status);
        Assert.Empty(typedProjection.Traits);
        Assert.Empty(typedProjection.OutsideScopeTraits);
    }

    [Fact]
    public void UnrelatedSpeciesAndNoSelectableNativePassivesRemainAbsent()
    {
        var catalog = Catalog();
        var orc = Direct(catalog, "species.orc");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, orc.Status);
        var view = NativeOriginPassiveEntitlementProjector.Project(catalog, orc);
        Assert.Equal("none", view.Status);
        Assert.Empty(view.Traits);
        Assert.Empty(view.UnresolvedReasons);
    }
    [Fact]
    public void CombinedAAndCAuthenticatedCoexistenceProjectsDistinctOpaqueGrants()
    {
        var catalog = Catalog();
        var proposal = new NativeOriginProposal("integration-a-c-retain-both",
            NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [
                new("elf", new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, "species.elf")),
                new("orc", new(NativeOriginInputKind.BiologicalParent),
                    new(NativeOriginSourceKind.Native, "species.orc"))
            ], [], []);
        var engine = new NativeOriginConstructionEngine(catalog);
        var offers = engine.Evaluate(new(proposal)).EvaluatedProposal.Candidates;
        var foundation = offers.Where(x => x.ContributorId == "elf" &&
            x.Identity.IntrinsicSlotId is
                "creatureType" or "size" or "walkingSpeedFeet").ToArray();
        Assert.Equal(3, foundation.Length);
        var visions = offers.Where(x =>
            x.Identity.MechanicalDefinitionId == "trait.low-light-vision" &&
            x.ContributorId is "elf" or "orc").ToArray();
        Assert.Equal(2, visions.Length);
        var keen = Assert.Single(offers, x => x.ContributorId == "elf" &&
            x.Identity.MechanicalDefinitionId == "trait.keen-senses");
        var chosen = visions.Append(keen).ToArray();
        var permissions = chosen.Where(x =>
            x.SelectionBasis.Eligibility != NativeOriginEligibility.Eligible)
            .Select((x, i) => new NativeTableRuleDecision(
                "allow-ac-" + i, new("dm", "passive-test-only"),
                new("campaign", "passive-projection"),
                new("candidate", x.Id),
                JsonSerializer.SerializeToElement(new { eligibility = "eligible" })))
            .ToArray();

        var relation = new NativeOriginRelationship("ac-vision-coexistence",
            NativeOriginRelationshipKind.Equivalent,
            visions.Select(x => x.Id).ToArray());
        var ruling = new NativeTableRuleDecision(
            "ac-vision-ruling", new("dm", "passive-test-only"),
            new("campaign", "passive-projection"),
            new("relationship", relation.Id),
            JsonSerializer.SerializeToElement(new {
                action = "retain-both", candidateIds = relation.CandidateIds
            }));
        var manifestations = foundation.Select((x, i) =>
            new NativeOriginManifestation("foundation-ac-" + i, x.Id,
                SelectedValue: x.OfferedValue))
            .Concat(chosen.Select((x, i) =>
                new NativeOriginManifestation("selected-ac-" + i, x.Id)))
            .ToArray();
        var result = engine.Evaluate(new(proposal with
        {
            Manifestations = manifestations,
            Relationships = [relation],
            Resolutions = [new(relation.Id,
                NativeOriginResolutionAction.RetainBoth,
                new(NativeOriginAdjudication.DmAuthorized,
                    TableDecisionId: ruling.Id))],
            TableDecisions = permissions.Append(ruling).ToArray()
        }, TrustedScope: new("campaign", "passive-projection")),
            new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);

        var projection = NativeOriginPassiveEntitlementProjector
            .ProjectApprovedMixed(catalog, result);
        Assert.Equal("resolved", projection.Status);
        Assert.Single(projection.Traits, x =>
            x.DefinitionId == "trait.keen-senses");
        var separatelyRetained = projection.OutsideScopeTraits.Where(x =>
            x.DefinitionId == "trait.low-light-vision").ToArray();
        Assert.Equal(2, separatelyRetained.Length);
        Assert.Equal(2, separatelyRetained.Select(x => x.SourceId)
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, separatelyRetained.Select(x => x.GrantId)
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, separatelyRetained.Select(x => x.ManifestationId)
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, separatelyRetained.SelectMany(x => x.SourceCandidateIds)
            .Distinct(StringComparer.Ordinal).Count());
        Assert.All(separatelyRetained, x => Assert.Single(x.SourceCandidateIds));

        var restored = result with
        {
            Profile = JsonSerializer.Deserialize<NativeOriginProfile>(
                JsonSerializer.Serialize(result.Profile))
        };
        var roundTrip = NativeOriginPassiveEntitlementProjector
            .ProjectApprovedMixed(catalog, restored);
        Assert.Equal(JsonSerializer.Serialize(projection),
            JsonSerializer.Serialize(roundTrip));

        // A second reported grant must not reuse one authenticated selection.
        var first = Assert.Single(result.Profile!.Underlying.InherentGrants, x =>
            x.Id == separatelyRetained[0].GrantId);
        var second = Assert.Single(result.Profile.Underlying.InherentGrants, x =>
            x.Id == separatelyRetained[1].GrantId);
        var grants = result.Profile.Underlying.InherentGrants.Select(x =>
            x.Id == second.Id ? x with {
                SourceCandidateIds = first.SourceCandidateIds
            } : x).ToArray();
        var changed = result.Profile.Underlying with { InherentGrants = grants };
        var forged = result with { Profile = result.Profile with
        {
            Underlying = changed,
            Current = changed
        }};
        var rejected = NativeOriginPassiveEntitlementProjector
            .ProjectApprovedMixed(catalog, forged);
        Assert.Equal("unresolved", rejected.Status);
        Assert.Empty(rejected.Traits);
        Assert.Empty(rejected.OutsideScopeTraits);
    }

}
