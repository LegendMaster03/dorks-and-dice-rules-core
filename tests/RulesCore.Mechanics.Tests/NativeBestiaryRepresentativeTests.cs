using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>Provisional native authoring examples, not promoted Bestiary data or
/// final numerical balance. No source-shaped fields, legacy CR conversion,
/// Family dependency or NPC class is required to project these statistics.</summary>
public sealed class NativeBestiaryRepresentativeTests
{
    private const string Fixture = """
        {"entries":[
          {"id":"creature-type.beast","name":"Beast","kind":"creatureType"},
          {"id":"rule.low-light-vision","name":"Low-Light Vision","kind":"rule",
            "effects":[{"actualLightLevel":"dim","perceivedLightLevel":"bright"}]},
          {"id":"trait.low-light-vision","name":"Low-Light Vision","kind":"trait","rule":"rule.low-light-vision"},
          {"id":"skill.listen","name":"Listen","kind":"skill","defaultAbility":"wisdom"},
          {"id":"skill.spot","name":"Spot","kind":"skill","defaultAbility":"wisdom"},
          {"id":"skill.tracking","name":"Tracking","kind":"skill","defaultAbility":"wisdom"},
          {"id":"skill.move-silently","name":"Move Silently","kind":"skill","defaultAbility":"dexterity"},
          {"id":"monster.fixture-owl","name":"Owl (native authoring fixture)","kind":"monster",
            "traitGrants":[{"traitId":"trait.low-light-vision"}],"definition":{
            "creatureTypeId":"creature-type.beast","sizeId":"size.tiny",
            "abilityScores":{"strength":4,"dexterity":14,"constitution":10,"intelligence":2,"wisdom":14,"charisma":6},
            "hitDice":[{"poolId":"innate","sourceId":"monster.fixture-owl","faces":4,"fixedCount":1,"fixedBaseHitPoints":2}],
            "baseAttackBonus":0,"proficiencyBonus":2,
            "defenseContributions":{"size":2},
            "baseSaves":{"fortitude":0,"reflex":2,"will":0},"proficientSaves":[],
            "movementSpeeds":{"walk":5,"fly":60},
            "skills":{"skill.listen":{"proficient":true},"skill.spot":{"proficient":true},"skill.move-silently":{"proficient":true}},
            "competencies":{},"resources":[],"damageDefenses":[],"innateSpells":[],
            "attackDamageRiders":[],"attackConditionRiders":[],"regeneration":[],
            "naturalAttacks":[{"id":"talons","delivery":"melee","governingAbility":"dexterity","functionalAnatomyId":"talons",
              "damageProfile":{"damageDice":[{"damageTypeId":"slashing","count":1,"faces":2}],"reachFeet":5}}]
          }},
          {"id":"monster.fixture-wolf","name":"Wolf (native authoring fixture)","kind":"monster",
            "traitGrants":[{"traitId":"trait.low-light-vision"}],"definition":{
            "creatureTypeId":"creature-type.beast","sizeId":"size.medium",
            "abilityScores":{"strength":14,"dexterity":14,"constitution":14,"intelligence":3,"wisdom":14,"charisma":6},
            "hitDice":[{"poolId":"innate","sourceId":"monster.fixture-wolf","faces":8,"fixedCount":3,"fixedBaseHitPoints":13}],
            "baseAttackBonus":2,"proficiencyBonus":2,
            "defenseContributions":{"size":0,"natural-armor":1},
            "baseSaves":{"fortitude":2,"reflex":2,"will":0},"proficientSaves":[],
            "movementSpeeds":{"walk":40},
            "skills":{"skill.listen":{"proficient":true},"skill.tracking":{"proficient":true},"skill.move-silently":{"proficient":true}},
            "competencies":{},"resources":[],"damageDefenses":[],"innateSpells":[],
            "attackDamageRiders":[],"attackConditionRiders":[],"regeneration":[],
            "naturalAttacks":[{"id":"bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"jaw",
              "damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":6}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}]
          }}
        ]}
        """;

