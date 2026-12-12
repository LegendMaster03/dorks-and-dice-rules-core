using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeOriginTraitPresentationTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native",
                    "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog missing.");
    }

    [Theory]
    [InlineData("ancestry.dragonborn.red", "fire", "line", 30)]
    [InlineData("ancestry.dragonborn.white", "cold", "line", 30)]
    public void FreshEvaluatedOffersAndGrantsRenderTheirOwnConfiguredValues(
        string ancestry, string type, string shape, int length)
    {
        var catalog = Catalog();
        var result = new NativeOriginConstructionEngine(catalog).Evaluate(
            new(new NativeOriginProposal("trait-presentation", NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"), [], [], [], SelectedAncestryId: ancestry),
                AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);
        var before = JsonSerializer.Serialize(result);
        var presentation = NativeOriginTraitPresentation.Project(result);
        Assert.NotNull(presentation.Manifested);
        var offer = Assert.Single(presentation.Offers, entry => entry.TraitId == "trait.damage-type-resistance");
        Assert.Equal($"You have 50% resistance to {type} damage.", offer.DescriptionPresentation!.Text);
        var grant = Assert.Single(presentation.Manifested.Current, entry => entry.TraitId == offer.TraitId);
        Assert.Equal(offer.DescriptionPresentation.Text, grant.DescriptionPresentation!.Text);
        Assert.Contains(result.Profile!.Current.InherentGrants, item => item.Id == grant.OccurrenceId);
        var breath = Assert.Single(presentation.Manifested.Current, entry => entry.TraitId == "trait.breath-weapon");
        Assert.True(breath.DescriptionPresentation!.IsResolved);
        Assert.Contains($"{shape} ({length} feet in length)", breath.DescriptionPresentation.Text!);
        Assert.Contains($"deals {type} damage", breath.DescriptionPresentation.Text!);
        Assert.Equal(before, JsonSerializer.Serialize(result));
    }

    [Fact]
    public void AlternateStrikeDescriptionUsesParentAndNestedEffectiveFields()
    {
        var effect = JsonSerializer.Deserialize<JsonElement>("""
            {"description":"Parent effect: {extraDamage.dice}.",
             "extraDamage":{"dice":"2d6"},
             "speedReduction":{"feet":15},
             "alternateStrikeMode":{
               "description":"The {extraDamage.dice} rider replaces {speedReduction.feet} feet of reduction; on failure set Speed to {alternateStrikeMode.onFailedSave.speedSetFeet}.",
               "onFailedSave":{"speedSetFeet":0}}}
            """);
        var result = NativeTraitPresentation.DescribeAlternateStrikeMode(effect);
        Assert.NotNull(result);
        Assert.True(result.IsResolved);
        Assert.Equal("The 2d6 rider replaces 15 feet of reduction; on failure set Speed to 0.", result.Text);
        Assert.False(NativeTraitPresentation.Describe(effect)!.Text!.Contains("Speed", StringComparison.Ordinal));
    }

    [Fact]
    public void BoundBreathValuesCannotOverwriteAlreadyPopulatedEffectiveFields()
    {
        var effect = JsonSerializer.Deserialize<JsonElement>("""
            {"description":"{damage.type} damage in a {area.lengthFeet}-foot {area.shape}.",
             "damage":{"type":"cold","typeFrom":"damageType"},
             "area":{"shape":"cone","lengthFeet":20},"areaFrom":"area"}
            """);
        var parameters = new Dictionary<string, JsonElement>
        {
            ["damageType"] = JsonSerializer.SerializeToElement("fire"),
            ["area"] = JsonSerializer.Deserialize<JsonElement>("""{"shape":"line","lengthFeet":30}""")
        };
        var result = NativeTraitPresentation.Describe(effect, parameters);
        Assert.NotNull(result);
        Assert.Equal("cold damage in a 20-foot cone.", result.Text);
        var absent = JsonSerializer.Deserialize<JsonElement>("""
            {"description":"{damage.type} damage in a {area.lengthFeet}-foot {area.shape}.",
             "damage":{"typeFrom":"damageType"},"areaFrom":"area"}
            """);
        var unresolved = NativeTraitPresentation.Describe(absent);
        Assert.NotNull(unresolved);
        Assert.False(unresolved.IsResolved);
        Assert.Null(unresolved.Text);
        Assert.Equal(new[] { "damage.type", "area.lengthFeet", "area.shape" }, unresolved.UnresolvedPaths);
    }
}
