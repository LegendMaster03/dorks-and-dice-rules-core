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
        File.WriteAllText(Path.Combine(native, "companion-features.json"), """
            [
              {"id":"class-feature.a.access","name":"A access","kind":"classFeature","parentClass":"class.a","classLevel":1,
               "companionInvocation":{"integration":"specialized","establishesAccess":true,
                 "eligibility":{"sizes":["size.medium"]},"advancementGrantSelectorIds":["a"],
                 "procedureIds":["bond","dismiss","return","replace","recover","restore","release"]}},
              {"id":"class-feature.a.training","name":"A training","kind":"classFeature","parentClass":"class.a","classLevel":2,
               "recipientGrants":[
                 {"id":"bonus","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.test","amount":3,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"a"},
                 {"id":"learned","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.test","amount":7,
                  "persistence":"learned","repeatable":false,"eligibilityKey":"a"},
                 {"id":"personal","recipient":"character","effectKind":"skill-proficiency","effectId":"skill.test",
                  "persistence":"entitlement","repeatable":false}]},
              {"id":"class-feature.b.access","name":"B access","kind":"classFeature","parentClass":"class.b","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,
                 "eligibility":{"definitionIds":["monster.native-test-runner"]},"advancementGrantSelectorIds":["b"]}},
              {"id":"class-feature.b.training","name":"B training","kind":"classFeature","parentClass":"class.b","classLevel":2,
               "recipientGrants":[
                 {"id":"bonus","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.test","amount":3,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"b"},
                 {"id":"competency","recipient":"companion","effectKind":"competency-ranks","effectId":"competency.test","amount":2,
                  "persistence":"entitlement","repeatable":true,"eligibilityKey":"b"}]},
              {"id":"class-feature.c.access","name":"C access","kind":"classFeature","parentClass":"class.c","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,
                 "eligibility":{"sizes":["size.tiny"]},"advancementGrantSelectorIds":["c"]}},
              {"id":"class-feature.c.training","name":"C training","kind":"classFeature","parentClass":"class.c","classLevel":2,
               "recipientGrants":[
                 {"id":"bonus","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.test","amount":9,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"c"}]},
              {"id":"class-feature.d.access","name":"D access","kind":"classFeature","parentClass":"class.d","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,
                 "eligibility":{"sizes":["size.medium"]},"advancementGrantSelectorIds":["d"]}},
              {"id":"class-feature.d.training","name":"D improvements","kind":"classFeature","parentClass":"class.d","classLevel":2,
               "recipientGrants":[
                 {"id":"addition","recipient":"companion","effectKind":"ability-addition","effectId":"strength","amount":2,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"d"},
                 {"id":"minimum","recipient":"companion","effectKind":"ability-minimum","effectId":"strength","amount":18,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"d"},
                 {"id":"derived","recipient":"companion","effectKind":"ability-derived","effectId":"dexterity","amount":14,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"d"},
                 {"id":"personal","recipient":"character","effectKind":"ability-addition","effectId":"wisdom","amount":2,
                  "persistence":"entitlement","repeatable":false},
                 {"id":"task","recipient":"relationship","effectKind":"capability","effectId":"class-feature.d.task",
                  "persistence":"relationship-dependent","repeatable":false,"eligibilityKey":"d",
                  "executor":"companion","resourceProvider":"character"}]},
              {"id":"class-feature.d.task","name":"Task","kind":"classFeature","parentClass":"class.d","classLevel":2},
              {"id":"class-feature.e.access","name":"E access","kind":"classFeature","parentClass":"class.e","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,
                 "eligibility":{"sizes":["size.medium"]},"advancementGrantSelectorIds":["e"]}},
              {"id":"class-feature.e.training","name":"E improvements","kind":"classFeature","parentClass":"class.e","classLevel":2,
               "recipientGrants":[
                 {"id":"addition","recipient":"companion","effectKind":"ability-addition","effectId":"strength","amount":2,
                  "persistence":"entitlement","repeatable":true,"eligibilityKey":"e"},
                 {"id":"minimum","recipient":"companion","effectKind":"ability-minimum","effectId":"strength","amount":20,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"e"},
                 {"id":"derived","recipient":"companion","effectKind":"ability-derived","effectId":"dexterity","amount":16,
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"e"}]}
            ]
            """);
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

    [Fact]
    public void RestoredAcquisitionsBindThroughActualRelationshipToOrdinaryCreatureTraining()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        NativeVerifiedRecipientAcquisitionProjection Scope(string suffix)
        {
            var source = "class." + suffix;
            var occurrence = "occurrence." + suffix;
            var access = new NativeFeatureAcquisitionIdentity("class-feature." + suffix + ".access",
                source, occurrence, 1, NativeAutomaticClassAcquisition.DecisionId, 1);
            var training = new NativeFeatureAcquisitionIdentity("class-feature." + suffix + ".training",
                source, occurrence, 2, NativeAutomaticClassAcquisition.DecisionId, 2);
            return new(owner, 7, catalog.RulesetId, catalog.Fingerprint, source, occurrence, 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!]);
        }
        var scopes = new[] { Scope("a"), Scope("b"), Scope("c") };
        var canonical = NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, scopes)!;
        Assert.Equal(6, canonical.Count);
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner, canonical);
        Assert.Equal(3, entitlements.Count);
        var empty = new NativeCompanionRelationshipState(ownerId, 0, []);
        var before = NativeCompanionRecipientBinding.Project(catalog, owner, 7, empty, Request(), scopes, []);
        Assert.Equal("unbound", before.Status);
        Assert.Contains(before.Grants!.Applicability, g => g.Grant.Recipient == "companion" && g.Status == "unbound");
        Assert.Contains(before.Grants.Contributions, g => g.Recipient == "character");
        var relationship = new NativeCompanionRelationship(ownerId, "relationship-a",
            "monster.native-test-runner", "runner-a", NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, entitlements.Select(e => e.OccurrenceId).ToArray());
        var state = empty with { Revision = 1, Maintained = [relationship] };
        var result = NativeCompanionRecipientBinding.Project(catalog, owner, 7, state, Request(), scopes, []);
        Assert.Equal("partial", result.Status);
        Assert.Equal(5, result.Creature!.Values["skill.test.total"].Value);
        Assert.Equal(3, result.Creature.Values["competency.test.level"].Value);
        Assert.Equal(2, Assert.Single(result.Grants!.Contributions, g => g.EffectKind == "skill-modifier").Provenance.Count);
        Assert.Contains(result.Grants.Applicability, g => g.Status == "ineligible" &&
            g.Grant.Identity.Acquisition.SourceId == "class.c");
        Assert.Equal(2, projector.ProjectEffective(Request("runner-b")).Values["skill.test.total"].Value);
        Assert.Equal("invalid-recipient", NativeCompanionRecipientBinding.Project(catalog, owner, 7,
            state, Request("runner-b"), scopes, []).Status);
        Assert.Equal("invalid-acquisition-scope", NativeCompanionRecipientBinding.Project(catalog, owner, 8,
            state, Request(), scopes, []).Status);
        var replacement = state with { Revision = 2, Maintained = [relationship with { CreatureOccurrenceId = "runner-b" }] };
        var replaced = NativeCompanionRecipientBinding.Project(catalog, owner, 7, replacement, Request("runner-b"), scopes, []);
        Assert.Equal(5, replaced.Creature!.Values["skill.test.total"].Value);
        Assert.NotEqual(Assert.Single(result.Creature.HitDice).OccurrenceId, Assert.Single(replaced.Creature.HitDice).OccurrenceId);
    }

    [Fact]
    public void MultipleMaintainedRecipientsRequireExactSelectionAndDoNotBroadcast()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        NativeVerifiedRecipientAcquisitionProjection Scope(string suffix)
        {
            var source = "class." + suffix;
            var occurrence = "occurrence." + suffix;
            var access = new NativeFeatureAcquisitionIdentity("class-feature." + suffix + ".access",
                source, occurrence, 1, NativeAutomaticClassAcquisition.DecisionId, 1);
            var training = new NativeFeatureAcquisitionIdentity("class-feature." + suffix + ".training",
                source, occurrence, 2, NativeAutomaticClassAcquisition.DecisionId, 2);
            return new(owner, 7, catalog.RulesetId, catalog.Fingerprint, source, occurrence, 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!]);
        }
        var scopes = new[] { Scope("a"), Scope("b"), Scope("c") };
        var canonical = NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, scopes)!;
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner, canonical);
        var ids = entitlements.Select(e => e.OccurrenceId).ToArray();
        var state = new NativeCompanionRelationshipState(ownerId, 1, [
            new(ownerId, "relationship-a", "monster.native-test-runner", "runner-a",
                NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, ids),
            new(ownerId, "relationship-b", "monster.native-test-runner", "runner-b",
                NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Dismissed, ids)
        ]);
        NativeCompanionCapacityGrant[] capacity = [new(ownerId, "capacity", new(2, 1, 1))];
        var requests = new[] { Request("runner-a"), Request("runner-b") };
        NativeCompanionRosterProjection Bind(IReadOnlyList<NativeCompanionRecipientSelection>? choices = null) =>
            NativeCompanionRecipientBinding.ProjectRoster(catalog, owner, 7, state, requests, scopes, capacity, choices);
        var unbound = Bind();
        Assert.Equal("recipient-selection-required", unbound.Status);
        Assert.All(unbound.Creatures!.Values, p => Assert.Equal(2, p.Values["skill.test.total"].Value));
        Assert.Single(unbound.Grants!.Contributions, g => g.Recipient == "character");
        var choices = canonical.SelectMany(a => a.Grants).Where(g => g.Recipient == "companion")
            .Select(g => new NativeCompanionRecipientSelection(g.Identity,
                g.Identity.Acquisition.SourceId == "class.b" ? "relationship-b" : "relationship-a")).ToArray();
        var selected = Bind(choices);
        Assert.Equal("partial", selected.Status);
        Assert.Equal(5, selected.Creatures!["runner-a"].Values["skill.test.total"].Value);
        Assert.Equal(5, selected.Creatures["runner-b"].Values["skill.test.total"].Value);
        Assert.Equal(1, selected.Creatures["runner-a"].Values["competency.test.level"].Value);
        Assert.Equal(3, selected.Creatures["runner-b"].Values["competency.test.level"].Value);
        Assert.Equal(2, selected.Grants!.Contributions.Count(g => g.EffectKind == "skill-modifier"));
        Assert.Contains(selected.Grants.Applicability, a => a.Status == "ineligible" && a.Grant.Identity.Acquisition.SourceId == "class.c");
        Assert.Equal("invalid-recipient-selection", Bind([.. choices, choices[0]]).Status);
        Assert.Equal("invalid-recipient-selection", Bind([choices[0] with { RelationshipId = "not-maintained" }]).Status);
        Assert.Equal("unresolved-capacity", NativeCompanionRecipientBinding.ProjectRoster(catalog, owner, 7,
            state, requests, scopes, [], choices).Status);
        Assert.Equal("invalid-recipient", NativeCompanionRecipientBinding.ProjectRoster(catalog, owner, 7,
            state, [requests[0]], scopes, capacity, choices).Status);
    }

    [Fact]
    public void RecipientAbilityGrantsUseCommonCompositionAndRelationshipRolesRemainDistinct()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        NativeVerifiedRecipientAcquisitionProjection Scope(string suffix)
        {
            var source = "class." + suffix;
            var occurrence = "occurrence." + suffix;
            NativeFeatureAcquisitionIdentity Id(string name, int level) =>
                new("class-feature." + suffix + "." + name, source, occurrence, level,
                    NativeAutomaticClassAcquisition.DecisionId, level);
            return new(owner, 8, catalog.RulesetId, catalog.Fingerprint, source, occurrence, 2,
                [NativeRecipientFeatureGrants.Read(catalog, Id("access", 1))!, NativeRecipientFeatureGrants.Read(catalog, Id("training", 2))!]);
        }
        var scopes = new[] { Scope("d"), Scope("e") };
        var canonical = NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 8, scopes)!;
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner, canonical);
        var rel = new NativeCompanionRelationship(ownerId, "relationship", "monster.native-test-runner", "runner-a",
            NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, entitlements.Select(e => e.OccurrenceId).ToArray());
        var state = new NativeCompanionRelationshipState(ownerId, 1, [rel]);
        var result = NativeCompanionRecipientBinding.Project(catalog, owner, 8, state, Request(), scopes, []);
        Assert.Equal("partial", result.Status);
        Assert.Equal(20, result.Creature!.Values["ability.strength.score"].Value);
        Assert.Equal("unsupported", result.Creature.Values["ability.dexterity.score"].Status);
        Assert.Equal("unsupported", result.Creature.Values["ac.normal"].Status);
        Assert.Equal(5, result.Creature.Values["skill.test.total"].Value);
        var capability = Assert.Single(result.Grants!.Contributions, g => g.Recipient == "relationship");
        Assert.Equal("class-feature.d.task", capability.EffectId);
        Assert.Equal("relationship", capability.RecipientOccurrenceId);
        Assert.Equal("runner-a", capability.ExecutorOccurrenceId);
        Assert.Equal(ownerId, capability.ResourceProviderOccurrenceId);
        Assert.Equal(2, result.Grants.Contributions.Count(g => g.EffectKind == "ability-addition" && g.Recipient == "companion"));
        var dOnly = NativeCompanionRecipientBinding.Project(catalog, owner, 8, state, Request(), [scopes[0]], []);
        Assert.Equal(18, dOnly.Creature!.Values["ability.strength.score"].Value);
        Assert.Equal(14, dOnly.Creature.Values["ability.dexterity.score"].Value);
        Assert.Equal(4, dOnly.Creature.Values["skill.test.total"].Value);
        var duplicate = dOnly.Grants!.Contributions.First(g => g.EffectKind == "ability-addition" && g.Recipient == "companion");
        var replay = NativeCompanionRecipientBinding.Project(catalog, owner, 8, state,
            Request() with { ApplicableRecipientOccurrenceId = "runner-a",
                Applicable = new(AbilityAdditions: new Dictionary<string,int> { ["strength"] = 2 },
                    SourceOccurrenceKeys: [duplicate.OccurrenceKey]) }, [scopes[0]], []);
        Assert.Equal("unresolved-creature", replay.Status);
        Assert.Contains(replay.Creature!.Issues, i => i.Code == "duplicate-creature-recipient-statistic");
    }

    [Fact]
    public void RealNativeOwlAndWolfHaveNormalizedFactsWithoutCompanionMetadata()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native", "bestiary", "owl.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var native = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(Path.Combine(dir!.FullName, "data", "rulesets"), "first-party-001"));
        var p = new NativeCreatureProjector(native);
        var owl = p.ProjectEffective(new(native.RulesetId, native.Fingerprint, "monster.owl", "owl-a", []));
        var wolf = p.ProjectEffective(new(native.RulesetId, native.Fingerprint, "monster.wolf", "wolf-a", []));
        Assert.Equal("partial", owl.Status);
        Assert.Equal("partial", wolf.Status);
        Assert.Equal(60, owl.Values["movement.fly"].Value);
        Assert.Equal(40, wolf.Values["movement.walk"].Value);
        var facts = NativeCompanionRecipientBinding.Facts(owl);
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, NativeCompanionRelationships.Evaluate(
            new(Sizes: ["size.tiny"]), facts));
        Assert.Equal(NativeCompanionEligibilityStatus.Unresolved, NativeCompanionRelationships.Evaluate(
            new(MaximumHitDice: 1), facts));
        Assert.Equal(NativeCompanionEligibilityStatus.Ineligible, NativeCompanionRelationships.Evaluate(
            new(Sizes: ["size.tiny"]), NativeCompanionRecipientBinding.Facts(wolf)));
    }

    private sealed class LifecycleReceivingAuthority : INativeCompanionLifecycleReceivingAuthority
    {
        internal bool AllowReceive = true;
        internal HashSet<string> Claims = new(StringComparer.Ordinal);
        public bool Authorizes(NativeCompanionRelationshipState state, NativeCompanionLifecycleCommand command,
            NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> entitlements,
            IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants) => true;
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => true;
        public bool AuthorizesLifecycle(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionLifecycleReceivingRequest request) => true;
        public bool CanClaimReceipts(NativeCompanionLifecycleReceivingState state, IReadOnlyList<string> ids) =>
            ids.All(id => !Claims.Contains(id));
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionLifecycleReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
    }

    [Fact]
    public void LifecycleReceivesIndependentIndividualsAndRebindsEarnedGrantsWithoutRefilling()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        NativeVerifiedRecipientAcquisitionProjection Scope(string suffix)
        {
            var source = "class." + suffix;
            var occurrence = "occurrence." + suffix;
            var access = new NativeFeatureAcquisitionIdentity("class-feature." + suffix + ".access",
                source, occurrence, 1, NativeAutomaticClassAcquisition.DecisionId, 1);
            var training = new NativeFeatureAcquisitionIdentity("class-feature." + suffix + ".training",
                source, occurrence, 2, NativeAutomaticClassAcquisition.DecisionId, 2);
            return new(owner, 7, catalog.RulesetId, catalog.Fingerprint, source, occurrence, 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!]);
        }
        var scopes = new[] { Scope("a"), Scope("b") };
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, scopes)!);
        var invocation = entitlements.Single(e => e.SourceId == "class.a");
        NativeCompanionIndividualEvidence Individual(string id, int hp, int dice, int resource,
            NativeCreatureStatisticInputs? permanent = null)
        {
            var request = Request(id) with { Permanent = permanent };
            var projected = projector.ProjectEffective(request);
            var health = new NativeHealthState(id, 3, projected.Values["hit-points.maximum"].Value!.Value, hp,
                null, false, false, projected.HitDice.Select(d => new NativeHitDiePool(d, dice)).ToArray());
            return new(request, 5, health, projected.Resources.Select(r => r with { Current = resource }).ToArray());
        }
        var old = Individual("runner-a", 4, 1, 1, new(AbilityAdditions: new Dictionary<string, int> { ["strength"] = 2 }));
        var successor = Individual("runner-b", 7, 0, 2);
        var relationship = new NativeCompanionRelationship(ownerId, "relationship-a", old.Projection.DefinitionId,
            old.Projection.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            entitlements.Select(e => e.OccurrenceId).ToArray());
        var state = new NativeCompanionLifecycleReceivingState(owner, 7, new(ownerId, 0, []), scopes, [], old);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionIndividualRevision Revision(NativeCompanionIndividualEvidence e) =>
            new(e.Projection.OccurrenceId, e.StateRevision, e.Health.Revision);
        NativeCompanionLifecycleReceivingRequest RequestFor(NativeCompanionLifecycleOperation operation,
            string procedure, NativeCompanionRelationship? proposed = null, NativeHealthCommand? recovery = null) =>
            new(catalog.RulesetId, catalog.Fingerprint, state.CharacterRevision, Revision(state.Individual),
                new("lifecycle-" + state.Relationships.Revision, state.Relationships.Revision, ownerId, relationship.RelationshipId,
                    new(procedure, invocation.OccurrenceId, operation, NativeCompanionPersistence.Bonded), proposed),
                state.Replacement is { } replacement ? Revision(replacement) : null, recovery);
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleReceivingRequest r) =>
            NativeCompanionLifecycleReceiving.Plan(catalog, state, r, authority);
        void Receive(NativeCompanionLifecycleReceivingPlan plan)
        {
            Assert.Equal("ready-for-owner-commit", plan.Status);
            foreach (var id in plan.NewReceiptIds!) Assert.True(authority.Claims.Add(id));
            state = state with { Relationships = plan.Relationships!,
                Individual = state.Replacement ?? (plan.Recovery?.State is { } health
                    ? state.Individual with { Health = health } : state.Individual), Replacement = null };
        }

        // Acquisition consumes the real owner's saved state rather than
        // initializing health or resource balances from the new relationship.
        var bond = Plan(RequestFor(NativeCompanionLifecycleOperation.Bond, "bond", relationship));
        Assert.Equal(6, bond.EffectiveCreature!.Values["skill.test.total"].Value);
        Assert.Contains(bond.Grants!.Applicability, g => g.Grant.Persistence == "learned" && g.Status == "requires-state-owner");
        Receive(bond);
        var dismiss = Plan(RequestFor(NativeCompanionLifecycleOperation.Dismiss, "dismiss"));
        Assert.Equal(NativeCompanionDeployment.Dismissed, Assert.Single(dismiss.Relationships!.Maintained).Deployment);
        Receive(dismiss);
        Assert.Same(old, state.Individual);
        Receive(Plan(RequestFor(NativeCompanionLifecycleOperation.Return, "return")));
        Assert.Same(old, state.Individual);
        Assert.Equal(4, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(state.Individual.Resources).Current);
        Assert.Equal(1, Assert.Single(state.Individual.Health.HitDice).Remaining);

        var heal = new NativeHealthCommand("heal", state.Individual.Health.Revision, NativeHealthOperation.Heal, 2);
        var recoveryRequest = RequestFor(NativeCompanionLifecycleOperation.Recover, "recover", recovery: heal);
        authority.AllowReceive = false;
        var refused = Plan(recoveryRequest);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Recovery);
        Assert.Equal(4, state.Individual.Health.CurrentHitPoints);
        authority.AllowReceive = true;
        var recovered = Plan(recoveryRequest);
        Assert.Equal(6, recovered.Recovery!.State!.CurrentHitPoints);
        Assert.Equal(relationship, Assert.Single(recovered.Relationships!.Maintained));
        Receive(recovered);
        Assert.Equal("stale-revision", Plan(recoveryRequest).Status);
        var fromZero = state with { Individual = state.Individual with { Health = state.Individual.Health with { CurrentHitPoints = 0 } } };
        Assert.Equal("receiver-required", NativeCompanionLifecycleReceiving.Plan(catalog, fromZero,
            RequestFor(NativeCompanionLifecycleOperation.Restore, "restore",
                recovery: new("restore-zero", state.Individual.Health.Revision, NativeHealthOperation.Heal, 2)), authority).Status);
        var dead = fromZero with { Individual = fromZero.Individual with { Health = fromZero.Individual.Health with { Dead = true } } };
        Assert.Equal("dead", NativeCompanionLifecycleReceiving.Plan(catalog, dead,
            RequestFor(NativeCompanionLifecycleOperation.Restore, "restore",
                recovery: new("restore-dead", state.Individual.Health.Revision, NativeHealthOperation.Heal, 2)), authority).Status);

        state = state with { Replacement = successor };
        var proposed = relationship with { CreatureOccurrenceId = successor.Projection.OccurrenceId };
        var replacementRequest = RequestFor(NativeCompanionLifecycleOperation.Replace, "replace", proposed);
        Assert.Equal("invalid-input", Plan(replacementRequest with
        {
            Command = replacementRequest.Command with { ProposedRelationship = proposed with { InvocationOccurrenceIds = [invocation.OccurrenceId] } }
        }).Status);
        var replacement = Plan(replacementRequest);
        Assert.Equal("ready-for-owner-commit", replacement.Status);
        Assert.Equal("runner-a", replacement.PreviousCreatureOccurrenceId);
        Assert.Equal("runner-b", replacement.EffectiveCreature!.OccurrenceId);
        Assert.Equal(5, replacement.EffectiveCreature.Values["skill.test.total"].Value);
        Assert.Equal(2, Assert.Single(replacement.Grants!.Contributions, g => g.EffectKind == "skill-modifier").Provenance.Count);
        Assert.Contains(replacement.Grants.Applicability, g => g.Grant.Persistence == "learned" && g.Status == "requires-state-owner");
        Assert.Null(replacement.Recovery);
        Assert.All(replacement.Revisions!.Where(r => r.Domain == "health"), r => Assert.Equal(r.ExpectedRevision, r.CandidateRevision));
        Receive(replacement);
        Assert.Same(successor, state.Individual);
        Assert.Equal(7, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(state.Individual.Health.HitDice).Remaining);
        Assert.Equal(2, Assert.Single(state.Individual.Resources).Current);
        Assert.Equal(4, old.Health.CurrentHitPoints);
        Assert.NotEqual(Assert.Single(old.Health.HitDice).Entitlement.OccurrenceId,
            Assert.Single(successor.Health.HitDice).Entitlement.OccurrenceId);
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
