using System.Text.Json;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCreatureDefinitionCompositionTests
{
    private static readonly NativeCreatureCharacteristicKey Darkvision = new("senses", "sense.darkvision");
    private static readonly NativeCreatureCharacteristicKey Walk = new("movementSpeeds", "walk");
    private static readonly NativeCreatureCharacteristicKey Fly = new("movementSpeeds", "fly");
    private static readonly NativeCreatureCharacteristicKey Swim = new("movementSpeeds", "swim");

    private static NativeCreatureCharacteristic Value(NativeCreatureCharacteristicKey key, int? value) =>
        new(key, JsonSerializer.SerializeToElement(value));

    private static NativeCreatureDefinitionFragment Family(string id, string[] parents,
        NativeCreatureCharacteristic[] values, NativeCreatureCharacteristicKey[]? remove = null,
        string[]? clear = null) => new(id, NativeCreatureDefinitionLayer.Family, parents, values, remove, clear);
    private static NativeCreatureDefinitionFragment Creature(string[] parents,
        NativeCreatureCharacteristic[] values, NativeCreatureCharacteristicKey[]? remove = null,
        string[]? clear = null) => new("creature", NativeCreatureDefinitionLayer.Creature, parents, values, remove, clear);
    private static NativeCreatureCompositionResult Resolve(params NativeCreatureDefinitionFragment[] definitions) =>
        NativeCreatureDefinitionComposition.Resolve(definitions, "creature");

    [Fact]
    public void DiamondDeduplicatesOneSource()
    {
        var result = Resolve(Family("a", [], [Value(Darkvision, 60)]),
            Family("b", ["a"], []), Family("c", ["a"], []), Creature(["b", "c"], []));
        Assert.True(result.Resolved);
        var sense = Assert.Single(result.Values);
        Assert.Equal(60, sense.Candidate.Value.GetInt32());
        Assert.Equal(new[] { "a" }, sense.Candidate.SourceIds);
    }

    [Fact]
    public void RemovalIsBranchLocalAndFinalRemovalExcludesBothPaths()
    {
        var a = Family("a", [], [Value(Darkvision, 60)]);
        var b = Family("b", ["a"], [], [Darkvision]);
        var c = Family("c", ["a"], []);
        var result = Resolve(a, b, c, Creature(["b", "c"], []));
        Assert.True(result.Resolved);
        Assert.Equal(60, Assert.Single(result.Values).Candidate.Value.GetInt32());
        var bothRemoved = Resolve(a, b, c with { Remove = [Darkvision] }, Creature(["b", "c"], []));
        Assert.True(bothRemoved.Resolved);
        Assert.Empty(bothRemoved.Values);
        var finalRemoved = Resolve(a, b, c, Creature(["c", "b"], [], [Darkvision]));
        Assert.True(finalRemoved.Resolved);
        Assert.Empty(finalRemoved.Values);
    }

    [Fact]
    public void ReplacementIsBranchLocalAndPeerConflictRequiresResolution()
    {
        var a = Family("a", [], [Value(Darkvision, 60)]);
        var b = Family("b", ["a"], [Value(Darkvision, 90)]);
        var c = Family("c", ["a"], []);
        foreach (var parents in new[] { new[] { "b", "c" }, new[] { "c", "b" } })
        {
            var result = Resolve(a, b, c, Creature(parents, []));
            Assert.False(result.Resolved);
            var conflict = Assert.Single(result.Conflicts);
            Assert.Equal(Darkvision, conflict.Identity);
            Assert.Equal(new[] { 90, 60 }, conflict.Candidates.Select(x => x.Value.GetInt32()));
            var fixedResult = Resolve(a, b, c, Creature(parents, [Value(Darkvision, 120)]));
            Assert.True(fixedResult.Resolved);
            Assert.Equal(120, Assert.Single(fixedResult.Values).Candidate.Value.GetInt32());
        }
    }

    [Fact]
    public void EquivalentIndependentValuesRetainBothSources()
    {
        var result = Resolve(Family("a", [], [Value(Darkvision, 60)]),
            Family("b", [], [Value(Darkvision, 60)]), Creature(["b", "a"], []));
        Assert.True(result.Resolved);
        Assert.Equal(new[] { "a", "b" }, Assert.Single(result.Values).Candidate.SourceIds);
    }

    [Fact]
    public void MovementModesAreOptionalAndComposeIndividually()
    {
        var result = Resolve(Family("a", [], [Value(Fly, 60), Value(Swim, 20)]),
            Creature(["a"], [Value(Fly, 40)]));
        Assert.True(result.Resolved);
        Assert.Equal(2, result.Values.Count);
        Assert.DoesNotContain(result.Values, v => v.Identity == Walk);
        Assert.Equal(40, result.Values.Single(v => v.Identity == Fly).Candidate.Value.GetInt32());
        Assert.Equal(20, result.Values.Single(v => v.Identity == Swim).Candidate.Value.GetInt32());
        var none = Resolve(Creature([], []));
        Assert.True(none.Resolved);
        Assert.Empty(none.Values);
    }

    [Fact]
    public void ClearIsBranchLocalAndAllowsLocalEntries()
    {
        var a = Family("a", [], [Value(Walk, 30), Value(Fly, 60)]);
        var b = Family("b", ["a"], [Value(Swim, 20)], clear: ["movementSpeeds"]);
        var branch = Resolve(a, b, Creature(["b"], []));
        Assert.True(branch.Resolved);
        Assert.Equal(Swim, Assert.Single(branch.Values).Identity);
        var result = Resolve(a, b, Creature(["a", "b"], []));
        Assert.True(result.Resolved);
        Assert.Equal(3, result.Values.Count);
    }

    [Fact]
    public void UnknownAndZeroAreDifferentFromRemoval()
    {
        var a = Family("a", [], [Value(Walk, 30), Value(Fly, 60), Value(Swim, 20)]);
        var result = Resolve(a, Creature(["a"], [Value(Walk, null), Value(Fly, 0)], [Swim]));
        Assert.True(result.Resolved);
        Assert.Equal(JsonValueKind.Null, result.Values.Single(v => v.Identity == Walk).Candidate.Value.ValueKind);
        Assert.Equal(0, result.Values.Single(v => v.Identity == Fly).Candidate.Value.GetInt32());
        Assert.DoesNotContain(result.Values, v => v.Identity == Swim);
    }

    [Fact]
    public void TypeDefaultsAreLowerPrecedenceButPeerTypesCanConflict()
    {
        var a = new NativeCreatureDefinitionFragment("type.a", NativeCreatureDefinitionLayer.Type,
            [], [Value(Walk, 20), Value(Fly, 60)]);
        var b = new NativeCreatureDefinitionFragment("type.b", NativeCreatureDefinitionLayer.Type,
            [], [Value(Walk, 30)]);
        var unresolved = Resolve(a, b, Creature(["type.a", "type.b"], []));
        Assert.False(unresolved.Resolved);
        Assert.Equal(Walk, Assert.Single(unresolved.Conflicts).Identity);
        var family = Family("family", ["type.a"], [Value(Walk, 40)]);
        var result = Resolve(a, b, family, Creature(["type.b", "family"], []));
        Assert.True(result.Resolved);
        Assert.Equal(40, result.Values.Single(v => v.Identity == Walk).Candidate.Value.GetInt32());
        Assert.Equal(60, result.Values.Single(v => v.Identity == Fly).Candidate.Value.GetInt32());
    }

    [Fact]
    public void FamilyPeerBranchesConflictEvenWhenOneRetainsTypeDefault()
    {
        var type = new NativeCreatureDefinitionFragment("type.a", NativeCreatureDefinitionLayer.Type,
            [], [Value(Darkvision, 60)]);
        var b = Family("b", ["type.a"], [Value(Darkvision, 90)]);
        var c = Family("c", ["type.a"], []);
        foreach (var parents in new[] { new[] { "b", "c" }, new[] { "c", "b" } })
        {
            var result = Resolve(type, b, c, Creature(parents, []));
            Assert.False(result.Resolved);
            var conflict = Assert.Single(result.Conflicts);
            Assert.Equal(Darkvision, conflict.Identity);
            Assert.Equal(new[] { 90, 60 }, conflict.Candidates.Select(x => x.Value.GetInt32()));
            var fixedResult = Resolve(type, b, c, Creature(parents, [Value(Darkvision, 120)]));
            Assert.True(fixedResult.Resolved);
            Assert.Equal(120, Assert.Single(fixedResult.Values).Candidate.Value.GetInt32());
        }
        var removed = Resolve(type, b, c with { Remove = [Darkvision] }, Creature(["b", "c"], []));
        Assert.True(removed.Resolved);
        Assert.Equal(90, Assert.Single(removed.Values).Candidate.Value.GetInt32());
    }

    [Fact]
    public void InheritedTypeDefaultDoesNotOutrankAnotherDirectType()
    {
        var a = new NativeCreatureDefinitionFragment("type.a", NativeCreatureDefinitionLayer.Type,
            [], [Value(Walk, 20)]);
        var b = new NativeCreatureDefinitionFragment("type.b", NativeCreatureDefinitionLayer.Type,
            [], [Value(Walk, 30)]);
        var family = Family("family", ["type.a"], []);
        var result = Resolve(a, b, family, Creature(["family", "type.b"], []));
        Assert.False(result.Resolved);
        Assert.Equal(Walk, Assert.Single(result.Conflicts).Identity);
    }

    [Fact]
    public void EqualPeerValuesRetainSourcesAcrossOriginalLayers()
    {
        var type = new NativeCreatureDefinitionFragment("type.a", NativeCreatureDefinitionLayer.Type,
            [], [Value(Walk, 20)]);
        var family = Family("a", ["type.a"], [Value(Walk, 20)]);
        var other = Family("b", ["type.a"], []);
        var result = Resolve(type, family, other, Creature(["a", "b"], []));
        Assert.True(result.Resolved);
        var candidate = Assert.Single(result.Values).Candidate;
        Assert.Equal(new[] { "a", "type.a" }, candidate.SourceIds);
        Assert.Equal(NativeCreatureDefinitionLayer.Family, candidate.Layer);
    }

    [Fact]
    public void GraphRejectsCyclesMissingParentsAndInvalidLayerEdges()
    {
        Assert.False(Resolve(Family("a", ["b"], []), Family("b", ["a"], []), Creature(["a"], [])).Resolved);
        Assert.False(Resolve(Creature(["missing"], [])).Resolved);
        Assert.False(Resolve(Family("a", ["creature"], []), Creature([], [])).Resolved);
        Assert.False(Resolve(Family("a", [], [Value(Walk, 10), Value(Walk, 20)]), Creature(["a"], [])).Resolved);
    }

    [Fact]
    public void IndependentOccurrencesWithEqualValuesDoNotCollapseAcrossKeys()
    {
        var a = new NativeCreatureCharacteristicKey("traitGrants", "grant.a");
        var b = new NativeCreatureCharacteristicKey("traitGrants", "grant.b");
        var result = Resolve(Family("a", [], [Value(a, 1)]),
            Family("b", [], [Value(b, 1)]), Creature(["a", "b"], []));
        Assert.True(result.Resolved);
        Assert.Equal(2, result.Values.Count);
    }
}
