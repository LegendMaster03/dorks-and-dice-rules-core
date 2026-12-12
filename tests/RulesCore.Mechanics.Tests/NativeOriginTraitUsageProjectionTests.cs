using System.Text.Json;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeOriginTraitUsageProjectionTests
{
    private static NativeRuleEntity Entity(string id, string kind, string json) =>
        new("first-party-001", id, id, kind, "native/arbitrary.json",
            JsonSerializer.Deserialize<JsonElement>(json));

    [Fact]
    public void SameDefinitionHasDistinctOwnerPayloadsWithoutChangingMechanics()
    {
        var definition = Entity("trait.example", "trait", """
            {"id":"trait.example","kind":"trait","name":"Example",
             "description":"Generic description","movementMode":"climb","speedFeet":15}
            """);
        var rule = Entity("rule.creature-origination", "rule", """
            {"biologicalTransmission":{"genes":{"trait.example":{"id":"natural-example",
             "description":"Biological description"}}},
             "methodDefinitions":[{"id":"construct-assembly","traitUsages":{
             "trait.example":{"id":"installed-example","name":"Installed Example"}}}]}
            """);

        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(rule, definition, out var biological));
        Assert.True(NativeTraitDefinitionCatalog.TryReadConstructPayload(rule, definition, true, out var operational));
        Assert.True(NativeTraitDefinitionCatalog.TryReadConstructPayload(rule, definition, false, out var installed));
        Assert.Equal("natural-example", biological.GetProperty("id").GetString());
        Assert.Equal("Biological description", biological.GetProperty("description").GetString());
        Assert.Equal("installed-example", operational.GetProperty("id").GetString());
        Assert.Equal("Installed Example", operational.GetProperty("name").GetString());
        Assert.Equal(15, biological.GetProperty("speedFeet").GetInt32());
        Assert.Equal(15, operational.GetProperty("speedFeet").GetInt32());
        Assert.True(operational.GetProperty("requiresOperationalComponent").GetBoolean());
        Assert.False(installed.TryGetProperty("requiresOperationalComponent", out _));
        Assert.False(biological.TryGetProperty("requiresOperationalComponent", out _));
        Assert.False(definition.Definition.TryGetProperty("requiresOperationalComponent", out _));
        Assert.False(definition.Definition.TryGetProperty("trait", out _));
    }

    [Fact]
    public void ContextualBindingsAndChoiceTimingRemainSeparateFromDefinition()
    {
        var definition = Entity("trait.example", "trait", """
            {"id":"trait.example","kind":"trait","name":"Example",
             "damageResistance":{"percent":50,"damageTypeFrom":"damageType"},
             "abilityChoice":{"from":["strength","constitution"],"perCharacter":true}}
            """);
        var rule = Entity("rule.creature-origination", "rule", """
            {"biologicalTransmission":{"genes":{"trait.example":{"id":"local",
             "abilityChoiceWhen":"source-selection",
             "originBindings":{"damageType":{"lookup":"nearest","sourceField":"damageType"}},
             "originComposition":{"recombinableParameters":["damageType"]}}}}}
            """);

        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(rule, definition, out var payload));
        Assert.Equal("damageType", payload.GetProperty("damageResistance").GetProperty("damageTypeFrom").GetString());
        Assert.Equal("nearest", payload.GetProperty("originBindings").GetProperty("damageType").GetProperty("lookup").GetString());
        Assert.Equal("source-selection", payload.GetProperty("abilityChoice").GetProperty("when").GetString());
        Assert.False(payload.TryGetProperty("originComposition", out _));
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalUsage(rule, definition.Id, out var usage));
        Assert.Equal("damageType", usage.GetProperty("originComposition").GetProperty("recombinableParameters")[0].GetString());
        Assert.False(definition.Definition.TryGetProperty("originBindings", out _));
        Assert.False(definition.Definition.GetProperty("abilityChoice").TryGetProperty("when", out _));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"biologicalTransmission\":{\"genes\":{\"trait.example\":{\"id\":\"local\",\"speedFeet\":999}}}}")]
    [InlineData("{\"biologicalTransmission\":{\"genes\":{\"trait.example\":{\"id\":\"local\",\"originBindings\":[]}}}}")]
    public void MissingOrMalformedUsageDoesNotProject(string json)
    {
        var definition = Entity("trait.example", "trait", """
            {"id":"trait.example","kind":"trait","name":"Example","speedFeet":15}
            """);
        var rule = Entity("rule.creature-origination", "rule", json);
        Assert.False(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(rule, definition, out _));
    }
}
