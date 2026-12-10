using System.Text.Json;
using RulesCore.Host;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class NativeClassDecisionPlannerTests
{
    private sealed class SavedFeatOwner(NativeRecipientFeatEvidence evidence) : INativeRecipientFeatAcquisitionAuthority
    {
        public NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope) => scope == evidence.Scope ? evidence : null;
        public bool AuthorizesAcquisition(NativeRecipientFeatEvidence current, NativeRecipientFeatCommand command) => false;
    }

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

    [Fact]
    public void AutomaticMulticlassRestoresEachTrackBeforeApplyingPersonalRecipientGrants()
    {
        var root = Path.Combine(Path.GetTempPath(), "recipient-multiclass-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(dir, "native"));
            File.WriteAllText(Path.Combine(dir, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(dir, "native", "classes.json"), """
                [
                  {"id":"skill.fixture","name":"Fixture Skill","kind":"skill","defaultAbility":"strength"},
                  {"id":"feat.fixture","name":"Fixture feat","kind":"feat","recipientGrants":[
                    {"id":"strength","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                     "amount":2,"persistence":"entitlement","repeatable":false},
                    {"id":"wisdom","recipient":"character","effectKind":"ability-addition","effectId":"wisdom",
                     "amount":2,"persistence":"entitlement","repeatable":false}]},
                  {"id":"class.a","name":"A","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":8},
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.a.training"]}]}},
                  {"id":"class.b","name":"B","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":6},
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.b.training"]},
                    {"level":2,"proficiencyBonus":2,"featureGrants":["class-feature.b.future"]}]}},
                  {"id":"class-feature.a.training","name":"Training A","kind":"classFeature",
                   "parentClass":"class.a","classLevel":1,"recipientGrants":[
                    {"id":"strength","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                     "amount":2,"persistence":"entitlement","repeatable":false},
                    {"id":"proficiency","recipient":"character","effectKind":"skill-proficiency","effectId":"skill.fixture",
                     "persistence":"entitlement","repeatable":false}]},
                  {"id":"class-feature.b.training","name":"Training B","kind":"classFeature",
                   "parentClass":"class.b","classLevel":1,"recipientGrants":[
                    {"id":"strength","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                     "amount":2,"persistence":"entitlement","repeatable":false},
                    {"id":"repeat","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                     "amount":1,"persistence":"entitlement","repeatable":true},
                    {"id":"modifier","recipient":"character","effectKind":"skill-modifier","effectId":"skill.fixture",
                     "amount":3,"persistence":"entitlement","repeatable":false},
                    {"id":"companion","recipient":"companion","effectKind":"ability-addition","effectId":"strength",
                     "amount":9,"persistence":"entitlement","repeatable":false,"eligibilityKey":"b"}]},
                  {"id":"class-feature.b.future","name":"Future training","kind":"classFeature","parentClass":"class.b",
                   "classLevel":2,"recipientGrants":[{"id":"increase","recipient":"character","effectKind":"ability-addition",
                   "effectId":"strength","amount":4,"persistence":"entitlement","repeatable":false}]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var actor = Guid.NewGuid();
            var owner = Guid.NewGuid();
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();
            var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 10,
                    ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
                [new("class.a", 1, a.ToString("D"))],
                Skills: new Dictionary<string, NativeSkillTraining>());
            var initial = new NativeClassDecisionRequest(actor, owner, 3, 0, catalog.RulesetId,
                catalog.Fingerprint, "class.a", null, a, 1, new Dictionary<string, string>(), primary, []);
            NativeClassDecisionResult Resolve(NativeClassDecisionRequest r)
            {
                Assert.NotNull(NativeClassDecisionPlanner.Validate(actor, r, catalog.RulesetId, catalog.Fingerprint));
                return NativeClassDecisionPlanner.Resolve(catalog, r, default);
            }
            var first = Resolve(initial);
            Assert.Equal("resolved", first.Status);
            Assert.Null(first.VerifiedRecipientAcquisitions);
            Assert.Equal(10, first.Projection!.Values["ability.strength.score"].Value);
            var aHistory = new NativeEarnedDecisionHistory[] { new(1, first.Plan!.Decisions) };
            var next = initial with { ClassId = "class.b", ProposedOccurrenceId = b,
                Primary = primary with { Advancements = [.. primary.Advancements, new("class.b", 1, b.ToString("D"))] },
                OtherClassHistories = [new("class.a", a, 1, aHistory)] };
            Assert.Equal("additional-class-history-required", Resolve(next with { OtherClassHistories = null }).Status);
            var acquired = Resolve(next);
            Assert.Equal("resolved", acquired.Status);
            Assert.Null(acquired.VerifiedRecipientAcquisitions);
            Assert.Equal(12, acquired.Projection!.Values["ability.strength.score"].Value);
            var bHistory = new NativeEarnedDecisionHistory[] { new(1, acquired.Plan!.Decisions) };
            var restore = next with { ExistingOccurrenceId = b, Operation = "project", History = bHistory };
            var restored = Resolve(restore);
            Assert.Equal("resolved", restored.Status);
            Assert.Equal(2, restored.VerifiedRecipientScopes!.Count);
            Assert.Equal(13, restored.Projection!.Values["ability.strength.score"].Value);
            Assert.Equal(6, restored.Projection.Values["skill.fixture.total"].Value);
            var featScope = new NativeRecipientFeatScope(actor, owner, 3, catalog.RulesetId, catalog.Fingerprint);
            var feats = new NativeRecipientFeatEvidence(featScope,
                [new("feat-receipt", "feat.fixture", "earned-opportunity", "actual-source", 2)],
                ["feat-receipt"], ["earned-opportunity"]);
            var featRestoration = NativeRecipientFeatAcquisition.Restore(catalog, featScope, new SavedFeatOwner(feats));
            Assert.Equal("resolved", featRestoration.Status);
            var withFeat = NativeClassDecisionPlanner.Resolve(catalog, restore, default, featRestoration.Restored);
            Assert.Equal("resolved", withFeat.Status);
            Assert.Equal(13, withFeat.Projection!.Values["ability.strength.score"].Value); // same nonrepeatable grant
            Assert.Equal(12, withFeat.Projection.Values["ability.wisdom.score"].Value);
            Assert.Equal(2, withFeat.VerifiedRecipientScopes!.Count); // class receipt contract unchanged
            Assert.Contains(withFeat.Projection.RecipientFeatureAcquisitions!, f => f.Identity.FeatureId == "feat.fixture");
            Assert.Equal("recipient-acquisition-history-review-required",
                NativeClassDecisionPlanner.Resolve(catalog, restore with { ActorId = Guid.NewGuid() }, default, featRestoration.Restored).Status);
            Assert.Equal("recipient-acquisition-history-review-required",
                NativeClassDecisionPlanner.Resolve(catalog, restore with { CharacterRevision = 4 }, default, featRestoration.Restored).Status);
            Assert.Empty(restored.Projection.RequiredChoices);
            Assert.Equal(10, new NativeCharacterProjector(catalog).Project(restore.Primary).Values["ability.strength.score"].Value);
            var missing = aHistory.Select(row => row with
            {
                Decisions = row.Decisions.Where(d => d.DecisionId != NativeRecipientAcquisitionDecision.DecisionId).ToArray()
            }).ToArray();
            Assert.Equal("recipient-acquisition-history-review-required", Resolve(restore with
            {
                OtherClassHistories = [new("class.a", a, 1, missing)]
            }).Status);
            Assert.Equal("history-invalid", Resolve(restore with
            {
                OtherClassHistories = [new("class.a", a, 1, bHistory)]
            }).Status);
            var wrongOwner = restored.VerifiedRecipientScopes.Select(x => x with { CharacterId = Guid.NewGuid() }).ToArray();
            Assert.Null(new NativeCharacterProjector(catalog).ProjectWithRestoredRecipients(restore.Primary, owner, 3, wrongOwner));
            Assert.Null(new NativeCharacterProjector(catalog).ProjectWithRestoredRecipients(restore.Primary, owner, 4,
                restored.VerifiedRecipientScopes));
            var incompleteScope = restored.VerifiedRecipientScopes.Select(x => x with { Acquisitions = [] }).ToArray();
            Assert.Null(new NativeCharacterProjector(catalog).ProjectWithRestoredRecipients(restore.Primary, owner, 3,
                incompleteScope));
            var b2 = restore with { TargetLevel = 2, Operation = "advance",
                Primary = restore.Primary with { Advancements = [new("class.a", 1, a.ToString("D")),
                    new("class.b", 2, b.ToString("D"))] } };
            var future = Resolve(b2);
            var futureWithFeat = NativeClassDecisionPlanner.Resolve(catalog, b2, default, featRestoration.Restored);
            Assert.Equal("resolved", futureWithFeat.Status);
            Assert.Equal(13, futureWithFeat.Projection!.Values["ability.strength.score"].Value);
            Assert.Equal(12, futureWithFeat.Projection.Values["ability.wisdom.score"].Value);
            Assert.Equal(future.Plan!.Decisions.Select(d => d.Outcome.GetRawText()),
                futureWithFeat.Plan!.Decisions.Select(d => d.Outcome.GetRawText()));
            Assert.Equal("resolved", future.Status);
            Assert.Equal(13, future.Projection!.Values["ability.strength.score"].Value);
            Assert.Null(future.VerifiedRecipientAcquisitions);
            Assert.Contains(future.Plan!.Decisions, d => d.DecisionId == NativeRecipientAcquisitionDecision.DecisionId);
            var restoredFuture = Resolve(b2 with { Operation = "project", History = [.. bHistory, new(2, future.Plan.Decisions)] });
            Assert.Equal("resolved", restoredFuture.Status);
            Assert.Equal(17, restoredFuture.Projection!.Values["ability.strength.score"].Value);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ElectedBardSpecializationAcquiresRecipientGrantsOnlyAtTheEarnedFeatureLevel(bool mixed)
    {
        DirectoryInfo? repo = new(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "data", "rulesets", "first-party-001",
            "native", "rules", "bard-artistic-expressions.json")))
            repo = repo.Parent;
        Assert.NotNull(repo);
        var source = Path.Combine(repo!.FullName, "data", "rulesets", "first-party-001");
        var root = Path.Combine(Path.GetTempPath(), "recipient-elective-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Test-only catalog copy. Replace one existing specialization's
            // level-six feature with a synthetic recipient declaration. This
            // does not redesign the real specialization or publish a ruling.
            var dir = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(source, "manifest.json"), Path.Combine(dir, "manifest.json"));
            foreach (var file in Directory.EnumerateFiles(Path.Combine(source, "native"), "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(dir, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            const string featureId = "artistic-specialization-feature.bard.cubism-level-6";
            var path = Path.Combine(dir, "native", "rules", "bard-artistic-expressions.json");
            var records = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsArray();
            var index = Enumerable.Range(0, records.Count).Single(i => records[i]!["id"]!.GetValue<string>() == featureId);
            records[index] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"id":"artistic-specialization-feature.bard.cubism-level-6","name":"Test directed specialization improvement",
                 "kind":"artistic-specialization-feature","parentSpecialization":"artistic-specialization.bard.cubism",
                 "minimumBardLevel":6,"recipientGrants":[
                   {"id":"personal","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                    "amount":2,"persistence":"entitlement","repeatable":false},
                   {"id":"companion","recipient":"companion","effectKind":"ability-minimum","effectId":"strength",
                    "amount":12,"persistence":"entitlement","repeatable":false,"eligibilityKey":"fixture"},
                   {"id":"relationship","recipient":"relationship","effectKind":"capability",
                    "effectId":"class-feature.recipient-fixture.delegation","persistence":"relationship-dependent",
                    "repeatable":false,"eligibilityKey":"fixture","executor":"companion","resourceProvider":"character"}],
                 "companionInvocation":{"integration":"limited","establishesAccess":true,
                   "eligibility":{"sizes":["size.tiny"]},"advancementGrantSelectorIds":["fixture"]}}
                """);
            File.WriteAllText(path, records.ToJsonString());
            File.WriteAllText(Path.Combine(dir, "native", "fixture-automatic-class.json"), """
                [
                  {"id":"feat.recipient-fixture","name":"Test feat","kind":"feat","recipientGrants":[
                    {"id":"personal","recipient":"character","effectKind":"ability-addition","effectId":"wisdom",
                     "amount":2,"persistence":"entitlement","repeatable":false}]},
                  {"id":"class-feature.recipient-fixture.delegation","name":"Test elected delegation procedure","kind":"classFeature",
                   "parentClass":"class.bard","classLevel":6,"definition":{"description":"Test-only delegated Skill capability."}},
                  {"id":"class.recipient-fixture","name":"Recipient Fixture","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":8},
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.recipient-fixture.first"]},
                      {"level":2,"proficiencyBonus":2,"featureGrants":["class-feature.recipient-fixture.second"]}]}},
                  {"id":"class-feature.recipient-fixture.first","name":"Test first","kind":"classFeature",
                   "parentClass":"class.recipient-fixture","classLevel":1,"recipientGrants":[
                    {"id":"personal","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                     "amount":1,"persistence":"entitlement","repeatable":false}]},
                  {"id":"class-feature.recipient-fixture.second","name":"Test second","kind":"classFeature",
                   "parentClass":"class.recipient-fixture","classLevel":2,"recipientGrants":[
                    {"id":"personal","recipient":"character","effectKind":"ability-addition","effectId":"strength",
                     "amount":4,"persistence":"entitlement","repeatable":false}]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var actor = Guid.NewGuid();
            var owner = Guid.NewGuid();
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
            var evidence = new NativeClassDecisionRequest(actor, owner, 7, 3, catalog.RulesetId, catalog.Fingerprint,
                "class.bard", occurrence, occurrence, 3, new Dictionary<string, string>(), primary, history);
            var featScope = new NativeRecipientFeatScope(actor, owner, 7, catalog.RulesetId, catalog.Fingerprint);
            var featState = new NativeRecipientFeatEvidence(featScope,
                [new("feat-receipt", "feat.recipient-fixture", "earned-opportunity", "actual-source", 6)],
                ["feat-receipt"], ["earned-opportunity"]);
            var feats = NativeRecipientFeatAcquisition.Restore(catalog, featScope, new SavedFeatOwner(featState)).Restored;
            Assert.NotNull(feats);
            NativeClassDecisionResult Resolve(NativeClassDecisionRequest request)
            {
                Assert.NotNull(NativeClassDecisionPlanner.Validate(actor, request, catalog.RulesetId, catalog.Fingerprint));
                return NativeClassDecisionPlanner.Resolve(catalog, request, default);
            }
            var otherOccurrence = Guid.NewGuid();
            var otherTrack = new NativeAdvancement("class.recipient-fixture", 1, otherOccurrence.ToString("D"));
            var otherHistory = Array.Empty<NativeEarnedDecisionHistory>();
            if (mixed)
            {
                var other = Resolve(evidence with { ClassId = otherTrack.ClassId, ExistingOccurrenceId = null,
                    ProposedOccurrenceId = otherOccurrence, TargetLevel = 1, History = [],
                    Primary = primary with { Advancements = [otherTrack] } });
                Assert.Equal("resolved", other.Status);
                otherHistory = [new(1, other.Plan!.Decisions)];
                evidence = evidence with { OtherClassHistories = [new(otherTrack.ClassId, otherOccurrence, 1, otherHistory)] };
            }
            for (var level = 3; level <= 6; level++)
            {
                evidence = evidence with
                {
                    TargetLevel = level, Primary = primary with { Advancements = mixed
                        ? [new("class.bard", level, track), otherTrack] : [new("class.bard", level, track)] },
                    Selections = level == 3
                        ? new Dictionary<string, string> { ["specialization"] = NativeBardPaintingTechniques.CubismId }
                        : new Dictionary<string, string>()
                };
                var candidate = Resolve(evidence);
                var withFeat = NativeClassDecisionPlanner.Resolve(catalog, evidence, default, feats);
                Assert.Equal("resolved", withFeat.Status);
                Assert.Equal(14, withFeat.Projection!.Values["ability.wisdom.score"].Value);
                Assert.Equal(candidate.Plan!.Decisions.Select(d => d.Outcome.GetRawText()),
                    withFeat.Plan!.Decisions.Select(d => d.Outcome.GetRawText()));
                Assert.Equal("resolved", candidate.Status);
                Assert.Null(candidate.VerifiedRecipientAcquisitions);
                Assert.Equal(mixed ? 11 : 10, candidate.Projection!.Values["ability.strength.score"].Value);
                var plan = Assert.IsType<NativeBardAcquisitionPlan>(candidate.Plan);
                if (level < 6)
                {
                    Assert.DoesNotContain(plan.Decisions, d => d.DecisionId == NativeRecipientAcquisitionDecision.DecisionId);
                    Assert.DoesNotContain(candidate.Projection.RecipientFeatureAcquisitions ?? [],
                        a => a.Identity.FeatureId == featureId);
                }
                else
                {
                    var decision = Assert.Single(plan.Decisions, d => d.DecisionId == NativeRecipientAcquisitionDecision.DecisionId);
                    var acquired = Assert.Single(decision.Outcome.Deserialize<NativeRecipientAcquisitionDecision>(json)!.Acquisitions);
                    Assert.Equal(featureId, acquired.FeatureId);
                    Assert.Equal(6, acquired.AcquisitionLevel);
                    Assert.Equal(3, acquired.DecisionAcquisitionLevel);
                    Assert.Equal(NativeBardAcquisition.DecisionId, acquired.DecisionId);
                }
                history.Add(new(level, plan.Decisions));
            }
            var restore = evidence with { Operation = "project", Selections = new Dictionary<string, string>() };
            var restored = Resolve(restore);
            var restoredWithFeat = NativeClassDecisionPlanner.Resolve(catalog, restore, default, feats);
            Assert.Equal("resolved", restoredWithFeat.Status);
            Assert.Equal(14, restoredWithFeat.Projection!.Values["ability.wisdom.score"].Value);
            Assert.Contains(restoredWithFeat.Projection.RecipientFeatureAcquisitions!,
                x => x.Identity.FeatureId == "feat.recipient-fixture");
            Assert.Equal(mixed ? 2 : 1, restoredWithFeat.VerifiedRecipientScopes!.Count);
            Assert.Equal("resolved", restored.Status);
            Assert.Equal(mixed ? 13 : 12, restored.Projection!.Values["ability.strength.score"].Value);
            Assert.Equal(mixed ? 2 : 1, restored.VerifiedRecipientScopes!.Count);
            if (mixed)
            {
                var throughAutomatic = restore with { ClassId = otherTrack.ClassId,
                    ExistingOccurrenceId = otherOccurrence, ProposedOccurrenceId = otherOccurrence,
                    TargetLevel = 1, History = otherHistory,
                    OtherClassHistories = [new("class.bard", occurrence, 6, history)] };
                var reverse = Resolve(throughAutomatic);
                var reverseWithFeat = NativeClassDecisionPlanner.Resolve(catalog, throughAutomatic, default, feats);
                Assert.Equal("resolved", reverseWithFeat.Status);
                Assert.Equal(14, reverseWithFeat.Projection!.Values["ability.wisdom.score"].Value);
                Assert.Equal(2, reverseWithFeat.VerifiedRecipientScopes!.Count);
                Assert.Equal("resolved", reverse.Status);
                Assert.Equal(13, reverse.Projection!.Values["ability.strength.score"].Value);
                Assert.Equal(2, reverse.VerifiedRecipientScopes!.Count);
                Assert.Equal(NativeBardPaintingTechniques.CubismId,
                    Assert.Single(reverse.Projection.FeatureIds, id => id == NativeBardPaintingTechniques.CubismId));
                Assert.Equal("additional-class-history-required", Resolve(throughAutomatic with { OtherClassHistories = [] }).Status);
                Assert.Equal("additional-class-history-required", Resolve(restore with { OtherClassHistories = [] }).Status);
                var forged = otherHistory.Select(row => row with { Decisions = row.Decisions.Where(d =>
                    d.DecisionId != NativeRecipientAcquisitionDecision.DecisionId).ToArray() }).ToArray();
                Assert.Equal("recipient-acquisition-history-review-required", Resolve(restore with
                {
                    OtherClassHistories = [new(otherTrack.ClassId, otherOccurrence, 1, forged)]
                }).Status);
            }
            var nextBard = restore with { Operation = "advance", TargetLevel = 7, Primary = primary with
            {
                Advancements = mixed ? [new("class.bard", 7, track), otherTrack] : [new("class.bard", 7, track)]
            }};
            var nextCandidate = Resolve(nextBard);
            Assert.Equal("resolved", nextCandidate.Status);
            Assert.Equal(mixed ? 13 : 12, nextCandidate.Projection!.Values["ability.strength.score"].Value);
            Assert.Null(nextCandidate.VerifiedRecipientAcquisitions);
            var acquisition = Assert.Single(restored.VerifiedRecipientAcquisitions!.Acquisitions);
            Assert.Equal(featureId, acquisition.Identity.FeatureId);
            Assert.Equal(3, acquisition.Grants.Count);
            // Feed the real restored elective receipt into the same roster
            // binder used by the existing command/cooperation receivers.
            // The catalog-only preview is never used as acquired evidence.
            var ownerId = owner.ToString("D");
            var earned = NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner,
                restore.CharacterRevision, restored.VerifiedRecipientScopes!);
            Assert.NotNull(earned);
            var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(owner, earned!));
            var relationship = new NativeCompanionRelationship(ownerId, "elected-bond", "monster.owl",
                "elected-owl", NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
                [invocation.OccurrenceId]);
            var roster = new NativeCompanionRelationshipState(ownerId, 0, [relationship]);
            var owl = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
                "monster.owl", "elected-owl", []);
            var bound = NativeCompanionRecipientBinding.Project(catalog, owner, restore.CharacterRevision,
                roster, owl, restored.VerifiedRecipientScopes!, []);
            Assert.Equal("partial", bound.Status);
            Assert.Equal(12, bound.Creature!.Values["ability.strength.score"].Value);
            var capability = Assert.Single(bound.Grants!.Contributions, g =>
                g.Recipient == "relationship" && g.EffectKind == "capability");
            Assert.Equal("elected-bond", capability.RecipientOccurrenceId);
            Assert.Equal("elected-owl", capability.ExecutorOccurrenceId);
            Assert.Equal(ownerId, capability.ResourceProviderOccurrenceId);
            Assert.Equal("class-feature.recipient-fixture.delegation", capability.EffectId);
            Assert.Equal(acquisition.Identity, Assert.Single(capability.Provenance).Identity.Acquisition);
            Assert.Equal(NativeBardPaintingTechniques.CubismId,
                Assert.Single(restored.Projection.FeatureIds, id => id == NativeBardPaintingTechniques.CubismId));
            var last = history[^1];
            history[^1] = last with { Decisions = last.Decisions.Where(d =>
                d.DecisionId != NativeRecipientAcquisitionDecision.DecisionId).ToArray() };
            Assert.Equal("recipient-acquisition-history-review-required", Resolve(restore).Status);
            history[^1] = last;
            var decisionRow = history[2];
            var choice = decisionRow.Decisions.Single(d => d.DecisionId == NativeBardAcquisition.DecisionId);
            var outcome = choice.Outcome.Deserialize<NativeBardAcquisitionOutcome>(json)!;
            history[2] = decisionRow with { Decisions = [new(NativeBardAcquisition.DecisionId,
                JsonSerializer.SerializeToElement(outcome with { Artistic = outcome.Artistic with
                    { SpecializationId = NativeBardPaintingTechniques.FuturismId } }, json))] };
            Assert.NotEqual("resolved", Resolve(restore).Status);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
