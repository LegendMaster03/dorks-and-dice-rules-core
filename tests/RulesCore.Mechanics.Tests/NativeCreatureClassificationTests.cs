using System.Text.Json;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCreatureClassificationTests
{
    private const string Beast = "creature-type.beast";
    private const string Monstrosity = "creature-type.monstrosity";
    private const string Vermin = "creature-type.vermin";
    private const string Giant = "creature-type.giant";
    private const string Humanoid = "creature-type.humanoid";
    private static readonly IReadOnlySet<string> Taxonomy =
        new HashSet<string>([Beast, Monstrosity, Vermin, Giant, Humanoid], StringComparer.Ordinal);

    private static NativeCreatureCharacteristicKey Key(string id) =>
        new(NativeCreatureClassification.Section, id);
    private static NativeCreatureCharacteristic Member(string id) =>
        new(Key(id), JsonSerializer.SerializeToElement(true));
    private static NativeCreatureDefinitionFragment Family(string id, string[] parents, params string[] types) =>
        new(id, NativeCreatureDefinitionLayer.Family, parents, types.Select(Member).ToArray());
    private static NativeCreatureDefinitionFragment Creature(string[] parents, params string[] types) =>
        new("creature", NativeCreatureDefinitionLayer.Creature, parents, types.Select(Member).ToArray());
    private static NativeCreatureClassificationResult Resolve(params NativeCreatureDefinitionFragment[] definitions) =>
        NativeCreatureClassification.Resolve(definitions, "creature", Taxonomy);

    [Fact]
    public void MultipleClassificationsAreASetWithoutATwoTypeLimit()
    {
        var result = Resolve(Family("a", [], Beast, Monstrosity),
            Family("b", [], Vermin), Creature(["b", "a"], Beast));
        Assert.True(result.Resolved);
        Assert.Equal(new[] { Beast, Monstrosity, Vermin }, result.Memberships.Select(m => m.TypeId));
        Assert.Equal(new[] { "creature" }, result.Memberships.Single(m => m.TypeId == Beast).SourceIds);
    }

    [Fact]
    public void MembershipDiamondDeduplicatesAndPeerProvenanceIsRetained()
    {
        var result = Resolve(Family("a", [], Beast), Family("b", ["a"]),
            Family("c", ["a"]), Family("d", [], Beast), Creature(["b", "c", "d"]));
        Assert.True(result.Resolved);
        Assert.Equal(new[] { "a", "d" }, Assert.Single(result.Memberships).SourceIds);
    }

    [Fact]
    public void RemovalAndReplacementAreBranchLocal()
    {
        var a = Family("a", [], Beast, Monstrosity);
        var b = Family("b", ["a"], Vermin) with { Remove = [Key(Beast)] };
        var c = Family("c", ["a"]);
        var inherited = Resolve(a, b, c, Creature(["b", "c"]));
        Assert.True(inherited.Resolved);
        Assert.Equal(new[] { Beast, Monstrosity, Vermin }, inherited.Memberships.Select(m => m.TypeId));
        var removed = Resolve(a, b, c, Creature(["b", "c"]) with { Remove = [Key(Beast)] });
        Assert.True(removed.Resolved);
        Assert.Equal(new[] { Monstrosity, Vermin }, removed.Memberships.Select(m => m.TypeId));
        var replaced = Resolve(a, b, c, Creature(["b", "c"], Giant) with
        { ClearSections = [NativeCreatureClassification.Section] });
        Assert.True(replaced.Resolved);
        Assert.Equal(Giant, Assert.Single(replaced.Memberships).TypeId);
    }

    [Fact]
    public void NoAutomaticParentTypeClassification()
    {
        var result = Resolve(Creature([], Giant));
        Assert.True(result.Resolved);
        Assert.Equal(Giant, Assert.Single(result.Memberships).TypeId);
        var both = Resolve(Creature([], Giant, Humanoid));
        Assert.True(both.Resolved);
        Assert.Equal(2, both.Memberships.Count);
    }

    [Fact]
    public void ClassificationPassDoesNotComposeUnrelatedStatistics()
    {
        var stat = new NativeCreatureCharacteristic(new("abilityScores", "strength"),
            JsonSerializer.SerializeToElement(10));
        var a = Family("a", [], Beast) with { Characteristics = [Member(Beast), stat] };
        var b = Family("b", [], Monstrosity) with
        { Characteristics = [Member(Monstrosity), stat with { Value = JsonSerializer.SerializeToElement(20) }] };
        var result = Resolve(a, b, Creature(["a", "b"]));
        Assert.True(result.Resolved);
        Assert.Equal(2, result.Memberships.Count);
    }

    [Fact]
    public void RejectsInvalidReferencesAndDeclarations()
    {
        Assert.False(Resolve(Creature([], "creature-type.unknown")).Resolved);
        Assert.False(Resolve(Creature([], Beast, Beast)).Resolved);
        Assert.False(Resolve(Creature([], Beast) with { Remove = [Key(Beast)] }).Resolved);
        Assert.False(Resolve(Creature(["missing"], Beast)).Resolved);
        Assert.False(Resolve(Family("a", ["b"]), Family("b", ["a"]), Creature(["a"])).Resolved);
        Assert.False(Resolve(Creature([]) with
        { Characteristics = [new(Key(Beast), JsonSerializer.SerializeToElement(false))] }).Resolved);
        var type = new NativeCreatureDefinitionFragment(Beast, NativeCreatureDefinitionLayer.Type,
            [], []);
        Assert.False(Resolve(type, Creature([Beast])).Resolved);
    }

    [Fact]
    public void EmptyAuthoredMembershipDoesNotInventAType()
    {
        var result = Resolve(Creature([]));
        Assert.True(result.Resolved);
        Assert.Empty(result.Memberships);
    }
}
