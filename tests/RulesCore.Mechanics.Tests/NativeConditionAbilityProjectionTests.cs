using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeConditionAbilityProjectionTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Fact]
    public void FatiguedRecalculatesEffectiveScoresAndDerivedValuesWithoutChangingBaseInputs()
    {
        var catalog = Catalog();
        var scores = new Dictionary<string, int> {
            ["strength"] = 10, ["dexterity"] = 14, ["constitution"] = 8,
            ["intelligence"] = 12, ["wisdom"] = 13, ["charisma"] = 15
        };
        var request = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint, scores,
            [new("class.warlock", 1, "warlock")], Skills: new Dictionary<string, NativeSkillTraining>(),
            DefenseContributions: new Dictionary<string, int> { ["size"] = 0 });
        var projector = new NativeCharacterProjector(catalog);
        var before = projector.Project(request);
        var fatigued = projector.Project(request with { ConditionIds = ["condition.fatigued", "condition.fatigued"] });
        int? Value(NativeCharacterProjection p, string key) => p.Values[key].Value;
        Assert.Equal(8, Value(fatigued, "ability.strength.score"));
        Assert.Equal(-1, Value(fatigued, "ability.strength.modifier"));
        Assert.Equal(12, Value(fatigued, "ability.dexterity.score"));
        Assert.Equal(1, Value(fatigued, "ability.dexterity.modifier"));
        Assert.Equal(1, Value(fatigued, "initiative"));
        Assert.Equal(11, Value(fatigued, "ac.normal"));
        Assert.Equal(11, Value(fatigued, "ac.touch"));
        Assert.Equal(10, Value(fatigued, "ac.base"));
        Assert.Equal(10, Value(fatigued, "ac.flat-footed"));
        Assert.Equal(Value(before, "save.reflex") - 1, Value(fatigued, "save.reflex"));
        Assert.Equal(Value(before, "ability.wisdom.score"), Value(fatigued, "ability.wisdom.score"));
        Assert.Equal(10, scores["strength"]);
        Assert.Equal(14, scores["dexterity"]);
        Assert.Equal(12, Value(projector.Project(request), "ac.normal"));

        var lowScores = new Dictionary<string, int>(scores) { ["strength"] = 1 };
        Assert.Equal(0, Value(projector.Project(request with
            { AbilityScores = lowScores, ConditionIds = ["condition.fatigued"] }), "ability.strength.score"));
        var overlap = projector.Project(request with { ConditionIds = ["condition.fatigued", "condition.entangled"] });
        Assert.Equal("unsupported", overlap.Values["ability.dexterity.score"].Status);
        Assert.Equal(10, Value(overlap, "ac.base"));
        Assert.Equal(8, Value(overlap, "ability.strength.score"));
    }
    [Fact]
    public void FractionalWalkingSpeedSurvivesTheCharacterProjection()
    {
        var catalog = Catalog();
        var projector = new NativeCharacterProjector(catalog);
        var scores = new Dictionary<string, int> {
            ["strength"] = 10, ["dexterity"] = 12, ["constitution"] = 10,
            ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10
        };
        var root = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint, scores, [],
            ConditionIds: ["condition.blinded"], BaseWalkSpeed: 25);
        var fraction = projector.Project(root).Values["movement.walk"];
        Assert.Equal("resolved", fraction.Status);
        Assert.Null(fraction.Value);
        Assert.Equal(12.5m, fraction.ExactValue);

        var whole = projector.Project(root with { BaseWalkSpeed = 30 }).Values["movement.walk"];
        Assert.Equal(15, whole.Value);
        Assert.Null(whole.ExactValue);
        var grappled = projector.Project(root with
            { ConditionIds = ["condition.blinded", "condition.grappled"] }).Values["movement.walk"];
        Assert.Equal(0, grappled.Value);
        Assert.Null(grappled.ExactValue);
    }
}
