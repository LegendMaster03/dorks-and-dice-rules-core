using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEffectiveCreatureTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "rc-effective-creature-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot catalog;
    private readonly NativeCreatureProjector projector;

    public NativeEffectiveCreatureTests()
    {
        var package = Path.Combine(root, "first-party-001");
        var native = Path.Combine(package, "native");
        Directory.CreateDirectory(native);
        File.WriteAllText(Path.Combine(package, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        // Synthetic native mechanical profiles, not balance rulings for SRD creatures.
        File.WriteAllText(Path.Combine(native, "creatures.json"), """
            {"monsters":[
              {"id":"monster.native-test-runner","name":"Native Test Runner","kind":"monster",
               "definition":{"nativeEffectiveProfile":{
                 "abilityScores":{"strength":14,"dexterity":12,"constitution":12,"intelligence":3,"wisdom":10,"charisma":8},
                 "sizeId":"size.medium","movementSpeeds":{"walk":40},"senses":{"sense.darkvision":60},
                 "defenseContributions":{"natural-armor":2,"size":0},
                 "hitDice":[{"poolId":"innate","sourceId":"monster.native-test-runner","faces":8,"baseHitPointGains":[4,5]}],
                 "baseAttackBonus":3,"proficiencyBonus":2,"baseSaves":{"fortitude":1,"reflex":0,"will":0},
                 "proficientSaves":["strength"],"skills":{"skill.test":{"ability":"strength"}},"competencies":{"competency.test":{"ranks":1,"ability":"wisdom"}},
                 "naturalAttacks":[{"id":"bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"jaw"}],
                 "resources":[{"id":"resource.test","maximum":2,"current":null,"recovery":"long-rest"}]
               }}},
              {"id":"monster.native-test-winged","name":"Native Test Winged","kind":"monster",
               "definition":{"nativeEffectiveProfile":{
                 "abilityScores":{"strength":6,"dexterity":16,"constitution":10,"intelligence":2,"wisdom":12,"charisma":6},
                 "sizeId":"size.tiny","movementSpeeds":{"walk":10,"fly":50},"senses":{"sense.darkvision":120},
                 "defenseContributions":{"size":2},
                 "hitDice":[{"poolId":"innate","sourceId":"monster.native-test-winged","faces":4,"baseHitPointGains":[3]}],
                 "baseAttackBonus":1,"proficiencyBonus":1,"baseSaves":{"fortitude":0,"reflex":1,"will":0},
                 "proficientSaves":[],"skills":{},"competencies":{},
                 "naturalAttacks":[{"id":"talons","delivery":"melee","governingAbility":"dexterity","functionalAnatomyId":"talons"}],
                 "resources":[]
               }}},
              {"id":"monster.source-only","name":"Source Only","kind":"monster",
               "definition":{"str":10,"dex":12,"hp":{"average":6},"ac":[12],"action":[{"name":"Bite","entries":["Source prose"]}]}}
            ]}
            """);
        File.WriteAllText(Path.Combine(native, "skill.json"),
            """{"id":"skill.test","name":"Test Skill","kind":"skill","defaultAbility":"strength"}""");
        File.WriteAllText(Path.Combine(native, "competency.json"),
            """{"id":"competency.test","name":"Test Competency","kind":"competency"}""");
        catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        projector = new(catalog);
    }

    private NativeEffectiveCreatureRequest Request(string occurrence = "runner-a",
        string definition = "monster.native-test-runner") =>
        new(catalog.RulesetId, catalog.Fingerprint, definition, occurrence, [],
            VerifiedFunctionalAnatomyIds: definition == "monster.native-test-runner" ? ["jaw"] : ["talons"]);

    [Fact]
    public void OrdinaryCreatureOccurrenceAndResolvedAbilityContributionsDriveDerivedStatistics()
    {
        var basis = projector.ProjectEffective(Request());
        var effective = projector.ProjectEffective(Request() with
        {
            Permanent = new(AbilityAdditions: new Dictionary<string, int> { ["strength"] = 2 }),
            Applicable = new(AbilityAdditions: new Dictionary<string, int> { ["strength"] = 4, ["constitution"] = 2 },
                AbilityMinimums: new Dictionary<string, int> { ["dexterity"] = 16, ["strength"] = 18 },
                AdditionalHitPoints: 1, SourceOccurrenceKeys: ["grant-a"]),
            ApplicableRecipientOccurrenceId = "runner-a",
            Equipment = new(DefenseContributions: new Dictionary<string, int> { ["armor"] = 1 }),
            Temporary = new(AbilityMinimums: new Dictionary<string, int> { ["dexterity"] = 14 })
        });
        Assert.Equal("runner-a", effective.OccurrenceId);
        Assert.Equal("monster.native-test-runner", effective.DefinitionId);
        Assert.Equal(14, basis.Values["ability.strength.score"].Value);
        Assert.Equal(20, effective.Values["ability.strength.score"].Value);
        Assert.Equal(5, effective.Values["ability.strength.modifier"].Value);
        Assert.Equal(16, effective.Values["ac.normal"].Value);
        Assert.Equal(13, effective.Values["ac.touch"].Value);
        Assert.Equal(13, effective.Values["ac.flat-footed"].Value);
        Assert.Equal(14, effective.Values["hit-points.maximum"].Value);
        Assert.Equal(7, effective.Values["save.strength"].Value);
        Assert.Equal(3, effective.Values["save.fortitude"].Value);
        Assert.Equal(8, Assert.Single(effective.NaturalAttackAccuracy).Modifier);
        Assert.Contains("grant-a", effective.SubmittedContributionOccurrenceKeys!);
        Assert.Equal("partial", effective.Status);
        Assert.Equal(11, basis.Values["hit-points.maximum"].Value);
    }

    [Fact]
    public void OrdinaryCreatureCanUseExistingAttackHealthResourceAndActivityResolvers()
    {
        var attacker = projector.ProjectEffective(Request());
        var defender = projector.ProjectEffective(Request("winged-b", "monster.native-test-winged"));
        Assert.Equal(50, defender.Values["movement.fly"].Value);
        Assert.Equal(120, defender.Senses!["sense.darkvision"]);
        var option = Assert.Single(attacker.NaturalAttackAccuracy);
        var hit = NativeCombatAttackResolver.Resolve(catalog,
            new(catalog.RulesetId, catalog.Fingerprint, option.Delivery, option.Modifier,
                14, null, NativeDefenseProfile.Normal, defender.DefenseContributions));
        Assert.Equal("resolved", hit.Status);
        Assert.True(hit.Hit);
        Assert.Equal(15, hit.ArmorClass);

        var second = projector.ProjectEffective(Request("runner-b"));
        Assert.NotEqual(Assert.Single(attacker.HitDice).OccurrenceId, Assert.Single(second.HitDice).OccurrenceId);
        NativeHealthState Health(NativeEffectiveCreatureProjection p) =>
            new(p.OccurrenceId, 0, p.Values["hit-points.maximum"].Value!.Value, 5,
                null, false, false, p.HitDice.Select(d => new NativeHitDiePool(d, d.Maximum)).ToArray());
        var firstState = Health(attacker);
        var secondState = Health(second);
        var heal = NativeHealthResolution.Apply(firstState, new("heal-a", 0, NativeHealthOperation.Heal, 2),
            new TestHealthAuthority());
        Assert.Equal("resolved", heal.Status);
        Assert.Equal(7, heal.State!.CurrentHitPoints);
        Assert.Equal(5, secondState.CurrentHitPoints);
        Assert.Equal(5, firstState.CurrentHitPoints);
        var entitlement = Assert.Single(attacker.Resources);
        Assert.Null(entitlement.Current);
        Assert.Equal(1, NativeResourceResolution.Spend(entitlement, 2, 1).Current);
        Assert.Equal(2, NativeResourceResolution.Recover(Assert.Single(second.Resources), 2, NativeRecoveryEvent.LongRest).Current);

        var activity = NativeCombatActivityResolution.Initialize("encounter", defender.OccurrenceId,
            NativeActionBudgetExperiment.Independent);
        Assert.Equal("resolved", activity.Status);
        Assert.Equal("winged-b", activity.State!.ActorId);
        var authority = new TestActivityAuthority();
        var started = NativeCombatActivityResolution.Plan(activity.State!,
            new("start", 0, "encounter", "winged-b", "turn-b", "turn", NativeCombatActivityKind.StartTurn),
            authority);
        Assert.Equal("resolved", started.Status);
        var move = NativeCombatActivityResolution.Plan(started.State!,
            new("move", started.State!.Revision, "encounter", "winged-b", "turn-b", "fly", NativeCombatActivityKind.Move,
                MovementCost: 15, MovementLimit: defender.Values["movement.fly"].Value!.Value),
            authority);
        Assert.Equal("resolved", move.Status);
        Assert.Equal(15m, move.State!.MovementSpent);
    }

    [Fact]
    public void ExistingTypedTrainingGrantsAreConsumedWithoutCharacterCreation()
    {
        var result = projector.ProjectEffective(Request() with
        {
            ApplicableRecipientOccurrenceId = "runner-a",
            SkillProficiencyGrants = [new("feature.test", "proficiency-a", "skill.test")],
            SkillModifierGrants = [new("feature.test", "modifier-a", "skill.test", 3)],
            CompetencyGrants = [new("feature.test", "competency-a", "competency.test", Ranks: 2)]
        });
        Assert.Equal(1, result.Values["skill.test.proficient"].Value);
        Assert.Equal(7, result.Values["skill.test.total"].Value);
        Assert.Equal(3, result.Values["competency.test.level"].Value);
        Assert.Equal(3, result.Values["competency.test.total"].Value);
        Assert.Contains("competency-a", result.SubmittedContributionOccurrenceKeys!);
        var duplicate = projector.ProjectEffective(Request() with
        {
            ApplicableRecipientOccurrenceId = "runner-a",
            SkillModifierGrants = [new("feature.test", "dup", "skill.test", 1),
                new("feature.test", "dup", "skill.test", 1)]
        });
        Assert.Equal("unsupported", duplicate.Values["skill.test.total"].Status);
    }

    [Fact]
    public void UnconvertedSourceUnknownAnatomyAndConflictsFailClosed()
    {
        var source = projector.ProjectEffective(Request("source-a", "monster.source-only"));
        Assert.Equal("unsupported", source.Status);
        Assert.Empty(source.NaturalAttackAccuracy);
        Assert.Empty(source.Values);
        Assert.Equal("partial", projector.Project("monster.source-only").Status);

        var noAnatomy = projector.ProjectEffective(Request() with { VerifiedFunctionalAnatomyIds = [] });
        Assert.Empty(noAnatomy.NaturalAttackAccuracy);
        Assert.Contains(noAnatomy.Issues, issue => issue.Code == "attack-accuracy-unresolved");
        var mismatch = projector.ProjectEffective(Request() with
        {
            ApplicableRecipientOccurrenceId = "runner-b", Applicable = new()
        });
        Assert.Equal("invalid", mismatch.Status);
        var conflicting = projector.ProjectEffective(Request() with
        {
            Permanent = new(DerivedAbilityScores: new Dictionary<string, int> { ["strength"] = 18 }),
            Applicable = new(DerivedAbilityScores: new Dictionary<string, int> { ["strength"] = 20 }),
            ApplicableRecipientOccurrenceId = "runner-a",
            Equipment = new(DefenseContributions: new Dictionary<string, int> { ["natural-armor"] = 1 })
        });
        Assert.Equal("unsupported", conflicting.Values["ability.strength.score"].Status);
        Assert.Empty(conflicting.NaturalAttackAccuracy);
        Assert.Null(conflicting.DefenseContributions);
        Assert.Equal("unsupported", conflicting.Values["ac.normal"].Status);
    }

    [Fact]
    public void ExistingArithmeticHandlesNegativeModifiersAndOverflow()
    {
        Assert.Equal(-1, NativeStatisticArithmetic.AbilityModifier(9));
        Assert.Equal(-2, NativeStatisticArithmetic.AbilityModifier(7));
        Assert.Equal(2, NativeStatisticArithmetic.AbilityModifier(15));
        Assert.Null(NativeStatisticArithmetic.TrainingTotal(int.MaxValue, 1, 0));
        Assert.Null(NativeStatisticArithmetic.MaximumHitPoints([int.MaxValue], 1, 1));
    }

    [Fact]
    public void SharedFixedModifierCompositionRejectsDuplicateOverlapAndOverflow()
    {
        NativeCharacterSkillModifierGrant first = new("feature.a", "occurrence.a", "skill.test", 2);
        NativeCharacterSkillModifierGrant second = new("feature.b", "occurrence.b", "skill.test", 3);
        var duplicate = NativeStatisticArithmetic.DuplicateSkillModifierOccurrences([first, first]);
        Assert.Equal("duplicate", NativeStatisticArithmetic.ComposeFixedSkillModifier(1, [first], duplicate, 10).Status);
        Assert.Equal("overlap", NativeStatisticArithmetic.ComposeFixedSkillModifier(1, [first, second],
            NativeStatisticArithmetic.DuplicateSkillModifierOccurrences([first, second]), 10).Status);
        Assert.Equal("overflow", NativeStatisticArithmetic.ComposeFixedSkillModifier(10, [first], new HashSet<string>(), 10).Status);
        Assert.Equal(3, NativeStatisticArithmetic.ComposeFixedSkillModifier(1, [first], new HashSet<string>(), 10).Value);
    }

    private sealed class TestHealthAuthority : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) =>
            state.OwnerId == "runner-a" && command.EventId == "heal-a";
    }

    private sealed class TestActivityAuthority : INativeCombatActivityAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) =>
            state.ActorId == "winged-b" && command.ActorId == "winged-b";
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
