using System.Text.Json;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCraftingRecipeHelpersTests
{
    private static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value);
    private static NativeCraftingReference Ref(string revision = "1", string source = "fixture") =>
        new("recipe.test", source, revision);

    [Fact]
    public void ChecklessRecipeNeedsNoParametersOrStages()
    {
        Assert.True(NativeCraftingRecipeParameters.Resolve(null, null, []).Resolved);
        Assert.True(NativeCraftingRecipeStages.Ready([], []).Resolved);
    }

    [Fact]
    public void TypedConfigurationUsesOnlyAuthorizedOverridesAndDefaults()
    {
        NativeCraftingParameterRule[] schema = [
            new("quantity", JsonValueKind.Number, true, Json(1), true,
                v => v.TryGetInt32(out var n) && n is > 0 and <= 100),
            new("checkless", JsonValueKind.True, DefaultValue: Json(true))
        ];
        var authored = new Dictionary<string, JsonElement> { ["quantity"] = Json(3) };
        var configured = new Dictionary<string, JsonElement> { ["quantity"] = Json(2) };
        var result = NativeCraftingRecipeParameters.Resolve(authored, configured, schema);
        Assert.True(result.Resolved);
        Assert.Equal(2, result.Values["quantity"].GetInt32());
        Assert.True(result.Values["checkless"].GetBoolean());
        configured["checkless"] = Json(false);
        Assert.False(NativeCraftingRecipeParameters.Resolve(authored, configured, schema).Resolved);
        configured.Remove("checkless");
        authored["quantity"] = Json("invalid");
        Assert.False(NativeCraftingRecipeParameters.Resolve(authored, configured, schema).Resolved);
    }

    [Fact]
    public void MissingUnknownAndMalformedStructuredParametersFailClosed()
    {
        Assert.False(NativeCraftingRecipeParameters.Resolve(null, null,
            [new("required", JsonValueKind.String, true)]).Resolved);
        Assert.False(NativeCraftingRecipeParameters.Resolve(
            new Dictionary<string, JsonElement> { ["unknown"] = Json(1) }, null, []).Resolved);
        using var duplicate = JsonDocument.Parse("""{"x":1,"x":2}""");
        var result = NativeCraftingRecipeParameters.Resolve(
            new Dictionary<string, JsonElement> { ["shape"] = duplicate.RootElement }, null,
            [new("shape", JsonValueKind.Object, Validate: _ => true)]);
        Assert.False(result.Resolved);
        Assert.Empty(result.Values);
    }

    [Fact]
    public void KnowledgeIsPinnedToSourceRevisionAndActorRevision()
    {
        NativeCraftingRecipeKnowledgeEvidence[] learned = [new("a", 3, Ref(), "learned")];
        Assert.True(NativeCraftingRecipeKnowledge.Evaluate(Ref(), "a", 3, learned).Known);
        Assert.False(NativeCraftingRecipeKnowledge.Evaluate(Ref("2"), "a", 3, learned).Known);
        Assert.False(NativeCraftingRecipeKnowledge.Evaluate(Ref(source: "other"), "a", 3, learned).Known);
        Assert.Null(NativeCraftingRecipeKnowledge.Evaluate(Ref(), "a", 4, learned).Known);
        Assert.Null(NativeCraftingRecipeKnowledge.Evaluate(Ref(), "a", 3, null).Known);
        Assert.Null(NativeCraftingRecipeKnowledge.Evaluate(Ref(), "a", 3, [learned[0], learned[0]]).Known);
    }

    [Fact]
    public void ConcurrentStagesBecomeReadyIndependently()
    {
        NativeCraftingRecipeStage[] stages = [new("refine", []), new("shape", []),
            new("assemble", ["refine", "shape"])];
        Assert.Equal(new[] { "refine", "shape" }, NativeCraftingRecipeStages.Ready(stages, []).Ready);
        Assert.Equal("shape", Assert.Single(NativeCraftingRecipeStages.Ready(stages, ["refine"]).Ready));
        Assert.Equal("assemble", Assert.Single(NativeCraftingRecipeStages.Ready(stages, ["refine", "shape"]).Ready));
        Assert.False(NativeCraftingRecipeStages.Ready(stages, ["assemble"]).Resolved);
        Assert.False(NativeCraftingRecipeStages.Ready(
            [new("a", ["b"]), new("b", ["a"])], []).Resolved);
    }

    [Fact]
    public void InterruptedWorkCanResumeWithoutAcceleratingElapsedDuration()
    {
        var target = new NativeCraftingWorkTarget(8, 10, true, true);
        var first = NativeCraftingRecipeStages.Advance(target, new(0, 0), 3, 3, [3, 3]);
        Assert.Equal(new NativeCraftingWorkAmount(6, 3), first.Amount);
        var interrupted = NativeCraftingRecipeStages.Advance(target, first.Amount!, 4, 0, []);
        Assert.Equal(new NativeCraftingWorkAmount(6, 7), interrupted.Amount);
        var resumed = NativeCraftingRecipeStages.Advance(target, interrupted.Amount!, 3, 2, [2]);
        Assert.True(resumed.TargetsMet);
        Assert.Equal(new NativeCraftingWorkAmount(8, 10), resumed.Amount);
    }

    [Fact]
    public void AttendanceAndCombinedLaborAreExplicitPolicies()
    {
        var target = new NativeCraftingWorkTarget(5, 5);
        Assert.False(NativeCraftingRecipeStages.Advance(target, new(0, 0), 3, 3, [2, 2]).Resolved);
        Assert.False(NativeCraftingRecipeStages.Advance(target, new(0, 0), 3, 1, [2]).Resolved);
        var result = NativeCraftingRecipeStages.Advance(target, new(0, 0), 5, 2, [2]);
        Assert.Equal(new NativeCraftingWorkAmount(2, 2), result.Amount);
        Assert.False(result.TargetsMet);
    }
}
