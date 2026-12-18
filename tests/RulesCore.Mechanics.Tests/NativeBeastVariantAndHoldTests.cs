using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBeastVariantAndHoldTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(directory.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    [Theory]
    [InlineData("ape", "Boulder Toss")]
    [InlineData("hyena", "Rampage")]
    [InlineData("rat", "Pack Tactics")]
    [InlineData("seahorse", "Quick Bubble Dash")]
    [InlineData("constrictor-snake", "Multiattack")]
    [InlineData("crocodile", "Tail Sweep")]
    public void GiantPresetChangesLevelAndSizeIndependently(string species, string unlock)
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        string id = "monster." + species;
        var giant = Assert.Single(p.ListLevelPresets(id), x => x.Id == "giant-" + species);
        var low = p.ProjectAtLevel(id, 1, sizeOverride: giant.SizeId);
        var high = p.ProjectAtLevel(id, giant.TotalLevel);
        Assert.DoesNotContain(low.ReferenceTraits!, t => t.Name == unlock);
        Assert.Contains(high.ReferenceTraits!, t => t.Name == unlock);
        Assert.False(Catalog.Value.TryGetById("monster.giant-" + species, out _));
    }

    [Fact]
    public void VariantsKeepTheirActionChoices()
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        var ape = p.ProjectAtLevel("monster.ape", 7);
        Assert.Contains(ape.NaturalAttackProfiles!, a => a.ProfileId == "rock" && a.NormalRangeFeet == 25);
        Assert.Contains(ape.ReferenceTraits!, a => a.Name == "Boulder Toss" &&
            a.Description.Contains("same rechargeable use as Rock"));
        Assert.Contains(ape.ReferenceTraits!, a => a.Name == "Leap" && a.Description.StartsWith("Bonus Action"));
        var hyena = p.ProjectAtLevel("monster.hyena", 5);
        Assert.Contains(hyena.ReferenceTraits!, a => a.Name == "Pack Tactics");
        Assert.Contains(hyena.ReferenceTraits!, a => a.Name == "Rampage");
        var rat = p.ProjectAtLevel("monster.rat", 3);
        Assert.Contains(rat.ReferenceTraits!, a => a.Name == "Agile");
        var ordinarySeahorse = p.ProjectAtLevel("monster.seahorse", 1);
        Assert.Empty(ordinarySeahorse.NaturalAttackProfiles ?? []);
        var seahorse = p.ProjectAtLevel("monster.seahorse", 4);
        Assert.Equal("ram", Assert.Single(seahorse.NaturalAttackProfiles!).ProfileId);
        Assert.Contains(seahorse.ReferenceTraits!, a => a.Name == "Bubble Dash" &&
            a.Description.StartsWith("Action") && a.Description.Contains("once per turn"));
        Assert.Contains(seahorse.ReferenceTraits!, a => a.Name == "Quick Bubble Dash" &&
            a.Description.Contains("Bonus Action") && a.Description.Contains("same once-per-turn limit"));
    }

    private sealed class Authority : INativeGrappleAuthority
    {
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest c) => true;
    }

    [Fact]
    public void ExistingGrappleCanOccupyTwoClawsAndReleasesOnlyTheSelectedOne()
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        var beast = p.ProjectAtLevel("monster.giant-crab", 3);
        var claws = beast.NaturalAttackProfiles!.Select(a => a.FunctionalAnatomyId).ToHashSet();
        Assert.True(claws.SetEquals(["left-claw", "right-claw"]));
        var left = new NativeGrappleHold("left", "crab", "first", "left-claw");
        var right = new NativeGrappleHold("right", "crab", "second", "right-claw");
        var state = new NativeGrappleState("scene", 0, [left]);
        Assert.False(NativeGrappleResolution.CanOccupy(state, right with { LimbId = left.LimbId }));
        Assert.True(NativeGrappleResolution.CanOccupy(state, right));
        state = state with { Holds = [left, right] };
        var authority = new Authority();
        var a = NativeCombatActivityResolution.Initialize("scene", "crab", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, "scene", "crab",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var result = NativeGrappleResolution.Plan(state, a, new("release", state.Revision, a.Revision,
            "crab", "first", "rule.grapple-procedure", NativeGrappleOperation.Release, left.Id), authority);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(right, Assert.Single(result.State!.Holds));
        Assert.Equal(new NativeGrappleConditionChange("first", "condition.grappled", left.Id, false), Assert.Single(result.Conditions!));
        Assert.True(NativeGrappleResolution.CanOccupy(result.State, left));
    }

    [Fact]
    public void TailRestrictionRefersToActualJawHoldAndStingerRemainsSeparate()
    {
        var p = new NativeCreatureProjector(Catalog.Value);
        var rex = p.ProjectAtLevel("monster.tyrannosaurus-rex", 12);
        Assert.Contains("currently held in the tyrannosaurus’s jaw", Assert.Single(rex.ReferenceTraits!,
            t => t.Name == "Tail Sweep").Description);
        var scorpion = p.ProjectAtLevel("monster.giant-scorpion", 7);
        var sting = Assert.Single(scorpion.NaturalAttackProfiles!, x => x.ProfileId == "sting");
        Assert.Equal("stinger", sting.FunctionalAnatomyId);
        Assert.Contains(sting.DamageDice, x => x.DamageTypeId == "poison");
    }
}
