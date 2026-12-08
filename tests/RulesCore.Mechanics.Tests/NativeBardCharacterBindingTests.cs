using System.Text.Json.Nodes;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardCharacterBindingTests
{
    private const string Cooking = "artistic-expression.bard.cooking";
    private const string Singing = "artistic-expression.bard.singing";
    private const string Fusion = "artistic-technique.bard.fusion-cuisine";
    private const string Suggestion = "artistic-technique.bard.suggestion";
    private const string Choice = "advancement.class.bard.artistic-expression";

    private sealed class Authority(bool allowed) : INativeBardCharacterAuthority
    {
        public bool Authorizes(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic) => allowed && characterId == "character";
        public bool AuthorizesExpertise(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic,
            IReadOnlyDictionary<string, string> selections) => allowed && characterId == "character";
    }

    private static string NativeRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native");
            if (File.Exists(Path.Combine(path, "classes", "base", "bard", "bard.json"))) return path;
        }
        throw new InvalidOperationException("Bard profile unavailable.");
    }

    private static void WithCatalog(bool enabled, Action<NativeCatalogSnapshot> test, Action<JsonArray>? customize = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "bard-binding-" + Guid.NewGuid().ToString("N"));
        try
        {
            var native = Path.Combine(root, "first-party-001", "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(root, "first-party-001", "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            var source = NativeRoot();
            var profile = JsonNode.Parse(File.ReadAllText(Path.Combine(source,
                "classes", "base", "bard", "bard.json")))!.AsObject();
            profile["selectable"] = enabled;
            File.WriteAllText(Path.Combine(native, "bard.json"), profile.ToJsonString());
            foreach (var path in new[] { "features/classes/bard/features.json",
                "rules/bard-artistic-expressions.json", "competencies.json", "skills.json",
                "equipment-qualifications.json", "equipment-traits.json", "rules/ordinary-armor.json" })
                File.Copy(Path.Combine(source, path), Path.Combine(native, Path.GetFileName(path)));
            if (customize is not null)
            {
                var path = Path.Combine(native, "bard-artistic-expressions.json");
                var rows = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
                customize(rows);
                File.WriteAllText(path, rows.ToJsonString());
            }
            test(NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void WithPublishedCatalog(Action<NativeCatalogSnapshot> test) =>
        test(NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Directory.GetParent(Directory.GetParent(NativeRoot())!.FullName)!.FullName, "first-party-001")));

    private static NativeCharacterRequest Request(NativeCatalogSnapshot catalog, int level) => new(
        catalog.RulesetId, catalog.Fingerprint,
        new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12,
            ["constitution"] = 14, ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 },
        [new("class.bard", level, "bard")],
        Skills: new Dictionary<string, NativeSkillTraining>(),
        Competencies: new Dictionary<string, NativeSkillTraining>());

    private static NativeBardArtisticAdvancementState History(NativeCatalogSnapshot catalog, bool singing)
    {
        var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", singing ? Singing : Cooking)!;
        for (var level = 1; level <= 3; level++)
        {
            var next = NativeBardArtisticAdvancement.Advance(catalog, state, state.Revision, level,
                singing ? null : 1, singing ? level > 1 : null,
                null, level == 3 ? singing ? NativeBardSingingSpecializations.ChantingId : NativeBardCookingSpecializations.SlowCookingId : null);
            Assert.Equal("resolved", next.Status);
            state = Assert.IsType<NativeBardArtisticAdvancementState>(next.State);
        }
        return state;
    }

    private sealed class AcquisitionAuthority(bool allowed = true) : INativeBardAcquisitionAuthority
    {
        public bool Authorizes(NativeBardAcquisitionContext context, NativeBardAcquisitionSelection selection) => allowed;
    }

    [Theory]
    [InlineData(Cooking, Fusion, "artistic-technique.bard.chef-de-cuisine")]
    [InlineData("artistic-expression.bard.painting", "artistic-technique.bard.alla-prima", "artistic-technique.bard.muralism")]
    [InlineData(Singing, Suggestion, "artistic-technique.bard.song-of-freedom")]
    public void AllExpressionsPlanAndRestoreTwentyActualAcquisitions(string expression, string first, string second) =>
        WithPublishedCatalog(catalog =>
        {
            var occurrence = Guid.NewGuid();
            var character = Guid.NewGuid();
            var id = occurrence.ToString("D");
            var receipts = new List<NativeBardAcquisitionOutcome>();
            var json = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            var expectedTechniques = new List<string>();
            for (var level = 1; level <= 20; level++)
            {
                var primary = Request(catalog, level) with
                {
                    Advancements = [new("class.bard", level, id)],
                    Skills = new Dictionary<string, NativeSkillTraining>
                    {
                        ["skill.arcana"] = new(Proficient: true),
                        ["skill.appraise"] = new(Proficient: true),
                        ["skill.history"] = new(Proficient: true),
                        ["skill.listen"] = new(Proficient: true)
                    }
                };
                var context = new NativeBardAcquisitionContext(character, level, 1, level == 1 ? null : occurrence, id, level,
                    primary, receipts.ToArray());
                var expertise = level == 2 ? new Dictionary<string, string>
                {
                    [id + ":expertise:2:1"] = "skill.arcana",
                    [id + ":expertise:2:2"] = "skill.appraise"
                } : level == 9 ? new Dictionary<string, string>
                {
                    [id + ":expertise:9:1"] = "skill.history",
                    [id + ":expertise:9:2"] = "skill.listen"
                } : null;
                string? technique = level == 10 ? first : level == 14 ? second : null;
                if (level == 18)
                {
                    var preview = NativeBardAcquisition.Plan(catalog, context, new(), new AcquisitionAuthority());
                    if (preview.Status == "choice-required")
                        technique = preview.TechniqueOptions!.First(x => x.Status == "eligible").Id;
                    else Assert.Equal("resolved", preview.Status);
                }
                if (technique is not null) expectedTechniques.Add(technique);
                var selection = new NativeBardAcquisitionSelection(level == 1 ? expression : null,
                    technique, expertise, level == 3 && expression == "artistic-expression.bard.painting"
                        ? NativeBardPaintingTechniques.QuadraturaId : level == 3 ? expression == Singing ? NativeBardSingingSpecializations.ChantingId : NativeBardCookingSpecializations.SlowCookingId : null);
                if (level == 1)
                {
                    var preview = NativeBardAcquisition.Plan(catalog, context, new(), new AcquisitionAuthority());
                    Assert.Equal("choice-required", preview.Status);
                    Assert.Equal(3, preview.ExpressionOptions!.Count);
                }
                if (level == 2)
                    Assert.Equal("choice-required", NativeBardAcquisition.Plan(catalog, context, new(),
                        new AcquisitionAuthority()).Status);
                if (level == 3)
                    Assert.Equal("choice-required", NativeBardAcquisition.Plan(catalog, context, new(),
                        new AcquisitionAuthority()).Status);
                var result = NativeBardAcquisition.Plan(catalog, context, selection, new AcquisitionAuthority());
                Assert.True(result.Status == "resolved", $"Bard {expression}, level {level}: {result.Status}; Expertise: {string.Join(", ", (result.ExpertiseOptions ?? []).Select(x => x.Key + ":" + x.Status))}");
                Assert.Equal(level, result.Plan!.TargetLevel);
                Assert.Equal((long)level, result.Plan.ExpectedCharacterRevision);
                Assert.Equal(occurrence, result.Plan.ProposedOccurrenceId);
                Assert.Equal(level == 1 ? (Guid?)null : occurrence, result.Plan.AdvancementOccurrenceId);
                Assert.Equal(level == 1 ? 2 : 1, result.Plan.Decisions.Count);
                var decision = Assert.Single(result.Plan.Decisions.Where(d => d.DecisionId == NativeBardAcquisition.DecisionId));
                if (level == 1)
                {
                    var method = Assert.Single(result.Plan.Decisions.Where(d =>
                        d.DecisionId == NativeCastingMethodGrantOccurrence.DecisionId));
                    Assert.Equal(result.Binding!.MethodGrant,
                        System.Text.Json.JsonSerializer.Deserialize<NativeCastingMethodGrantOccurrence>(
                            method.Outcome.GetRawText(), json));
                }
                receipts.Add(System.Text.Json.JsonSerializer.Deserialize<NativeBardAcquisitionOutcome>(
                    decision.Outcome.GetRawText(), json)!);
                Assert.Equal(expression, result.Binding!.ExpressionId);
                Assert.Equal(expectedTechniques.ToArray(), result.Binding.TechniqueIds.ToArray());
                Assert.Equal(expression, result.Binding.MethodGrant!.SourceId);
                Assert.Equal(id, result.Binding.MethodGrant.TargetOccurrenceId);
                Assert.Equal(1, result.Binding.MethodGrant.GrantedAtClassLevel);
                Assert.Equal((level + 1) / 2, NativeCharacterOrdinaryCasting.Project(catalog, primary,
                    NativeOrdinaryCastingProfile.SpellPoints).EffectiveLevel);
                Assert.Equal("unauthorized", NativeBardAcquisition.Plan(catalog, context, selection,
                    new AcquisitionAuthority(false)).Status);
            }
            var restored = NativeBardAcquisition.Restore(catalog, id, receipts);
            Assert.Equal("resolved", restored.Status);
            Assert.Equal(20L, restored.Artistic!.Revision);
            Assert.Equal(4, restored.ExpertiseSelections!.Count);
            Assert.Equal(expression is Cooking or Singing ? 3 : 2, expectedTechniques.Count);
            if (expression == "artistic-expression.bard.painting")
                Assert.Equal(NativeBardPaintingTechniques.QuadraturaId, restored.Artistic.Levels[2].SpecializationId);
            Assert.Equal(expectedTechniques.ToArray(), restored.Artistic.Levels.Where(x => x.TechniqueId is not null)
                .Select(x => x.TechniqueId!).ToArray());
            Assert.Equal("history-invalid", NativeBardAcquisition.Restore(catalog, id,
                receipts.Where(x => x.Artistic.BardLevel != 3).ToArray()).Status);
            var tampered = receipts.ToArray();
            tampered[0] = tampered[0] with { Artistic = tampered[0].Artistic with { CompetencyIncrement = 6 } };
            Assert.Equal("history-invalid", NativeBardAcquisition.Restore(catalog, id, tampered).Status);
        });

    [Fact]
    public void VerifiedTrainingComposerCombinesBardWithExistingSourcesWithoutReprojectableFalseBaseline() =>
        WithCatalog(true, catalog =>
        {
            var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Cooking)!;
            state = NativeBardArtisticAdvancement.Advance(catalog, state, 0, 1, 0, null).State!;
            var request = Request(catalog, 1);
            // Equipment is not used by the training reducer.
            var life = new NativeLifeExperienceEarnedProjection([], [], null!, [], [], []);
            var verified = new NativeVerifiedBardTraining("character", state, new Authority(true));
            var result = NativeCharacterTrainingComposer.Compose(catalog, request, life,
                [new("fixture.background", "background:skill", "skill.arcana")], [],
                new Dictionary<string, string>(), new Dictionary<string, string>(),
                NativeCompetencyDuplicateProficiencyPolicy.AddRank, bard: verified);
            Assert.Equal("resolved", result.Status);
            Assert.Equal(Cooking, result.Bard!.ExpressionId);
            Assert.Equal(1, result.Projection!.Values["competency.cooking.level"].Value);
            Assert.Equal(1, result.Projection.Values["skill.arcana.proficient"].Value);
            Assert.DoesNotContain(Choice, result.Projection.RequiredChoices);
            Assert.Null(result.ComposedPrimary);
            var rejected = NativeCharacterTrainingComposer.Compose(catalog, request, life,
                [], [new(Cooking, "fake", "competency.cooking", Ranks: 1)],
                new Dictionary<string, string>(), new Dictionary<string, string>(),
                NativeCompetencyDuplicateProficiencyPolicy.AddRank, bard: verified);
            Assert.Equal("invalid", rejected.Status);
        });

    [Fact]
    public void AlreadyProficientSingingAcquisitionDoesNotCreateADuplicateGrant() =>
        WithCatalog(true, catalog =>
        {
            var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", Singing)!;
            state = NativeBardArtisticAdvancement.Advance(catalog, state, 0, 1, null, true).State!;
            var training = NativeBardArtisticAdvancement.ProjectTraining(catalog, state);
            Assert.Equal("resolved", training.Status);
            Assert.Empty(training.SkillGrants);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundHistoryUsesOrdinaryTrainingAndResolvesOnlyExpressionChoice(bool singing) =>
        WithCatalog(true, catalog =>
        {
            var history = History(catalog, singing);
            var request = Request(catalog, 3) with
            {
                Competencies = new Dictionary<string, NativeSkillTraining>
                    { ["competency.cooking"] = new(Ranks: 1) }
            };
            var unbound = new NativeCharacterProjector(catalog).Project(request);
            Assert.Contains(Choice, unbound.RequiredChoices);
            var decisionTrack = Assert.Single(unbound.ClassDecisionTracks!);
            Assert.Equal("class.bard", decisionTrack.ClassId);
            Assert.Equal("bard", decisionTrack.OccurrenceId);
            Assert.Equal(3, decisionTrack.ClassLevel);
            Assert.Equal(new[] { Choice, "bard:expertise:2:1", "bard:expertise:2:2" },
                decisionTrack.RequiredChoiceKeys);
            var result = NativeBardCharacterBinding.Project(catalog, "character", request, history, new Authority(true));
            Assert.Equal("resolved", result.Status);
            Assert.Equal(singing ? Singing : Cooking, result.ExpressionId);
            Assert.Empty(result.TechniqueIds);
            var character = Assert.IsType<NativeCharacterProjection>(result.Character);
            Assert.DoesNotContain(Choice, character.RequiredChoices);
            Assert.Contains(result.ExpressionId!, character.FeatureIds);
            Assert.Contains(character.ActionProjection!.Actions, a => a.SourceConceptKey == result.ExpressionId);
            Assert.DoesNotContain(character.ActionProjection.Actions, a =>
                a.SourceConceptKey == (singing ? Cooking : Singing));
            Assert.All(character.ActionProjection.Actions, a => Assert.Equal("partial", a.State));
            // Cooking already met the cap at acquisition; the skipped grant stays skipped.
            Assert.Equal(1, character.Values["competency.cooking.level"].Value);
            if (singing)
            {
                Assert.Equal(1, character.Values["skill.perform-sing.proficient"].Value);
                var pool = Assert.Single(character.Resources.Where(r => r.Id == NativeBardSinging.ResourceId));
                Assert.Equal(3, pool.Maximum);
                Assert.Equal("long-rest", pool.Recovery);
                Assert.Null(pool.Current);
            }
            else
            {
                Assert.DoesNotContain(character.Resources, r => r.Id == NativeBardSinging.ResourceId);
                Assert.Contains(character.EarnedClassEquipment!.Qualifications, q => q.QualificationId == "equipment.group.armor.heavy");
            }
        });

    [Fact]
    public void RestoredSlowCookingGrantRefreshesWornHeavyArmorWithoutInventingZero() =>
        WithPublishedCatalog(catalog =>
        {
            var history = History(catalog, false);
            var request = Request(catalog, 3) with
            {
                Competencies = new Dictionary<string, NativeSkillTraining>
                    { ["competency.cooking"] = new(Ranks: 1) },
                InventoryOccurrences = [new("plate", "baseitem.plate-armor", 1, true, true, false, null, 0)],
                ArmorPreview = new("plate", 0, 0, true, true),
                DefenseContributions = new Dictionary<string, int> { ["size"] = 0 },
                BaseWalkSpeed = 30
            };
            var unbound = new NativeCharacterProjector(catalog).Project(request);
            Assert.Equal("training-unresolved", unbound.ArmorPreview?.Status);
            var bound = NativeBardCharacterBinding.Project(catalog, "character", request, history, new Authority(true));
            Assert.Equal("resolved", bound.Status);
            var armor = Assert.IsType<NativeArmorPreviewResult>(bound.Character!.ArmorPreview);
            Assert.Equal("resolved", armor.Status);
            Assert.True(armor.Proficient);
            Assert.Equal(0, armor.AttackRollAdjustment);
            Assert.False(armor.AffectedSkillDisadvantage);
            Assert.DoesNotContain(bound.Character.Issues, issue => issue.Code == "armor-training-unresolved");
            // Bard already grants Medium Armor, so compare the same Heavy
            // Armor on a different verified Expression without Slow Cooking.
            var untrained = NativeBardCharacterBinding.Project(catalog, "character", request,
                History(catalog, true), new Authority(true));
            Assert.Equal("training-unresolved", untrained.Character!.ArmorPreview?.Status);
        });

    [Theory]
    [InlineData(1, false, false, true, 0)]
    [InlineData(3, false, false, true, 1)]
    [InlineData(3, true, false, true, 3)]
    [InlineData(3, true, true, true, 6)]
    [InlineData(3, false, false, false, 0)]
    public void ProficiencyContributionIsExclusive(int bonus, bool proficient, bool expertise,
        bool half, int expected) =>
        Assert.Equal(expected, NativeSkillProficiencyContribution.Evaluate(bonus, proficient, expertise, half));

    [Fact]
    public void ExpertiseAndJackOfAllTradesUseOneProficiencyContribution() =>
        WithCatalog(true, catalog =>
        {
            var history = History(catalog, false);
            var request = Request(catalog, 3) with
            {
                Skills = new Dictionary<string, NativeSkillTraining>
                {
                    ["skill.arcana"] = new(Proficient: true),
                    ["skill.appraise"] = new(Proficient: true),
                    ["skill.animal-handling"] = new(),
                    ["skill.balance"] = new(),
                    ["skill.tumble"] = new(),
                    ["skill.acrobatics"] = new()
                },
                Competencies = new Dictionary<string, NativeSkillTraining>
                {
                    ["competency.cooking"] = new(Ranks: 1, Ability: "wisdom")
                }
            };
            var selections = new Dictionary<string, string>
            {
                ["bard:expertise:2:1"] = "skill.arcana",
                ["bard:expertise:2:2"] = "skill.appraise"
            };
            var ordinary = new NativeCharacterProjector(catalog).Project(request);
            Assert.Equal(2, ordinary.ExpertiseChoices!.Count);
            Assert.All(ordinary.ExpertiseChoices, c => Assert.Equal("incomplete", c.Status));
            Assert.Equal(2, ordinary.Values["skill.arcana.total"].Value);
            var result = NativeBardCharacterBinding.Project(catalog, "character", request, history,
                new Authority(true), expertiseSelections: selections);
            var character = Assert.IsType<NativeCharacterProjection>(result.Character);
            Assert.All(character.ExpertiseChoices!, c => Assert.Equal("resolved", c.Status));
            Assert.All(Assert.Single(ordinary.ClassDecisionTracks!).RequiredChoiceKeys, key =>
                Assert.Contains(key, ordinary.RequiredChoices));
            Assert.All(Assert.Single(character.ClassDecisionTracks!).RequiredChoiceKeys, key =>
                Assert.DoesNotContain(key, character.RequiredChoices));
            Assert.Equal(4, character.Values["skill.arcana.total"].Value);
            Assert.Equal(4, character.Values["skill.arcana.proficiency-contribution"].Value);
            Assert.Equal(2, character.Values["skill.animal-handling.total"].Value);
            Assert.Equal(0, character.Values["skill.animal-handling.proficient"].Value);
            Assert.Equal(2, character.Values["skill.acrobatics.total"].Value);
            Assert.False(character.Values.ContainsKey("skill.acrobatics.proficiency-contribution"));
            Assert.Equal(2, character.Values["competency.cooking.total"].Value);

            selections["bard:expertise:2:2"] = "skill.arcana";
            var duplicate = NativeBardCharacterBinding.Project(catalog, "character", request, history,
                new Authority(true), expertiseSelections: selections).Character!;
            Assert.Contains(duplicate.ExpertiseChoices!, c => c.Status == "invalid");
            Assert.Equal(4, duplicate.Values["skill.arcana.total"].Value);

            selections["bard:expertise:2:2"] = "skill.animal-handling";
            var untrained = NativeBardCharacterBinding.Project(catalog, "character", request, history,
                new Authority(true), expertiseSelections: selections).Character!;
            Assert.Contains(untrained.ExpertiseChoices!, c => c.Status == "invalid");
            Assert.Equal(2, untrained.Values["skill.animal-handling.total"].Value);
        });

    [Fact]
    public void GatedClassDoesNotAcceptEvenAuthorizedHistory() =>
        WithCatalog(false, catalog =>
        {
            var result = NativeBardCharacterBinding.Project(catalog, "character", Request(catalog, 3),
                History(catalog, false), new Authority(true));
            Assert.Equal("class-not-selectable", Assert.Single(result.Issues).Code);
            Assert.Null(result.Character);
        });

    [Fact]
    public void RejectsUnauthorizedMismatchedAndAlreadyComposedHistory() =>
        WithCatalog(true, catalog =>
        {
            var history = History(catalog, false);
            var request = Request(catalog, 3);
            var authority = new Authority(true);
            Assert.Equal("bard-history-unauthorized", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request, history, new Authority(false)).Issues).Code);
            Assert.Equal("bard-occurrence-mismatch", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", Request(catalog, 2), history, authority).Issues).Code);
            Assert.Equal("bard-occurrence-mismatch", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request, history with { ClassOccurrenceId = "other" }, authority).Issues).Code);
            Assert.Equal("bard-training-already-composed", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request with { EarnedCompetencyTraining =
                    [new(Cooking, "bard:artistic-training:1", "competency.cooking", Ranks: 1)] },
                history, authority).Issues).Code);
            Assert.Equal("bard-history-invalid", Assert.Single(NativeBardCharacterBinding.Project(
                catalog, "character", request, history with { Revision = 0 }, authority).Issues).Code);
        });

    [Fact]
    public void SpecializationProgressionGrantsOnlyAttainedFeaturesOfSelectedPath()
    {
        const string later = "artistic-specialization-feature.bard.fixture-cubism";
        WithCatalog(true, catalog =>
        {
            var state = NativeBardArtisticAdvancement.Initialize(catalog, "bard", NativeBardPainting.ExpressionId)!;
            for (var level = 1; level <= 7; level++)
            {
                var next = NativeBardArtisticAdvancement.Advance(catalog, state, state.Revision, level,
                    level < 4 ? 1 : 2, null,
                    null,
                    level == 3 ? NativeBardPaintingTechniques.CubismId : null);
                Assert.Equal("resolved", next.Status);
                state = next.State!;
                var result = NativeBardCharacterBinding.Project(catalog, "character", Request(catalog, level),
                    state, new Authority(true));
                Assert.Equal("resolved", result.Status);
                if (level >= 6) Assert.Contains(NativeBardPaintingTechniques.ComplexRecompositionId, result.Character!.FeatureIds);
                else Assert.DoesNotContain(NativeBardPaintingTechniques.ComplexRecompositionId, result.Character!.FeatureIds);
                if (level < 7) Assert.DoesNotContain(later, result.Character!.FeatureIds);
                else
                {
                    Assert.Contains(later, result.Character!.FeatureIds);
                    Assert.Contains(result.Character.GrantedFeatures!, f => f.Id == later && f.AcquisitionLevel == 7);
                    Assert.Contains(result.Character.ActionProjection!.Actions, a => a.SourceConceptKey == later);
                }
                Assert.DoesNotContain(NativeBardPaintingTechniques.FuturismId, result.Character!.FeatureIds);
            }
        }, rows =>
        {
            var parent = rows.Single(n => n!["id"]!.GetValue<string>() == NativeBardPaintingTechniques.CubismId)!;
            parent["progression"]!.AsArray().Add(new JsonObject
            {
                ["bardLevel"] = 7, ["featureIds"] = new JsonArray(JsonValue.Create(later))
            });
            rows.Add(JsonNode.Parse("""
                {"id":"artistic-specialization-feature.bard.fixture-cubism","kind":"artistic-specialization-feature",
                 "name":"Fixture feature","parentSpecialization":"artistic-specialization.bard.cubism",
                 "minimumBardLevel":7,"description":"Test-only automatic feature.",
                 "actionPresentations":[{"id":"fixture","name":"Fixture action","kind":"activity","actionType":"action",
                  "limitedUse":false,"unresolvedReason":"Test fixture."}]}
                """));
        });
    }
}
