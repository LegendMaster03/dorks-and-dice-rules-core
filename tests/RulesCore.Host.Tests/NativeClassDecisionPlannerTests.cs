using System.Text.Json;
using RulesCore.Host;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class NativeClassDecisionPlannerTests
{
    [Fact]
    public void DelegatedPlannerValidatesActorAndAcquisitionInputs()
    {
        var actor = Guid.NewGuid();
        var character = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        const string ruleset = "first-party-001";
        var primary = new NativeCharacterRequest(ruleset, fingerprint,
            new Dictionary<string, int>(), [new("class.bard", 1, occurrence.ToString("D"))]);
        var selections = new Dictionary<string, string> { ["expression"] = "artistic-expression.bard.cooking" };
        var request = new NativeClassDecisionRequest(actor, character, 7, 3, ruleset, fingerprint,
            "class.bard", null, occurrence, 1, selections, primary, []);
        NativeClassDecisionRequest? Verify(NativeClassDecisionRequest r, Guid? owner = null) =>
            NativeClassDecisionPlanner.Validate(owner ?? actor, r, ruleset, fingerprint);
        Assert.NotNull(Verify(request));
        Assert.Null(Verify(request, Guid.NewGuid()));
        Assert.Null(Verify(request with { CharacterId = Guid.Empty }));
        Assert.Null(Verify(request with { CharacterRevision = -1 }));
        Assert.Null(Verify(request with { OriginRevision = -1 }));
        Assert.Null(Verify(request with { ProposedOccurrenceId = Guid.NewGuid() }));
        Assert.Null(Verify(request with { ClassId = "class.warlock" }));
        Assert.Null(Verify(request with { TargetLevel = 2 }));
        Assert.Null(Verify(request with { Fingerprint = "stale" }));
        Assert.Null(Verify(request with { Primary = primary with { Advancements = [] } }));
        Assert.Null(Verify(request with { Operation = "project" }));
        Assert.Null(Verify(request with { ResourceAction = new("resource", 1, null) }));
    }

    [Fact]
    public void GenericDecisionAuthorityOffersAndRestoresPaintingSpecializationWithoutEarlyTechnique()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native", "rules", "bard-artistic-expressions.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(Path.Combine(dir!.FullName, "data", "rulesets"), "first-party-001"));
        var actor = Guid.NewGuid();
        var character = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var track = occurrence.ToString("D");
        var history = new List<NativeEarnedDecisionHistory>();
        var expression = NativeBardPainting.ExpressionId;
        var state = NativeBardArtisticAdvancement.Initialize(catalog, track, expression)!;
        var expertise = new Dictionary<string, string>
        {
            [track + ":expertise:2:1"] = "skill.arcana",
            [track + ":expertise:2:2"] = "skill.appraise"
        };
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        for (var level = 1; level <= 2; level++)
        {
            state = NativeBardArtisticAdvancement.Advance(catalog, state, level - 1, level, level - 1, null).State!;
            history.Add(new(level, [new(NativeBardAcquisition.DecisionId,
                JsonSerializer.SerializeToElement(new NativeBardAcquisitionOutcome(expression, state.Levels[^1],
                    level == 2 ? expertise : new Dictionary<string, string>()), json))]));
        }
        var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12, ["constitution"] = 14,
                ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16 },
            [new("class.bard", 3, track)], Skills: new Dictionary<string, NativeSkillTraining>
            {
                ["skill.arcana"] = new(Proficient: true), ["skill.appraise"] = new(Proficient: true)
            }, Competencies: new Dictionary<string, NativeSkillTraining>());
        var evidence = new NativeClassDecisionRequest(actor, character, 7, 3, catalog.RulesetId, catalog.Fingerprint, "class.bard", occurrence,
            occurrence, 3, new Dictionary<string, string>(), primary, history);
        NativeClassDecisionResult Resolve(NativeClassDecisionRequest input) =>
            NativeClassDecisionPlanner.Resolve(catalog, input, default);
        var preview = Resolve(evidence);
        Assert.Equal("choice-required", preview.Status);
        var specs = Assert.Single(preview.Choices!.Where(c => c.Key == "specialization"));
        Assert.DoesNotContain(preview.Choices!, c => c.Key == "technique");
        Assert.Equal(4, specs.Options.Count);
        var selection = new Dictionary<string, string>
        {
            ["specialization"] = NativeBardPaintingTechniques.CubismId
        };
        var selected = Resolve(evidence with { Selections = selection });
        Assert.Equal("resolved", selected.Status);
        Assert.Contains(NativeBardPaintingTechniques.CubismId, selected.Projection!.FeatureIds);
        Assert.DoesNotContain(NativeBardPainting.AllaPrimaId, selected.Projection.FeatureIds);
        Assert.DoesNotContain(NativeBardPaintingTechniques.FuturismId, selected.Projection.FeatureIds);
        var receipt = Assert.Single(selected.Plan!.Decisions);
        history.Add(new(3, [receipt]));
        var restored = Resolve(evidence with { Operation = "project", Selections = new Dictionary<string, string>() });
        Assert.Equal("resolved", restored.Status);
        Assert.Contains(NativeBardPaintingTechniques.CubismId, restored.Projection!.FeatureIds);
        Assert.DoesNotContain(NativeBardPaintingTechniques.FuturismId, restored.Projection.FeatureIds);
        var row = receipt.Outcome.Deserialize<NativeBardAcquisitionOutcome>(json)!;
        history[2] = new(3, [new(NativeBardAcquisition.DecisionId,
            JsonSerializer.SerializeToElement(row with { Artistic = row.Artistic with
            {
                TechniqueId = "artistic-technique.bard.cubism", SpecializationId = null
            } }, json))]);
        var legacy = Resolve(evidence with { Operation = "project", Selections = new Dictionary<string, string>() });
        Assert.Equal("specialization-history-review-required", legacy.Status);
        Assert.Null(legacy.Projection);
    }

    [Fact]
    public void AutomaticRecipientFeaturesRequireExactStoredAcquisitionReceipt()
    {
        var root = Path.Combine(Path.GetTempPath(), "recipient-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(dir, "native"));
            File.WriteAllText(Path.Combine(dir, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(dir, "native", "classes.json"), """
                [
                  {"id":"class.fixture","name":"Fixture","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":8},
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.fixture.access"]}]}},
                  {"id":"class-feature.fixture.access","name":"Access","kind":"classFeature",
                    "parentClass":"class.fixture","classLevel":1,"definition":{},
                    "companionInvocation":{"integration":"limited","establishesAccess":true,
                      "eligibility":{"sizes":["size.tiny"]},"advancementGrantSelectorIds":["fixture"]}}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var actor = Guid.NewGuid();
            var owner = Guid.NewGuid();
            var occurrence = Guid.NewGuid();
            var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 10,
                    ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
                [new("class.fixture", 1, occurrence.ToString("D"))]);
            var request = new NativeClassDecisionRequest(actor, owner, 3, 0, catalog.RulesetId,
                catalog.Fingerprint, "class.fixture", null, occurrence, 1,
                new Dictionary<string, string>(), primary, []);
            NativeClassDecisionResult Resolve(NativeClassDecisionRequest value) =>
                NativeClassDecisionPlanner.Resolve(catalog, value, default);
            var candidate = Resolve(request);
            Assert.Equal("resolved", candidate.Status);
            Assert.Null(candidate.VerifiedRecipientAcquisitions);
            var plan = candidate.Plan!;
            Assert.Contains(plan.Decisions, d => d.DecisionId == NativeRecipientAcquisitionDecision.DecisionId);
            var restoredRequest = request with { ExistingOccurrenceId = occurrence, Operation = "project",
                History = [new(1, plan.Decisions)] };
            var restored = Resolve(restoredRequest);
            Assert.Equal("resolved", restored.Status);
            var evidence = restored.VerifiedRecipientAcquisitions!;
            Assert.Equal(owner, evidence.CharacterId);
            Assert.Equal(3, evidence.CharacterRevision);
            Assert.Equal("class-feature.fixture.access", Assert.Single(evidence.Acquisitions).Identity.FeatureId);
            Assert.Equal("recipient-acquisition-history-review-required", Resolve(restoredRequest with
            {
                History = [new(1, plan.Decisions.Where(d => d.DecisionId != NativeRecipientAcquisitionDecision.DecisionId).ToArray())]
            }).Status);
            var invalid = new NativeRecipientAcquisitionDecision([new("class-feature.unearned", "class.fixture",
                occurrence.ToString("D"), 1, NativeAutomaticClassAcquisition.DecisionId, 1)]);
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            Assert.Equal("history-invalid", Resolve(restoredRequest with
            {
                History = [new(1, plan.Decisions.Select(d => d.DecisionId == NativeRecipientAcquisitionDecision.DecisionId
                    ? new NativeBardAcquisitionDecision(d.DecisionId, JsonSerializer.SerializeToElement(invalid, json)) : d).ToArray())]
            }).Status);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
