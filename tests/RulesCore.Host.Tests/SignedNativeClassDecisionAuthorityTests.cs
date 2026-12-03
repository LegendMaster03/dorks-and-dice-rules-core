using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Host;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class SignedNativeClassDecisionAuthorityTests
{
    [Fact]
    public void ExactOwnerEvidenceBindsAllAcquisitionInputs()
    {
        var key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var actor = Guid.NewGuid();
        var character = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        const string ruleset = "first-party-001";
        const long now = 10000;
        var primary = new NativeCharacterRequest(ruleset, fingerprint,
            new Dictionary<string, int>(), [new("class.bard", 1, occurrence.ToString("D"))]);
        var selections = new Dictionary<string, string> { ["expression"] = "artistic-expression.bard.cooking" };
        var payload = new NativeClassDecisionEvidence(SignedNativeClassDecisionAuthority.Purpose,
            actor, character, 7, 3, ruleset, fingerprint, "class.bard", null, occurrence, 1,
            selections, primary, [], now, now + 120);
        NativeClassDecisionRequest Sign(NativeClassDecisionEvidence p)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(p, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return new(character, 7, 3, ruleset, fingerprint, "class.bard", null, occurrence, 1, selections,
                new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(key, bytes))));
        }
        NativeClassDecisionEvidence? Verify(NativeClassDecisionRequest r, Guid? owner = null, long time = now) =>
            SignedNativeClassDecisionAuthority.VerifyEvidence(owner ?? actor, r, ruleset, fingerprint, key, time);
        var request = Sign(payload);
        Assert.NotNull(Verify(request));
        Assert.Null(Verify(request, Guid.NewGuid()));
        Assert.Null(Verify(request, time: now + 121));
        Assert.Null(Verify(request with { CharacterId = Guid.NewGuid() }));
        Assert.Null(Verify(request with { CharacterRevision = 8 }));
        Assert.Null(Verify(request with { OriginRevision = 4 }));
        Assert.Null(Verify(request with { ProposedOccurrenceId = Guid.NewGuid() }));
        Assert.Null(Verify(request with { ClassId = "class.warlock" }));
        Assert.Null(Verify(request with { TargetLevel = 2 }));
        Assert.Null(Verify(request with { Selections = new Dictionary<string, string>() }));
        Assert.Null(Verify(request with { AuthorityEvidence = null }));
        Assert.Null(Verify(Sign(payload with { Purpose = SignedNativeMagicAuthority.Purpose })));
        Assert.Null(Verify(Sign(payload with { Primary = primary with { Advancements = [] } })));
    }

    [Fact]
    public void GenericDecisionAuthorityOffersAndRestoresIndependentPaintingChoices()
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
        var evidence = new NativeClassDecisionEvidence(SignedNativeClassDecisionAuthority.Purpose,
            actor, character, 7, 3, catalog.RulesetId, catalog.Fingerprint, "class.bard", occurrence,
            occurrence, 3, new Dictionary<string, string>(), primary, history, 10000, 10120);
        NativeClassDecisionResult Resolve(NativeClassDecisionEvidence input) =>
            SignedNativeClassDecisionAuthority.Resolve(catalog, input, default);
        var preview = Resolve(evidence);
        Assert.Equal("choice-required", preview.Status);
        var specs = Assert.Single(preview.Choices!.Where(c => c.Key == "specialization"));
        var techniques = Assert.Single(preview.Choices!.Where(c => c.Key == "technique"));
        Assert.Equal(3, specs.Options.Count);
        Assert.Equal(2, techniques.Options.Count);
        var selection = new Dictionary<string, string>
        {
            ["specialization"] = NativeBardPaintingTechniques.CubismId,
            ["technique"] = NativeBardPainting.AllaPrimaId
        };
        var selected = Resolve(evidence with { Selections = selection });
        Assert.Equal("resolved", selected.Status);
        Assert.Contains(NativeBardPaintingTechniques.CubismId, selected.Projection!.FeatureIds);
        Assert.Contains(NativeBardPainting.AllaPrimaId, selected.Projection.FeatureIds);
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
}
