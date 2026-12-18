using System.Text.Json;
using System.Text.Json.Nodes;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeSwarmCombatantTests
{
    private const string RatId = "monster.swarm-probe-rat";
    private const string PiranhaId = "monster.swarm-probe-piranha";
    private const string WolfId = "monster.beast-probe-wolf";
    private static readonly NativeSpatialFootprint NarrowGap = new(2.5m, 2.5m);
    private static readonly NativeSpatialFootprint MediumSpace = new(5m, 5m);
    private static readonly NativeSpatialFootprint LargeSpace = new(10m, 10m);
    private static readonly NativeSwarmDefinition Rat = Formation("size.medium", flow: true, share: true, "walk");
    private static readonly NativeSwarmDefinition Piranha = Formation("size.medium", flow: true, share: true, "swim");
    private static readonly NativeSwarmDefinition TightRats = Formation("size.large", flow: false, share: false, "walk");

    private sealed record ExistingSwarm(string SourceId, string MemberSizeId, string MemberTypeId,
        string FootprintSizeId, int MaximumHitPoints, decimal ReachFeet,
        IReadOnlyDictionary<string, int> Movement, IReadOnlyList<NativeContextualDamageDice> Full,
        IReadOnlyList<NativeContextualDamageDice> Bloodied, string Pending, string? MovementChoice = null)
    {
        public string MemberFixtureId => SourceId.Replace("monster.", "monster.member-probe-", StringComparison.Ordinal);
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static ExistingSwarm[] Roster() => JsonSerializer.Deserialize<ExistingSwarm[]>(
        File.ReadAllText(Path.Combine(FindRepository(), "tests", "fixtures", "swarm-existing-roster.json")), Json)!;
    public static IEnumerable<object[]> ExistingIds() => Roster().Select(r => new object[] { r.SourceId });

    private static NativeSwarmDefinition Formation(string size, bool flow, bool share, string mode) =>
        new(size, flow, share, [mode], 20, 10, "bite", [new("piercing", 2, 4)], [new("piercing", 1, 4)]);

    private static string FindRepository()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "RulesCore.slnx"))) return d.FullName;
        throw new InvalidOperationException("Rules Core checkout not found.");
    }

    private static void WithCatalog(Action<NativeCreatureProjector> check, ExistingSwarm? baseline = null,
        bool addSecondOwlAttack = false)
    {
        string repo = FindRepository();
        var root = Path.Combine(Path.GetTempPath(), "rc-swarm-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"runtimeContentRoot":"native/","nativeRoot":"native/","workingRoot":"working/"}""");
            foreach (string name in new[] { "swarm-combatant-members.json", "fragmented-beast-progression.json" })
                File.Copy(Path.Combine(repo, "tests", "fixtures", name), Path.Combine(native, name));
            File.Copy(Path.Combine(repo, "data", "rulesets", "first-party-001", "native", "creature-types.json"),
                Path.Combine(native, "creature-types.json"));
            File.Copy(Path.Combine(repo, "data", "rulesets", "first-party-001", "native", "swarm-generation-preview.json"),
                Path.Combine(native, "swarm-generation-preview.json"));
            if (addSecondOwlAttack)
            {
                var path = Path.Combine(native, "fragmented-beast-progression.json");
                var document = JsonNode.Parse(File.ReadAllText(path))!;
                var owl = document["entries"]!.AsArray().Single(n =>
                    n!["id"]!.GetValue<string>() == "creature-progression.beast-probe-owl")!;
                var changes = owl["progression"]!["changes"]![0]!["set"]!.AsArray();
                var second = changes.Single(c => c!["section"]!.GetValue<string>() == "naturalAttacks")!.DeepClone();
                second["key"] = "beak";
                second["value"]!["id"] = "beak";
                changes.Add(second);
                File.WriteAllText(path, document.ToJsonString());
            }
            if (baseline is not null)
                WriteMemberFixture(native, baseline);
            check(new(NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"))));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static void WriteMemberFixture(string native, ExistingSwarm sample)
    {
        // Test-only input adapter. Borrow available movement modes from the
        // existing formation and use an ordinary attack to isolate attrition.
        // This is not publication or reverse-engineering a real member block.
        string fragment = "creature-progression.swarm-fixture-" + sample.SourceId["monster.".Length..];
        var values = new List<object>();
        void Add(string section, object value, string? key = null) => values.Add(new { section, value, key });
        foreach (string ability in new[] { "strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma" })
            Add("abilityScores", 10, ability);
        Add("creatureTypeId", sample.MemberTypeId);
        Add("sizeId", sample.MemberSizeId);
        Add("defenseContributions", 2, "size");
        Add("baseAttackBonus", 0);
        Add("proficiencyBonus", 2);
        Add("proficientSaves", Array.Empty<string>());
        Add("resources", Array.Empty<NativeResource>());
        foreach (var (mode, speed) in sample.Movement) Add("movementSpeeds", speed, mode);
        Add("functionalAnatomy", true, "jaw");
        Add("hitDice", new NativeCreatureDiePool("innate", fragment, 4, FixedCount: 1, FixedBaseHitPoints: 2), "innate");
        Add("naturalAttacks", new
        {
            id = "bite", delivery = "melee", governingAbility = "strength", functionalAnatomyId = "jaw",
            damageProfile = new { reachFeet = 5, damageDice = new[] { sample.Full[0] } }
        }, "bite");
        object[] entries =
        [
            new { id = sample.MemberFixtureId, kind = "monster", name = "Swarm baseline member fixture",
                definition = new { progressionId = fragment, minimumLevel = 1, maximumLevel = 1 } },
            new { id = fragment, kind = "creatureProgression", name = "Swarm baseline member progression",
                progression = new { layer = "Creature", parentIds = Array.Empty<string>(), changes = new[] { new { level = 1, set = values } } } }
        ];
        File.WriteAllText(Path.Combine(native, "baseline-member.json"), JsonSerializer.Serialize(new { entries }, Json));
    }

    [Fact]
    public void BaselineCoversEveryHistoricallySelectedSwarmEntry()
    {
        var rows = Roster();
        string bestiary = Path.Combine(FindRepository(), "data", "rulesets", "first-party-001", "working", "bestiary");
        var present = Directory.GetFiles(bestiary, "swarm-of-*.json").Select(path =>
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.GetProperty("baselineStatus").GetString() == "retained-native-definition"
                ? document.RootElement.GetProperty("id").GetString() : null;
        }).OfType<string>().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(present, rows.Select(r => r.SourceId).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(11, rows.Length);
    }

    [Theory]
    [MemberData(nameof(ExistingIds))]
    public void ExistingSwarmsKeepTheirSizeMovementReachAndBothStrengthProfiles(string sourceId)
    {
        var sample = Roster().Single(r => r.SourceId == sourceId);
        Assert.False(string.IsNullOrWhiteSpace(sample.Pending));
        string bestiary = Path.Combine(FindRepository(), "data", "rulesets", "first-party-001", "working", "bestiary");
        using var source = JsonDocument.Parse(File.ReadAllText(Path.Combine(bestiary, sourceId["monster.".Length..] + ".json")));
        var body = source.RootElement.GetProperty("definition");
        var type = body.GetProperty("type");
        Assert.Equal("creature-type." + type.GetProperty("type").GetString(), sample.MemberTypeId);
        Assert.Equal("T", type.GetProperty("swarmSize").GetString());
        Assert.Equal("size.tiny", sample.MemberSizeId);
        Assert.Equal(body.GetProperty("size")[0].GetString() == "L" ? "size.large" : "size.medium", sample.FootprintSizeId);
        Assert.Equal(body.GetProperty("hp").GetProperty("average").GetInt32(), sample.MaximumHitPoints);
        var speed = body.GetProperty("speed");
        foreach (var (mode, feet) in sample.Movement)
        {
            if (mode == sample.MovementChoice)
            {
                var pick = speed.GetProperty("choose");
                Assert.Contains(mode, pick.GetProperty("from").EnumerateArray().Select(option => option.GetString()));
                Assert.Equal(feet, pick.GetProperty("amount").GetInt32());
            }
            else Assert.Equal(feet, speed.GetProperty(mode).GetInt32());
        }
        var attackText = body.GetProperty("action")[0].GetRawText();
        Assert.Contains($"reach {sample.ReachFeet:0} ft.", attackText);
        foreach (var d in sample.Full.Concat(sample.Bloodied).Distinct())
        {
            var dice = d.StaticModifier == 0 ? $"{d.Count}d{d.Faces}" : $"{d.Count}d{d.Faces} + {d.StaticModifier}";
            Assert.Contains($"{{@damage {dice}}}", attackText);
        }
        WithCatalog(projector =>
        {
            var definition = new NativeSwarmDefinition(sample.FootprintSizeId, true, true, sample.Movement.Keys.ToArray(),
                sample.MaximumHitPoints, sample.MaximumHitPoints / 2, "bite", sample.Full, sample.Bloodied,
                GroupReachFeet: sample.ReachFeet);
            var full = Preview(projector, sample.MemberFixtureId, definition, sample.MaximumHitPoints);
            var weak = Preview(projector, sample.MemberFixtureId, definition, sample.MaximumHitPoints / 2);
            Assert.Equal(sample.MaximumHitPoints, full.MaximumHitPoints);
            Assert.Equal(sample.FootprintSizeId, full.FootprintSizeId);
            Assert.Equal(sample.MemberSizeId, full.MemberSizeId);
            Assert.Equal(sample.Movement.OrderBy(p => p.Key), full.MovementSpeeds!.OrderBy(p => p.Key));
            Assert.Equal(sample.ReachFeet, full.Attack!.ReachFeet);
            Assert.Equal(full.Attack.AttackBonus, weak.Attack!.AttackBonus);
            Assert.Equal(sample.Full.ToArray(), full.Attack.DamageDice.ToArray());
            Assert.Equal(sample.Bloodied.ToArray(), weak.Attack.DamageDice.ToArray());
            Assert.Equal("bloodied", weak.Strength);
        }, sample);
    }

    [Theory]
    [MemberData(nameof(ExistingIds))]
    public void ExistingSourcesExerciseTheSharedGeneratorWithoutAnyPerCreatureSwarmDefinition(string sourceId)
    {
        var sample = Roster().Single(r => r.SourceId == sourceId);
        WithCatalog(projector =>
        {
            var generated = projector.GenerateSwarm("generated-one", sample.MemberFixtureId, 1);
            Assert.True(generated.Status == "preview", generated.Reason);
            Assert.Equal("swarm", generated.CombatantType);
            Assert.Equal(4, generated.MaximumHitPoints); // Twice the fixture member's two HP, not the imported swarm HP.
            Assert.Equal(4, generated.CurrentHitPoints);
            Assert.Equal("size.small", generated.FootprintSizeId);
            var weak = projector.GenerateSwarm("generated-one", sample.MemberFixtureId, 1, currentHitPoints: 2);
            Assert.Equal("bloodied", weak.Strength);
            Assert.Equal(generated.Attack!.AttackBonus, weak.Attack!.AttackBonus);
            Assert.Equal(sample.Full[0], Assert.Single(weak.Attack.DamageDice));
            Assert.Equal(sample.Full[0].Count * 2, Assert.Single(generated.Attack.DamageDice).Count);
        }, sample);
    }

    [Fact]
    public void GeneratesANewFormationFromAnOrdinaryOwlWithoutChangingItsStandardDefinition()
    {
        WithCatalog(projector =>
        {
            const string owl = "monster.beast-probe-owl";
            var standard = projector.ProjectAtLevel(owl, 4);
            var cohesive = projector.GenerateSwarm("owl-group", owl, 4);
            var loose = projector.GenerateSwarm("owl-group", owl, 4,
                new(NativeSwarmFormation.Loose, FootprintSizeId: "size.medium", MaximumHitPoints: 20), currentHitPoints: 10);
            Assert.True(cohesive.Status == "preview", cohesive.Reason);
            Assert.True(loose.Status == "preview", loose.Reason);
            Assert.Equal(8, standard.Values["hit-points.maximum"].Value);
            Assert.Equal(16, cohesive.MaximumHitPoints);
            Assert.Equal(20, loose.MaximumHitPoints);
            Assert.Equal("bloodied", loose.Strength);
            Assert.Equal(70, cohesive.MovementSpeeds!["fly"]);
            Assert.Equal("talons", cohesive.Attack!.ProfileId);
            Assert.Equal(2, Assert.Single(cohesive.Attack.DamageDice).Count);
            Assert.Equal(1, Assert.Single(loose.Attack!.DamageDice).Count);
            Assert.False(cohesive.ShareOccupiedSpace);
            Assert.False(cohesive.FlowThroughMemberClearance);
            Assert.True(loose.ShareOccupiedSpace);
            Assert.True(loose.FlowThroughMemberClearance);
            Assert.Equal("size.tiny", projector.ProjectAtLevel(owl, 4).SizeId);
        });
    }

    [Fact]
    public void MultipleAttacksRequireAChoiceButNoNewCreatureOrCombatRule()
    {
        WithCatalog(projector =>
        {
            const string owl = "monster.beast-probe-owl";
            var unselected = projector.GenerateSwarm("owl-group", owl, 1);
            Assert.Equal("unresolved", unselected.Status);
            Assert.Contains("Select one", unselected.Reason);
            var selected = projector.GenerateSwarm("owl-group", owl, 1, new(MemberAttackId: "beak"));
            Assert.Equal("preview", selected.Status);
            Assert.Equal("beak", selected.Attack!.ProfileId);
            Assert.Equal("unresolved", projector.GenerateSwarm("owl-group", owl, 1,
                new(MemberAttackId: "not-authored")).Status);
        }, addSecondOwlAttack: true);
    }

    [Fact]
    public void RealRatMatchesTheRemovedRecipeAtTheSameSetupAndNativeWolfNeedsNoFlag()
    {
        var root = FindRepository();
        var rulesets = Path.Combine(root, "data", "rulesets");
        var native = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(rulesets, "first-party-001"));
        using var formerRecipe = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests", "fixtures", "swarm-rat-preset.json")));
        var recipe = formerRecipe.RootElement.GetProperty("entries")[0];
        Assert.False(native.TryGetById(recipe.GetProperty("id").GetString()!, out _));
        foreach (var former in Roster())
            Assert.False(native.TryGetById(former.SourceId, out _), former.SourceId);

        var definition = recipe.GetProperty("definition");
        string rat = definition.GetProperty("memberId").GetString()!;
        var shape = new NativeSwarmBuildOptions(NativeSwarmFormation.Loose,
            FootprintSizeId: definition.GetProperty("footprintSizeId").GetString(),
            MaximumHitPoints: definition.GetProperty("maximumHitPoints").GetInt32());
        var projector = new NativeCreatureProjector(native);
        var full = projector.GenerateSwarm("rat-group", rat, options: shape);
        Assert.True(full.Status == "preview", full.Reason);
        Assert.Equal("monster.rat", full.MemberDefinitionId);
        Assert.Equal("size.tiny", full.MemberSizeId);
        Assert.Equal("size.medium", full.FootprintSizeId);
        Assert.Equal(14, full.MaximumHitPoints);
        Assert.Equal(14, full.CurrentHitPoints);
        Assert.Equal("full", full.Strength);
        Assert.Equal(0, full.InitiativeModifier);
        Assert.Equal(20, full.MovementSpeeds!["walk"]);
        Assert.Equal(20, full.MovementSpeeds!["climb"]);
        Assert.True(full.ShareOccupiedSpace);
        Assert.True(full.FlowThroughMemberClearance);
        var bite = Assert.IsType<NativeSwarmGroupAttack>(full.Attack);
        Assert.Equal("Bite", bite.ProfileId);
        Assert.Equal(2, bite.AttackBonus);
        Assert.Equal(5m, bite.ReachFeet);
        Assert.Equal(new NativeContextualDamageDice("piercing", 0, 0, 2), Assert.Single(bite.DamageDice));
        var injured = projector.GenerateSwarm("rat-group", rat, options: shape, currentHitPoints: 7);
        Assert.Equal("bloodied", injured.Strength);
        Assert.Equal(1, Assert.Single(injured.Attack!.DamageDice).StaticModifier);
        Assert.Equal(full.Attack!.DamageDice.ToArray(), projector.GenerateSwarm("rat-group", rat, memberLevel: 1, options: shape).Attack!.DamageDice.ToArray());
        Assert.Equal("unresolved", projector.GenerateSwarm("rat-group", rat, memberLevel: 99).Status);
        Assert.Equal("size.medium", projector.GenerateSwarm("rat-group", rat, memberSize: "size.medium").MemberSizeId);

        var wolf = projector.GenerateSwarm("wolf-group", "monster.wolf", memberLevel: 2);
        Assert.True(wolf.Status == "preview", wolf.Reason);
        Assert.Equal("monster.wolf", wolf.MemberDefinitionId);
        Assert.Equal("bite", wolf.Attack!.ProfileId);
        Assert.Equal("unresolved", projector.GenerateSwarm("wolf-group", "monster.wolf", memberLevel: 99).Status);
        Assert.Equal("unresolved", projector.GenerateSwarm("rat-group", "monster.swarm-of-rats").Status);
    }

    private static NativeSwarmCombatantPreview Preview(NativeCreatureProjector projector, string source,
        NativeSwarmDefinition form, int hp = 20, int level = 1)
    {
        var swarm = projector.ProjectSwarm("swarm-one", source, level, form, hp);
        Assert.True(swarm.Status == "preview", swarm.Reason);
        Assert.Equal("swarm", swarm.CombatantType);
        return swarm;
    }

    [Fact]
    public void RatFlowUsesMemberSizeButMustEndInAFullGroupFootprint()
    {
        WithCatalog(projector =>
        {
            var swarm = Preview(projector, RatId, Rat);
            Assert.Equal("size.tiny", swarm.MemberSizeId);
            Assert.Equal("size.medium", swarm.FootprintSizeId);
            Assert.True(NativeSwarmCombatant.PreviewPlacement(swarm,
                new("walk", NarrowGap, MediumSpace, DestinationSharesOccupiedSpace: true)).Eligible);
            Assert.False(NativeSwarmCombatant.PreviewPlacement(swarm,
                new("walk", NarrowGap, NarrowGap, DestinationSharesOccupiedSpace: false)).Eligible);
            // The same authoring for the same species can forbid overlap.
            var loose = Preview(projector, RatId, Rat with { ShareOccupiedSpace = false, FlowThroughMemberClearance = false });
            Assert.False(NativeSwarmCombatant.PreviewPlacement(loose, new("walk", NarrowGap, MediumSpace, false)).Eligible);
            Assert.False(NativeSwarmCombatant.PreviewPlacement(loose, new("walk", MediumSpace, MediumSpace, true)).Eligible);
        });
    }

    [Fact]
    public void PiranhasUseTheSameFlowRulesWithSwimInsteadOfWalk()
    {
        WithCatalog(projector =>
        {
            var swarm = Preview(projector, PiranhaId, Piranha);
            Assert.Equal(30, swarm.MovementSpeeds!["swim"]);
            Assert.True(NativeSwarmCombatant.PreviewPlacement(swarm, new("swim", NarrowGap, MediumSpace, true)).Eligible);
            Assert.False(NativeSwarmCombatant.PreviewPlacement(swarm, new("walk", NarrowGap, MediumSpace, true)).Eligible);
            Assert.Equal("unresolved", projector.ProjectSwarm("swarm-one", PiranhaId, 1,
                Piranha with { MovementModes = ["walk"] }, 20).Status);
        });
    }

    [Fact]
    public void TightRatFormationUsesSharedAttritionWithoutFlowOrSpaceSharing()
    {
        WithCatalog(projector =>
        {
            var full = Preview(projector, RatId, TightRats, 11);
            var bloodied = Preview(projector, RatId, TightRats, 10);
            var defeated = Preview(projector, RatId, TightRats, 0);
            Assert.Equal("full", full.Strength);
            Assert.Equal("bloodied", bloodied.Strength);
            Assert.Equal("defeated", defeated.Strength);
            Assert.Equal(full.Attack!.AttackBonus, bloodied.Attack!.AttackBonus);
            Assert.Equal(2, Assert.Single(full.Attack.DamageDice).Count);
            Assert.Equal(1, Assert.Single(bloodied.Attack.DamageDice).Count);
            Assert.Null(defeated.Attack);
            Assert.False(NativeSwarmCombatant.PreviewPlacement(full, new("walk", MediumSpace, LargeSpace, false)).Eligible);
            Assert.False(NativeSwarmCombatant.PreviewPlacement(full, new("walk", LargeSpace, LargeSpace, true)).Eligible);
            Assert.True(NativeSwarmCombatant.PreviewPlacement(full, new("walk", LargeSpace, LargeSpace, false)).Eligible);
            Assert.False(NativeSwarmCombatant.PreviewPlacement(defeated, new("walk", LargeSpace, LargeSpace, false)).Eligible);
        });
    }

    [Fact]
    public void OrdinaryWolfRemainsAStandardIndividualDefinition()
    {
        WithCatalog(projector =>
        {
            var wolf = projector.ProjectAtLevel(WolfId, 4);
            Assert.Equal("partial", wolf.Status);
            Assert.Equal(WolfId, wolf.DefinitionId);
            Assert.Equal("size.medium", wolf.SizeId);
            Assert.Equal("bite", Assert.Single(wolf.NaturalAttackProfiles!).ProfileId);
            Assert.Contains(wolf.HitDice, pool => pool.SourceId == "creature-progression.beast-probe-wolf");
        });
    }

    private sealed class VerifiedFixtureDamage : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) =>
            state.OwnerId == "swarm-one" && state.Revision == 1 &&
            command is { EventId: "area-fixture", Operation: NativeHealthOperation.ApplyDamage, Amount: 6 };
    }

    [Fact]
    public void AreaCoveringMultipleCellsSelectsOneHealthOwnerAndOneExistingDamageSettlement()
    {
        WithCatalog(projector =>
        {
            var swarm = Preview(projector, RatId, Rat, 14);
            var target = NativeSwarmCombatant.PreviewAreaTarget(swarm, ["a", "b", "c"], ["b", "c", "c", "d"]);
            var miss = NativeSwarmCombatant.PreviewAreaTarget(swarm, ["a", "b", "c"], ["x", "y"]);
            Assert.Equal("resolved", target.Status);
            Assert.Equal("swarm-one", target.TargetGroupId);
            Assert.Null(miss.TargetGroupId);
            var hp = new NativeHealthState(target.TargetGroupId!, 1, swarm.MaximumHitPoints,
                swarm.CurrentHitPoints, null, false, false, []);
            var damage = NativeHealthResolution.Apply(hp, new("area-fixture", 1, NativeHealthOperation.ApplyDamage, 6),
                new VerifiedFixtureDamage());
            Assert.Equal(6, damage.HitPointsLost);
            Assert.Equal(8, damage.State!.CurrentHitPoints);
            Assert.Equal("bloodied", Preview(projector, RatId, Rat, damage.State.CurrentHitPoints).Strength);
        });
    }

    [Fact]
    public void InvalidFormationStateAndNonWeakerBloodiedAttackFailClosed()
    {
        WithCatalog(projector =>
        {
            Assert.Equal("unresolved", projector.ProjectSwarm("swarm-one", RatId, 1, Rat, 21).Status);
            Assert.Equal("unresolved", projector.ProjectSwarm("swarm-one", RatId, 1,
                Rat with { BloodiedDamage = [new("piercing", 2, 4)] }, 10).Status);
            Assert.Equal("unresolved", projector.ProjectSwarm(RatId, RatId, 1, Rat, 20).Status);
            Assert.Equal("unresolved", projector.ProjectSwarm("swarm-one", WolfId, 4,
                TightRats with { FootprintSizeId = "size.tiny" }, 20).Status);
        });
    }
}
