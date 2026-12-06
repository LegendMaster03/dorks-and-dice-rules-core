using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMechanicsTests
{
    [Fact]
    public void OrdinaryFutureClassFeaturesCarryHierarchyAndSharedGrantsWithoutAClassSpecificEvaluator()
    {
        using var fixture = new NativeFixture(futureFeatures: true);
        var request = fixture.Input() with { InventoryOccurrences = [new("sword", "item.future-sword", 1, true, true, false)] };
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var first = projector.Project(request with { Advancements = [new("class.demo", 1, "class-a")] });
        Assert.DoesNotContain("feature.future.improvement", first.FeatureIds);
        Assert.Empty(first.EarnedSpellAcquisitionGrants!);
        var final = projector.Project(request);
        var parent = Assert.Single(final.GrantedFeatures!, f => f.Id == "feature.future.parent");
        var child = Assert.Single(final.GrantedFeatures!, f => f.Id == "feature.future.improvement");
        Assert.Equal(parent.Id, child.ParentFeatureId);
        Assert.Equal("class-a", child.ClassOccurrenceId);
        Assert.Equal(3, child.AcquisitionLevel);
        Assert.Equal("future-improvement", child.Kind);
        var coverage = Assert.Single(final.Inventory!.Items).EquipmentCoverage!;
        Assert.True(coverage.Proficient);
        Assert.Null(coverage.TrainingLevel);
        Assert.Equal(1, coverage.EstablishedTrainingLevel);
        Assert.Null(coverage.MasteryLevel);
        Assert.Equal(child.Id, Assert.Single(final.EarnedClassEquipment!.Qualifications).Provenance.Single().SourceId);
        var spell = Assert.Single(final.EarnedSpellAcquisitionGrants!);
        Assert.Equal(child.Id, spell.SourceId);
        Assert.Equal("class-a:future-bonus:3", spell.GrantOccurrenceId);
        Assert.Contains(final.ActionProjection!.Actions, a => a.SourceConceptKey == child.Id);
        Assert.DoesNotContain("feature.future.orphan", final.FeatureIds);
        Assert.Contains(final.Issues, i => i.Code == "class-feature-ancestry-invalid");
    }

    [Fact]
    public void TrainingStructureSurvivesUnresolvedNumericalValues()
    {
        using var fixture = new NativeFixture();
        var request = fixture.Input() with { Skills = null };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        var family = Assert.Single(projection.Training!, entry => entry.Id == "skill.perform");
        Assert.True(family.IsFamily);
        Assert.False(family.SupportsRanks);
        Assert.Equal("charisma", family.GoverningAbility);
        var member = Assert.Single(projection.Training!, entry => entry.Id == "skill.perform-act");
        Assert.Equal(family.Id, member.FamilyId);
        Assert.False(member.SupportsRanks);
        var composite = Assert.Single(projection.Training!, entry => entry.Id == "skill.perception");
        Assert.Equal(new[] { "skill.listen", "skill.spot" }, composite.ComponentIds);
        Assert.Equal("arithmetic-mean", composite.Composition);
        Assert.False(composite.SupportsRanks);
        Assert.DoesNotContain("skill.perception.total", projection.Values.Keys);
    }

    [Fact]
    public void CompetencyChecksUseLevelWithoutRetiredProficiency()
    {
        using var fixture = new NativeFixture();
        var request = fixture.Input() with
        {
            Competencies = new Dictionary<string, NativeSkillTraining>
            {
                ["competency.smithing"] = new(Ranks: 2, Proficient: true, Ability: "intelligence"),
                ["competency.cooking"] = new(Ranks: 2, Ability: "wisdom"),
                ["competency.alchemy"] = new(Proficient: true, Ability: "intelligence"),
                ["competency.navigation"] = new(Ability: "wisdom")
            }
        };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        // Intelligence -1, Wisdom +2, proficiency bonus +2.
        Assert.Equal(1, projection.Values["competency.smithing.total"].Value);
        Assert.Equal(4, projection.Values["competency.cooking.total"].Value);
        Assert.Equal(-1, projection.Values["competency.alchemy.total"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", projection.Values.Keys);
        Assert.Equal(2, projection.Values["competency.navigation.total"].Value);
        Assert.DoesNotContain(projection.Issues, issue =>
            issue.Code == "training-profile-conflict");
    }

    [Fact]
    public void CompetencyLevelResolvesWithoutAbilityAndSkillRanksDoNotContribute()
    {
        using var fixture = new NativeFixture();
        var request = fixture.Input() with
        {
            Skills = new Dictionary<string, NativeSkillTraining>
            {
                ["skill.listen"] = new(Ranks: 1, Proficient: true)
            },
            Competencies = new Dictionary<string, NativeSkillTraining>
            {
                ["competency.smithing"] = new(Ranks: 1, Proficient: true)
            }
        };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        Assert.Equal(4, projection.Values["skill.listen.total"].Value);
        Assert.Equal("unsupported", projection.Values["competency.smithing.total"].Status);
        Assert.DoesNotContain(projection.Issues, issue =>
            issue.Code == "training-profile-conflict" && issue.Path == "skill.listen");
        Assert.Equal(1, projection.Values["competency.smithing.level"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", projection.Values.Keys);
        Assert.DoesNotContain(projection.Issues, issue =>
            issue.Code == "training-ability-unresolved" &&
            issue.Path == "competency.smithing");
        Assert.DoesNotContain(projection.Issues, issue =>
            issue.Code == "training-profile-conflict" &&
            issue.Path == "competency.smithing");
    }

    [Fact]
    public void LegacyCompetencyFacetsNeverChooseAnActivityAbility()
    {
        // Historical facets are not part of the native Competency's ability contract.
        using var fixture = new NativeFixture(legacyCompetencyFacet: true);
        var request = fixture.Input() with
        {
            Competencies = new Dictionary<string, NativeSkillTraining>
            {
                ["competency.smithing"] = new(Ranks: 2, Proficient: true)
            }
        };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        Assert.Equal("unsupported", projection.Values["competency.smithing.total"].Status);
        Assert.Equal(2, projection.Values["competency.smithing.level"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", projection.Values.Keys);
        Assert.DoesNotContain(projection.Issues, issue =>
            issue.Code == "training-ability-unresolved" &&
            issue.Path == "competency.smithing");
    }

    [Fact]
    public void CompetencyLevelsRemainIndependentOfAbilitiesAndUnlistedEntriesStartAtZero()
    {
        using var fixture = new NativeFixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var input = fixture.Input() with
        {
            Competencies = new Dictionary<string, NativeSkillTraining>
            {
                ["competency.smithing"] = new(Ranks: 3, Proficient: true, Ability: "intelligence")
            }
        };
        var first = projector.Project(input);
        var second = projector.Project(input with
        {
            AbilityScores = new Dictionary<string, int>(input.AbilityScores, StringComparer.Ordinal)
                { ["intelligence"] = 16 }
        });
        Assert.Equal(3, first.Values["competency.smithing.level"].Value);
        Assert.Equal(3, second.Values["competency.smithing.level"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", first.Values.Keys);
        Assert.DoesNotContain("competency.smithing.proficient", second.Values.Keys);
        Assert.Equal(2, first.Values["competency.smithing.total"].Value);
        Assert.Equal(6, second.Values["competency.smithing.total"].Value);
        Assert.Equal(0, second.Values["competency.cooking.level"].Value);
        Assert.DoesNotContain("competency.cooking.proficient", second.Values.Keys);
        var withoutScores = projector.Project(input with
        {
            AbilityScores = new Dictionary<string, int>()
        });
        Assert.Equal(3, withoutScores.Values["competency.smithing.level"].Value);
        Assert.Equal("unsupported", withoutScores.Values["competency.smithing.total"].Status);
    }

    [Fact]
    public void InvalidCompetencyGrantBatchDoesNotExposePartialTraining()
    {
        using var fixture = new NativeFixture();
        var result = NativeCompetencyTraining.CombineValidated(fixture.Catalog,
        [
            new("feature.valid", "valid", "competency.smithing", Ranks: 1),
            new("feature.invalid", "invalid", "competency.alchemy", Ranks: -1)
        ]);
        Assert.Equal("invalid", result.Status);
        Assert.Empty(result.Training);
        Assert.Contains(result.Issues, issue =>
            issue.Code == "invalid-competency-grant-effect" &&
            issue.Path == "invalid");
    }

    [Fact]
    public void ValidatedCompetencyGrantsAccumulateOnlyExplicitLevels()
    {
        using var fixture = new NativeFixture();
        var grants = new NativeCompetencyTrainingGrant[]
        {
            new("upbringing.dwarf.general", "dwarf-craft", "competency.smithing", Ranks: 1),
            new("background.smith", "background-craft", "competency.smithing", Proficient: true),
            new("feat.training", "feat-one", "competency.smithing", Ranks: 1),
            new("feat.training", "feat-two", "competency.smithing", Ranks: 1),
            new("upbringing.goliath.general", "clan-craft", "competency.cooking", Ranks: 2)
        };
        var result = NativeCompetencyTraining.CombineValidated(fixture.Catalog, grants);
        Assert.Equal("resolved", result.Status);
        Assert.Empty(result.Issues);
        Assert.Equal(3, result.Training["competency.smithing"].Ranks);
        Assert.False(result.Training["competency.smithing"].Proficient);
        Assert.Equal(2, result.Training["competency.cooking"].Ranks);
        Assert.False(result.Training["competency.cooking"].Proficient);
        Assert.Equal("unresolved", NativeCompetencyTraining.CheckPrerequisite(
            fixture.Catalog, result.Training,
            new("competency.smithing", MinimumRanks: 3, RequiresProficiency: true)).Status);
        Assert.True(NativeCompetencyTraining.CheckPrerequisite(
            fixture.Catalog, result.Training,
            new("competency.cooking", MinimumRanks: 2)).Satisfied);
        Assert.Null(NativeCompetencyTraining.CheckPrerequisite(
            fixture.Catalog, result.Training,
            new("competency.cooking", MinimumRanks: 2, RequiresProficiency: true)).Satisfied);
        Assert.False(NativeCompetencyTraining.CheckPrerequisite(
            fixture.Catalog, result.Training,
            new("competency.smithing", MinimumRanks: 4)).Satisfied);
    }

    [Fact]
    public void RetiredProficiencyDoesNotAddLevelsOrDuplicateRewards()
    {
        using var fixture = new NativeFixture();
        var grants = new NativeCompetencyTrainingGrant[]
        {
            new("upbringing", "c", "competency.alchemy", Proficient: true),
            new("background", "a", "competency.alchemy", Proficient: true),
            new("feature", "b", "competency.alchemy", Ranks: 2, Proficient: true),
            new("feature", "rank", "competency.alchemy", Ranks: 1)
        };
        var result = NativeCompetencyTraining.CombineValidated(fixture.Catalog, grants);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(new NativeCompetencyTrainingState(3, false),
            result.Training["competency.alchemy"]);
        Assert.Empty(result.DuplicateResolutions!);
        var reversed = NativeCompetencyTraining.CombineValidated(
            fixture.Catalog, grants.Reverse().ToArray());
        Assert.Equal(result.Training["competency.alchemy"],
            reversed.Training["competency.alchemy"]);
        Assert.Equal(result.DuplicateResolutions, reversed.DuplicateResolutions);

        var single = NativeCompetencyTraining.CombineValidated(fixture.Catalog,
        [
            new("background", "only", "competency.alchemy", Proficient: true)
        ]);
        Assert.Equal(new NativeCompetencyTrainingState(0, false), single.Training["competency.alchemy"]);
        var repeatedOccurrence = NativeCompetencyTraining.CombineValidated(
            fixture.Catalog,
        [
            new("feat", "same", "competency.alchemy", Ranks: 1),
            new("feat", "same", "competency.alchemy", Ranks: 1)
        ]);
        Assert.Equal("invalid", repeatedOccurrence.Status);
        Assert.Empty(repeatedOccurrence.Training);
        Assert.Contains(repeatedOccurrence.Issues, issue =>
            issue.Code == "duplicate-competency-grant-occurrence");

        var wrongKind = NativeCompetencyTraining.CombineValidated(fixture.Catalog,
        [
            new("feature", "once", "skill.listen", Ranks: 1)
        ]);
        Assert.Equal("invalid", wrongKind.Status);
        Assert.Empty(wrongKind.Training);
        Assert.Contains(wrongKind.Issues, issue =>
            issue.Code == "unknown-competency-grant-target");
    }

    [Fact]
    public void RetiredDuplicatePolicyDoesNotAwardAlternateCompetencies()
    {
        using var fixture = new NativeFixture();
        NativeCompetencyTrainingGrant[] grants =
        [
            new("upbringing", "a", "competency.smithing", Ranks: 1, Proficient: true),
            new("background", "b", "competency.smithing", Ranks: 1, Proficient: true,
                DuplicateProficiencyAlternativeCompetencyId: "competency.cooking")
        ];
        foreach (var policy in new[] { NativeCompetencyDuplicateProficiencyPolicy.AddRank,
            NativeCompetencyDuplicateProficiencyPolicy.ChooseAnotherProficiency })
        {
            var result = NativeCompetencyTraining.CombineValidated(fixture.Catalog, grants, policy);
            Assert.Equal("resolved", result.Status);
            Assert.Equal(new NativeCompetencyTrainingState(2, false), result.Training["competency.smithing"]);
            Assert.DoesNotContain("competency.cooking", result.Training.Keys);
            Assert.Empty(result.DuplicateResolutions!);
            var reverse = NativeCompetencyTraining.CombineValidated(fixture.Catalog, grants.Reverse().ToArray(), policy);
            Assert.Equal(result.Training["competency.smithing"], reverse.Training["competency.smithing"]);
        }
        var unknownMode = NativeCompetencyTraining.CombineValidated(
            fixture.Catalog, [], (NativeCompetencyDuplicateProficiencyPolicy)99);
        Assert.Equal("invalid", unknownMode.Status);
    }

    [Theory]
    [InlineData(4, 1, 4)]
    [InlineData(6, 2, 5)]
    [InlineData(9, 2, 8)]
    [InlineData(100, 1, 100)]
    [InlineData(int.MaxValue, 1, int.MaxValue)]
    public void EmphasisCancelsOpposingFacesOnAnyDie(int sides, int first, int second)
    {
        Assert.Equal("reroll-required", NativeRolls.Resolve(NativeRollMode.Emphasis, first, second, sides: sides).Status);
        Assert.Equal("counteract", NativeRolls.Resolve(NativeRollMode.Emphasis, first, second, "counteract", sides).EffectKey);
    }

    [Fact]
    public void GeneralizedEmphasisKeepsIdenticalFacesAndSelectsSymmetricExtremes()
    {
        Assert.Equal(5, NativeRolls.Resolve(NativeRollMode.Emphasis, 5, 5, sides: 9).Selected);
        Assert.Equal(9, NativeRolls.Resolve(NativeRollMode.Emphasis, 3, 9, sides: 10).Selected);
        Assert.Equal(9, NativeRolls.Resolve(NativeRollMode.Emphasis, 9, 3, sides: 10).Selected);
        Assert.Equal("invalid-dice", NativeRolls.Resolve(NativeRollMode.Emphasis, 1, 7, sides: 6).Status);
        Assert.Equal("invalid-dice", NativeRolls.Resolve(NativeRollMode.Normal, 1, sides: 0).Status);
    }

    [Fact]
    public void EmphasisSpecialCancellationOverridesReroll()
    {
        Assert.Equal("counteract", NativeRolls.Resolve(NativeRollMode.Emphasis, 1, 20,
            "counteract").EffectKey);
        Assert.Equal("invalid-dice", NativeRolls.Resolve(NativeRollMode.Normal, 21).Status);
    }

    [Fact]
    public void NativeClassTrainingValidatesSelectedSkillAndPreservesIndependentInputs()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with {
            ClassSkillSelections = new Dictionary<string, string> { ["class-a:1"] = "skill.spot" }
        };
        var result = new NativeCharacterProjector(fixture.Catalog).Project(input);
        Assert.Equal("resolved", Assert.Single(result.ClassSkillChoices!).Status);
        Assert.Equal(1, result.Values["skill.spot.proficient"].Value);
        Assert.Equal(4, result.Values["skill.spot.total"].Value);
        Assert.Equal(2, result.Values["skill.listen.total"].Value);
        var missing = new NativeCharacterProjector(fixture.Catalog).Project(input with {
            ClassSkillSelections = new Dictionary<string, string>()
        });
        Assert.Equal("incomplete", Assert.Single(missing.ClassSkillChoices!).Status);
        Assert.Equal(0, missing.Values["skill.spot.proficient"].Value);
        var suppressed = new NativeCharacterProjector(fixture.Catalog).Project(input with {
            SuppressedSkillProficiencies = ["skill.spot"]
        });
        Assert.Equal(0, suppressed.Values["skill.spot.proficient"].Value);
        Assert.Equal(2, suppressed.Values["skill.spot.total"].Value);
    }

    [Fact]
    public void EnteringAnotherClassDoesNotEraseStartingClassSkillTraining()
    {
        using var fixture = new NativeFixture(secondClass: true);
        var input = fixture.Input() with {
            Advancements = [new("class.demo", 3, "class-a"), new("class.secondary", 1, "class-b")],
            ClassSkillSelections = new Dictionary<string, string> { ["class-a:1"] = "skill.spot", ["class-b:1"] = "skill.perform-act" }
        };
        var result = new NativeCharacterProjector(fixture.Catalog).Project(input);
        Assert.Equal(2, result.ClassSkillChoices!.Count);
        Assert.All(result.ClassSkillChoices, choice => Assert.Equal("resolved", choice.Status));
        Assert.Equal(1, result.Values["skill.spot.proficient"].Value);
        Assert.Equal(4, result.Values["skill.spot.total"].Value);
        Assert.Equal(1, result.Values["skill.perform-act.proficient"].Value);
        var duplicate = new NativeCharacterProjector(fixture.Catalog).Project(input with
        {
            ClassSkillSelections = new Dictionary<string, string> { ["class-a:1"] = "skill.spot", ["class-b:1"] = "skill.spot" }
        });
        Assert.Equal("resolved", duplicate.ClassSkillChoices![0].Status);
        Assert.Equal("invalid", duplicate.ClassSkillChoices[1].Status);
    }

    [Fact]
    public void CrossSourceSkillDuplicatePreservesOriginalAndResolvesReplacement()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with {
            EarnedSkillProficiencies = [
                new("origin", "origin-a", "skill.spot"),
                new("background", "background-b", "skill.spot")],
            ClassSkillSelections = new Dictionary<string, string>()
        };
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var pending = projector.Project(input);
        var choice = Assert.Single(pending.SkillDuplicateChoices!);
        Assert.Equal("incomplete", choice.Status);
        Assert.Equal(4, pending.Values["skill.spot.total"].Value);
        Assert.False(pending.Values.ContainsKey("skill.perform-act.total"));
        Assert.Contains(choice.Options, option => option.Value == "skill.perform-act");
        var resolved = projector.Project(input with {
            SkillDuplicateSelections = new Dictionary<string, string> { [choice.Key] = "skill.perform-act" }
        });
        Assert.Equal("resolved", Assert.Single(resolved.SkillDuplicateChoices!).Status);
        Assert.Equal(4, resolved.Values["skill.spot.total"].Value);
        Assert.Equal(3, resolved.Values["skill.perform-act.total"].Value);
        Assert.Contains(resolved.EffectiveSkillGrants!, grant => grant.SkillId == "skill.perform-act");
    }

    [Fact]
    public void SourceReplacementCannotDisplaceAnExistingClassSkillChoice()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with
        {
            EarnedSkillProficiencies = [new("origin", "origin-a", "skill.perform-act"),
                new("background", "background-b", "skill.perform-act")],
            ClassSkillSelections = new Dictionary<string, string> { ["class-a:1"] = "skill.spot" }
        };
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var pending = projector.Project(input);
        var duplicate = Assert.Single(pending.SkillDuplicateChoices!);
        Assert.Equal("resolved", Assert.Single(pending.ClassSkillChoices!).Status);
        Assert.DoesNotContain(duplicate.Options, option => option.Value == "skill.spot");
        var stale = projector.Project(input with
        {
            SkillDuplicateSelections = new Dictionary<string, string> { [duplicate.Key] = "skill.spot" }
        });
        Assert.Equal("resolved", Assert.Single(stale.ClassSkillChoices!).Status);
        Assert.Equal("invalid", Assert.Single(stale.SkillDuplicateChoices!).Status);
        Assert.Equal(1, stale.Values["skill.spot.proficient"].Value);
        Assert.Equal(1, stale.Values["skill.perform-act.proficient"].Value);
    }

    [Fact]
    public void RejectedReplacementPreservesAnIndependentValidSavedReplacement()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with
        {
            Skills = new Dictionary<string, NativeSkillTraining> { ["skill.spot"] = new(), ["skill.listen"] = new() },
            EarnedSkillProficiencies = [
                new("origin", "spot-a", "skill.spot"), new("background", "spot-b", "skill.spot"),
                new("origin", "listen-a", "skill.listen"), new("upbringing", "listen-b", "skill.listen")],
            SkillDuplicateSelections = new Dictionary<string, string> {
                ["spot-b"] = "skill.perform-act", ["listen-a"] = "skill.unknown" }
        };
        var result = new NativeCharacterProjector(fixture.Catalog).Project(input);
        Assert.Equal("resolved", result.SkillDuplicateChoices!.Single(c => c.Key == "spot-b").Status);
        Assert.Equal("invalid", result.SkillDuplicateChoices!.Single(c => c.Key == "listen-a").Status);
        Assert.Equal(1, result.Values["skill.perform-act.proficient"].Value);
        Assert.Equal(1, result.Values["skill.spot.proficient"].Value);
        Assert.Equal(1, result.Values["skill.listen.proficient"].Value);
        Assert.Contains(result.Issues, issue => issue.Code == "training-skill-alternative-invalid" && issue.Path == "listen-a");
        var strict = NativeCharacterTrainingComposer.ComposeSkillProficiencies(
            fixture.Catalog, input.EarnedSkillProficiencies!, input.SkillDuplicateSelections!);
        Assert.Equal("invalid", strict.Status);

        var conflict = new NativeCharacterProjector(fixture.Catalog).Project(input with {
            SkillDuplicateSelections = new Dictionary<string, string> {
                ["spot-b"] = "skill.perform-act", ["listen-a"] = "skill.perform-act" }
        });
        Assert.Equal(2, conflict.SkillDuplicateChoices!.Count);
        Assert.All(conflict.SkillDuplicateChoices!, choice => Assert.Equal("invalid", choice.Status));
        Assert.DoesNotContain(conflict.EffectiveSkillGrants!, grant => grant.SkillId == "skill.perform-act");
    }

    [Fact]
    public void InvalidSkillOccurrenceDoesNotDiscardIndependentEarnedTraining()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with {
            Skills = new Dictionary<string, NativeSkillTraining> { ["skill.perception"] = new() },
            EarnedSkillProficiencies = [
                new("origin", "reused", "skill.spot"),
                new("background", "reused", "skill.listen"),
                new("upbringing", "independent", "skill.perform-act")]
        };
        var result = new NativeCharacterProjector(fixture.Catalog).Project(input);
        Assert.Null(result.Values["skill.spot.proficient"].Value);
        Assert.Null(result.Values["skill.listen.total"].Value);
        Assert.Null(result.Values["skill.perception.total"].Value);
        Assert.Equal(1, result.Values["skill.perform-act.proficient"].Value);
        Assert.Equal("independent", Assert.Single(result.EffectiveSkillGrants!).OccurrenceId);
        var pending = new NativeCharacterProjector(fixture.Catalog).Project(input with {
            EarnedSkillProficiencies = [new("origin", "spot-a", "skill.spot"), new("background", "spot-b", "skill.spot")]
        });
        Assert.Single(pending.SkillDuplicateChoices!);
        Assert.Single(pending.EffectiveSkillGrants!);
        Assert.Equal(1, pending.Values["skill.spot.proficient"].Value);
    }

    [Fact]
    public void NativeCompetencyCompositionAddsEachEarnedOccurrenceAndAllocationOnce()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with
        {
            Competencies = new Dictionary<string, NativeSkillTraining>
            {
                ["competency.smithing"] = new(Ranks: 2, Ability: "strength")
            },
            EarnedCompetencyTraining = [
                new("origin", "origin-smith", "competency.smithing", Ranks: 1),
                new("background", "background-smith", "competency.smithing", Ranks: 1)]
        };
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var result = projector.Project(input);
        Assert.Equal(4, result.Values["competency.smithing.level"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", result.Values.Keys);
        Assert.Equal(4, result.Values["competency.smithing.total"].Value);
        Assert.Equal(0, result.Values["competency.alchemy.level"].Value);
        Assert.Equal("Artisan", result.Values["competency.smithing.level"].LevelName);
        Assert.Equal(NativeCompetencyRankNames.MaximumLevel, result.Values["competency.smithing.level"].MaximumLevel);
        Assert.Equal(4, result.Values["competency.smithing.allocation-maximum"].Value);
        Assert.Equal(2, result.Values["competency.smithing.earned-ranks"].Value);
        Assert.Equal(6, result.Values["competency.alchemy.allocation-maximum"].Value);
        Assert.Equal("Untrained", result.Values["competency.alchemy.level"].LevelName);
        var capped = projector.Project(input with
        {
            Competencies = new Dictionary<string, NativeSkillTraining>
            {
                ["competency.smithing"] = new(Ranks: 5, Ability: "strength")
            }
        });
        Assert.Equal(6, capped.Values["competency.smithing.level"].Value);
        Assert.Equal("Grandmaster", capped.Values["competency.smithing.level"].LevelName);
        Assert.Equal(6, capped.Values["competency.smithing.total"].Value);
        Assert.Equal(4, capped.Values["competency.smithing.allocation-maximum"].Value);
        var earnedAtCap = projector.Project(input with
        {
            EarnedCompetencyTraining = [
                new("origin", "one", "competency.smithing", Ranks: 6, Proficient: true),
                new("background", "two", "competency.smithing", Proficient: true)]
        });
        Assert.Equal(6, earnedAtCap.Values["competency.smithing.level"].Value);
        Assert.Equal(6, earnedAtCap.Values["competency.smithing.earned-ranks"].Value);
        Assert.Equal(0, earnedAtCap.Values["competency.smithing.allocation-maximum"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", earnedAtCap.Values.Keys);
        var composed = projector.Project(input with { EarnedCompetencyTraining = null });
        Assert.Equal(2, composed.Values["competency.smithing.level"].Value);
        Assert.DoesNotContain("competency.smithing.allocation-maximum", composed.Values.Keys);
        Assert.DoesNotContain("competency.smithing.earned-ranks", composed.Values.Keys);
        var suppressed = projector.Project(input with { SuppressedCompetencyProficiencies = ["competency.smithing"] });
        Assert.Equal(4, suppressed.Values["competency.smithing.level"].Value);
        Assert.DoesNotContain("competency.smithing.proficient", suppressed.Values.Keys);
        Assert.Equal(4, suppressed.Values["competency.smithing.total"].Value);
        var invalid = projector.Project(input with
        {
            EarnedCompetencyTraining = [input.EarnedCompetencyTraining![0], input.EarnedCompetencyTraining[0]]
        });
        Assert.Null(invalid.Values["competency.smithing.level"].Value);
        Assert.Null(invalid.Values["competency.smithing.level"].LevelName);
        Assert.Equal(NativeCompetencyRankNames.MaximumLevel, invalid.Values["competency.smithing.level"].MaximumLevel);
        Assert.DoesNotContain("competency.smithing.allocation-maximum", invalid.Values.Keys);
        Assert.Equal(0, invalid.Values["competency.alchemy.level"].Value);
        Assert.Contains(invalid.Issues, issue => issue.Code == "duplicate-competency-grant-occurrence");
        var isolated = projector.Project(input with
        {
            EarnedCompetencyTraining = [input.EarnedCompetencyTraining![0],
                input.EarnedCompetencyTraining[0], new("background", "cooking", "competency.cooking", Ranks: 2, Proficient: true)]
        });
        Assert.Null(isolated.Values["competency.smithing.level"].Value);
        Assert.Equal(2, isolated.Values["competency.cooking.level"].Value);
        Assert.DoesNotContain("competency.cooking.proficient", isolated.Values.Keys);
        var crossTargetReuse = projector.Project(input with
        {
            EarnedCompetencyTraining = [input.EarnedCompetencyTraining![0],
                input.EarnedCompetencyTraining[0] with { CompetencyId = "competency.cooking" },
                new("background", "navigation", "competency.navigation", Ranks: 1)]
        });
        Assert.Null(crossTargetReuse.Values["competency.smithing.level"].Value);
        Assert.Null(crossTargetReuse.Values["competency.cooking.level"].Value);
        Assert.Equal(1, crossTargetReuse.Values["competency.navigation.level"].Value);
    }

    [Fact]
    public void FixedEarnedSkillModifiersEnterNativeChildTotalsBeforeComposite()
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input() with
        {
            Skills = new Dictionary<string, NativeSkillTraining>
            {
                ["skill.listen"] = new(MiscModifier: 1),
                ["skill.spot"] = new(),
                ["skill.perception"] = new()
            },
            EarnedSkillModifiers = [
                new("species.elf", "keen-listen", "skill.listen", 2),
                new("species.elf", "keen-spot", "skill.spot", 2)]
        };
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var baseline = projector.Project(input with { EarnedSkillModifiers = null });
        var result = projector.Project(input);
        foreach (var id in new[] { "skill.listen", "skill.spot", "skill.perception" })
            Assert.Equal(baseline.Values[id + ".total"].Value + 2, result.Values[id + ".total"].Value);
        var duplicate = projector.Project(input with { EarnedSkillModifiers =
            [input.EarnedSkillModifiers![0], input.EarnedSkillModifiers[0], input.EarnedSkillModifiers[1]] });
        Assert.Null(duplicate.Values["skill.listen.total"].Value);
        Assert.Null(duplicate.Values["skill.perception.total"].Value);
        Assert.Equal(result.Values["skill.spot.total"].Value, duplicate.Values["skill.spot.total"].Value);
        Assert.Contains(duplicate.Issues, issue => issue.Code == "duplicate-skill-modifier-occurrence");
        var overlap = projector.Project(input with { EarnedSkillModifiers =
            [.. input.EarnedSkillModifiers!, new("species.halfling", "hearing", "skill.listen", 2)] });
        Assert.Null(overlap.Values["skill.listen.total"].Value);
        Assert.Contains(overlap.Issues, issue => issue.Code == "skill-modifier-overlap-unresolved");
    }

    [Fact]
    public void DefenseProfilesDeriveFromBaseAndSignedModifiers()
    {
        var parts = new Dictionary<string, int>
        {
            ["natural-armor"] = 1, ["armor"] = 5, ["shield"] = 2,
            ["dexterity"] = 3, ["dodge"] = 1, ["deflection"] = 2
        };
        var baseline = NativeDefenses.EvaluateBase(parts);
        Assert.Equal(11, baseline);
        Assert.Equal(baseline + 13, NativeDefenses.Evaluate(NativeDefenseProfile.Normal, parts));
        Assert.Equal(baseline + 5, NativeDefenses.Evaluate(NativeDefenseProfile.Touch, parts));
        Assert.Equal(baseline + 9, NativeDefenses.Evaluate(NativeDefenseProfile.FlatFooted, parts));
        Assert.Equal(baseline + 1, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, parts));

        parts = new Dictionary<string, int>
        {
            ["natural-armor"] = 8, ["external-natural-armor"] = 2,
            ["size"] = -2, ["dexterity"] = -3, ["intrinsic-deflection"] = 1
        };
        baseline = NativeDefenses.EvaluateBase(parts);
        Assert.Equal(17, baseline);
        Assert.Equal(baseline - 1, NativeDefenses.Evaluate(NativeDefenseProfile.Normal, parts));
        Assert.Equal(baseline - 11, NativeDefenses.Evaluate(NativeDefenseProfile.Touch, parts));
        Assert.Equal(baseline - 1, NativeDefenses.Evaluate(NativeDefenseProfile.FlatFooted, parts));
        Assert.Equal(baseline - 11, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, parts));
    }

    [Fact]
    public void BaseAcRefactorPreservesProfileArithmeticAcrossSignedContributions()
    {
        var keys = new[] { "armor", "shield", "natural-armor", "external-natural-armor",
            "dexterity", "dodge", "size", "deflection", "intrinsic-deflection" };
        var random = new Random(20261203);
        for (var trial = 0; trial < 1000; trial++)
        {
            var parts = keys.ToDictionary(k => k, _ => random.Next(-5, 11));
            var start = random.Next(5, 16);
            var full = start + parts.Values.Sum();
            var touch = full - parts["armor"] - parts["shield"]
                - parts["natural-armor"] - parts["external-natural-armor"];
            var denial = Math.Max(0, parts["dexterity"]) + parts["dodge"];
            Assert.Equal(full, NativeDefenses.Evaluate(NativeDefenseProfile.Normal, parts, start));
            Assert.Equal(touch, NativeDefenses.Evaluate(NativeDefenseProfile.Touch, parts, start));
            Assert.Equal(full - denial, NativeDefenses.Evaluate(NativeDefenseProfile.FlatFooted, parts, start));
            Assert.Equal(touch - denial, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, parts, start));
        }
    }

    [Fact]
    public void BaseAcIncludesOnlyIntrinsicPassiveContributions()
    {
        var parts = new Dictionary<string, int>
        {
            ["armor"] = 5, ["shield"] = 2, ["natural-armor"] = 1,
            ["external-natural-armor"] = 2, ["dexterity"] = 3, ["dodge"] = 1,
            ["size"] = -1, ["deflection"] = 2, ["intrinsic-deflection"] = 3
        };
        Assert.Equal(13, NativeDefenses.EvaluateBase(parts));
        Assert.Equal(28, NativeDefenses.Evaluate(NativeDefenseProfile.Normal, parts));
        Assert.Equal(18, NativeDefenses.Evaluate(NativeDefenseProfile.Touch, parts));
        Assert.Equal(24, NativeDefenses.Evaluate(NativeDefenseProfile.FlatFooted, parts));
        Assert.Equal(14, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, parts));
        parts["dexterity"] = -5;
        Assert.Equal(13, NativeDefenses.EvaluateBase(parts));
        Assert.Equal(10, NativeDefenses.EvaluateBase(new Dictionary<string, int>()));
    }

    [Fact]
    public void BaseAcProjectionIsIndependentOfDexterityAndKnownTemporaryConditions()
    {
        using var fixture = new NativeFixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var input = fixture.Input() with
        {
            DefenseContributions = new Dictionary<string, int>
            {
                ["natural-armor"] = 2, ["size"] = -1,
                ["intrinsic-deflection"] = 1, ["deflection"] = 3,
                ["armor"] = 4, ["shield"] = 2, ["dodge"] = 1
            }
        };
        var ordinary = projector.Project(input);
        Assert.Equal("resolved", ordinary.Values["ac.base"].Status);
        Assert.Equal(12, ordinary.Values["ac.base"].Value);
        Assert.Equal(25, ordinary.Values["ac.normal"].Value);
        Assert.Equal(17, ordinary.Values["ac.touch"].Value);
        var blinded = projector.Project(input with { ConditionIds = ["condition.blinded"] });
        Assert.Equal("resolved", blinded.Values["ac.base"].Status);
        Assert.Equal(12, blinded.Values["ac.base"].Value);
        var withoutDexterity = projector.Project(input with
        {
            AbilityScores = input.AbilityScores.Where(x => x.Key != "dexterity")
                .ToDictionary(x => x.Key, x => x.Value)
        });
        Assert.Equal(12, withoutDexterity.Values["ac.base"].Value);
        Assert.False(withoutDexterity.Values.ContainsKey("ac.normal"));
    }

    [Fact]
    public void BaseAcDoesNotInventMissingOrUnconvertedContributions()
    {
        using var fixture = new NativeFixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var missing = projector.Project(fixture.Input() with { DefenseContributions = null });
        Assert.Equal("unsupported", missing.Values["ac.base"].Status);
        Assert.Null(missing.Values["ac.base"].Value);
        var unknown = projector.Project(fixture.Input() with
        {
            DefenseContributions = new Dictionary<string, int> { ["unknown"] = 5 }
        });
        Assert.Equal("unsupported", unknown.Values["ac.base"].Status);
        Assert.Null(unknown.Values["ac.base"].Value);
    }

    [Fact]
    public void FourDefenseProfilesPreserveApprovedDifferences()
    {
        var parts = new Dictionary<string, int> {
            ["armor"] = 4, ["shield"] = 2, ["dexterity"] = 3 };
        Assert.Equal(19, NativeDefenses.Evaluate(NativeDefenseProfile.Normal, parts));
        Assert.Equal(13, NativeDefenses.Evaluate(NativeDefenseProfile.Touch, parts));
        Assert.Equal(16, NativeDefenses.Evaluate(NativeDefenseProfile.FlatFooted, parts));
        Assert.Equal(10, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, parts));
        parts["dexterity"] = -2;
        Assert.Equal(8, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, parts));
    }

    [Fact]
    public void RestDoesNotInventUnspecifiedRecovery()
    {
        var sorcery = new NativeResource("resource.sorcery-points", 5, 1, "long-rest");
        Assert.Equal(1, NativeResourceResolution.Recover(sorcery, 1, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(5, NativeResourceResolution.Recover(sorcery, 1, NativeRecoveryEvent.LongRest).Current);
        Assert.Equal("insufficient-resource", NativeResourceResolution.Spend(sorcery, 1, 2).Status);
        Assert.Equal("unsupported", NativeResourceResolution.Recover(
            sorcery with { Recovery = "unsupported" }, 1, NativeRecoveryEvent.LongRest).Status);
        var pact = new NativeResource("resource.pact-magic", 2, 0, "short-or-long-rest", 3);
        Assert.Equal(2, NativeResourceResolution.Recover(pact, 0,
            NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(2, NativeResourceResolution.Recover(pact, 0,
            NativeRecoveryEvent.LongRest).Current);
        Assert.Equal("invalid-input", NativeResourceResolution.Recover(pact, 0,
            (NativeRecoveryEvent)42).Status);
    }

    [Fact]
    public void CharacterIsCalculatedFromNativeProgressionAndOwnSnapshot()
    {
        using var fixture = new NativeFixture();
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(fixture.Input());
        Assert.Equal(1, projection.ContractVersion);
        Assert.Equal(3, projection.Values["ability.dexterity.modifier"].Value);
        Assert.Equal(2, projection.Values["proficiency.bonus"].Value);
        Assert.Equal(5, projection.Values["save.dexterity"].Value);
        Assert.Equal(3, projection.Values["initiative"].Value);
        Assert.Equal(10, projection.Values["ac.base"].Value);
        Assert.Equal(19, projection.Values["ac.normal"].Value);
        Assert.Equal(13, projection.Values["ac.touch"].Value);
        Assert.Equal(16, projection.Values["ac.flat-footed"].Value);
        Assert.Equal(10, projection.Values["ac.touch-flat-footed"].Value);
        Assert.Contains("class-feature.demo.known", projection.FeatureIds);
        var feature = Assert.Single(projection.GrantedFeatures!);
        Assert.Equal("class-feature.demo.known", feature.Id);
        Assert.Equal("Known", feature.Name);
        Assert.Equal("classFeature", feature.Kind);
        Assert.Equal(3, projection.Resources.Single(r => r.Id == "resource.sorcery-points").Maximum);
        Assert.Equal(2, projection.Values["skill.listen.total"].Value);
        Assert.Equal(3, projection.Values["skill.perception.total"].Value);
    }

    [Theory]
    [InlineData(0, 0, 12, 12, 10, 10)]
    [InlineData(2, 0, 14, 12, 12, 10)]
    [InlineData(2, 1, 15, 12, 13, 10)]
    public void OrdinaryDefenseContributionsDoNotRequireEquipmentCertification(
        int armor, int shield, int normal, int touch, int flat, int touchFlat)
    {
        using var fixture = new NativeFixture();
        var input = fixture.Input();
        var scores = new Dictionary<string, int>(input.AbilityScores!, StringComparer.Ordinal)
            { ["dexterity"] = 14 };
        var components = new Dictionary<string, int> { ["size"] = 0 };
        if (armor != 0) components["armor"] = armor;
        if (shield != 0) components["shield"] = shield;
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(input with
        {
            AbilityScores = scores, DefenseContributions = components
        });
        foreach (var (key, expected) in new[] { ("ac.normal", normal), ("ac.touch", touch),
                     ("ac.flat-footed", flat), ("ac.touch-flat-footed", touchFlat) })
        {
            Assert.Equal("resolved", projection.Values[key].Status);
            Assert.Equal(expected, projection.Values[key].Value);
        }
        Assert.DoesNotContain(projection.Issues, issue => issue.Code == "equipment-grants-unverified");
    }

    [Fact]
    public void ApprovedBlindedEffectsSuppressPositiveDexterityAndHalveMovement()
    {
        using var fixture = new NativeFixture();
        var request = fixture.Input() with {
            ConditionIds = ["condition.blinded"], BaseWalkSpeed = 30
        };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        Assert.Equal(14, projection.Values["ac.normal"].Value);
        Assert.Equal(8, projection.Values["ac.touch"].Value);
        Assert.Equal(15, projection.Values["movement.walk"].Value);
        // The approved Blinded condition has no initiative modifier. Its
        // sight/attack restrictions must not erase an independent number.
        Assert.Equal("resolved", projection.Values["initiative"].Status);
        Assert.Equal(3, projection.Values["initiative"].Value);
    }

    [Fact]
    public void WetRetainsIndependentCharacterNumbers()
    {
        using var fixture = new NativeFixture();
        var baseline = new NativeCharacterProjector(fixture.Catalog).Project(fixture.Input());
        var wet = new NativeCharacterProjector(fixture.Catalog).Project(
            fixture.Input() with { ConditionIds = ["condition.wet"] });
        foreach (var key in new[] { "ability.dexterity.score", "ability.dexterity.modifier",
                     "save.dexterity", "proficiency.bonus", "skill.listen.total", "initiative" })
            Assert.Equal(baseline.Values[key], wet.Values[key]);
    }

    [Fact]
    public void UnknownConditionsAreNotSilentlyIgnored()
    {
        using var fixture = new NativeFixture();
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(
            fixture.Input() with { ConditionIds = ["condition.unknown"], BaseWalkSpeed = 30 });
        Assert.Equal("unsupported", projection.Values["ac.normal"].Status);
        Assert.Equal("unsupported", projection.Values["movement.walk"].Status);
        Assert.Contains(projection.Issues, issue => issue.Code == "condition-unavailable");
        Assert.Equal("unsupported", projection.Values["ability.dexterity.modifier"].Status);
        Assert.Equal(2, projection.Values["proficiency.bonus"].Value);
    }

    [Fact]
    public void ManualUnknownConditionBaselinePreservesKnownNativeEffects()
    {
        using var fixture = new NativeFixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var input = fixture.Input() with { ConditionIds = ["condition.blinded"], BaseWalkSpeed = 30 };
        var known = projector.Project(input);
        var manual = projector.Project(input with {
            ConditionIds = ["condition.blinded", "condition.unknown"],
            IncludeManualConditionBaselines = true
        });
        Assert.Equal("partial", manual.Status);
        Assert.Equal(known.Values.Count, manual.Values.Count);
        foreach (var (key, value) in known.Values)
            Assert.Equal(value, manual.Values[key]);
        Assert.Contains(manual.Issues, issue => issue.Code == "condition-manual-adjudication" &&
            issue.Path == "condition.unknown");
        Assert.NotEqual("resolved", NativeConditionEffects.RollMode(fixture.Catalog,
            ["condition.unknown"], new("ability-check", "affected-creature", "dexterity")).Status);
    }

    [Fact]
    public void TypedNativeRollEffectsRespectAttackRolesAndCancelOpposites()
    {
        using var fixture = new NativeFixture();
        var byAffected = new NativeRollContext("attack-roll", "attacks-by-affected-creature");
        var againstAffected = new NativeRollContext("attack-roll", "attacks-against-affected-creature");
        Assert.Equal(NativeRollMode.Disadvantage, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.blinded"], byAffected).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.blinded"], againstAffected).Mode);
        Assert.Equal(NativeRollMode.Advantage, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.petrified"], againstAffected).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.poisoned", "condition.blessed"],
            new NativeRollContext("ability-check", "affected-creature")).Mode);
    }

    [Fact]
    public void MissingSaveAbilityCannotConcealDexterityDisadvantage()
    {
        using var fixture = new NativeFixture();
        var omitted = NativeConditionEffects.RollMode(fixture.Catalog, ["condition.restrained"],
            new NativeRollContext("saving-throw", "affected-creature"));
        Assert.Equal("unsupported", omitted.Status);
        Assert.Null(omitted.Mode);
        Assert.Contains(omitted.Issues, i => i.Code == "roll-ability-required");
        Assert.Equal(NativeRollMode.Disadvantage, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.restrained"],
            new NativeRollContext("saving-throw", "affected-creature", "dexterity")).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.restrained"],
            new NativeRollContext("saving-throw", "affected-creature", "wisdom")).Mode);
    }

    [Fact]
    public void ConditionalRollEffectsRemainUnresolvedWithoutEventFacts()
    {
        using var fixture = new NativeFixture();
        var evaluation = NativeConditionEffects.RollMode(fixture.Catalog,
            ["condition.frightened"], new NativeRollContext("attack-roll", "affected-creature"));
        Assert.Equal("unsupported", evaluation.Status);
        Assert.Null(evaluation.Mode);
        Assert.Contains(evaluation.Issues, issue => issue.Code == "conditional-roll-unresolved");
    }


    [Fact]
    public void FrightenedPredicateUsesKnownLineOfSightRatherThanAssumingTrue()
    {
        using var fixture = new NativeFixture();
        var roll = new NativeRollContext("attack-roll", "attacks-by-affected-creature");
        var visible = new NativeEffectContext(Flags: new Dictionary<string, bool> {
            ["fearSourceWithinLineOfSight"] = true });
        var hidden = new NativeEffectContext(Flags: new Dictionary<string, bool> {
            ["fearSourceWithinLineOfSight"] = false });
        Assert.Equal(NativeRollMode.Disadvantage, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.frightened"], roll, visible).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.frightened"], roll, hidden).Mode);
        Assert.Equal("unsupported", NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.frightened"], roll).Status);
    }

    [Fact]
    public void WetSaveMatchesDamageTypeAndSourceKindAndCancelsOpposites()
    {
        using var fixture = new NativeFixture();
        var roll = new NativeRollContext("saving-throw", "affected-creature");
        NativeEffectContext Facts(string sourceKind, params string[] damageTypes) => new(
            Qualifiers: new Dictionary<string, string> {
                ["sourceKind"] = sourceKind, ["purpose"] = "ordinary-save" },
            SourceDamageTypes: damageTypes);
        Assert.Equal(NativeRollMode.Disadvantage, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.wet"], roll, Facts("spell", "cold")).Mode);
        Assert.Equal(NativeRollMode.Advantage, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.wet"], roll, Facts("effect", "fire")).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.wet"], roll, Facts("spell", "fire", "lightning")).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.wet"], roll, Facts("weapon", "cold")).Mode);
        Assert.Equal("unsupported", NativeConditionEffects.RollMode(
            fixture.Catalog, ["condition.wet"], roll, new NativeEffectContext(
                SourceDamageTypes: ["fire"])).Status);
    }

    [Fact]
    public void ConditionalProneDefenseUsesIncomingAttackType()
    {
        using var fixture = new NativeFixture();
        var parts = new Dictionary<string, int> { ["armor"] = 4, ["dexterity"] = 3 };
        var melee = new NativeEffectContext(Qualifiers: new Dictionary<string, string> {
            ["incomingAttackType"] = "melee" });
        var ranged = new NativeEffectContext(Qualifiers: new Dictionary<string, string> {
            ["incomingAttackType"] = "ranged" });
        Assert.Equal(13, NativeConditionEffects.ArmorClass(
            fixture.Catalog, ["condition.prone"], NativeDefenseProfile.Normal,
            parts, melee).Result.Value);
        Assert.Equal(21, NativeConditionEffects.ArmorClass(
            fixture.Catalog, ["condition.prone"], NativeDefenseProfile.Normal,
            parts, ranged).Result.Value);
        Assert.Equal("unsupported", NativeConditionEffects.ArmorClass(
            fixture.Catalog, ["condition.prone"], NativeDefenseProfile.Normal,
            parts).Result.Status);
    }

    [Fact]
    public void ConditionalEntangledSpeedDistinguishesAnchoredFromUnanchored()
    {
        using var fixture = new NativeFixture();
        var tied = new NativeEffectContext(Flags: new Dictionary<string, bool> { ["anchored"] = true });
        var loose = new NativeEffectContext(Flags: new Dictionary<string, bool> { ["anchored"] = false });
        Assert.Equal(0, NativeConditionEffects.WalkSpeed(
            fixture.Catalog, ["condition.entangled"], 30, tied).Result.Value);
        Assert.Equal(15, NativeConditionEffects.WalkSpeed(
            fixture.Catalog, ["condition.entangled"], 30, loose).Result.Value);
        Assert.Equal("unsupported", NativeConditionEffects.WalkSpeed(
            fixture.Catalog, ["condition.entangled"], 30).Result.Status);
    }

    [Fact]
    public void UnknownPredicateIsUnresolvedEvenWithUnrelatedFacts()
    {
        using var fixture = new NativeFixture();
        var result = NativeConditionEffects.RollMode(fixture.Catalog, ["condition.unknown-predicate"],
            new NativeRollContext("attack-roll", "attacks-by-affected-creature"),
            new NativeEffectContext(Flags: new Dictionary<string, bool> { ["anchored"] = true }));
        Assert.Equal("unsupported", result.Status);
        Assert.Null(result.Mode);
        Assert.Contains(result.Issues, i => i.Code == "conditional-roll-unresolved");
    }

    [Fact]
    public void UnavailableAndVersionMismatchedMechanicsDoNotBecomeZero()
    {
        using var fixture = new NativeFixture();
        var wrong = fixture.Input() with { Fingerprint = "outdated" };
        var rejection = new NativeCharacterProjector(fixture.Catalog).Project(wrong);
        Assert.Equal("invalid", rejection.Status);
        Assert.Contains(rejection.Issues, issue => issue.Code == "ruleset-version-mismatch");
        var missing = fixture.Input() with {
            Advancements = [new NativeAdvancement("class.untranslated", 1, "a")],
            DefenseContributions = null,
            Skills = null
        };
        var result = new NativeCharacterProjector(fixture.Catalog).Project(missing);
        Assert.Equal("partial", result.Status);
        Assert.Contains(result.Issues, issue => issue.Code == "unsupported-advancement");
        Assert.Equal("unsupported", result.Values["advancement.total-level"].Status);
        Assert.False(result.Values.ContainsKey("ac.normal"));
    }

    [Fact]
    public void UntrustedOversizedNumericInputsFailWithoutOverflowing()
    {
        using var fixture = new NativeFixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var defenseOverflow = projector.Project(fixture.Input() with {
            DefenseContributions = new Dictionary<string, int> { ["armor"] = int.MaxValue }
        });
        Assert.Equal("invalid", defenseOverflow.Status);
        Assert.Contains(defenseOverflow.Issues, i => i.Code == "invalid-input-limits");
        var hitPointOverflow = projector.Project(fixture.Input() with {
            HitPointGains = new Dictionary<string, int> {
                ["first"] = int.MaxValue, ["second"] = int.MaxValue,
                ["third"] = int.MaxValue }
        });
        Assert.Equal("invalid", hitPointOverflow.Status);
        Assert.Contains(hitPointOverflow.Issues, i => i.Code == "invalid-input-limits");
    }

    [Fact]
    public void RejectedDuplicateAdvancementWithholdsAllClassDerivedBenefits()
    {
        using var fixture = new NativeFixture();
        var request = fixture.Input() with
        {
            Advancements = [
                new NativeAdvancement("class.demo", 3, "same-occurrence"),
                new NativeAdvancement("class.demo", 3, "same-occurrence")]
        };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        Assert.Equal("partial", projection.Status);
        Assert.Equal("unsupported", projection.Values["advancement.total-level"].Status);
        Assert.Equal("unsupported", projection.Values["proficiency.bonus"].Status);
        Assert.Equal("unsupported", projection.Values["save.dexterity"].Status);
        Assert.Equal("unsupported", projection.Values["skill.listen.total"].Status);
        Assert.Equal(3, projection.Values["ability.dexterity.modifier"].Value);
        Assert.Empty(projection.FeatureIds);
        Assert.Empty(projection.Resources);
        Assert.Empty(projection.RequiredChoices);
        Assert.Contains(projection.Issues, i => i.Code == "duplicate-advancement-occurrence");
    }

    [Fact]
    public void MissingAdvancementIdentityDoesNotCauseAnUnhandledLookupFailure()
    {
        using var fixture = new NativeFixture();
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(
            fixture.Input() with
            {
                Advancements = [new NativeAdvancement(null!, 3, "class-a")],
                SelectedOptions = [null!]
            });
        Assert.Equal("partial", projection.Status);
        Assert.Empty(projection.FeatureIds);
        Assert.Empty(projection.Resources);
        Assert.Contains(projection.Issues, issue => issue.Code == "unsupported-advancement");
    }

    [Fact]
    public void NativeProgressionGapIsRejectedBeforeBenefitsAreGranted()
    {
        using var fixture = new NativeFixture(progressions: "gap");
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(fixture.Input());
        Assert.Equal("unsupported", projection.Values["advancement.total-level"].Status);
        Assert.Empty(projection.FeatureIds);
        Assert.Empty(projection.Resources);
        Assert.Contains(projection.Issues, i => i.Code == "progression-gap");
    }

    [Fact]
    public void DuplicateNativeProgressionRowsYieldAnIssueInsteadOfThrowing()
    {
        using var fixture = new NativeFixture(progressions: "duplicate");
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(fixture.Input());
        Assert.Equal("partial", projection.Status);
        Assert.Equal("unsupported", projection.Values["advancement.total-level"].Status);
        Assert.Contains(projection.Issues, i => i.Code == "progression-invalid");
    }

    [Fact]
    public void MultipleClassesResolveTotalLevelAndStartingClassSaves()
    {
        using var fixture = new NativeFixture(secondClass: true);
        var request = fixture.Input() with
        {
            Advancements = [
                new NativeAdvancement("class.demo", 3, "class-a"),
                new NativeAdvancement("class.secondary", 1, "class-b")]
        };
        var projection = new NativeCharacterProjector(fixture.Catalog).Project(request);
        Assert.Equal(4, projection.Values["advancement.total-level"].Value);
        Assert.Equal(2, projection.Values["proficiency.bonus"].Value);
        Assert.Equal(5, projection.Values["save.dexterity"].Value);
        Assert.Equal(2, projection.Values["save.wisdom"].Value);
        var reversed = new NativeCharacterProjector(fixture.Catalog).Project(request with
        {
            Advancements = request.Advancements.Reverse().ToArray()
        });
        Assert.Equal(3, reversed.Values["save.dexterity"].Value);
        Assert.Equal(4, reversed.Values["save.wisdom"].Value);
    }

    [Fact]
    public async Task ParallelProjectionsAreIdentical()
    {
        using var fixture = new NativeFixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var tasks = Enumerable.Range(0, 32).Select(_ => Task.Run(() => projector.Project(fixture.Input())));
        var results = await Task.WhenAll(tasks);
        Assert.All(results, item => Assert.Equal(results[0].Status, item.Status));
        Assert.All(results, item => Assert.Equal(results[0].Fingerprint, item.Fingerprint));
        Assert.All(results, item => Assert.Equal(results[0].Issues.Select(i => i.Code),
            item.Issues.Select(i => i.Code)));
        Assert.All(results, item => Assert.Equal(results[0].Values["ac.normal"], item.Values["ac.normal"]));
    }

    [Fact]
    public void ExtendedSavesRetainIndependentGoverningAbilitiesWithoutClassContributions()
    {
        using var fixture = new NativeFixture(secondClass: true);
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var input = fixture.Input();
        foreach (var advancements in new IReadOnlyList<NativeAdvancement>[] {
            [], input.Advancements, [.. input.Advancements, new("class.secondary", 1, "class-b")] })
        {
            var result = projector.Project(input with { Advancements = advancements });
            Assert.Equal(1, result.Values["save.fortitude"].Value);
            Assert.Equal(3, result.Values["save.reflex"].Value);
            Assert.Equal(2, result.Values["save.will"].Value);
        }
        var partial = projector.Project(input with {
            AbilityScores = new Dictionary<string, int> { ["constitution"] = 8, ["wisdom"] = 10 } });
        Assert.Equal(-1, partial.Values["save.fortitude"].Value);
        Assert.Equal(0, partial.Values["save.will"].Value);
        Assert.False(partial.Values.ContainsKey("save.reflex"));
    }

    [Theory]
    [InlineData("{\"fortitude\":2,\"reflex\":0}", 3, 3, 2)]
    [InlineData("{\"fortitude\":-2,\"will\":3}", -1, 3, 5)]
    [InlineData("{\"fortitude\":\"invalid\",\"reflex\":1}", null, 4, 2)]
    [InlineData("{\"fortitude\":2147483647}", null, 3, 2)]
    [InlineData("null", null, null, null)]
    public void ExtendedSavesApplyOnlyExplicitValidContributions(string authored, int? fortitude, int? reflex, int? will)
    {
        using var fixture = new NativeFixture(baseSaves: authored);
        var result = new NativeCharacterProjector(fixture.Catalog).Project(fixture.Input());
        Assert.Equal(fortitude, result.Values["save.fortitude"].Value);
        Assert.Equal(reflex, result.Values["save.reflex"].Value);
        Assert.Equal(will, result.Values["save.will"].Value);
        Assert.Equal(5, result.Values["save.dexterity"].Value);
    }

    [Fact]
    public void DuplicateExtendedSavePropertiesAreRejectedAtCatalogLoad()
    {
        Assert.Throws<NativeCatalogLoadException>(() =>
        {
            using var fixture = new NativeFixture(baseSaves: "{\"fortitude\":2,\"fortitude\":3}");
        });
    }

    [Fact]
    public void MultipleNonzeroTracksSumBaseSavesBeforeOneAbilityModifier()
    {
        using var fixture = new NativeFixture(secondClass: true,
            baseSaves: "{\"fortitude\":2,\"reflex\":1}",
            secondaryBaseSaves: "{\"fortitude\":1,\"will\":2}");
        var input = fixture.Input();
        var result = new NativeCharacterProjector(fixture.Catalog).Project(input with {
            Advancements = [.. input.Advancements, new("class.secondary", 1, "class-b")] });
        Assert.Equal(4, result.Values["save.fortitude"].Value);
        Assert.Equal(4, result.Values["save.reflex"].Value);
        Assert.Equal(4, result.Values["save.will"].Value);
    }

    private sealed class NativeFixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "rc-mechanics-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public NativeFixture(string progressions = "valid", bool secondClass = false,
            bool legacyCompetencyFacet = false, string? baseSaves = null, string? secondaryBaseSaves = null, bool futureFeatures = false)
        {
            var root = Path.Combine(_root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(root, "native"));
            File.WriteAllText(Path.Combine(root, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(root, "native", "class.json"), """
                {"id":"class.demo","name":"Demo","kind":"class","definition":{
                  "skillChoices":{"count":1,"from":["listen","spot","perform-act"]},
                  "savingThrowProficiencies":["dexterity"],
                  "progression":[
                    {"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.demo.known"]},
                    {"level":2,"proficiencyBonus":2,"featureGrants":[]},
                    {"level":3,"proficiencyBonus":2,"featureGrants":[],"sorceryPointMaximum":3}
                  ]}}
                """);
            if (progressions is "gap" or "duplicate")
            {
                var file = Path.Combine(root, "native", "class.json");
                var original = File.ReadAllText(file);
                var replacement = progressions == "gap"
                    ? original.Replace("{\"level\":2,", "{\"level\":4,", StringComparison.Ordinal)
                    : original.Replace("{\"level\":2,", "{\"level\":1,", StringComparison.Ordinal);
                File.WriteAllText(file, replacement);
            }
            if (secondClass)
                File.WriteAllText(Path.Combine(root, "native", "secondary.json"), """
                    {"id":"class.secondary","name":"Secondary","kind":"class","definition":{
                    "savingThrowProficiencies":["wisdom"],
                    "multiclassSkillChoices":{"count":1,"from":["spot","perform-act"]},
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[]}]}}
                    """);
            if (baseSaves is not null)
            {
                var file = Path.Combine(root, "native", "class.json");
                File.WriteAllText(file, File.ReadAllText(file).Replace(
                    "{\"level\":3,", "{\"level\":3,\"baseSaves\":" + baseSaves + ",", StringComparison.Ordinal));
            }
            if (secondClass && secondaryBaseSaves is not null)
            {
                var file = Path.Combine(root, "native", "secondary.json");
                File.WriteAllText(file, File.ReadAllText(file).Replace(
                    "{\"level\":1,", "{\"level\":1,\"baseSaves\":" + secondaryBaseSaves + ",", StringComparison.Ordinal));
            }
            File.WriteAllText(Path.Combine(root, "native", "skills.json"), """
                {"skills":[
                  {"id":"skill.perform","name":"Perform","kind":"skill-family","defaultAbility":"charisma"},
                  {"id":"skill.perform-act","name":"Perform (Act)","kind":"skill","family":"skill.perform","defaultAbility":"charisma"},
                  {"id":"skill.listen","name":"Listen","kind":"skill","defaultAbility":"wisdom"},
                  {"id":"skill.spot","name":"Spot","kind":"skill","defaultAbility":"wisdom"},
                  {"id":"skill.perception","name":"Perception","kind":"skill","defaultAbility":"wisdom",
                   "childSkills":["skill.listen","skill.spot"],
                   "composition":{"operation":"arithmetic-mean","rounding":"truncate-toward-zero"}}
                ]}
                """);
            File.WriteAllText(Path.Combine(root, "native", "competencies.json"), """
                {"competencies":[
                  {"id":"competency.smithing","name":"Smithing","kind":"competency",
                   "profile":{"proficiency":"binary","level":"progressive","abilityResolution":"per-activity"}},
                  {"id":"competency.cooking","name":"Cooking","kind":"competency",
                   "profile":{"proficiency":"binary","level":"progressive","abilityResolution":"per-activity"}},
                  {"id":"competency.alchemy","name":"Alchemy","kind":"competency",
                   "profile":{"proficiency":"binary","level":"progressive","abilityResolution":"per-activity"}},
                  {"id":"competency.navigation","name":"Navigation","kind":"competency",
                   "profile":{"proficiency":"binary","level":"progressive","abilityResolution":"per-activity"}}
                ]}
                """);
            if (legacyCompetencyFacet)
            {
                // Simulate an obsolete facet that must not supply a task's Ability.
                var competencyFile = Path.Combine(root, "native", "competencies.json");
                var original = File.ReadAllText(competencyFile);
                const string marker = "\"id\":\"competency.smithing\",\"name\":\"Smithing\",\"kind\":\"competency\",";
                var replaced = original.Replace(marker,
                    marker + "\"facets\":[{\"governingAbility\":\"intelligence\"}],",
                    StringComparison.Ordinal);
                if (replaced == original)
                    throw new InvalidOperationException("Competency fixture marker not found.");
                File.WriteAllText(competencyFile, replaced);
            }
            File.WriteAllText(Path.Combine(root, "native", "conditions.json"), """
                {"conditions":[
                  {"id":"condition.blinded","name":"Blinded","kind":"condition", "effects":[
                    {"type":"roll-mode","appliesTo":"attack-roll","mode":"disadvantage"},
                    {"type":"speed","operation":"multiply","factor":0.5},
                    {"type":"defense-adjustment","operation":"suppress-contributions",
                     "contributions":["positive-dexterity","dodge"]},
                    {"type":"defense-adjustment","operation":"add-modifier",
                     "defense":"armor-class","value":-2}
                  ]},
                  {"id":"condition.poisoned","name":"Poisoned","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"ability-check","mode":"disadvantage"}]},
                  {"id":"condition.restrained","name":"Restrained","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"saving-throw","ability":"dexterity",
                     "mode":"disadvantage"}]},
                  {"id":"condition.blessed","name":"Blessed","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"ability-check","mode":"advantage"}]},
                  {"id":"condition.petrified","name":"Petrified","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"attack-roll","mode":"advantage",
                     "subject":"attacks-against-affected-creature"}]},
                  {"id":"condition.frightened","name":"Frightened","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"attack-roll","mode":"disadvantage",
                     "when":{"fearSourceWithinLineOfSight":true}}]},
                  {"id":"condition.prone","name":"Prone","kind":"condition","effects":[
                    {"type":"defense-adjustment","operation":"add-modifier","defense":"armor-class",
                     "value":-4,"when":{"incomingAttackType":"melee"},
                     "nonStackingGroup":"prone-or-helpless-melee-exposure"},
                    {"type":"defense-adjustment","operation":"add-modifier","defense":"armor-class",
                     "value":4,"when":{"incomingAttackType":"ranged"}}]},
                  {"id":"condition.entangled","name":"Entangled","kind":"condition","effects":[
                    {"type":"speed","operation":"multiply","factor":0.5,"when":{"anchored":false}},
                    {"type":"speed","operation":"set","value":0,"when":{"anchored":true}}]},
                  {"id":"condition.wet","name":"Wet","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"saving-throw","mode":"disadvantage",
                     "when":{"sourceKind":["spell","effect"],"sourceDealsAnyDamageType":["cold","lightning"]}},
                    {"type":"roll-mode","appliesTo":"saving-throw","mode":"disadvantage",
                     "when":{"purpose":"resist-extreme-cold"}},
                    {"type":"roll-mode","appliesTo":"saving-throw","mode":"advantage",
                     "when":{"sourceKind":["spell","effect"],"sourceDealsDamageType":"fire"}}]},
                  {"id":"condition.unknown-predicate","name":"Unknown Predicate","kind":"condition","effects":[
                    {"type":"roll-mode","appliesTo":"attack-roll","mode":"advantage",
                     "when":{"unsupportedFuturePredicate":true}}]}
                ]}
                """);
            File.WriteAllText(Path.Combine(root, "native", "feature.json"),
                """{"id":"class-feature.demo.known","name":"Known","kind":"classFeature"}""");
            if (futureFeatures)
            {
                var file = Path.Combine(root, "native", "class.json");
                File.WriteAllText(file, File.ReadAllText(file)
                    .Replace("\"class-feature.demo.known\"", "\"class-feature.demo.known\",\"feature.future.parent\"")
                    .Replace("{\"level\":3,\"proficiencyBonus\":2,\"featureGrants\":[]",
                        "{\"level\":3,\"proficiencyBonus\":2,\"featureGrants\":[\"feature.future.improvement\",\"feature.future.orphan\"]"));
                File.WriteAllText(Path.Combine(root, "native", "future.json"), """
                    [
                      {"id":"feature.future.parent","name":"Parent","kind":"future-choice","parentClass":"class.demo","classLevel":1},
                      {"id":"feature.future.improvement","name":"Improvement","kind":"future-improvement","parentClass":"class.demo","classLevel":3,"parentFeatureId":"feature.future.parent",
                       "definition":{"equipmentTrainingGrants":{"fixed":[{"id":"weapon","targetId":"equipment.weapon.future-sword"}]},
                         "mechanics":{"spellAcquisition":{"target":"selected-class-repertoire","targetClassId":"class.demo","acquisitionClassLevel":3,"grantOccurrenceKey":"future-bonus","opportunities":{"acquireSpells":1}}},
                         "actionPresentation":{"kind":"activity","limitedUse":false,"unresolvedReason":"Manual"}}},
                      {"id":"feature.future.orphan","name":"Orphan","kind":"future-improvement","parentClass":"class.demo","classLevel":3,"parentFeatureId":"feature.future.missing"},
                      {"id":"equipment.weapon.future-sword","name":"Sword","kind":"equipment-type","equipmentCategory":"weapon","groupIds":[]},
                      {"id":"item.future-sword","name":"Sword","kind":"item","equipmentTypeId":"equipment.weapon.future-sword","inventoryCategory":"weapon","weight":3,"weightUnit":"lb","requiresAttunement":false}
                    ]
                    """);
            }
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_root, "first-party-001"));
        }

        public NativeCharacterRequest Input() => new(
            "first-party-001", Catalog.Fingerprint,
            new Dictionary<string, int> {
                ["strength"] = 10, ["dexterity"] = 16, ["constitution"] = 12,
                ["intelligence"] = 8, ["wisdom"] = 14, ["charisma"] = 12 },
            [new NativeAdvancement("class.demo", 3, "class-a")],
            Skills: new Dictionary<string, NativeSkillTraining> {
                ["skill.listen"] = new(9), ["skill.spot"] = new(0),
                ["skill.perception"] = new(MiscModifier: 1) },
            DefenseContributions: new Dictionary<string, int> { ["armor"] = 4, ["shield"] = 2 });

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
