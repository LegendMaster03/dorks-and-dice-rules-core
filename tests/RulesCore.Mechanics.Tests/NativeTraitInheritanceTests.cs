using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeTraitInheritanceTests
{
    private static readonly IReadOnlyDictionary<string, bool> NoFacts =
        new Dictionary<string, bool>();

    [Fact]
    public void DirectAndInheritedGrantsComposeWithoutDuplicatingDiamondRoutes()
    {
        var result = NativeTraitInheritance.Resolve(
            [new("root", [new("left"), new("right")]),
             new("left", [new("shared", 2)]),
             new("right", [new("shared", 2)]),
             new("shared", [])],
            [new("equipment.group", "group", [new("root")]),
             new("equipment.type", "type", [new("shared", 3)])],
            2, NoFacts);

        Assert.Equal("resolved", result.Status);
        var shared = Assert.Single(result.Traits.Where(t => t.TraitId == "shared"));
        Assert.Equal("available", shared.Status);
        Assert.Equal(2, shared.Routes.Count);
        Assert.Equal("available", Assert.Single(shared.Routes.Where(r => r.SourceId == "equipment.group")).Status);
        Assert.Equal("locked", Assert.Single(shared.Routes.Where(r => r.SourceId == "equipment.type")).Status);
    }

    [Fact]
    public void InheritedGatesAccumulateAndAreReevaluatedForTheCurrentConfiguration()
    {
        NativeTraitInheritanceDefinition[] definitions =
            [new("heavy", [new("leverage", 1, ["two-handed"])]),
             new("leverage", [new("sweep", 3)]), new("sweep", [])];
        NativeTraitGrantSource[] sources =
            [new("property", "item", [new("heavy", 2, ["relative-heavy"])])];

        NativeResolvedTrait Sweep(int? level, params (string, bool)[] facts) =>
            Assert.Single(NativeTraitInheritance.Resolve(definitions, sources, level,
                facts.ToDictionary(f => f.Item1, f => f.Item2)).Traits.Where(t => t.TraitId == "sweep"));

        var available = Sweep(3, ("relative-heavy", true), ("two-handed", true));
        Assert.Equal("available", available.Status);
        Assert.Equal(3, Assert.Single(available.Routes).RequiredTrainingLevel);
        Assert.Equal(new[] { "relative-heavy", "two-handed" }, available.Routes[0].RequiredFactIds.ToArray());
        Assert.Equal("locked", Sweep(2, ("relative-heavy", true), ("two-handed", true)).Status);
        Assert.Equal("inapplicable", Sweep(3, ("relative-heavy", false), ("two-handed", true)).Status);
        Assert.Equal("unresolved", Sweep(3, ("relative-heavy", true)).Status);
        Assert.Equal("unresolved", Sweep(null, ("relative-heavy", true), ("two-handed", true)).Status);
    }

    [Fact]
    public void AlternativeRoutesDoNotDiscardHigherUnconditionalUnlocks()
    {
        var result = NativeTraitInheritance.Resolve(
            [new("shared", [])],
            [new("property", "item", [new("shared", 2, ["heavy"])]),
             new("type", "type", [new("shared", 4)])],
            4, new Dictionary<string, bool> { ["heavy"] = false });
        var trait = Assert.Single(result.Traits);
        Assert.Equal("available", trait.Status);
        Assert.Equal(new[] { 2, 4 }, trait.Routes.Select(r => r.RequiredTrainingLevel).ToArray());
        Assert.Equal("inapplicable", trait.Routes[0].Status);
        Assert.Equal("available", trait.Routes[1].Status);
    }

    [Fact]
    public void RepeatedSourcePathDoesNotCreateAnotherEntitlement()
    {
        var source = new NativeTraitGrantSource("group", "group", [new("trait")]);
        var result = NativeTraitInheritance.Resolve([new("trait", [])], [source, source], null, NoFacts);
        var trait = Assert.Single(result.Traits);
        Assert.Single(trait.Routes);
        Assert.Equal("available", trait.Status);
    }

    [Fact]
    public void RepeatedEdgesPreserveDistinctQualificationGatesAndSourceLoss()
    {
        NativeTraitInheritanceDefinition[] definitions =
            [new("root", [new("shared", 1, ["fact-a"]), new("shared", 2, ["fact-b"]),
                new("shared", 1, ["fact-a"])]), new("shared", [])];
        var nested = new NativeTraitGrantSource("group", "group", [new("root")]);
        var direct = new NativeTraitGrantSource("type", "type", [new("shared", 1)]);
        var facts = new Dictionary<string, bool> { ["fact-a"] = false, ["fact-b"] = true };

        NativeResolvedTrait Shared(params NativeTraitGrantSource[] sources) =>
            Assert.Single(NativeTraitInheritance.Resolve(definitions, sources, 2, facts)
                .Traits.Where(t => t.TraitId == "shared"));

        var both = Shared(nested, direct);
        Assert.Equal("available", both.Status);
        Assert.Equal(3, both.Routes.Count);
        Assert.Equal(2, Shared(nested).Routes.Count);
        Assert.Equal("available", Shared(nested).Status);
        Assert.Single(Shared(direct).Routes);
        Assert.Equal("available", Shared(direct).Status);
    }

    [Fact]
    public void UnknownReferencesAndCyclesFailWithoutPartialResults()
    {
        var unknown = NativeTraitInheritance.Resolve(
            [new("a", [new("missing")])], [], 1, NoFacts);
        Assert.Equal("unresolved", unknown.Status);
        Assert.Empty(unknown.Traits);
        Assert.Equal("invalid-trait-grant", Assert.Single(unknown.Issues).Code);

        var cycle = NativeTraitInheritance.Resolve(
            [new("a", [new("b")]), new("b", [new("a")]), new("valid", [])],
            [new("type", "type", [new("valid")])], 1, NoFacts);
        Assert.Equal("unresolved", cycle.Status);
        Assert.Empty(cycle.Traits);
        Assert.Equal("cyclic-trait-inheritance", Assert.Single(cycle.Issues).Code);
    }

    [Fact]
    public void NegativeTrainingRequirementsAreInvalidRatherThanOrdinaryAvailability()
    {
        var result = NativeTraitInheritance.Resolve(
            [new("trait", [])], [new("type", "type", [new("trait", -1)])], 0, NoFacts);
        Assert.Equal("unresolved", result.Status);
        Assert.Empty(result.Traits);
    }
}
