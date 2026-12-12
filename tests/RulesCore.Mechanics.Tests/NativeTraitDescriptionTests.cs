using System.Text.Json;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeTraitDescriptionTests
{
    private static JsonElement Json(string value) =>
        JsonSerializer.Deserialize<JsonElement>(value);

    private const string Resistance =
        "You have {damageResistance.percent}% resistance to {damageResistance.damageType} damage.";

    [Theory]
    [InlineData(50, "fire")]
    [InlineData(25, "cold")]
    [InlineData(100, "poison")]
    public void DescriptionReflectsTheSuppliedEffectiveOccurrence(int percent, string type)
    {
        var mechanics = JsonSerializer.SerializeToElement(new
        {
            damageResistance = new { percent, damageType = type }
        });
        var result = NativeTraitDescription.Render(Resistance, mechanics);
        Assert.True(result.IsResolved);
        Assert.Equal($"You have {percent}% resistance to {type} damage.", result.Text);
        Assert.Empty(result.UnresolvedPaths);
    }

    [Fact]
    public void SameRendererWorksForNonOriginTraits()
    {
        var mechanics = Json("""{"spatialEffect":{"kind":"push","feet":10}}""");
        var result = NativeTraitDescription.Render(
            "Move the target up to {spatialEffect.feet} ft away.", mechanics);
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
        Assert.Equal(new[] { "damageResistance.damageType" }, result.UnresolvedPaths);
        var objectValue = NativeTraitDescription.Render("{damageResistance}",
            Json("""{"damageResistance":{"percent":50}}"""));
        Assert.False(objectValue.IsResolved);
    }

    [Theory]
    [InlineData("{damageResistance.percent + 5}")]
    [InlineData("{}")]
    [InlineData("{damageResistance..percent}")]
    [InlineData("{damageResistance.damageType")]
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
        var result = NativeTraitDescription.Render("{name}", Json("""{"name":"{secret}"}"""));
        Assert.True(result.IsResolved);
        Assert.Equal("{secret}", result.Text);
    }

    [Fact]
    public void LiteralDescriptionRemainsUnchanged()
    {
        var result = NativeTraitDescription.Render("A fixed description.", Json("{}"));
        Assert.True(result.IsResolved);
        Assert.Equal("A fixed description.", result.Text);
    }

    [Theory]
    [InlineData(50, "fire")]
    [InlineData(25, "cold")]
    public void ConfiguredResistancePresentationUsesEffectiveFieldPaths(int percent, string type)
    {
        var effective = JsonSerializer.SerializeToElement(new
        {
            description = Resistance,
            damageResistance = new { percent, damageTypeFrom = "damageType" }
        });
        var configured = new Dictionary<string, JsonElement>
        {
            ["damageType"] = JsonSerializer.SerializeToElement(type)
        };
        var result = NativeTraitPresentation.Describe(effective, configured);
        Assert.NotNull(result);
        Assert.True(result.IsResolved);
        Assert.Equal($"You have {percent}% resistance to {type} damage.", result.Text);
        Assert.False(effective.GetProperty("damageResistance").TryGetProperty("damageType", out _));
        Assert.Equal("damageType", effective.GetProperty("damageResistance").GetProperty("damageTypeFrom").GetString());

        var missing = NativeTraitPresentation.Describe(effective);
        Assert.NotNull(missing);
        Assert.False(missing.IsResolved);
        Assert.Equal(new[] { "damageResistance.damageType" }, missing.UnresolvedPaths);
    }

    [Fact]
    public void FixedEffectiveDamageTypeIsNotReplacedByParameters()
    {
        var effect = JsonSerializer.SerializeToElement(new
        {
            description = Resistance,
            damageResistance = new { percent = 40, damageType = "cold" }
        });
        var result = NativeTraitPresentation.Describe(effect,
            new Dictionary<string, JsonElement>
            {
                ["damageType"] = JsonSerializer.SerializeToElement("fire")
            });
        Assert.NotNull(result);
        Assert.Equal("You have 40% resistance to cold damage.", result.Text);
    }

    [Fact]
    public void LiteralDottedKeysAndArrayIndicesReadOnlyExistingFields()
    {
        var effect = Json("""
            {"skillBonuses":{"skill.listen":3},"damage":[{"percent":25},{"percent":40}]}
            """);
        var result = NativeTraitDescription.Render(
            """Gain +{skillBonuses["skill.listen"]}; {damage[1].percent}% resistance.""", effect);
        Assert.True(result.IsResolved);
        Assert.Equal("Gain +3; 40% resistance.", result.Text);
        var missing = NativeTraitDescription.Render("{damage[2].percent}", effect);
        Assert.True(missing.ValidTemplate);
        Assert.False(missing.IsResolved);
    }

    [Theory]
    [InlineData("{damage[-1].percent}")]
    [InlineData("{damage[1+1].percent}")]
    [InlineData("{damage[*].percent}")]
    [InlineData("{damage[index].percent}")]
    public void OnlyLiteralIndicesAreAccepted(string template)
    {
        Assert.False(NativeTraitDescription.Render(template, Json("{}")).ValidTemplate);
    }
}
