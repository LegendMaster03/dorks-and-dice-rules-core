using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeDragonProgressionTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var path = Path.Combine(dir.FullName, "data", "rulesets");
            if (Directory.Exists(Path.Combine(path, "first-party-001")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(path, "first-party-001"));
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Rules Core first-party content is required.");
    });

    [Theory]
    [InlineData("black", "line", "acid")]
    [InlineData("blue", "line", "lightning")]
    [InlineData("green", "line", "poison")]
    [InlineData("red", "line", "fire")]
    [InlineData("white", "line", "cold")]
    [InlineData("brass", "cone", "fire")]
    [InlineData("bronze", "cone", "lightning")]
    [InlineData("copper", "cone", "acid")]
    [InlineData("gold", "cone", "fire")]
    [InlineData("silver", "cone", "cold")]
    public void AllNativeLevelsComposeThroughExistingStatblockProjection(string species, string shape, string damage)
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        var id = "monster.dragon-" + species;
        Assert.Equal("unsupported", projector.ProjectAtLevel(id, 0).Status);
        Assert.Equal("unsupported", projector.ProjectAtLevel(id, 21).Status);
        int previousHp = 0;
        for (int level = 1; level <= 20; level++)
        {
            var p = projector.ProjectAtLevel(id, level);
            Assert.True(p.Status == "partial", string.Join("; ", p.Issues.Select(i => i.Code + ": " + i.Detail)));
            Assert.Equal(level, p.CreatureLevel);
            Assert.Equal("creature-type.dragon", p.CreatureTypeId);
            Assert.Null(p.ChallengeRating);
            Assert.Null(p.AdvancedComponents);
            Assert.Null(p.SourceCombat);
            var mature = (p.ReferenceTraits ?? []).Where(t => t.Id.StartsWith("trait.creature.dragon-")).ToArray();
            Assert.Equal(level >= 10 ? 3 : 0, mature.Length);
            Assert.Equal(level >= 11, p.NaturalAttackProfiles!.Any(a => a.ProfileId == "tail"));
            var hp = Assert.IsType<int>(p.Values["hit-points.maximum"].Value);
            Assert.True(hp >= previousHp);
            previousHp = hp;
            Assert.Equal(p.DefenseContributions!["natural-armor"],
                p.Values["ac.normal"].Value - p.Values["ac.touch"].Value);
            Assert.Equal(p.DefenseContributions["natural-armor"],
                p.Values["ac.flat-footed"].Value - p.Values["ac.touch-flat-footed"].Value);
            Assert.Equal(10 + p.DefenseContributions["size"], p.Values["ac.base"].Value);
            Assert.Equal(p.Values["combat.base-attack-bonus"].Value + p.Values["ability.strength.modifier"].Value,
                p.NaturalAttackAccuracy.Single(a => a.ProfileId == "claw").Modifier);
            var claw = p.NaturalAttackProfiles!.Single(a => a.ProfileId == "claw");
            Assert.Equal(level >= 11 ? 10m : 5m, claw.ReachFeet);
            Assert.Equal(p.Values["ability.strength.modifier"].Value, Assert.Single(claw.DamageDice).StaticModifier);
            Assert.Equal(level >= 3, p.Values.TryGetValue("movement.fly", out var fly) && fly.Value > 0);
            if (level == 1)
            {
                Assert.Empty(p.LevelAbilities!);
                Assert.Equal(15, hp);
                Assert.Equal(14, p.Values["ac.normal"].Value);
                continue;
            }
            var primary = p.LevelAbilities!.Single(a => a.Id == "primary-breath");
            Assert.Equal(damage, primary.DamageTypeId);
            Assert.Equal(shape, primary.Shape);
            Assert.Equal("not-integrated", primary.ExecutionStatus);
            Assert.Equal(1, primary.UsesPerEncounter);
            Assert.Equal(level >= 7 && shape == "line", primary.LingeringDamageDieFaces is not null);
            if (level >= 3 && shape == "cone")
            {
                var secondary = p.LevelAbilities!.Single(a => a.Id == "secondary-breath");
                Assert.Equal(primary.UsageGroupId, secondary.UsageGroupId);
                Assert.Null(secondary.DamageTypeId);
                Assert.Equal(level < 7 ? 1 : (int?)null, secondary.MaximumTargets);
                Assert.Null(primary.MaximumTargets);
                if (species == "bronze")
                {
                    Assert.Equal(level < 7 ? 5 : 10, secondary.PushFeet);
                    Assert.Null(secondary.Control);
                }
                else
                {
                    Assert.Null(secondary.PushFeet);
                    var control = Assert.IsType<NativeCreatureBreathControl>(secondary.Control);
                    var expected = species switch
                    {
                        "brass" => "sleep", "copper" => "slow", "gold" => "weaken", "silver" => "paralyze",
                        _ => throw new InvalidOperationException("Unexpected Metallic Dragon species.")
                    };
                    Assert.Equal(expected, control.Kind);
                    Assert.Equal(species == "brass" ? "will" : "fortitude", secondary.SaveId);
                }
            }
            else Assert.Single(p.LevelAbilities);
        }
        Assert.Equal(136, previousHp);
    }

    [Fact]
    public void AdvancedPreviewDoesNotChangeStandardAnatomyAndLegacyDoesNotScale()
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        const string id = "monster.dragon-red";
        var standard = projector.ProjectAtLevel(id, 11);
        var advanced = projector.ProjectAtLevel(id, 11, includeAdvanced: true);
        var impaired = projector.ProjectAtLevel(id, 11, includeAdvanced: true, impairedComponent: "wings");
        Assert.Equal("wings", Assert.Single(advanced.AdvancedComponents!).FunctionId);
        Assert.NotNull(impaired.CapabilityStates);
        Assert.Equal(25, impaired.Values["movement.fly"].Value);
        Assert.Equal(50, standard.Values["movement.fly"].Value);
        Assert.Equal(50, advanced.Values["movement.fly"].Value);
        foreach (var metric in new[] { "ac.base", "ac.normal", "hit-points.maximum" })
            Assert.Equal(standard.Values[metric].Value, impaired.Values[metric].Value);
        Assert.Equal("unsupported", projector.ProjectAtLevel(id, 11, impairedComponent: "wings").Status);
        Assert.Equal("unavailable", projector.ProjectAtLevel("monster.adult-red-dragon", 11).Status);
        Assert.Equal("unsupported", projector.ProjectAtLevel("monster.ancient-red-dragon", 11).Status);
        Assert.NotNull(projector.Project("monster.ancient-red-dragon").ChallengeRating);
    }

    [Fact]
    public void AnExistingOccurrenceDoesNotAcquireVerifiedClawsFromThePreview()
    {
        var catalog = Catalog.Value;
        var projector = new NativeCreatureProjector(catalog);
        var request = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.dragon-red", "existing-red-dragon", [], CreatureLevel: 1);
        Assert.Empty(projector.ProjectEffective(request).NaturalAttackAccuracy);
        Assert.Single(projector.ProjectEffective(request with { VerifiedFunctionalAnatomyIds = ["claws"] })
            .NaturalAttackAccuracy);
        Assert.Equal("unsupported", projector.ProjectEffective(request with { CreatureLevel = null }).Status);
    }
    private sealed class BreathAuthority(bool verified) : INativeCreatureBreathAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request) => verified;
        public bool AuthorizesBreath(NativeCatalogSnapshot catalog, NativeCreatureBreathRequest request,
            NativeCreatureLevelAbility ability) => verified;
    }

    [Fact]
    public void BreathUsesVerifiedSavesAndMitigationAndOneSharedUse()
    {
        var catalog = Catalog.Value;
        NativeCreatureBreathRequest Request(string species, string ability, string save, params int[] rolls)
        {
            return new("encounter", "breath-event", "area", ability,
                new(catalog.RulesetId, catalog.Fingerprint, "monster.dragon-" + species, "dragon-instance",
                    [], CreatureLevel: 7),
                "action", "breath-pool", 0, 0, rolls, []);
        }
        NativeVerifiedSavingThrowRequest Save(string actor, NativeCreatureBreathRequest context, string saveId, int die) =>
            new("encounter", context.EventId, actor, "creature-ability." + context.AbilityId,
                catalog.RulesetId, catalog.Fingerprint, saveId, 15,
                new(saveId == "reflex" ? "dexterity" : "constitution", 0, 0, ExtendedSaveModifier: 0),
                die, null, false, []);
        var red = Request("red", "primary-breath", "reflex", 5, 5);
        red = red with { Targets =
        [
            new("a", Save("a", red, "reflex", 3), new("fire", [], Resistances: [50])),
            new("b", Save("b", red, "reflex", 16))
        ] };
        var plan = NativeCreatureBreathResolution.Plan(catalog, red, new BreathAuthority(true));
        Assert.True(plan.Status == "planned", plan.Reason);
        Assert.Equal(5, plan.Targets![0].Damage!.FinalDamage);
        Assert.Null(plan.Targets[1].Damage);
        Assert.Equal(4, plan.LingeringDamageDieFaces);
        Assert.Equal(1, plan.NextSpent);
        Assert.Equal("unauthorized", NativeCreatureBreathResolution.Plan(catalog,red,new BreathAuthority(false)).Status);
        var bronze = Request("bronze", "secondary-breath", "fortitude");
        bronze = bronze with { Targets = [new("a", Save("a", bronze, "fortitude", 3),
            ClearPushFeet: 5, BlockedBySolidObstruction: true)] };
        var push = NativeCreatureBreathResolution.Plan(catalog, bronze, new BreathAuthority(true));
        Assert.True(push.Status == "planned", push.Reason);
        Assert.Equal(plan.UsageGroupId, push.UsageGroupId);
        Assert.NotNull(Assert.Single(push.Targets!).Displacement);
        Assert.Equal("usage-exhausted", NativeCreatureBreathResolution.Plan(catalog,
            bronze with { PreviouslySpent = 1 }, new BreathAuthority(true)).Status);
        // Reference-only control may not spend the shared use, even without targets.
        var referenceOnly = Request("gold", "secondary-breath", "fortitude");
        var withheld = NativeCreatureBreathResolution.Plan(catalog, referenceOnly, new BreathAuthority(true));
        Assert.Equal("not-integrated", withheld.Status);
        Assert.Null(withheld.NextSpent);
        Assert.Null(withheld.Targets);
    }

}
