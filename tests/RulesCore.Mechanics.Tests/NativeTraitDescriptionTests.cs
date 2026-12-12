using System.Text.Json;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeTraitDescriptionTests
{
    private static JsonElement Json(string value) =>
        JsonSerializer.Deserialize<JsonElement>(value);

    private const string Resistance =
        "You have {mechanics.damageResistance.percent}% resistance to {parameters.damageType} damage.";

    [Theory]
    [InlineData(50, "fire")]
    [InlineData(25, "cold")]
    [InlineData(100, "poison")]
    public void DescriptionReflectsTheSuppliedEffectiveOccurrence(int percent, string type)
    {
        var mechanics = JsonSerializer.SerializeToElement(new
        {
            damageResistance = new { percent }
        });
        var parameters = new Dictionary<string, JsonElement>
        {
            ["damageType"] = JsonSerializer.SerializeToElement(type)
        };
        var result = NativeTraitDescription.Render(Resistance, mechanics, parameters);
        Assert.True(result.IsResolved);
        Assert.Equal($"You have {percent}% resistance to {type} damage.", result.Text);
        Assert.Empty(result.UnresolvedPaths);
    }

    [Fact]
    public void SameRendererWorksForNonOriginTraits()
    {
        var mechanics = Json("""{"spatialEffect":{"kind":"push","feet":10}}""");
        var result = NativeTraitDescription.Render(
            "Move the target up to {mechanics.spatialEffect.feet} ft away.", mechanics);
        Assert.True(result.IsResolved);
        Assert.Equal("Move the target up to 10 ft away.", result.Text);
    }

    [Fact]
    public void MissingOrNonScalarValuesAreUnresolved()
    {
        var result = NativeTraitDescription.Render(Resistance, Json("""{"damageResistance":{"percent":50}}"""));
        Assert.True(result.ValidTemplate);
        Assert.False(result.IsResolved);
        Assert.Null(result.Text);
        Assert.Equal(new[] { "parameters.damageType" }, result.UnresolvedPaths);
        var objectValue = NativeTraitDescription.Render("{mechanics.damageResistance}",
            Json("""{"damageResistance":{"percent":50}}"""));
        Assert.False(objectValue.IsResolved);
    }

    [Theory]
    [InlineData("{mechanics.damageResistance.percent + 5}")]
    [InlineData("{damageType}")]
    [InlineData("{mechanics..percent}")]
    [InlineData("{parameters.damageType")]
    [InlineData("unmatched }")]
    public void InvalidTemplateDoesNotExecute(string template)
    {
        var result = NativeTraitDescription.Render(template, Json("{}"));
        Assert.False(result.ValidTemplate);
        Assert.Null(result.Text);
    }

    [Fact]
    public void SubstitutionsAreNotEvaluatedRecursively()
    {
        var result = NativeTraitDescription.Render("{parameters.name}", Json("{}"),
            new Dictionary<string, JsonElement> { ["name"] = Json("\"{mechanics.secret}\"") });
        Assert.True(result.IsResolved);
        Assert.Equal("{mechanics.secret}", result.Text);
    }

    [Fact]
    public void LiteralDescriptionRemainsUnchanged()
    {
        var result = NativeTraitDescription.Render("A fixed description.", Json("{}"));
        Assert.True(result.IsResolved);
        Assert.Equal("A fixed description.", result.Text);
    }
}
