using System.Text.Json;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCraftingRecipeDefinitionTests
{
    private static NativeCraftingRecipeDefinitionPolicy Policy()
    {
        var descriptor = new NativeCraftingProcedureDescriptor("manufacturing", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            new HashSet<string>(), new HashSet<string> { "stages", "products" },
            new HashSet<string> { "crafter" }, new HashSet<string> { "roll" },
            new HashSet<string>(), new HashSet<string>(), []);
        return new(descriptor,
            checkMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
                ["skill"] = [new("skill", JsonValueKind.String, true)]
            },
            retryMechanics: new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
                ["requires-new-material"] = []
            });
    }

    [Fact]
    public void StageDefinitionPolicyRejectsUnsupportedMechanicsAndInvalidGraph()
    {
        var policy = Policy();
        var check = new NativeCraftingRecipeCheckDefinition("check", "roll", "crafter",
            new("skill", new Dictionary<string, JsonElement> { ["skill"] = JsonSerializer.SerializeToElement("history") }));
        NativeCraftingRecipeStageDefinition[] stages = [
            new("first", [], Checks: [check], Retry: new("requires-new-material")),
            new("last", ["first"])
        ];
        var encoded = NativeCraftingRecipeDefinitionCodec.Encode(stages);
        var resolved = NativeCraftingRecipeParameters.Resolve(
            new Dictionary<string, JsonElement> { ["stages"] = encoded }, null,
            [policy.StageRule("stages", true)]);
        Assert.True(resolved.Resolved);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(
            resolved.Values["stages"], out var decoded));
        Assert.Equal("requires-new-material", decoded![0].Retry!.Key);
        Assert.False(policy.ValidateStages([stages[0] with { Dependencies = ["last"] }, stages[1]]));
        Assert.False(policy.ValidateStages([stages[0] with { Retry = new("invented") }]));
        Assert.False(policy.ValidateChecks([check with { InputKey = "unsupported" }]));
        Assert.False(policy.ValidateChecks([check with { ParticipantRole = "unsupported" }]));
    }

    [Theory]
    [InlineData("""[{"id":"stage","dependencies":[],"script":"execute"}]""")]
    [InlineData("""[{"id":"stage","id":"other","dependencies":[]}]""")]
    [InlineData("""[{"id":"stage"}]""")]
    public void TypedAuthoredStageDataRejectsUnknownDuplicateAndMissingFields(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.False(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeStageDefinition[]>(
            document.RootElement, out _));
    }
}