    private static void WithCatalog(string json, Action<NativeCatalogSnapshot> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "rc-native-bestiary-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "creatures.json"), json);
            check(NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static NativeEffectiveCreatureProjection Project(NativeCatalogSnapshot catalog, string creature,
        params string[] anatomy) => new NativeCreatureProjector(catalog).ProjectEffective(
            new(catalog.RulesetId, catalog.Fingerprint, "monster.fixture-" + creature, creature + "-individual", [],
                VerifiedFunctionalAnatomyIds: anatomy));

    [Theory]
    [InlineData("owl", "talons", 2, 1, 12, 14, 14, 12, 12, 2, 2, 0)]
    [InlineData("wolf", "jaw", 19, 3, 11, 13, 12, 11, 10, 4, 6, 2)]
    public void OrdinaryNativeStatisticsResolveWithoutImportedTotals(string creature, string anatomy,
        int hp, int dice, int baseAc, int normalAc, int touchAc, int flatAc, int exposedTouchAc,
        int accuracy, int damageFaces, int damageModifier)
    {
        WithCatalog(Fixture, catalog =>
        {
            var effective = Project(catalog, creature, anatomy);
            Assert.Equal("partial", effective.Status);
            Assert.Equal(hp, effective.Values["hit-points.maximum"].Value);
            Assert.Equal(dice, effective.Values["hit-dice.maximum"].Value);
            Assert.Equal(baseAc, effective.Values["ac.base"].Value);
            Assert.Equal(normalAc, effective.Values["ac.normal"].Value);
            Assert.Equal(touchAc, effective.Values["ac.touch"].Value);
            Assert.Equal(flatAc, effective.Values["ac.flat-footed"].Value);
            Assert.Equal(exposedTouchAc, effective.Values["ac.touch-flat-footed"].Value);
            var contributions = Assert.IsAssignableFrom<IReadOnlyDictionary<string, int>>(effective.DefenseContributions);
            Assert.Equal(baseAc, NativeDefenses.EvaluateBase(contributions));
            Assert.Equal(normalAc, NativeDefenses.Evaluate(NativeDefenseProfile.Normal, contributions));
            Assert.Equal(touchAc, NativeDefenses.Evaluate(NativeDefenseProfile.Touch, contributions));
            Assert.Equal(flatAc, NativeDefenses.Evaluate(NativeDefenseProfile.FlatFooted, contributions));
            Assert.Equal(exposedTouchAc, NativeDefenses.Evaluate(NativeDefenseProfile.TouchFlatFooted, contributions));
            Assert.Equal(2, effective.Values["initiative"].Value);
            Assert.Equal(2, effective.Values["proficiency.bonus"].Value);
            Assert.Equal(accuracy, Assert.Single(effective.NaturalAttackAccuracy).Modifier);
            var damage = Assert.Single(Assert.Single(effective.NaturalAttackProfiles!).DamageDice);
            Assert.Equal(damageFaces, damage.Faces);
            Assert.Equal(damageModifier, damage.StaticModifier);
            Assert.Equal(9, effective.SavingThrowBases!.Count);
            Assert.Equal(4, effective.Values["skill.listen.total"].Value);
            Assert.Empty(effective.Resources);
            Assert.Null(effective.ChallengeRating);
            Assert.Null(effective.Senses);
        });
    }

    [Theory]
    [InlineData("owl")]
    [InlineData("wolf")]
    public void LowLightUsesCanonicalTraitRatherThanInventedNumericSense(string creature)
    {
        WithCatalog(Fixture, catalog =>
        {
            Assert.True(catalog.TryGetById("monster.fixture-" + creature, out var record));
            Assert.True(NativeTraitGrantCatalog.TryReadGrants(record!.Definition, out var grants));
            var grant = Assert.Single(grants);
            Assert.Equal("trait.low-light-vision", grant.TraitId);
            Assert.Equal(0, grant.RequiredTrainingLevel);
            Assert.Empty(grant.RequiredFactIds!);
            Assert.True(catalog.TryGetById(grant.TraitId, out var trait));
            Assert.True(NativeTraitDefinitionCatalog.IsTrait(trait));
            Assert.Equal("rule.low-light-vision", trait!.Definition.GetProperty("rule").GetString());
            Assert.True(catalog.TryGetById("rule.low-light-vision", out var rule));
            var effect = Assert.Single(rule!.Definition.GetProperty("effects").EnumerateArray());
            Assert.Equal("dim", effect.GetProperty("actualLightLevel").GetString());
            Assert.Equal("bright", effect.GetProperty("perceivedLightLevel").GetString());
            // Authored reference only: the existing creature projector does
            // not receive this trait. Do not manufacture a range or claim
            // executable light perception from catalog validation.
            Assert.Null(Project(catalog, creature, creature == "owl" ? "talons" : "jaw").Senses);
        });
    }

    [Fact]
    public void AnatomyDependencyAndMovementAreIndependent()
    {
        WithCatalog(Fixture, catalog =>
        {
            var owl = Project(catalog, "owl");
            Assert.Equal(60, owl.Values["movement.fly"].Value);
            Assert.Equal(5, owl.Values["movement.walk"].Value);
            Assert.Empty(owl.NaturalAttackAccuracy);
            Assert.Contains(owl.Issues, issue => issue.Code == "attack-accuracy-unresolved");
            var wolf = Project(catalog, "wolf", "jaw");
            Assert.Equal(40, wolf.Values["movement.walk"].Value);
            Assert.False(wolf.Values.ContainsKey("movement.fly"));
            Assert.Single(wolf.NaturalAttackAccuracy);
        });
    }

    [Fact]
    public void TuningAuthoredConstitutionRecomputesHpAndSaves()
    {
        // Only a fixture edit: no new balancing layer or runtime override.
        WithCatalog(Fixture.Replace("\"constitution\":14", "\"constitution\":16", StringComparison.Ordinal), catalog =>
        {
            var wolf = Project(catalog, "wolf", "jaw");
            Assert.Equal(22, wolf.Values["hit-points.maximum"].Value);
            Assert.Equal(5, wolf.Values["save.fortitude"].Value);
            Assert.Equal(3, wolf.Values["save.constitution"].Value);
            Assert.Equal(4, Assert.Single(wolf.NaturalAttackAccuracy).Modifier);
            Assert.Equal(11, wolf.Values["ac.base"].Value);
            Assert.Equal(13, wolf.Values["ac.normal"].Value);
            Assert.Equal(12, wolf.Values["ac.touch"].Value);
            Assert.Equal(11, wolf.Values["ac.flat-footed"].Value);
            Assert.Equal(10, wolf.Values["ac.touch-flat-footed"].Value);
        });
    }

    [Fact]
    public void DexterityTuningUsesAllSharedDefenseProfiles()
    {
        // Positive Dexterity is excluded when flat-footed; negative
        // Dexterity remains. Base AC is independent of either.
        WithCatalog(Fixture.Replace("\"dexterity\":14", "\"dexterity\":8", StringComparison.Ordinal), catalog =>
        {
            var wolf = Project(catalog, "wolf", "jaw");
            Assert.Equal(11, wolf.Values["ac.base"].Value);
            Assert.Equal(10, wolf.Values["ac.normal"].Value);
            Assert.Equal(9, wolf.Values["ac.touch"].Value);
            Assert.Equal(10, wolf.Values["ac.flat-footed"].Value);
            Assert.Equal(9, wolf.Values["ac.touch-flat-footed"].Value);
        });
    }
}
