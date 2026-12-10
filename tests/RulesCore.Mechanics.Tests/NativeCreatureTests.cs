using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCreatureTests
{
    [Fact]
    public void SourceInitiativeProficiencyDoesNotSilentlyBecomeDexterity()
    {
        var root = Path.Combine(Path.GetTempPath(), "rc-creature-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "creatures.json"), """
                {"monsters":[
                    {"id":"monster.proficient","name":"Proficient","kind":"monster",
                     "definition":{"dex":9,"initiative":{"proficiency":2},"cr":{"cr":"10"}}},
                    {"id":"monster.normal","name":"Normal","kind":"monster",
                     "definition":{"dex":15,"cr":"1/4"}},
                    {"id":"monster.explicit","name":"Explicit","kind":"monster",
                     "definition":{"dex":15,"initiative":{"bonus":7},"cr":"1"}}
                ]}
                """);
            var snapshot = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var projector = new NativeCreatureProjector(snapshot);
            var proficient = projector.Project("monster.proficient");
            Assert.Equal("unsupported", proficient.Values["initiative"].Status);
            Assert.Null(proficient.Values["initiative"].Value);
            Assert.Equal("10", proficient.ChallengeRating);
            Assert.Contains(proficient.Issues, issue => issue.Code == "initiative-profile-unconverted");
            Assert.Equal(2, projector.Project("monster.normal").Values["initiative"].Value);
            Assert.Equal("1/4", projector.Project("monster.normal").ChallengeRating);
            Assert.Equal(7, projector.Project("monster.explicit").Values["initiative"].Value);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private sealed class ProjectedSaveAuthority(NativeEffectiveCreatureProjection expected, bool permit = true)
        : INativeProjectedSavingThrowAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest request) =>
            permit && expected.RulesetId == c.RulesetId && expected.Fingerprint == c.Fingerprint &&
            request.ActorId == "direct-actor" &&
            expected.SavingThrowBases?.GetValueOrDefault(request.SaveId) == request.Training;
        public bool AuthorizesProjectedProficiency(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest request,
            NativeProjectedSavingThrowProficiency proficiency) =>
            Authorizes(c,request) && proficiency.IndividualOccurrenceId == expected.OccurrenceId;
    }

    [Fact]
    public void DirectTypedStatblockNeedsNoSeparateEffectiveProfile()
    {
        var root = Path.Combine(Path.GetTempPath(), "rc-statblock-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "creatures.json"), """
                {"entries":[
                    {"id":"rule.monster-statblock-foundation","name":"Foundation","kind":"rule"},
                    {"id":"rule.creature-type-inheritance","name":"Type rule","kind":"rule",
                     "genericParent":{"id":"creature","naturalWeaponCompetency":false}},
                    {"id":"creature-type.fixture-parent","name":"Parent","kind":"creatureType","parent":"creature",
                     "hitDie":8,"naturalWeaponCompetency":true,"savingThrowDefaults":{"strong":["fortitude"]},
                     "senses":[{"kind":"darkvision","rangeFeet":60}]},
                    {"id":"creature-type.fixture-child","name":"Child","kind":"creatureType","parent":"creature-type.fixture-parent",
                     "savingThrowDefaults":{"strong":["reflex"]},"senses":[{"kind":"low-light-vision"}]},
                    {"id":"monster.direct","name":"Direct","kind":"monster","definition":{
                        "abilityScores":{"strength":14,"dexterity":12,"constitution":12,"wisdom":10},
                        "sizeId":"size.medium","defenseContributions":{"natural-armor":2,"size":0},
                        "baseAttackBonus":2,"proficiencyBonus":2,"baseSaves":{"fortitude":1,"reflex":0,"will":0},
                        "proficientSaves":["strength"],"movementSpeeds":{"walk":30},"resources":[],
                        "creatureTypeId":"creature-type.fixture-child",
                        "hitDice":[{"poolId":"innate","sourceId":"monster.direct","fixedCount":2,"fixedBaseHitPoints":9}],
                        "naturalAttacks":[{"id":"bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"jaw",
                          "damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}]
                    }},
                    {"id":"monster.override","name":"Override","kind":"monster","definition":{
                        "abilityScores":{"strength":14,"dexterity":12},"baseAttackBonus":2,"proficiencyBonus":2,
                        "nativeEffectiveProfile":{"baseAttackBonus":null,"proficiencyBonus":3}
                    }},
                    {"id":"monster.cr-override","name":"CR override","kind":"monster",
                     "statBlockFoundationId":"rule.monster-statblock-foundation","definition":{
                       "cr":"1/4","nativeEffectiveProfile":{"challengeRating":9}
                    }},
                    {"id":"monster.cr-explicit","name":"CR explicit","kind":"monster",
                     "statBlockFoundationId":"rule.monster-statblock-foundation","definition":{
                       "cr":"1/4","nativeEffectiveProfile":{"challengeRating":9,"proficiencyBonus":null}
                    }},
                    {"id":"monster.cr-native","name":"CR native","kind":"monster",
                     "statBlockFoundationId":"rule.monster-statblock-foundation","definition":{
                       "cr":"9","nativeEffectiveProfile":{"baseAttackBonus":1}
                    }}
                ]}
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var projector = new NativeCreatureProjector(catalog);
            var direct = projector.ProjectEffective(new(catalog.RulesetId,catalog.Fingerprint,"monster.direct","direct-a",[],
                VerifiedFunctionalAnatomyIds:["jaw"]));
            Assert.Equal("partial",direct.Status);
            Assert.Equal(11,direct.Values["hit-points.maximum"].Value);
            Assert.Equal(13,direct.Values["ac.normal"].Value);
            Assert.Equal(2,direct.Values["save.fortitude"].Value);
            Assert.Equal(4,direct.Values["save.strength"].Value);
            Assert.Equal(8,Assert.Single(direct.HitDice).Faces);
            Assert.Equal(60,direct.Senses!["sense.darkvision"]);
            Assert.Equal(new[]{"reflex"},direct.TypeDefaults!.StrongSaves);
            Assert.Equal(true,direct.TypeDefaults.NaturalWeaponCompetency);
            Assert.Contains(direct.TypeDefaults.Senses,s=>s.Kind=="low-light-vision" && s.RangeFeet is null);
            var save = new NativeVerifiedSavingThrowRequest("encounter","save","direct-actor","source",
                catalog.RulesetId,catalog.Fingerprint,"strength",14,direct.SavingThrowBases!["strength"],10,null,false,[]);
            var result = NativeVerifiedSavingThrow.Resolve(catalog,save,new ProjectedSaveAuthority(direct));
            Assert.Equal("resolved",result.Status);
            Assert.True(result.Succeeded);
            Assert.Equal(14,result.Total);
            Assert.Equal("unauthorized",NativeVerifiedSavingThrow.Resolve(catalog,save with {
                Training=save.Training with { ProjectedProficiency=new("other-individual",2) }
            },new ProjectedSaveAuthority(direct)).Status);
            var fort = NativeVerifiedSavingThrow.Resolve(catalog,save with {
                SaveId="fortitude",Dc=12,Training=direct.SavingThrowBases["fortitude"]
            },new ProjectedSaveAuthority(direct));
            Assert.Equal("resolved",fort.Status);
            Assert.True(fort.Succeeded);
            Assert.Equal(12,fort.Total);
            Assert.Equal(4,Assert.Single(direct.NaturalAttackAccuracy).Modifier);
            Assert.Equal(new NativeContextualDamageDice("piercing",1,4,2),
                Assert.Single(Assert.Single(direct.NaturalAttackProfiles!).DamageDice));
            var over = projector.ProjectEffective(new(catalog.RulesetId,catalog.Fingerprint,"monster.override","override-a",[]));
            Assert.Equal(14,over.Values["ability.strength.score"].Value);
            Assert.Equal("unsupported",over.Values["combat.base-attack-bonus"].Status);
            Assert.Equal(3,over.Values["proficiency.bonus"].Value);
            NativeEffectiveCreatureProjection From(string id) => projector.ProjectEffective(
                new(catalog.RulesetId,catalog.Fingerprint,id,"individual",[]));
            Assert.Equal(4,From("monster.cr-override").Values["proficiency.bonus"].Value);
            Assert.Equal("unsupported",From("monster.cr-explicit").Values["proficiency.bonus"].Status);
            Assert.Equal("unsupported",From("monster.cr-native").Values["proficiency.bonus"].Status);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void SourceShapedCreatureIsPartialAndDoesNotInventTouchArmorClass()
    {
        var root = Path.Combine(Path.GetTempPath(), "rc-creature-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "creature.json"), """
                {"id":"monster.sample","name":"Sample","kind":"monster",
                 "definition":{"str":8,"dex":15,"con":10,"int":10,"wis":8,"cha":8,
                               "ac":[15],"hp":{"average":10},"speed":{"walk":30},
                               "action":[{"name":"Source-only attack","entries":["Unconverted"]}]}}
                """);
            var snapshot = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var result = new NativeCreatureProjector(snapshot).Project("monster.sample");
            Assert.Equal("partial", result.Status);
            Assert.Equal(15, result.Values["ac.normal"].Value);
            Assert.Equal("unsupported", result.Values["ac.touch"].Status);
            Assert.Equal(10, result.Values["hit-points.maximum"].Value);
            Assert.Contains(result.Issues, issue => issue.Code == "source-conversion-required");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }
}
