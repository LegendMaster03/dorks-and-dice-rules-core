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
                 "naturalAttacks":[{"id":"bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"jaw",
                   "damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}],
                 "damageDefenses":[{"id":"fire-resistance","damageTypeId":"fire","kind":"resistance","amount":50},
                   {"id":"cold-immunity","damageTypeId":"cold","kind":"immunity"},
                   {"id":"piercing-reduction","damageTypeId":"piercing","kind":"reduction","amount":2},
                   {"id":"fire-vulnerability","damageTypeId":"fire","kind":"vulnerability","amount":10}],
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
                 "innateSpells":[{"id":"inherent-cantrip","spellId":"spell.fixture","castingAbility":"wisdom","method":"component"}],
                 "resources":[]
               }}},
              {"id":"monster.native-test-rider","name":"Native Test Rider","kind":"monster",
               "definition":{"nativeEffectiveProfile":{
                 "abilityScores":{"strength":14,"dexterity":12,"constitution":12,"intelligence":3,"wisdom":10,"charisma":8},
                 "sizeId":"size.medium","movementSpeeds":{"walk":40},
                 "defenseContributions":{"natural-armor":2,"size":0},
                 "hitDice":[{"poolId":"innate","sourceId":"monster.native-test-rider","faces":8,"baseHitPointGains":[4,5]}],
                 "baseAttackBonus":3,"proficiencyBonus":2,"naturalAttacks":[
                   {"id":"bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"jaw",
                    "damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}],
                 "attackDamageRiders":[{"id":"venom-damage","attackProfileId":"bite","damageDice":[{"damageTypeId":"poison","count":1,"faces":4}]}],
                 "resources":[]
               }}},
              {"id":"monster.native-test-condition-rider","name":"Native Test Condition Rider","kind":"monster",
               "definition":{"nativeEffectiveProfile":{
                 "abilityScores":{"strength":14,"dexterity":12,"constitution":12,"intelligence":3,"wisdom":10,"charisma":8},
                 "sizeId":"size.medium","movementSpeeds":{"walk":40},
                 "defenseContributions":{"natural-armor":2,"size":0},
                 "hitDice":[{"poolId":"innate","sourceId":"monster.native-test-condition-rider","faces":8,"baseHitPointGains":[4,5]}],
                 "baseAttackBonus":3,"proficiencyBonus":2,"naturalAttacks":[
                   {"id":"bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"jaw",
                    "damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}],
                 "attackConditionRiders":[{"id":"venom-condition","attackProfileId":"bite","trigger":"damaging-hit",
                    "saveId":"fortitude","saveDc":12,"conditionId":"condition.rider-fixture","durationRounds":2}],
                 "resources":[]
               }}},
              {"id":"monster.native-test-regeneration","name":"Native Test Regeneration","kind":"monster",
               "definition":{"nativeEffectiveProfile":{
                 "abilityScores":{"strength":14,"dexterity":12,"constitution":12,"intelligence":3,"wisdom":10,"charisma":8},
                 "sizeId":"size.medium","movementSpeeds":{"walk":40},
                 "defenseContributions":{"natural-armor":2,"size":0},
                 "hitDice":[{"poolId":"innate","sourceId":"monster.native-test-regeneration","faces":8,"baseHitPointGains":[4,5]}],
                 "baseAttackBonus":3,"proficiencyBonus":2,
                 "regeneration":[{"id":"renewal","boundary":"start","amount":2,"minimumCurrentHitPoints":1,
                    "suppressingDamageTypes":["fire","acid"]}],
                 "resources":[{"id":"resource.test","maximum":2,"current":null,"recovery":"long-rest"}]
               }}},
              {"id":"monster.source-only","name":"Source Only","kind":"monster",
               "definition":{"str":10,"dex":12,"hp":{"average":6},"ac":[12],"action":[{"name":"Bite","entries":["Source prose"]}]}}
            ]}
            """);
        File.WriteAllText(Path.Combine(native, "rider-condition.json"),
            """{"id":"condition.rider-fixture","name":"Rider Fixture","kind":"condition","effects":[]}""");
        File.WriteAllText(Path.Combine(native, "skill.json"),
            """{"id":"skill.test","name":"Test Skill","kind":"skill","defaultAbility":"strength"}""");
        File.WriteAllText(Path.Combine(native, "training-skill.json"),
            """{"id":"skill.training-fixture","name":"Training Fixture","kind":"skill","defaultAbility":"strength"}""");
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
                 {"id":"learned","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.training-fixture","amount":7,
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
        File.WriteAllText(Path.Combine(native, "recipient-health-magic.json"), """
            [
              {"id":"spell.fixture","kind":"spell","name":"Test spell","level":0,"components":{},"time":[{"unit":"action","number":1}]},
              {"id":"class.f","name":"F","kind":"class","definition":{
                "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":8},
                "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.f.access"]},
                  {"level":2,"proficiencyBonus":2,"featureGrants":["class-feature.f.training"]}]}},
              {"id":"class-feature.f.access","name":"F access","kind":"classFeature","parentClass":"class.f","classLevel":1,
               "creatureAdvancementIds":["creature-advancement.class-fixture"],
               "companionInvocation":{"integration":"specialized","establishesAccess":true,"eligibility":{"sizes":["size.medium"]},
                 "advancementGrantSelectorIds":["f"],"procedureIds":["bond","dismiss","return","replace","release"]}},
              {"id":"class-feature.f.training","name":"F entitlements","kind":"classFeature","parentClass":"class.f","classLevel":2,
               "recipientGrants":[
                {"id":"hp","recipient":"companion","effectKind":"maximum-hp-addition","effectId":"hit-points.maximum","amount":3,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"dice","recipient":"companion","effectKind":"hit-die-pool","effectId":"hit-dice","amount":1,"dieFaces":8,"baseHitPointGain":4,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"armor","recipient":"companion","effectKind":"defense-contribution","effectId":"armor","amount":1,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"move","recipient":"companion","effectKind":"movement-speed","effectId":"walk","amount":45,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"flight","recipient":"companion","effectKind":"movement-speed","effectId":"fly","amount":30,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"resource","recipient":"companion","effectKind":"resource-entitlement","effectId":"resource.fixture.granted","amount":3,
                 "recovery":"long-rest","persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"spell","recipient":"companion","effectKind":"spell-access","effectId":"spell.fixture",
                 "castingAbility":"wisdom","castingMethod":"component","executor":"companion","resourceProvider":"companion",
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"f"},
                {"id":"personal-hp","recipient":"character","effectKind":"maximum-hp-addition","effectId":"hit-points.maximum","amount":3,
                 "persistence":"entitlement","repeatable":false},
                {"id":"personal-dice","recipient":"character","effectKind":"hit-die-pool","effectId":"hit-dice","amount":1,"dieFaces":8,"baseHitPointGain":4,
                 "persistence":"entitlement","repeatable":false},
                {"id":"personal-armor","recipient":"character","effectKind":"defense-contribution","effectId":"armor","amount":1,
                 "persistence":"entitlement","repeatable":false},
                {"id":"personal-move","recipient":"character","effectKind":"movement-speed","effectId":"walk","amount":35,
                 "persistence":"entitlement","repeatable":false},
                {"id":"personal-resource","recipient":"character","effectKind":"resource-entitlement","effectId":"resource.fixture.personal","amount":2,
                 "recovery":"short-or-long-rest","persistence":"entitlement","repeatable":false},
                {"id":"personal-spell","recipient":"character","effectKind":"spell-access","effectId":"spell.fixture",
                 "castingAbility":"wisdom","castingMethod":"component","executor":"character","resourceProvider":"character",
                 "persistence":"entitlement","repeatable":false}]},
              {"id":"class-feature.g.access","name":"G access","kind":"classFeature","parentClass":"class.g","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,"eligibility":{"sizes":["size.medium"]},
                 "advancementGrantSelectorIds":["g"]}},
              {"id":"class-feature.g.training","name":"G entitlements","kind":"classFeature","parentClass":"class.g","classLevel":2,
               "recipientGrants":[
                {"id":"hp","recipient":"companion","effectKind":"maximum-hp-addition","effectId":"hit-points.maximum","amount":3,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"g"},
                {"id":"dice","recipient":"companion","effectKind":"hit-die-pool","effectId":"hit-dice","amount":1,"dieFaces":8,"baseHitPointGain":4,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"g"},
                {"id":"armor","recipient":"companion","effectKind":"defense-contribution","effectId":"armor","amount":2,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"g"},
                {"id":"move","recipient":"companion","effectKind":"movement-speed","effectId":"walk","amount":50,
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"g"},
                {"id":"resource","recipient":"companion","effectKind":"resource-entitlement","effectId":"resource.fixture.granted","amount":3,
                 "recovery":"short-or-long-rest","persistence":"entitlement","repeatable":false,"eligibilityKey":"g"},
                {"id":"spell","recipient":"companion","effectKind":"spell-access","effectId":"spell.fixture",
                 "castingAbility":"wisdom","castingMethod":"component","executor":"companion","resourceProvider":"companion",
                 "persistence":"entitlement","repeatable":false,"eligibilityKey":"g"}]},
              {"id":"class-feature.h.access","name":"H access","kind":"classFeature","parentClass":"class.h","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,"eligibility":{"maximumHitDice":2},
                 "advancementGrantSelectorIds":["h"]}},
              {"id":"class-feature.i.access","name":"I access","kind":"classFeature","parentClass":"class.i","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,"eligibility":{},
                 "advancementGrantSelectorIds":["i"],"procedureIds":["replace"]}}
            ]
            """);
        File.WriteAllText(Path.Combine(native, "recipient-feats.json"), """
            [
              {"id":"feat.test-bond","name":"Test Bond","kind":"feat",
               "companionInvocation":{"integration":"limited","establishesAccess":true,
                 "eligibility":{"sizes":["size.medium"]},"procedureIds":["bond","manifest","dismiss","return","replace","release"]}},
              {"id":"feat.test-training","name":"Test Training","kind":"feat",
               "prerequisiteFeatIds":["feat.test-bond"],
               "companionInvocation":{"integration":"limited","establishesAccess":false,
                 "eligibility":{"sizes":["size.medium"]},"advancementGrantSelectorIds":["ft"]},
               "recipientGrants":[{"id":"bonus","recipient":"companion","effectKind":"skill-modifier",
                 "effectId":"skill.test","amount":3,"persistence":"entitlement","repeatable":false,"eligibilityKey":"ft"},
                 {"id":"personal","recipient":"character","effectKind":"skill-proficiency","effectId":"skill.test",
                 "persistence":"entitlement","repeatable":false}]},
              {"id":"feat.test-learning","name":"Test Learning","kind":"feat",
               "companionInvocation":{"integration":"limited","establishesAccess":false,
                 "eligibility":{"sizes":["size.medium"]},"advancementGrantSelectorIds":["learn"]},
               "recipientGrants":[
                 {"id":"learned-skill","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.test",
                  "amount":3,"persistence":"learned","repeatable":false,"eligibilityKey":"learn"},
                 {"id":"permanent-competency","recipient":"companion","effectKind":"competency-ranks","effectId":"competency.test",
                  "amount":2,"persistence":"creature-permanent","repeatable":false,"eligibilityKey":"learn"},
                 {"id":"permanent-constitution","recipient":"companion","effectKind":"ability-addition","effectId":"constitution",
                  "amount":2,"persistence":"creature-permanent","repeatable":false,"eligibilityKey":"learn"},
                 {"id":"temporary-hp-limit","recipient":"companion","effectKind":"maximum-hp-addition","effectId":"hit-points.maximum",
                  "amount":5,"persistence":"temporary","repeatable":false,"eligibilityKey":"learn"}]}
            ]
            """);
        File.WriteAllText(Path.Combine(native, "creature-advancement.json"), """
            [
              {"id":"creature-advancement.attack-capacity","kind":"creature-advancement","name":"Attack capacity fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.attack-capacity",
                 "progression":[{"milestone":1},{"milestone":2,"attackCapacity":[{"id":"ordinary-total","count":2}]},
                   {"milestone":3,"attackCapacity":[{"id":"ordinary-total","count":3}]}],
                 "electiveOpportunities":[{"id":"specialization","minimumMilestone":2,"optionIds":["additional-attack"]}],
                 "electiveOptions":[{"id":"additional-attack","contribution":{"milestone":1,
                   "attackCapacity":[{"id":"extra","count":1,"cumulative":true}]}}]}},
              {"id":"creature-advancement.elective-entitlements","kind":"creature-advancement","name":"Elective entitlement fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.elective-entitlements",
                 "progression":[{"milestone":1,"additionalHitDice":[{"poolId":"development","count":1,"faces":6,"baseHitPointGain":3}]}],
                 "electiveOpportunities":[{"id":"choice","minimumMilestone":2,"optionIds":["reserves"]}],
                 "electiveOptions":[{"id":"reserves","contribution":{"milestone":1,
                   "additionalHitDice":[{"poolId":"development","count":2,"faces":6,"baseHitPointGain":3}],
                   "resources":[{"id":"resource.creature-advancement.elective-reserve","maximum":3,"recovery":"long-rest"}]}}]}},
              {"id":"creature-advancement.elective-capabilities","kind":"creature-advancement","name":"Elective capability fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.elective-capabilities",
                 "progression":[{"milestone":1,"abilityAdditions":{"strength":2},
                   "capabilityRules":[{"kind":"movement","targetId":"walk","available":true}]}],
                 "electiveOpportunities":[{"id":"development","minimumMilestone":1,"optionIds":["mobility","conflict"]}],
                 "electiveOptions":[{"id":"mobility","contribution":{"milestone":1,"capabilityRules":[
                   {"kind":"movement","targetId":"walk","available":true,"movementSpeed":55},
                   {"kind":"sense","targetId":"sense.darkvision","available":true,"senseRange":90},
                   {"kind":"damageDefense","targetId":"fire-resistance","available":true,"defenseAmount":25},
                   {"kind":"movement","targetId":"fly","available":true}]}},
                   {"id":"conflict","contribution":{"milestone":1,"capabilityRules":[
                     {"kind":"movement","targetId":"walk","available":false}]}}]}},
              {"id":"creature-advancement.elective-capabilities-repeatable","kind":"creature-advancement","name":"Invalid repeatable capability option",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.elective-capabilities-repeatable",
                 "progression":[{"milestone":1}],
                 "electiveOpportunities":[{"id":"development","minimumMilestone":1,"optionIds":["mobility"]}],
                 "electiveOptions":[{"id":"mobility","repeatable":true,"contribution":{"milestone":1,
                   "capabilityRules":[{"kind":"movement","targetId":"walk","available":true,"movementSpeed":55}]}}]}},
              {"id":"creature-advancement.elective-fixture","kind":"creature-advancement","name":"Elective fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.elective-fixture",
                 "progression":[{"milestone":1,"abilityAdditions":{"strength":2}},{"milestone":2,"abilityAdditions":{"strength":4}}],
                 "electiveOpportunities":[{"id":"first","minimumMilestone":1,"optionIds":["stamina","study","practice"]},
                   {"id":"second","minimumMilestone":2,"optionIds":["stamina","study","practice","advanced-study"]},
                   {"id":"third","minimumMilestone":2,"optionIds":["practice","advanced-study"]}],
                 "electiveOptions":[{"id":"stamina","contribution":{"milestone":1,"additionalHitPoints":2}},
                   {"id":"study","contribution":{"milestone":1,"skillModifiers":{"skill.training-fixture":3}}},
                   {"id":"practice","repeatable":true,"contribution":{"milestone":1,"competencyRanks":{"competency.test":1}}},
                   {"id":"advanced-study","prerequisiteOptionIds":["study"],"contribution":{"milestone":1,"abilityAdditions":{"intelligence":2}}}]}},
              {"id":"creature-advancement.foundation-combat","kind":"creature-advancement","name":"Combat foundation fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.foundation-combat",
                 "progression":[{"milestone":1,"foundation":{"defenseContributions":{"natural-armor":1,"size":0},
                    "baseSaves":{"fortitude":2,"reflex":1,"will":0},"proficientSaves":["dexterity"],"proficiencyBonus":2},
                    "skillProficiencies":["skill.test"],"skillModifiers":{"skill.training-fixture":3},"competencyRanks":{"competency.test":2}},
                  {"milestone":2,"foundation":{"defenseContributions":{"natural-armor":3,"size":0},
                    "baseSaves":{"fortitude":3,"reflex":2,"will":1},"proficientSaves":["dexterity","wisdom"],"proficiencyBonus":3},
                    "skillProficiencies":["skill.test"],"skillModifiers":{"skill.training-fixture":4},"competencyRanks":{"competency.test":3}}]}},
              {"id":"creature-advancement.foundation-conflict","kind":"creature-advancement","name":"Conflicting foundation",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.foundation-conflict",
                 "progression":[{"milestone":1,"foundation":{"defenseContributions":{"natural-armor":5}}}]}},
              {"id":"creature-advancement.establishment-fixture","kind":"creature-advancement","name":"Establishment fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.establishment-fixture",
                 "progression":[{"milestone":1,"foundation":{"hitDice":[{"poolId":"development","count":1,"baseHitPointGain":2}],"baseAttackBonus":1,"proficiencyBonus":1}}]}},
              {"id":"creature-advancement.eligibility-definition","kind":"creature-advancement","name":"Definition eligibility",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.eligibility-definition",
                 "eligibility":[{"referencePoint":"definition","predicate":{"maximumHitDice":1}}],
                 "progression":[{"milestone":1,"foundation":{"hitDice":[{"poolId":"development","count":1,"faces":4,"baseHitPointGain":2}]}}]}},
              {"id":"creature-advancement.eligibility-foundation","kind":"creature-advancement","name":"Foundation eligibility",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.eligibility-foundation",
                 "eligibility":[{"referencePoint":"establishedFoundation","predicate":{"maximumHitDice":2}}],
                 "progression":[{"milestone":1,"additionalHitDice":[{"poolId":"development","count":1,"faces":4,"baseHitPointGain":2}]}]}},
              {"id":"creature-advancement.eligibility-effective","kind":"creature-advancement","name":"Effective eligibility",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.eligibility-effective",
                 "eligibility":[{"referencePoint":"effectiveProjection","predicate":{"maximumHitDice":2}}],
                 "progression":[{"milestone":1,"additionalHitDice":[{"poolId":"development","count":1,"faces":4,"baseHitPointGain":2}]}]}},
              {"id":"creature-advancement.possession-eligibility","kind":"creature-advancement","name":"Possession eligibility",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.possession-eligibility",
                 "eligibility":[{"referencePoint":"definition","predicate":{"capabilityPredicates":[
                   {"kind":"naturalAttack","targetId":"bite","requirement":"possessed"}]}}],
                 "progression":[{"milestone":1,"abilityMinimums":{"strength":14}}]}},
              {"id":"creature-advancement.availability-eligibility","kind":"creature-advancement","name":"Availability eligibility",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.availability-eligibility",
                 "eligibility":[{"referencePoint":"effectiveProjection","predicate":{"capabilityPredicates":[
                   {"kind":"naturalAttack","targetId":"bite","requirement":"available"}]}}],
                 "progression":[{"milestone":1,"abilityMinimums":{"strength":14}}]}},
              {"id":"creature-advancement.regeneration-fixture","kind":"creature-advancement","name":"Regeneration fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.regeneration-fixture",
                 "progression":[{"milestone":1,"capabilityRules":[{"kind":"regeneration","targetId":"renewal","available":false}]},
                   {"milestone":2,"capabilityRules":[{"kind":"regeneration","targetId":"renewal","available":true,"regenerationAmount":5}]}]}},
              {"id":"creature-advancement.condition-rider-fixture","kind":"creature-advancement","name":"Condition rider fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.condition-rider-fixture",
                 "progression":[{"milestone":1,"capabilityRules":[{"kind":"attackConditionRider","targetId":"venom-condition","available":false}]},
                   {"milestone":2,"capabilityRules":[{"kind":"attackConditionRider","targetId":"venom-condition","available":true,"riderSaveDc":15}]}]}},
              {"id":"creature-advancement.rider-fixture","kind":"creature-advancement","name":"Originating damage rider fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.rider-fixture",
                 "progression":[{"milestone":1,"capabilityRules":[{"kind":"attackDamageRider","targetId":"venom-damage","available":false}]},
                   {"milestone":2,"capabilityRules":[{"kind":"attackDamageRider","targetId":"venom-damage","available":true,
                     "riderDamageDice":[{"damageTypeId":"poison","count":2,"faces":6}]}]},
                   {"milestone":3,"capabilityRules":[{"kind":"attackDamageRider","targetId":"venom-damage","available":true},
                     {"kind":"naturalAttack","targetId":"bite","available":false}]}]}},
              {"id":"creature-advancement.rider-conflict","kind":"creature-advancement","name":"Conflicting rider fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.rider-conflict",
                 "progression":[{"milestone":1,"capabilityRules":[{"kind":"attackDamageRider","targetId":"venom-damage","available":true,
                   "riderDamageDice":[{"damageTypeId":"poison","count":3,"faces":6}]}]}]}},
              {"id":"creature-advancement.innate-magic","kind":"creature-advancement","name":"Innate magic fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.innate-magic",
                 "progression":[{"milestone":1,"capabilityRules":[{"kind":"innateSpell","targetId":"inherent-cantrip","available":false}]},
                   {"milestone":2,"capabilityRules":[{"kind":"innateSpell","targetId":"inherent-cantrip","available":true}]}]}},
              {"id":"creature-advancement.defense-capabilities","kind":"creature-advancement","name":"Damage defense fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.defense-capabilities",
                 "progression":[{"milestone":1,"capabilityRules":[{"kind":"damageDefense","targetId":"fire-resistance","available":true,"defenseAmount":25},
                   {"kind":"damageDefense","targetId":"cold-immunity","available":false},
                   {"kind":"damageDefense","targetId":"piercing-reduction","available":true,"defenseAmount":1},
                   {"kind":"damageDefense","targetId":"fire-vulnerability","available":false}]},
                 {"milestone":2,"capabilityRules":[{"kind":"damageDefense","targetId":"fire-resistance","available":true},
                   {"kind":"damageDefense","targetId":"cold-immunity","available":true},
                   {"kind":"damageDefense","targetId":"piercing-reduction","available":true},
                   {"kind":"damageDefense","targetId":"fire-vulnerability","available":true}]}]}},
              {"id":"creature-advancement.capability-fixture","kind":"creature-advancement","name":"Capability fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.capability-fixture","progression":[
                 {"milestone":1,"capabilityRules":[{"kind":"movement","targetId":"walk","available":false},{"kind":"sense","targetId":"sense.darkvision","available":false},{"kind":"naturalAttack","targetId":"bite","available":false}]},
                 {"milestone":2,"capabilityRules":[{"kind":"movement","targetId":"walk","available":true},{"kind":"sense","targetId":"sense.darkvision","available":true},{"kind":"naturalAttack","targetId":"bite","available":true},{"kind":"movement","targetId":"fly","available":true}]}]}},
              {"id":"creature-advancement.effectiveness-fixture","kind":"creature-advancement","name":"Effectiveness fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.effectiveness-fixture","progression":[
                 {"milestone":1,"capabilityRules":[{"kind":"movement","targetId":"walk","available":true,"movementSpeed":20},{"kind":"sense","targetId":"sense.darkvision","available":true,"senseRange":30},
                   {"kind":"naturalAttack","targetId":"bite","available":true,"damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":2}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}]},
                 {"milestone":2,"capabilityRules":[{"kind":"movement","targetId":"walk","available":true,"movementSpeed":50},{"kind":"sense","targetId":"sense.darkvision","available":true,"senseRange":90},
                   {"kind":"naturalAttack","targetId":"bite","available":true,"damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":2,"faces":6}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}]}]}},
              {"id":"creature-advancement.effectiveness-peer","kind":"creature-advancement","name":"Effectiveness peer",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.effectiveness-peer","progression":[
                 {"milestone":1,"capabilityRules":[{"kind":"sense","targetId":"sense.darkvision","available":true,"senseRange":15}]}]}},
              {"id":"creature-advancement.capability-peer","kind":"creature-advancement","name":"Capability peer",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.capability-peer","progression":[
                 {"milestone":1,"capabilityRules":[{"kind":"naturalAttack","targetId":"bite","available":false}]}]}},
              {"id":"creature-advancement.capability-invalid","kind":"creature-advancement","name":"Invalid capability",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.capability-invalid","progression":[
                 {"milestone":1,"capabilityRules":[{"kind":"unsupported-capability","targetId":"unknown","available":true}]}]}},
              {"id":"class.progression-fixture","kind":"class","name":"Progression fixture","definition":{
                "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":8},
                "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.progression-fixture.access"]},
                  {"level":2,"proficiencyBonus":2,"featureGrants":[]}]}},
              {"id":"class-feature.progression-fixture.access","kind":"classFeature","name":"Progression access",
               "parentClass":"class.progression-fixture","classLevel":1,
               "creatureAdvancementIds":["creature-advancement.roster-fixture"],
               "companionInvocation":{"integration":"specialized","establishesAccess":true,
                 "eligibility":{"sizes":["size.medium"]},"procedureIds":["bond","dismiss","return","release"]}},
              {"id":"creature-advancement.roster-fixture","kind":"creature-advancement","name":"Roster progression fixture",
               "definition":{"authority":"characterClass","authoritySourceId":"class.progression-fixture","progression":[
                 {"milestone":1,"additionalHitDice":[{"poolId":"development","count":1,"faces":6,"baseHitPointGain":3}],
                  "resources":[{"id":"resource.creature-advancement.roster","maximum":2,"recovery":"long-rest"}]},
                 {"milestone":2,"additionalHitDice":[{"poolId":"development","count":2,"faces":6,"baseHitPointGain":3}],
                  "resources":[{"id":"resource.creature-advancement.roster","maximum":3,"recovery":"long-rest"}]}],
                 "electiveOpportunities":[{"id":"second","minimumMilestone":2,"optionIds":["stamina","reserves"]}],
                 "electiveOptions":[{"id":"stamina","contribution":{"milestone":1,"additionalHitPoints":2}},
                   {"id":"reserves","contribution":{"milestone":1,
                     "additionalHitDice":[{"poolId":"development","count":2,"faces":6,"baseHitPointGain":3}],
                     "resources":[{"id":"resource.creature-advancement.elective-reserve","maximum":3,"recovery":"long-rest"}]}}]}},
              {"id":"class.retained-fixture","kind":"class","name":"Retained fixture","definition":{
                "verifiedFeatureAcquisition":"automatic-progression-v1","hitDie":{"number":1,"faces":8},
                "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.retained-fixture.access"]}]}},
              {"id":"class-feature.retained-fixture.access","kind":"classFeature","name":"Retained access",
               "parentClass":"class.retained-fixture","classLevel":1,
               "creatureAdvancementIds":["creature-advancement.retained-fixture"],
               "companionInvocation":{"integration":"specialized","establishesAccess":true,
                 "eligibility":{"sizes":["size.medium"]},"procedureIds":["bond","dismiss","return","release"]}},
              {"id":"creature-advancement.retained-fixture","kind":"creature-advancement","name":"Retained progression fixture",
               "definition":{"authority":"characterClass","authoritySourceId":"class.retained-fixture",
                 "progression":[{"milestone":1,
                   "foundation":{"hitDice":[{"poolId":"foundation","count":1,"baseHitPointGain":2}],"baseAttackBonus":1,"proficiencyBonus":1},
                   "additionalHitDice":[{"poolId":"practice","count":2,"faces":6,"baseHitPointGain":3}],
                   "resources":[{"id":"resource.creature-advancement.retained","maximum":3,"recovery":"long-rest"}],
                   "capabilityRules":[{"kind":"movement","targetId":"walk","available":false},
                     {"kind":"naturalAttack","targetId":"bite","available":false}]}]}},
              {"id":"creature-advancement.class-fixture","kind":"creature-advancement","name":"Class fixture",
               "definition":{"authority":"characterClass","authoritySourceId":"class.f","progression":[
                 {"milestone":1,"foundation":{"hitDice":[{"poolId":"development","count":1,"baseHitPointGain":2}],"baseAttackBonus":1,"proficiencyBonus":1}},
                 {"milestone":2,"foundation":{"hitDice":[{"poolId":"development","count":2,"baseHitPointGain":2}],"baseAttackBonus":2,"proficiencyBonus":2},
                  "abilityMinimums":{"strength":12}}]}},
              {"id":"creature-advancement.independent-fixture","kind":"creature-advancement","name":"Independent fixture",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.independent-fixture","progression":[
                 {"milestone":1,"abilityAdditions":{"constitution":2},"additionalHitDice":[{"poolId":"practice","count":1,"faces":6,"baseHitPointGain":3}],
                  "resources":[{"id":"resource.creature-advancement.practice","maximum":2,"recovery":"long-rest"}]},
                 {"milestone":2,"abilityAdditions":{"constitution":4},"additionalHitDice":[{"poolId":"practice","count":2,"faces":6,"baseHitPointGain":3}],
                  "resources":[{"id":"resource.creature-advancement.practice","maximum":3,"recovery":"long-rest"}]}]}},
              {"id":"creature-advancement.feat-fixture","kind":"creature-advancement","name":"Feature fixture",
               "definition":{"authority":"characterFeature","authoritySourceId":"feat.advancement-fixture","progression":[
                 {"milestone":1,"abilityMinimums":{"dexterity":15},"additionalHitPoints":2}]}},
              {"id":"feat.advancement-fixture","kind":"feat","name":"Advancement fixture",
               "creatureAdvancementIds":["creature-advancement.feat-fixture"]},
              {"id":"creature-advancement.sync-foundation","kind":"creature-advancement","name":"Synchronized foundation fixture",
               "definition":{"authority":"synchronizedProgression","authoritySourceId":"creature-advancement.sync-foundation","progression":[
                 {"milestone":1,"foundation":{"hitDice":[{"poolId":"development","count":1,"baseHitPointGain":2}],"baseAttackBonus":1,"proficiencyBonus":1}}]}},
              {"id":"creature-advancement.sync-growth","kind":"creature-advancement","name":"Synchronized growth fixture",
               "definition":{"authority":"synchronizedProgression","authoritySourceId":"creature-advancement.sync-growth","progression":[
                 {"milestone":1,"additionalHitDice":[{"poolId":"sync","count":1,"faces":6,"baseHitPointGain":3}],
                  "resources":[{"id":"resource.creature-advancement.sync","maximum":2,"recovery":"long-rest"}]},
                 {"milestone":2,"additionalHitDice":[{"poolId":"sync","count":2,"faces":6,"baseHitPointGain":3}],
                  "resources":[{"id":"resource.creature-advancement.sync","maximum":3,"recovery":"long-rest"}]}]}},
              {"id":"creature-advancement.sync-fixture","kind":"creature-advancement","name":"Synchronized fixture",
               "definition":{"authority":"synchronizedProgression","authoritySourceId":"creature-advancement.sync-fixture","progression":[
                 {"milestone":1,"abilityMinimums":{"strength":14}},
                 {"milestone":3,"abilityMinimums":{"strength":18}}]}}
            ]
            """);
        catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        projector = new(catalog);
    }

    private NativeCatalogSnapshot EstablishmentCatalog()
    {
        var native = Path.Combine(root, "first-party-001", "native");
        DirectoryInfo? sourceDir = new(AppContext.BaseDirectory);
        while (sourceDir is not null && !File.Exists(Path.Combine(sourceDir.FullName, "data", "rulesets", "first-party-001", "native", "bestiary", "owl.json")))
            sourceDir = sourceDir.Parent;
        if (sourceDir is null) throw new InvalidOperationException("Native Bestiary fixture source unavailable.");
        var sourceRoot = Path.Combine(sourceDir.FullName, "data", "rulesets", "first-party-001", "native");
        foreach (var species in new[] { "owl", "wolf", "imp" })
            File.Copy(Path.Combine(sourceRoot, "bestiary", species + ".json"), Path.Combine(native, "establishment-" + species + ".json"));
        File.Copy(Path.Combine(sourceRoot, "creature-types.json"), Path.Combine(native, "establishment-types.json"));
        File.Copy(Path.Combine(sourceRoot, "monster-statblock-foundation.json"), Path.Combine(native, "establishment-foundation-rule.json"));
        return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    }

    // The creature is deliberately a fixture, not a new ruling about an SRD
    // creature. Its trait definition is the actual native Dragonborn gene.
    private NativeCatalogSnapshot PassiveTraitCatalog(string grants, int? climb = null, bool alterLightRule = false, bool completeDefenses = true)
    {
        var native = Path.Combine(root, "first-party-001", "native");
        DirectoryInfo? source = new(AppContext.BaseDirectory);
        const string relative = "data/rulesets/first-party-001/native/origination/biological/genes";
        while (source is not null && !Directory.Exists(Path.Combine(source.FullName, relative)))
            source = source.Parent;
        if (source is null) throw new InvalidOperationException("Canonical movement traits unavailable.");
        var names = new[] { "natural-climber", "coldwater-swimmer", "cavernous-sight", "sunlight-sensitivity", "sand-burrower", "draconic-wings", "low-light-vision", "stonebound-tremorsense", "poison-resilience", "damage-type-resistance", "born-of-flame", "born-of-ice", "cloudy-escape" };
        foreach (var name in names)
            File.Copy(Path.Combine(source.FullName, relative, "trait." + name + ".json"),
                Path.Combine(native, "trait." + name + ".json"), overwrite: true);
        var origination = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(source.FullName,
            "data/rulesets/first-party-001/native/rules/creature-origination.json")))!.AsObject();
        var genes = origination["biologicalTransmission"]!["genes"]!.AsObject();
        var retained = names.Select(name => "trait." + name).ToHashSet(StringComparer.Ordinal);
        foreach (var key in genes.Select(entry => entry.Key).Where(key => !retained.Contains(key)).ToArray())
            genes.Remove(key);
        foreach (var method in origination["methodDefinitions"]!.AsArray())
            if (method?["id"]?.GetValue<string>() == "construct-assembly")
                method.AsObject().Remove("traitUsages");
        File.WriteAllText(Path.Combine(native, "origination-rule.json"), origination.ToJsonString());
        File.WriteAllText(Path.Combine(native, "typed-defense-fixtures.json"), """
            [
              {"id":"trait.fixture-acid-resistance","kind":"trait","name":"Acid resistance fixture","damageDefense":{"damageTypeId":"acid","kind":"resistance","amount":50}},
              {"id":"trait.fixture-cold-immunity","kind":"trait","name":"Cold immunity fixture","damageDefense":{"damageTypeId":"cold","kind":"immunity"}},
              {"id":"trait.fixture-slashing-vulnerability","kind":"trait","name":"Slashing vulnerability fixture","damageDefense":{"damageTypeId":"slashing","kind":"vulnerability","amount":50}},
              {"id":"trait.fixture-piercing-reduction","kind":"trait","name":"Piercing reduction fixture","damageDefense":{"damageTypeId":"piercing","kind":"reduction","amount":2}}
            ]
            """);
        var lightRule = File.ReadAllText(Path.Combine(source.FullName,
            "data/rulesets/first-party-001/native/rules/low-light-vision.json"));
        File.WriteAllText(Path.Combine(native, "light-rule.json"), alterLightRule
            ? lightRule.Replace("\"perceivedLightLevel\": \"bright\"", "\"perceivedLightLevel\": \"darkness\"")
            : lightRule);
        var speeds = climb is int feet ? new Dictionary<string, int> { ["walk"] = 30, ["climb"] = feet }
            : new Dictionary<string, int> { ["walk"] = 30 };
        using var document = System.Text.Json.JsonDocument.Parse(grants);
        File.WriteAllText(Path.Combine(native, "passive-creature.json"),
            System.Text.Json.JsonSerializer.Serialize(new
            {
                id = "monster.passive-trait-fixture", name = "Passive Trait Fixture", kind = "monster",
                definition = new { nativeEffectiveProfile = new
                {
                    movementSpeeds = speeds,
                    senses = new Dictionary<string, int> { ["sense.darkvision"] = 60 },
                    abilityScores = new Dictionary<string, int> { ["strength"] = 12, ["constitution"] = 12 },
                    hitDice = new[] { new { poolId = "innate", sourceId = "monster.passive-trait-fixture", faces = 8, baseHitPointGains = new[] { 4, 5 } } },
                    resources = Array.Empty<NativeResource>(),
                    damageDefenses = completeDefenses ? Array.Empty<NativeCreatureDamageDefense>() : null,
                    passiveTraitGrants = document.RootElement
                }}
            }));
        return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    }

    [Fact]
    public void InherentCanonicalClimbUsesExistingCreatureSpeedProjectionAndRetainsAllSources()
    {
        var pinned = PassiveTraitCatalog("""
            [{"id":"first","traitId":"trait.natural-climber"},
             {"id":"second","traitId":"trait.natural-climber"}]
            """);
        var receiver = new NativeCreatureProjector(pinned);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var effective = receiver.ProjectEffective(request);
        Assert.Equal("partial", effective.Status);
        Assert.Equal(15, effective.Values["movement.climb.base"].Value);
        Assert.Equal(15, effective.Values["movement.climb"].Value);
        Assert.Equal(30, effective.Values["movement.walk"].Value);
        Assert.Equal(12, effective.Values["ability.strength.score"].Value);
        Assert.Equal(2, effective.PassiveMovementTraits!.Count);
        Assert.True(pinned.TryGetById("trait.natural-climber", out var canonical));
        Assert.All(effective.PassiveMovementTraits, grant =>
        {
            Assert.Equal(request.OccurrenceId, grant.RecipientOccurrenceId);
            Assert.Equal(request.DefinitionId, grant.SourceDefinitionId);
            Assert.Equal("trait.natural-climber", grant.TraitId);
            Assert.True(System.Text.Json.JsonElement.DeepEquals(
                FlatPayload(canonical), grant.CompleteEffect));
        });
        Assert.Equal(new[] { "first", "second" }, effective.PassiveMovementTraits.Select(x => x.GrantId));
        var other = receiver.ProjectEffective(request with { OccurrenceId = "individual-b" });
        Assert.All(other.PassiveMovementTraits!, grant => Assert.Equal("individual-b", grant.RecipientOccurrenceId));
        var replaced = receiver.ProjectEffective(request with
        {
            Temporary = new(MovementSpeeds: new Dictionary<string, int> { ["climb"] = 25 })
        });
        Assert.Equal(25, replaced.Values["movement.climb"].Value);
        Assert.All(replaced.PassiveMovementTraits!, grant => Assert.Equal(15, grant.BaseSpeedFeet));
        Assert.Equal("invalid", receiver.ProjectEffective(request with { Fingerprint = "stale" }).Status);
    }

    [Theory]
    [InlineData("""[{"id":"x","traitId":"trait.sand-burrower"}]""", null)]
    [InlineData("""[{"id":"x","traitId":"trait.draconic-wings"}]""", null)]
    [InlineData("""[{"id":"x","traitId":"trait.unknown"}]""", null)]
    [InlineData("""[{"id":"x","traitId":"trait.natural-climber"},{"id":"x","traitId":"trait.natural-climber"}]""", null)]
    [InlineData("""[{"id":"x","traitId":"trait.natural-climber"}]""", 30)]
    public void UnsupportedOrConflictingPassiveTraitDoesNotBecomeUnrestrictedMovement(string grants, int? climb)
    {
        var pinned = PassiveTraitCatalog(grants, climb);
        var result = new NativeCreatureProjector(pinned).ProjectEffective(new(
            pinned.RulesetId, pinned.Fingerprint, "monster.passive-trait-fixture", "individual-a", []));
        Assert.Equal("invalid", result.Status);
        Assert.Null(result.PassiveMovementTraits);
        Assert.Empty(result.Values);
        Assert.Contains(result.Issues, issue => issue.Code == "creature-passive-trait-unresolved");
    }

    [Fact]
    public void CanonicalSwimPreservesOrdinaryMovementAndDoesNotGrantWaterBreathing()
    {
        var pinned = PassiveTraitCatalog("""
            [{"id":"first-swim","traitId":"trait.coldwater-swimmer"},
             {"id":"second-swim","traitId":"trait.coldwater-swimmer"},
             {"id":"climb","traitId":"trait.natural-climber"}]
            """);
        var receiver = new NativeCreatureProjector(pinned);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var effective = receiver.ProjectEffective(request);
        Assert.Equal("partial", effective.Status);
        Assert.Equal(15, effective.Values["movement.swim.base"].Value);
        Assert.Equal(15, effective.Values["movement.swim"].Value);
        Assert.Equal(15, effective.Values["movement.climb"].Value);
        Assert.Equal(30, effective.Values["movement.walk"].Value);
        var sources = effective.PassiveMovementTraits!.Where(g => g.Mode == "swim").ToArray();
        Assert.Equal(2, sources.Length);
        Assert.All(sources, grant =>
        {
            Assert.Equal("trait.coldwater-swimmer", grant.TraitId);
            Assert.Equal(15, grant.BaseSpeedFeet);
            Assert.False(grant.CompleteEffect.GetProperty("grantsWaterBreathing").GetBoolean());
        });
        var replaced = receiver.ProjectEffective(request with
        {
            Temporary = new(MovementSpeeds: new Dictionary<string, int> { ["swim"] = 25 })
        });
        Assert.Equal(25, replaced.Values["movement.swim"].Value);
        Assert.All(replaced.PassiveMovementTraits!.Where(g => g.Mode == "swim"),
            grant => Assert.Equal(15, grant.BaseSpeedFeet));
        using var unsupported = System.Text.Json.JsonDocument.Parse("""
            {"movementMode":"swim","speedFeet":15,"grantsWaterBreathing":true}
            """);
        Assert.False(NativePassiveMovementTrait.TryReadOrdinary(unsupported.RootElement, out _));
    }

    [Fact]
    public void CanonicalLightAndClimbComposeWithoutInventingRangeOrLosingOtherFacts()
    {
        var pinned = PassiveTraitCatalog("""
            [{"id":"light-one","traitId":"trait.low-light-vision"},
             {"id":"light-two","traitId":"trait.low-light-vision"},
             {"id":"climber","traitId":"trait.natural-climber"}]
            """);
        var receiver = new NativeCreatureProjector(pinned);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var effective = receiver.ProjectEffective(request);
        Assert.Equal("partial", effective.Status);
        Assert.Equal(15, effective.Values["movement.climb"].Value);
        Assert.Equal(30, effective.Values["movement.walk"].Value);
        Assert.Equal(12, effective.Values["ability.strength.score"].Value);
        Assert.Equal(60, effective.Senses!["sense.darkvision"]);
        Assert.False(effective.Senses.ContainsKey("sense.low-light-vision"));
        Assert.Equal(2, effective.PassiveLightTraits!.Count);
        Assert.Equal(new[] { "light-one", "light-two" }, effective.PassiveLightTraits.Select(t => t.GrantId));
        Assert.True(pinned.TryGetById("trait.low-light-vision", out var canonical));
        Assert.All(effective.PassiveLightTraits, trait =>
        {
            Assert.Equal(request.OccurrenceId, trait.RecipientOccurrenceId);
            Assert.Equal(request.DefinitionId, trait.SourceDefinitionId);
            Assert.Equal("rule.low-light-vision", trait.RuleId);
            Assert.True(System.Text.Json.JsonElement.DeepEquals(
                FlatPayload(canonical), trait.CompleteEffect));
        });
        Assert.Equal("bright", receiver.ProjectInherentLightPerception(request, "dim").PerceivedLightLevel);
        Assert.Equal("bright", receiver.ProjectInherentLightPerception(request, "bright").PerceivedLightLevel);
        Assert.Equal("darkness", receiver.ProjectInherentLightPerception(request, "darkness").PerceivedLightLevel);
        Assert.Equal("unresolved", receiver.ProjectInherentLightPerception(request, "magical-darkness").Status);
        Assert.Equal("unresolved", receiver.ProjectInherentLightPerception(
            request with { Fingerprint = "stale" }, "dim").Status);
        Assert.Equal(NativeCreatureCapabilityAvailability.Available, Assert.Single(
            effective.CapabilityFacts!.States, state => state.TargetId == "sense.low-light-vision").Availability);
    }

    [Fact]
    public void LowLightCapabilityGateDoesNotGrantRangeOrErasePossession()
    {
        var pinned = PassiveTraitCatalog("""[{"id":"light","traitId":"trait.low-light-vision"}]""");
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var rule = new NativeCreatureCapabilityRule(NativeCreatureCapabilityKind.Sense,
            "sense.low-light-vision", false);
        var effective = NativeEffectiveCreature.Resolve(pinned, request, capabilityRules:
            [new(rule, ["progression-gate"])]);
        Assert.Equal("partial", effective.Status);
        var state = Assert.Single(effective.CapabilityFacts!.States, x => x.TargetId == rule.TargetId);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, state.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, state.Availability);
        Assert.Equal(new[] { "progression-gate" }, state.SourceOccurrenceIds);
        Assert.Single(effective.PassiveLightTraits!);
        Assert.Equal(60, effective.Senses!["sense.darkvision"]);
        Assert.Equal("unresolved", NativePassiveLightTrait.PerceiveCreature(effective, "dim").Status);
        Assert.False(NativeCreatureCapabilities.ValidRules([rule with { SenseRange = 60 }]));
        var opened = NativeEffectiveCreature.Resolve(pinned, request, capabilityRules:
            [new(rule with { Available = true }, ["progression-gate"])]);
        Assert.Equal(NativeCreatureCapabilityAvailability.Available, Assert.Single(
            opened.CapabilityFacts!.States, x => x.TargetId == rule.TargetId).Availability);
        Assert.Equal("bright", NativePassiveLightTrait.PerceiveCreature(opened, "dim").PerceivedLightLevel);
    }

    [Fact]
    public void RangedSenseCoverageDoesNotEstablishLowLightAbsenceOrGrantIt()
    {
        var pinned = PassiveTraitCatalog("[]");
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var receiver = new NativeCreatureProjector(pinned);
        var effective = receiver.ProjectEffective(request);
        Assert.Null(effective.PassiveLightTraits);
        Assert.Equal("unresolved", receiver.ProjectInherentLightPerception(request, "dim").Status);
        Assert.Null(NativeCreatureCapabilities.Matches(effective.CapabilityFacts,
            new(NativeCreatureCapabilityKind.Sense, "sense.low-light-vision",
                NativeCreatureCapabilityRequirement.Absent)));
        var opened = NativeEffectiveCreature.Resolve(pinned, request, capabilityRules:
            [new(new(NativeCreatureCapabilityKind.Sense, "sense.low-light-vision", true), ["gate"])]);
        Assert.Equal(NativeCreatureCapabilityPossession.Unresolved, Assert.Single(
            opened.CapabilityFacts!.States, x => x.TargetId == "sense.low-light-vision").Possession);
        Assert.Null(opened.PassiveLightTraits);
    }

    [Fact]
    public void AlteredLightRuleAndConditionalSenseFailClosed()
    {
        var pinned = PassiveTraitCatalog("""[{"id":"light","traitId":"trait.low-light-vision"}]""",
            alterLightRule: true);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var invalid = new NativeCreatureProjector(pinned).ProjectEffective(request);
        Assert.Equal("invalid", invalid.Status);
        Assert.Null(invalid.PassiveLightTraits);
        var conditional = PassiveTraitCatalog("""[{"id":"sense","traitId":"trait.stonebound-tremorsense"}]""");
        var unresolved = new NativeCreatureProjector(conditional).ProjectEffective(
            request with { Fingerprint = conditional.Fingerprint });
        Assert.Equal("invalid", unresolved.Status);
        Assert.Null(unresolved.PassiveLightTraits);
    }

    [Fact]
    public void CanonicalPoisonResilienceRetainsCompoundEvidenceAndReceivesActualGroupedDamage()
    {
        var pinned = PassiveTraitCatalog("""
            [{"id":"first","traitId":"trait.poison-resilience"},
             {"id":"second","traitId":"trait.poison-resilience"},
             {"id":"climb","traitId":"trait.natural-climber"}]
            """);
        var receiver = new NativeCreatureProjector(pinned);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var effective = receiver.ProjectEffective(request);
        Assert.Equal("partial", effective.Status);
        var defense = Assert.Single(effective.DamageDefenses!);
        Assert.Equal("trait.poison-resilience", defense.Id);
        Assert.Equal("poison", defense.DamageTypeId);
        Assert.Equal("resistance", defense.Kind);
        Assert.Equal(50, defense.Amount);
        Assert.Equal(2, effective.PassiveDefenseTraits!.Count);
        Assert.True(pinned.TryGetById("trait.poison-resilience", out var canonical));
        Assert.All(effective.PassiveDefenseTraits, grant =>
        {
            Assert.Equal(defense.Id, grant.DamageDefenseId);
            Assert.Equal(request.OccurrenceId, grant.RecipientOccurrenceId);
            Assert.Equal(request.DefinitionId, grant.SourceDefinitionId);
            Assert.Equal(new[] { "poison-effects" }, grant.SavingThrowAdvantageAgainst);
            Assert.True(System.Text.Json.JsonElement.DeepEquals(
                FlatPayload(canonical), grant.CompleteEffect));
        });
        Assert.Equal(15, effective.Values["movement.climb"].Value);
        Assert.Equal(60, effective.Senses!["sense.darkvision"]);
        Assert.Equal(11, effective.Values["hit-points.maximum"].Value);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 10, new("temp", 2), false, false,
            effective.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var scope = new NativeCreatureDamageTargetScope(FoundationScope(request));
        var individual = new NativeCompanionIndividualEvidence(request, scope.Individual.StateRevision, health, []);
        var owner = new CreatureDamageOwner(new(scope, individual));
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "source", request.OccurrenceId,
            health.OwnerId, health.Revision, pinned.RulesetId, pinned.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new("poison", [8]), new("fire", [2])], CreatureDefenseTarget: scope);
        NativeVerifiedDamagePlan Plan(NativeVerifiedDamageRequest r) =>
            NativeVerifiedCombatDamage.Plan(pinned, health, r, owner);
        var plan = Plan(damage);
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(6, plan.Mitigation!.FinalDamage);
        Assert.Equal(50, Assert.Single(plan.GroupedMitigation!.Groups!, g => g.DamageTypeId == "poison").EffectivePercentage);
        Assert.Equal(6, plan.Health!.State!.CurrentHitPoints);
        Assert.Null(plan.Health.State.TemporaryHitPoints);
        Assert.All(plan.Health.State.HitDice, d => Assert.Equal(0, d.Remaining));
        Assert.Equal(10, health.CurrentHitPoints);
        Assert.Equal("stale-revision", Plan(damage with
        {
            CreatureDefenseTarget = new(scope.Individual with { StateRevision = scope.Individual.StateRevision + 1 })
        }).Status);
        Assert.Equal("creature-defense-target-required", Plan(damage with { CreatureDefenseTarget = null }).Status);
        owner.Allow = false;
        Assert.Equal("unauthorized", Plan(damage).Status);
    }

    [Fact]
    public void CanonicalTypedDefenseTraitsReachActualGroupedCreatureDamage()
    {
        var pinned = PassiveTraitCatalog("""
            [{"id":"acid","traitId":"trait.fixture-acid-resistance"},
             {"id":"cold","traitId":"trait.fixture-cold-immunity"},
             {"id":"slash","traitId":"trait.fixture-slashing-vulnerability"},
             {"id":"pierce-one","traitId":"trait.fixture-piercing-reduction"},
             {"id":"pierce-two","traitId":"trait.fixture-piercing-reduction"}]
            """);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var effective = new NativeCreatureProjector(pinned).ProjectEffective(request);
        Assert.Equal("partial", effective.Status);
        Assert.Equal(4, effective.DamageDefenses!.Count);
        Assert.Equal(5, effective.PassiveTypedDefenseTraits!.Count);
        Assert.Null(effective.PassiveDefenseTraits);
        Assert.Equal(2, effective.PassiveTypedDefenseTraits.Count(g => g.Defense.Kind == "reduction"));
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 10, new("temp", 2), false, false,
            effective.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var scope = new NativeCreatureDamageTargetScope(FoundationScope(request));
        var owner = new CreatureDamageOwner(new(scope,
            new NativeCompanionIndividualEvidence(request, scope.Individual.StateRevision, health, [])));
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "source", request.OccurrenceId,
            health.OwnerId, health.Revision, pinned.RulesetId, pinned.Fingerprint, NativeDamageOriginKind.Other, 18,
            DamageGroups: [new("acid", [4]), new("cold", [5]), new("slashing", [4]), new("piercing", [5])],
            CreatureDefenseTarget: scope);
        var plan = NativeVerifiedCombatDamage.Plan(pinned, health, damage, owner);
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(11, plan.Mitigation!.FinalDamage);
        Assert.Equal(1, plan.Health!.State!.CurrentHitPoints);
        Assert.Null(plan.Health.State.TemporaryHitPoints);
        var suppressed = NativeEffectiveCreature.Resolve(pinned, request, capabilityRules:
            [new(new(NativeCreatureCapabilityKind.DamageDefense, "trait.fixture-piercing-reduction", false), ["gate"])]);
        Assert.DoesNotContain(suppressed.DamageDefenses!, d => d.Id == "trait.fixture-piercing-reduction");
        Assert.Equal(2, suppressed.PassiveTypedDefenseTraits!.Count(g => g.Defense.Kind == "reduction"));
        using var invalid = System.Text.Json.JsonDocument.Parse("""
            {"damageDefense":{"damageTypeId":"cold","kind":"immunity","amount":100}}
            """);
        Assert.False(NativePassiveTypedDefenseTrait.TryRead("trait.fixture", invalid.RootElement, out _));
    }

    [Fact]
    public void KnownResistanceDoesNotEstablishCompleteDefenseCoverage()
    {
        var pinned = PassiveTraitCatalog("""[{"id":"poison","traitId":"trait.poison-resilience"}]""",
            completeDefenses: false);
        var request = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var effective = new NativeCreatureProjector(pinned).ProjectEffective(request);
        Assert.Equal("partial", effective.Status);
        Assert.Single(effective.DamageDefenses!);
        Assert.DoesNotContain(NativeCreatureCapabilityKind.DamageDefense, effective.CapabilityFacts!.CompleteCategories);
        Assert.Null(NativeCreatureCapabilities.Matches(effective.CapabilityFacts,
            new(NativeCreatureCapabilityKind.DamageDefense, "unknown-defense", NativeCreatureCapabilityRequirement.Absent)));
    }

    [Theory]
    [InlineData("trait.damage-type-resistance")]
    [InlineData("trait.born-of-flame")]
    [InlineData("trait.cloudy-escape")]
    public void UnboundLevelGatedOrConditionalResistanceIsNotAnUnconditionalCreatureDefense(string id)
    {
        var grants = System.Text.Json.JsonSerializer.Serialize(new[] { new { id = "resistance", traitId = id } });
        var pinned = PassiveTraitCatalog(grants);
        var effective = new NativeCreatureProjector(pinned).ProjectEffective(new(
            pinned.RulesetId, pinned.Fingerprint, "monster.passive-trait-fixture", "individual-a", []));
        Assert.Equal("invalid", effective.Status);
        Assert.Null(effective.PassiveDefenseTraits);
        Assert.Contains(effective.Issues, issue => issue.Code == "creature-passive-trait-unresolved");
    }

    private sealed class PassiveSaveOwner(NativePassiveTraitSavingThrowEvidence? evidence)
        : INativePassiveTraitSavingThrowAuthority
    {
        public NativePassiveTraitSavingThrowEvidence? Evidence = evidence;
        public bool Allow = true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request) => Allow;
        public NativePassiveTraitSavingThrowEvidence? LoadPassiveTraitSavingThrow(
            NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request) => Evidence;
    }

    [Fact]
    public void CanonicalPoisonResilienceReceivesVerifiedSaveAdvantageOnlyForApplicablePoisonEffects()
    {
        var pinned = PassiveTraitCatalog("""
            [{"id":"first","traitId":"trait.poison-resilience"},
             {"id":"second","traitId":"trait.poison-resilience"}]
            """);
        var input = new NativeEffectiveCreatureRequest(pinned.RulesetId, pinned.Fingerprint,
            "monster.passive-trait-fixture", "individual-a", []);
        var creature = new NativeCreatureProjector(pinned).ProjectEffective(input);
        var scope = FoundationScope(input);
        var request = new NativeVerifiedSavingThrowRequest("encounter", "poison-save", "mapped-actor",
            "poison-source", pinned.RulesetId, pinned.Fingerprint, "fortitude", 13,
            new("constitution", 1, 0, ExtendedSaveModifier: 0), 5, 15, false, []);
        var evidence = new NativePassiveTraitSavingThrowEvidence(request, scope, creature,
            ["first", "second"], true);
        var owner = new PassiveSaveOwner(evidence);
        NativeVerifiedSavingThrowResult Resolve(NativeVerifiedSavingThrowRequest r) =>
            NativeVerifiedSavingThrow.Resolve(pinned, r, owner);
        var save = Resolve(request);
        Assert.Equal("resolved", save.Status);
        Assert.Equal(NativeRollMode.Advantage, save.Mode);
        Assert.Equal(15, save.NaturalFace);
        Assert.True(save.Succeeded);
        Assert.Equal(16, save.Total);

        // Nonpoison event, suppression, and ordinary cancellation all flow
        // through the existing save resolver instead of rolling twice.
        var single = request with { SecondDie = null };
        owner.Evidence = evidence with { Request = single, IsPoisonEffect = false };
        var ordinary = Resolve(single);
        Assert.Equal("resolved", ordinary.Status);
        Assert.Equal(NativeRollMode.Normal, ordinary.Mode);
        Assert.False(ordinary.Succeeded);
        owner.Evidence = evidence with { Request = single, ApplicableGrantIds = [] };
        Assert.Equal(NativeRollMode.Normal, Resolve(single).Mode);
        var cancelled = single with { DisadvantageGranted = true };
        owner.Evidence = evidence with { Request = cancelled };
        Assert.Equal(NativeRollMode.Normal, Resolve(cancelled).Mode);
        Assert.Single(creature.DamageDefenses!);
        Assert.Equal(2, creature.PassiveDefenseTraits!.Count);

        // Owner evidence is exact to a single event and individual, and
        // neither missing classification nor a foreign grant can authorize.
        owner.Evidence = evidence with { IsPoisonEffect = null };
        Assert.Equal("trait-save-evidence-required", Resolve(request).Status);
        owner.Evidence = evidence with { ApplicableGrantIds = ["unknown"] };
        Assert.Equal("trait-save-evidence-required", Resolve(request).Status);
        owner.Evidence = evidence with { Individual = scope with { OccurrenceId = "other" } };
        Assert.Equal("trait-save-evidence-required", Resolve(request).Status);
        owner.Evidence = evidence;
        Assert.Equal("trait-save-evidence-required", Resolve(request with { EventId = "other-save" }).Status);
        Assert.Equal("ruleset-version-mismatch", Resolve(request with { Fingerprint = "stale" }).Status);
        owner.Evidence = null;
        Assert.Equal("trait-save-evidence-required", Resolve(request).Status);
        owner.Evidence = evidence;
        owner.Allow = false;
        Assert.Equal("unauthorized", Resolve(request).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnerRestoredCompanionActivatedTraitRetainsSourcesAndNeverRefillsResource(bool receiveTransitions)
    {
        var native = Path.Combine(root, "first-party-001", "native");
        var creatures = Path.Combine(native, "creatures.json");
        var original = File.ReadAllText(creatures);
        const string pool = """
            {"id":"resource.test","maximum":2,"current":null,"recovery":"long-rest"}
            """;
        Assert.Contains(pool, original);
        File.WriteAllText(creatures, original.Replace(pool, pool + """
            ,{"id":"fire-breath-use","maximum":1,"recovery":"short-or-long-rest"}
            """));
        var authored = """
            [
              {"id":"trait.fixture-fire-breath","name":"Fixture Fire Breath","kind":"trait","areaDamage":{"activation":"action","area":{"shape":"cone","lengthFeet":60},"damage":{"saveId":"dexterity","dc":21,"damageTypeId":"fire","diceCount":17,"dieFaces":6},"resourceId":"fire-breath-use","rechargeMinimum":5}},
              {"id":"class-feature.a.traits","name":"Trait fixture","kind":"classFeature",
               "parentClass":"class.a","classLevel":2,"recipientGrants":[
                 {"id":"breath","recipient":"companion","effectKind":"trait","effectId":"trait.fixture-fire-breath",
                  "persistence":"relationship-dependent","repeatable":false,"eligibilityKey":"a"}]},
              {"id":"creature-advancement.fixture-breath","name":"Fixture Breath Progression","kind":"creature-advancement",
               "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.fixture-breath",
                "progression":[
                  {"milestone":1,"capabilityRules":[{"kind":"activatedTrait","targetId":"trait.fixture-fire-breath","available":false}]},
                  {"milestone":2,"capabilityRules":[{"kind":"activatedTrait","targetId":"trait.fixture-fire-breath","available":true}]},
                  {"milestone":3,"capabilityRules":[{"kind":"activatedTrait","targetId":"trait.fixture-fire-breath","available":false}]},
                  {"milestone":4,"capabilityRules":[{"kind":"activatedTrait","targetId":"trait.fixture-fire-breath","available":true}]}]}}
            ]
            """;
        File.WriteAllText(Path.Combine(native, "activated-recipient-fixtures.json"), receiveTransitions
            ? authored.Replace("\"independentCreature\"", "\"synchronizedProgression\"") : authored);
        var pinned = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var ownerId = character.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a", "track-a", 1,
            NativeAutomaticClassAcquisition.DecisionId, 1);
        var trait = new NativeFeatureAcquisitionIdentity("class-feature.a.traits", "class.a", "track-a", 2,
            NativeAutomaticClassAcquisition.DecisionId, 2);
        var acquired = NativeRecipientFeatureGrants.Read(pinned, trait)!;
        var source = Assert.Single(acquired.Grants);
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 7, pinned.RulesetId,
            pinned.Fingerprint, "class.a", "track-a", 2,
            [NativeRecipientFeatureGrants.Read(pinned, access)!, acquired]);
        var canonical = NativeCompanionRecipientBinding.ReadAcquisitions(pinned, character, 7, [track])!;
        var entitlements = NativeCompanionRecipientBinding.Entitlements(character, canonical);
        var input = Request() with { Fingerprint = pinned.Fingerprint };
        var baseline = new NativeCreatureProjector(pinned).ProjectEffective(input);
        Assert.Null(baseline.ActivatedTraits);
        var health = new NativeHealthState(input.OccurrenceId, 3, 11, 8, new("temp", 2), false, false,
            baseline.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var balances = baseline.Resources.Select(r => r with { Current = 0 }).ToArray();
        var relationship = new NativeCompanionRelationship(ownerId, "relationship-a",
            input.DefinitionId, input.OccurrenceId, NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, entitlements.Select(e => e.OccurrenceId).ToArray());
        var scope = new NativeCompanionRosterScope(owner, character, pinned.RulesetId, pinned.Fingerprint, 7, 1);
        var state = new NativeCompanionRelationshipState(ownerId, 1, [relationship]);
        const string progression = "creature-advancement.fixture-breath";
        NativeCompanionIndividualEvidence Individual(int milestone, long revision) =>
            new(input, revision, health, balances, new(
                new(owner, pinned.RulesetId, pinned.Fingerprint, input.DefinitionId, input.OccurrenceId, revision),
                NativeCreatureFoundationEstablishment.Ordinary, input,
                [new(progression, "development", Milestone: new(progression,
                    receiveTransitions ? "party-development" : input.OccurrenceId, revision, milestone))], []));
        var rosterOwner = new RosterOwner(new(scope, state, [track], [], [Individual(1, 7)]));
        NativeCompanionOwnerRosterProjection Read() =>
            NativeCompanionRecipientBinding.ProjectOwnerLoaded(pinned, rosterOwner.Current.Scope, rosterOwner);
        NativeEffectiveCreatureProjection Effective(NativeCompanionOwnerRosterProjection read)
        {
            Assert.True(read.Status == "partial", read.Status + ": " + read.Reason);
            return read.Projection!.Creatures![input.OccurrenceId];
        }
        var withheld = Effective(Read());
        Assert.Empty(withheld.ActivatedTraits!);
        Assert.Equal(source.Identity, Assert.Single(withheld.ActivatedTraitGrants!).Acquisition);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, Assert.Single(withheld.CapabilityFacts!.States,
            x => x.Kind == NativeCreatureCapabilityKind.ActivatedTrait).Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, Assert.Single(withheld.CapabilityFacts.States,
            x => x.Kind == NativeCreatureCapabilityKind.ActivatedTrait).Availability);
        var lifecycleOwner = new LifecycleReceivingAuthority { AllowSync = true };
        NativeCompanionLifecycleReceivingState LifecycleState() =>
            new(character, rosterOwner.Current.Scope.CharacterRevision, rosterOwner.Current.Relationships,
                rosterOwner.Current.ClassAcquisitions, [], Assert.Single(rosterOwner.Current.Individuals));
        void Receive(NativeCompanionLifecycleReceivingPlan plan)
        {
            Assert.True(plan.Status == "ready-for-owner-commit", plan.Status + ": " + plan.Reason);
            Assert.Null(plan.EntitlementHealth);
            Assert.Null(plan.EntitlementResources);
            var next = Assert.Single(plan.NextAdvancements!);
            var old = Assert.Single(rosterOwner.Current.Individuals);
            var rel = plan.Relationships!;
            Assert.Equal(new NativeCombatExecutionRevision("creature-state", input.OccurrenceId,
                old.StateRevision, next.Scope.StateRevision), Assert.Single(plan.Revisions!, r => r.Domain == "creature-state"));
            Assert.Equal(new NativeCombatExecutionRevision("health", input.OccurrenceId, health.Revision, health.Revision),
                Assert.Single(plan.Revisions!, r => r.Domain == "health"));
            lifecycleOwner.Claims.UnionWith(plan.NewReceiptIds!);
            rosterOwner.Current = rosterOwner.Current with {
                Relationships = rel,
                Scope = rosterOwner.Current.Scope with { RelationshipRevision = rel.Revision },
                Individuals = [old with { Advancement = next, StateRevision = next.Scope.StateRevision }]
            };
            Assert.Same(health, Assert.Single(rosterOwner.Current.Individuals).Health);
            Assert.Same(balances, Assert.Single(rosterOwner.Current.Individuals).Resources);
        }
        void AdvanceGate(int milestone)
        {
            var actual = LifecycleState();
            var old = actual.Individual;
            var next = old.Advancement! with {
                Scope = old.Advancement.Scope with { StateRevision = old.StateRevision + 1 },
                Sources = [old.Advancement.Sources[0] with { Milestone = old.Advancement.Sources[0].Milestone! with
                    { Revision = old.Advancement.Sources[0].Milestone!.Revision + 1, Value = milestone } }]
            };
            var command = new NativeCompanionSynchronizationReceivingRequest(pinned.RulesetId, pinned.Fingerprint,
                "gate-" + milestone, actual.CharacterRevision, actual.Relationships.Revision,
                new(input.OccurrenceId, old.StateRevision, health.Revision), [next]);
            var selector = new NativeCompanionOwnerScope(owner, character, pinned.RulesetId, pinned.Fingerprint,
                actual.CharacterRevision, actual.Relationships.Revision, command.Individual, command.EventId,
                NativeCompanionOwnerOperation.Synchronization);
            NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionSynchronizationReceivingRequest r)
            {
                lifecycleOwner.Loaded = new(selector, actual, Synchronization: r);
                return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(pinned, selector, lifecycleOwner);
            }
            lifecycleOwner.AllowSync = false;
            Assert.Equal("unauthorized", Plan(command).Status);
            lifecycleOwner.AllowSync = true;
            lifecycleOwner.AllowReceive = false;
            Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
            lifecycleOwner.AllowReceive = true;
            var accepted = Plan(command);
            Assert.True(accepted.Status == "ready-for-owner-commit", accepted.Status + ": " + accepted.Reason);
            Assert.Equal(milestone % 2 == 0, accepted.EffectiveCreature!.ActivatedTraits!.Count == 1);
            Assert.Equal(next.Sources[0].Milestone!.Revision,
                Assert.Single(accepted.Revisions!, r => r.Domain == "creature-progression").ExpectedRevision);
            Receive(accepted);
            Assert.Equal("duplicate-event", Plan(command).Status);
        }
        if (receiveTransitions)
        {
            AdvanceGate(2);
            AdvanceGate(3);
            Assert.Empty(Effective(Read()).ActivatedTraits!);
            AdvanceGate(4);
        }
        else rosterOwner.Current = rosterOwner.Current with { Individuals = [Individual(2, 8)] };
        var openRead = Read();
        var open = Effective(openRead);
        var profile = Assert.Single(open.ActivatedTraits!);
        Assert.Equal("trait.fixture-fire-breath", profile.TraitId);
        Assert.Equal(21, profile.Terms.Damage.Dc);
        Assert.Equal(source.Identity, Assert.Single(open.ActivatedTraitGrants!).Acquisition);
        Assert.Equal(withheld.Resources, open.Resources);
        var poolBalance = Assert.Single(balances, r => r.Id == profile.Terms.ResourceId);
        Assert.Equal(0, poolBalance.Current);
        var basis = new NativeCreatureBreathBasis(input.OccurrenceId, input.DefinitionId,
            Assert.Single(rosterOwner.Current.Individuals).StateRevision, profile.TraitId,
            "resources", 9, poolBalance, openRead.ReadRevisions!, open);
        Assert.Equal(profile.Terms, NativeCreatureBreathExecution.ReadTerms(pinned, basis));
        Assert.Null(NativeCreatureBreathExecution.ReadTerms(pinned, basis with
        { ReadRevisions = basis.ReadRevisions.Where(r => r.Domain != "companion-relationship").ToArray() }));
        Assert.Null(NativeCreatureBreathExecution.ReadTerms(pinned, basis with
        { Effective = open with { ActivatedTraitGrants = [] } }));
        // Owner-restored loss of the acquisition removes the effect even
        // while the independent progression and resource remain in place.
        var lower = track with { CharacterRevision = 8, ClassLevel = 1,
            Acquisitions = [NativeRecipientFeatureGrants.Read(pinned, access)!] };
        rosterOwner.Current = rosterOwner.Current with {
            Scope = scope with { CharacterRevision = 8 }, ClassAcquisitions = [lower] };
        if (receiveTransitions)
        {
            var actual = LifecycleState();
            var old = actual.Individual;
            var next = old.Advancement! with {
                Scope = old.Advancement.Scope with { StateRevision = old.StateRevision + 1 }
            };
            var command = new NativeCompanionAdvancementReceivingRequest(pinned.RulesetId, pinned.Fingerprint,
                "lose-breath", 7, 8, actual.Relationships.Revision,
                new(input.OccurrenceId, old.StateRevision, health.Revision), [track], NextAdvancements: [next]);
            var disposition = new NativeCompanionAcquisitionLoss([], new Dictionary<string, NativeCompanionEntitlementLoss>());
            var selector = new NativeCompanionOwnerScope(owner, character, pinned.RulesetId, pinned.Fingerprint,
                8, actual.Relationships.Revision, command.Individual, command.EventId,
                NativeCompanionOwnerOperation.AcquisitionLoss);
            NativeCompanionLifecycleReceivingPlan Plan()
            {
                lifecycleOwner.Loaded = new(selector, actual, Advancement: command, Loss: disposition);
                return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(pinned, selector, lifecycleOwner);
            }
            lifecycleOwner.AllowAcquisitionLoss = false;
            Assert.Equal("unauthorized", Plan().Status);
            lifecycleOwner.AllowAcquisitionLoss = true;
            lifecycleOwner.AllowReceive = false;
            Assert.Equal("owner-transaction-unavailable", Plan().Status);
            lifecycleOwner.AllowReceive = true;
            var accepted = Plan();
            Assert.True(accepted.Status == "ready-for-owner-commit", accepted.Status + ": " + accepted.Reason);
            Assert.Single(accepted.Relationships!.Maintained);
            Assert.Empty(accepted.EffectiveCreature!.ActivatedTraits!);
            Assert.Empty(accepted.EffectiveCreature.ActivatedTraitGrants!);
            Receive(accepted);
            Assert.Equal("duplicate-event", Plan().Status);
        }
        var removed = Effective(Read());
        Assert.Empty(removed.ActivatedTraits!);
        Assert.Empty(removed.ActivatedTraitGrants!);
        Assert.Equal(open.Resources, removed.Resources);
        Assert.Null(NativeCreatureBreathExecution.ReadTerms(pinned, basis with { Effective = removed }));
        Assert.Equal(0, poolBalance.Current);
    }

    [Fact]
    public void OwnerRestoredClassAndFeatAcquireSameCanonicalTraitWithoutDuplicatingBenefits()
    {
        // Use real canonical traits; the class/feat assignments are isolated
        // test content, not decisions about live class or feat balance.
        _ = PassiveTraitCatalog("[]");
        var native = Path.Combine(root, "first-party-001", "native");
        File.WriteAllText(Path.Combine(native, "recipient-trait-fixtures.json"), """
            [
              {"id":"class-feature.a.traits","name":"Trait fixture","kind":"classFeature",
               "parentClass":"class.a","classLevel":2,"recipientGrants":[
                 {"id":"climb","recipient":"companion","effectKind":"trait","effectId":"trait.natural-climber",
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"a"},
                 {"id":"poison","recipient":"companion","effectKind":"trait","effectId":"trait.poison-resilience",
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"a"}]},
              {"id":"feat.trait-fixture","name":"Trait fixture feat","kind":"feat",
               "companionInvocation":{"integration":"limited","establishesAccess":false,
                 "eligibility":{"sizes":["size.medium"]},"advancementGrantSelectorIds":["trait"]},
               "recipientGrants":[
                 {"id":"poison","recipient":"companion","effectKind":"trait","effectId":"trait.poison-resilience",
                  "persistence":"relationship-dependent","repeatable":false,"eligibilityKey":"trait"}]},
              {"id":"feat.unsupported-trait-fixture","name":"Unsupported trait","kind":"feat","recipientGrants":[
                 {"id":"conditional","recipient":"companion","effectKind":"trait","effectId":"trait.cloudy-escape",
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"a"}]}
            ]
            """);
        var pinned = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var ownerId = character.ToString("D");
        var featScope = new NativeRecipientFeatScope(owner, character, 6, pinned.RulesetId, pinned.Fingerprint);
        var featOwner = new FeatOwner(new(featScope, [], [], []));
        var command = new NativeRecipientFeatCommand(featScope, "trait-receipt", "feat.trait-fixture",
            "trait-opportunity", "earned-opportunity-source");
        var plan = NativeRecipientFeatAcquisition.Plan(pinned, command, featOwner);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Empty(NativeRecipientFeatAcquisition.Restore(pinned, featScope, featOwner).Restored!.Scopes);
        featOwner.Receive(plan);
        var restored = NativeRecipientFeatAcquisition.Restore(pinned, featOwner.Current.Scope, featOwner).Restored!;
        Assert.Single(restored.Scopes);
        Assert.Equal("unauthorized", NativeRecipientFeatAcquisition.Plan(pinned, command, featOwner).Status);
        var invalid = new NativeFeatureAcquisitionIdentity("feat.unsupported-trait-fixture",
            "feat.unsupported-trait-fixture", null, 0,
            NonClass: new("feat", "unsupported", 7));
        Assert.Null(NativeRecipientFeatureGrants.Read(pinned, invalid));
        var access = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a", "track-a", 1,
            NativeAutomaticClassAcquisition.DecisionId, 1);
        var traits = new NativeFeatureAcquisitionIdentity("class-feature.a.traits", "class.a", "track-a", 2,
            NativeAutomaticClassAcquisition.DecisionId, 2);
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 7, pinned.RulesetId,
            pinned.Fingerprint, "class.a", "track-a", 2,
            [NativeRecipientFeatureGrants.Read(pinned, access)!, NativeRecipientFeatureGrants.Read(pinned, traits)!]);
        var scopes = new[] { track }.Concat(restored.Scopes).ToArray();
        var canonical = NativeCompanionRecipientBinding.ReadAcquisitions(pinned, character, 7, scopes)!;
        var entitlements = NativeCompanionRecipientBinding.Entitlements(character, canonical);
        var input = Request() with { Fingerprint = pinned.Fingerprint };
        var basis = new NativeCreatureProjector(pinned).ProjectEffective(input);
        Assert.Null(basis.PassiveDefenseTraits);
        Assert.Null(basis.PassiveMovementTraits);
        var health = new NativeHealthState(input.OccurrenceId, 3, 11, 8, new("temp", 2), false, false,
            basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(input, 7, health,
            basis.Resources.Select(r => r with { Current = 0 }).ToArray());
        var relationship = new NativeCompanionRelationship(ownerId, "relationship-a",
            input.DefinitionId, input.OccurrenceId, NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, entitlements.Select(e => e.OccurrenceId).ToArray());
        var scope = new NativeCompanionRosterScope(owner, character, pinned.RulesetId, pinned.Fingerprint, 7, 1);
        var state = new NativeCompanionRelationshipState(ownerId, 1, [relationship]);
        var rosterOwner = new RosterOwner(new(scope, state, [track], [], [individual], RestoredFeats: restored));
        var read = NativeCompanionRecipientBinding.ProjectOwnerLoaded(pinned, scope, rosterOwner);
        Assert.Equal("partial", read.Status);
        var effective = read.Projection!.Creatures![input.OccurrenceId];
        Assert.Equal(15, effective.Values["movement.climb"].Value);
        Assert.Equal(40, effective.Values["movement.walk"].Value);
        Assert.Equal(2, effective.PassiveDefenseTraits!.Count);
        Assert.Equal(50, Assert.Single(effective.DamageDefenses!, d => d.Id == "trait.poison-resilience").Amount);
        Assert.Contains(effective.PassiveDefenseTraits, g => g.Acquisition?.Acquisition == traits);
        Assert.Contains(effective.PassiveDefenseTraits, g => g.Acquisition?.Acquisition.NonClass?.OccurrenceId == "trait-receipt");
        Assert.Equal(2, Assert.Single(read.Projection.Grants!.Contributions,
            g => g.EffectKind == "trait" && g.EffectId == "trait.poison-resilience").Provenance.Count);
        Assert.All(effective.PassiveDefenseTraits, g => Assert.Equal(input.OccurrenceId, g.RecipientOccurrenceId));
        var save = new NativeVerifiedSavingThrowRequest("encounter", "save", "mapped-actor", "source",
            pinned.RulesetId, pinned.Fingerprint, "fortitude", 13,
            new("constitution", 1, 0, ExtendedSaveModifier: 0), 5, 15, false, []);
        var saveOwner = new PassiveSaveOwner(new(save,
            new(owner, pinned.RulesetId, pinned.Fingerprint, input.DefinitionId, input.OccurrenceId, 7),
            effective, effective.PassiveDefenseTraits.Select(g => g.GrantId).ToArray(), true));
        Assert.Equal(NativeRollMode.Advantage, NativeVerifiedSavingThrow.Resolve(pinned, save, saveOwner).Mode);
        Assert.Equal(8, health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(individual.Resources).Current);
        Assert.Equal("unauthorized", NativeCompanionRecipientBinding.ProjectOwnerLoaded(pinned,
            scope with { CharacterRevision = 8 }, rosterOwner).Status);
        // A detached independent projection never gains these class/feat
        // entitlements simply because their catalog definitions exist.
        Assert.Null(new NativeCreatureProjector(pinned).ProjectEffective(input).PassiveDefenseTraits);
    }

    private sealed class DarkvisionOwner(NativePersonalDarkvisionEvidence? evidence)
        : INativePersonalDarkvisionReadAuthority
    {
        public NativePersonalDarkvisionEvidence? Current { get; set; } = evidence;
        public NativePersonalDarkvisionEvidence? Load(NativePersonalDarkvisionScope scope) => Current;
    }

    [Theory]
    [InlineData(1, 0, 0, false)]
    [InlineData(4, 0, 60, false)]
    [InlineData(4, 60, 120, true)]
    public void RestoredPersonalCavernousSightPreservesLevelGateRangeAndInnateDrawback(
        int level, int baseRange, int expected, bool sensitivity)
    {
        _ = PassiveTraitCatalog("[]");
        var native = Path.Combine(root, "first-party-001", "native");
        File.WriteAllText(Path.Combine(native, "personal-darkvision-fixture.json"), """
            [
              {"id":"class.darkvision-fixture","name":"Darkvision fixture","kind":"class",
               "definition":{"verifiedFeatureAcquisition":"automatic-progression-v1",
                 "hitDie":{"number":1,"faces":8},"progression":[
                   {"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.darkvision-fixture.sight"]},
                   {"level":2,"proficiencyBonus":2},{"level":3,"proficiencyBonus":2},{"level":4,"proficiencyBonus":2}]}},
              {"id":"class-feature.darkvision-fixture.sight","name":"Sight","kind":"classFeature",
               "parentClass":"class.darkvision-fixture","classLevel":1,"recipientGrants":[
                 {"id":"sight","recipient":"character","effectKind":"trait","effectId":"trait.cavernous-sight",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"flame","recipient":"character","effectKind":"trait","effectId":"trait.born-of-flame",
                  "persistence":"entitlement","repeatable":false}]}
            ]
            """);
        var pinned = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var receiver = new NativeCharacterProjector(pinned);
        var character = Guid.NewGuid();
        var id = character.ToString("D");
        var request = new NativeCharacterRequest(pinned.RulesetId, pinned.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12, ["constitution"] = 12,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
            [new("class.darkvision-fixture", level, "sight-track")], BaseWalkSpeed: 30);
        var baseline = receiver.Project(request);
        Assert.NotEqual("invalid", baseline.Status);
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 7, pinned.RulesetId,
            pinned.Fingerprint, "class.darkvision-fixture", "sight-track", level, baseline.RecipientFeatureAcquisitions!);
        var restored = receiver.ProjectWithRestoredRecipients(request, character, 7, [track]);
        Assert.NotNull(restored);
        Assert.NotEqual("invalid", restored.Status);
        var grant = Assert.Single(restored.AcquiredPassiveTraits!, g => g.Darkvision is not null);
        Assert.Equal(new NativeAcquiredDarkvisionTerm(60, 60, 4), grant.Darkvision);
        var flame = Assert.Single(restored.AcquiredPassiveTraits!, g => g.TypedDefense is not null);
        Assert.Equal(4, flame.TypedDefense!.RequiredCharacterLevel);
        var scope = new NativePersonalDarkvisionScope(character, 7, pinned.RulesetId, pinned.Fingerprint);
        var dependency = new NativeCombatExecutionRevision("character", id, 7, 7);
        var evidence = new NativePersonalDarkvisionEvidence(scope, restored, baseRange,
            [grant.GrantId], [], [dependency]);
        var owner = new DarkvisionOwner(evidence);
        NativePersonalDarkvisionResult Read() => receiver.ProjectOwnerLoadedDarkvision(scope, owner);
        var result = Read();
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.RangeFeet);
        Assert.Equal(sensitivity, result.RequiredSunlightSensitivity is not null);
        if (level < 4) Assert.Equal(grant.GrantId, Assert.Single(result.PendingGrantIds!));
        else Assert.Equal(grant.GrantId, Assert.Single(result.ActiveGrantIds!));
        Assert.Equal(dependency, Assert.Single(result.ReadRevisions!));
        owner.Current = evidence with { OtherApplicableExtensionGrantIds = ["origin-sight"] };
        Assert.Equal(expected, Read().RangeFeet);
        owner.Current = evidence with { ApplicableAcquiredGrantIds = [] };
        Assert.Equal(baseRange, Read().RangeFeet);
        owner.Current = evidence with { ApplicableAcquiredGrantIds = ["unknown"] };
        Assert.Equal("unresolved", Read().Status);
        owner.Current = evidence with { ReadRevisions = [] };
        Assert.Equal("unresolved", Read().Status);
        owner.Current = evidence with { Scope = scope with { CharacterRevision = 8 } };
        Assert.Equal("unresolved", Read().Status);
        Assert.False(NativeAcquiredPassiveTraits.Supports(pinned, "trait.cavernous-sight", "companion"));
        Assert.Null(NativePassiveDarkvisionTrait.Compose(1_000_000, grant.Darkvision));
        var health = new NativeHealthState(id, 3, 11, 10, null, false, false, []);
        var damage = new NativeVerifiedDamageRequest("encounter", "flame-damage", "source", "mapped-actor",
            id, 3, pinned.RulesetId, pinned.Fingerprint, NativeDamageOriginKind.Other, 8,
            DamageGroups: [new("fire", [8])]);
        var damageOwner = new PersonalTraitDamageOwner(new(damage, health, character, 7, restored,
            [flame.GrantId], [dependency]));
        var plan = NativeVerifiedCombatDamage.Plan(pinned, health, damage, damageOwner);
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(level >= 4 ? 4 : 8, plan.Mitigation!.FinalDamage);
        Assert.False(NativeAcquiredPassiveTraits.Supports(pinned, "trait.born-of-flame", "companion"));
    }

    [Fact]
    public void RestoredPersonalClassAndFeatUseTheSharedCanonicalPassiveTraitReaderAndSaveReceiver()
    {
        _ = PassiveTraitCatalog("[]");
        var native = Path.Combine(root, "first-party-001", "native");
        File.WriteAllText(Path.Combine(native, "personal-trait-fixtures.json"), """
            [
              {"id":"class.personal-trait-fixture","name":"Personal trait fixture","kind":"class",
               "definition":{"verifiedFeatureAcquisition":"automatic-progression-v1",
                 "hitDie":{"number":1,"faces":8},"progression":[
                   {"level":1,"proficiencyBonus":2,"featureGrants":["class-feature.personal-trait-fixture.passives"]}]}},
              {"id":"class-feature.personal-trait-fixture.passives","name":"Passives","kind":"classFeature",
               "parentClass":"class.personal-trait-fixture","classLevel":1,"recipientGrants":[
                 {"id":"climb","recipient":"character","effectKind":"trait","effectId":"trait.natural-climber",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"swim","recipient":"character","effectKind":"trait","effectId":"trait.coldwater-swimmer",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"acid","recipient":"character","effectKind":"trait","effectId":"trait.fixture-acid-resistance",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"cold","recipient":"character","effectKind":"trait","effectId":"trait.fixture-cold-immunity",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"slash","recipient":"character","effectKind":"trait","effectId":"trait.fixture-slashing-vulnerability",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"pierce","recipient":"character","effectKind":"trait","effectId":"trait.fixture-piercing-reduction",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"light","recipient":"character","effectKind":"trait","effectId":"trait.low-light-vision",
                  "persistence":"entitlement","repeatable":false},
                 {"id":"poison","recipient":"character","effectKind":"trait","effectId":"trait.poison-resilience",
                  "persistence":"entitlement","repeatable":false}]},
              {"id":"feat.personal-trait-fixture","name":"Personal trait feat","kind":"feat","recipientGrants":[
                 {"id":"poison","recipient":"character","effectKind":"trait","effectId":"trait.poison-resilience",
                  "persistence":"entitlement","repeatable":false}]}
            ]
            """);
        var pinned = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var characterId = character.ToString("D");
        var featScope = new NativeRecipientFeatScope(owner, character, 6, pinned.RulesetId, pinned.Fingerprint);
        var featOwner = new FeatOwner(new(featScope, [], [], []));
        var command = new NativeRecipientFeatCommand(featScope, "personal-receipt", "feat.personal-trait-fixture",
            "personal-opportunity", "earned-opportunity-source");
        var plan = NativeRecipientFeatAcquisition.Plan(pinned, command, featOwner);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        featOwner.Receive(plan);
        var restored = NativeRecipientFeatAcquisition.Restore(pinned, featOwner.Current.Scope, featOwner).Restored!;
        var request = new NativeCharacterRequest(pinned.RulesetId, pinned.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12, ["constitution"] = 12,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
            [new("class.personal-trait-fixture", 1, "personal-track")], BaseWalkSpeed: 30);
        var projector = new NativeCharacterProjector(pinned);
        var ordinary = projector.Project(request);
        Assert.NotEqual("invalid", ordinary.Status);
        Assert.Null(ordinary.AcquiredPassiveTraits);
        var candidate = Assert.Single(ordinary.RecipientFeatureAcquisitions!);
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 7, pinned.RulesetId,
            pinned.Fingerprint, "class.personal-trait-fixture", "personal-track", 1, [candidate]);
        var projection = projector.ProjectWithRestoredRecipients(request, character, 7,
            [track], restoredFeats: restored);
        Assert.NotNull(projection);
        Assert.NotEqual("invalid", projection.Status);
        var acquired = Assert.IsAssignableFrom<IReadOnlyList<NativeAcquiredPassiveTrait>>(projection.AcquiredPassiveTraits);
        Assert.Equal(9, acquired.Count);
        Assert.Equal(15, Assert.Single(acquired, g => g.Movement?.Mode == "climb").Movement!.BaseSpeedFeet);
        var swimGrant = Assert.Single(acquired, g => g.Movement?.Mode == "swim");
        Assert.Equal(15, swimGrant.Movement!.BaseSpeedFeet);
        Assert.False(swimGrant.CompleteEffect.GetProperty("grantsWaterBreathing").GetBoolean());
        Assert.Equal("bright", NativeAcquiredPassiveTraits.Perceive(acquired, "dim").PerceivedLightLevel);
        Assert.Equal("darkness", NativeAcquiredPassiveTraits.Perceive(acquired, "darkness").PerceivedLightLevel);
        Assert.Equal(2, acquired.Count(g => g.Resistance is not null));
        Assert.All(acquired, grant =>
        {
            Assert.Equal(characterId, grant.RecipientOccurrenceId);
            Assert.True(pinned.TryGetById(grant.TraitId, out var definition));
            Assert.True(System.Text.Json.JsonElement.DeepEquals(
                FlatPayload(definition), grant.CompleteEffect));
        });
        Assert.Contains(acquired, g => g.Acquisition.Acquisition.NonClass?.OccurrenceId == "personal-receipt");
        Assert.Equal(ordinary.Values["movement.walk"], projection.Values["movement.walk"]);
        Assert.Equal(ordinary.Values["ability.constitution.score"], projection.Values["ability.constitution.score"]);
        // No fabricated effective special speed or complete defense coverage.
        Assert.False(projection.Values.ContainsKey("movement.climb"));

        var save = new NativeVerifiedSavingThrowRequest("encounter", "personal-save", "mapped-actor", "source",
            pinned.RulesetId, pinned.Fingerprint, "fortitude", 13,
            new("constitution", 1, 0, ExtendedSaveModifier: 0), 5, 15, false, []);
        var applicable = acquired.Where(g => g.Resistance is not null).Select(g => g.GrantId).ToArray();
        var evidence = new NativePassiveTraitSavingThrowEvidence(save, null, null, applicable, true,
            new(character, 7, projection));
        var saveOwner = new PassiveSaveOwner(evidence);
        var resolved = NativeVerifiedSavingThrow.Resolve(pinned, save, saveOwner);
        Assert.Equal("resolved", resolved.Status);
        Assert.Equal(NativeRollMode.Advantage, resolved.Mode);
        Assert.Equal(15, resolved.NaturalFace);
        saveOwner.Evidence = evidence with { Personal = new(Guid.NewGuid(), 7, projection) };
        Assert.Equal("trait-save-evidence-required", NativeVerifiedSavingThrow.Resolve(pinned, save, saveOwner).Status);
        saveOwner.Evidence = evidence with { ApplicableGrantIds = ["unknown"] };
        Assert.Equal("trait-save-evidence-required", NativeVerifiedSavingThrow.Resolve(pinned, save, saveOwner).Status);

        var health = new NativeHealthState(characterId, 3, 11, 10, new("temp", 2), false, false, []);
        var damage = new NativeVerifiedDamageRequest("encounter", "personal-damage", "source", "mapped-actor",
            characterId, 3, pinned.RulesetId, pinned.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new("poison", [8]), new("fire", [2])]);
        var dependency = new NativeCombatExecutionRevision("character", characterId, 7, 7);
        var damageEvidence = new NativePersonalTraitDamageEvidence(damage, health, character, 7, projection,
            applicable, [dependency]);
        var damageOwner = new PersonalTraitDamageOwner(damageEvidence);
        NativeVerifiedDamagePlan Receive() => NativeVerifiedCombatDamage.Plan(pinned, health, damage, damageOwner);
        var received = Receive();
        Assert.Equal("resolved", received.Status);
        Assert.Equal(6, received.Mitigation!.FinalDamage);
        Assert.Equal(6, received.Health!.State!.CurrentHitPoints);
        Assert.Null(received.Health.State.TemporaryHitPoints);
        Assert.Equal(dependency, Assert.Single(received.DefenseReadRevisions!));
        Assert.Equal(10, health.CurrentHitPoints);
        damageOwner.Current = damageEvidence with { ApplicableGrantIds = [applicable[0]] };
        Assert.Equal(6, Receive().Mitigation!.FinalDamage);
        damageOwner.Current = damageEvidence with { ApplicableGrantIds = [] };
        Assert.Equal(10, Receive().Mitigation!.FinalDamage);
        damageOwner.Current = damageEvidence with { CharacterRevision = 8 };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        damageOwner.Current = damageEvidence with { ApplicableGrantIds = ["unknown"] };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        damageOwner.Current = damageEvidence with { Request = damage with { EventId = "wrong-event" } };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        damageOwner.Current = null;
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        damageOwner.Current = damageEvidence;
        damageOwner.Grouped = false;
        Assert.Equal("unauthorized", Receive().Status);
        damageOwner.Grouped = true;
        var mixed = damage with { IncomingDamage = 18,
            DamageGroups = [new("acid", [4]), new("cold", [5]), new("slashing", [4]), new("piercing", [5])] };
        var typedIds = acquired.Where(g => g.TypedDefense is not null).Select(g => g.GrantId).ToArray();
        damageOwner.Current = damageEvidence with { Request = mixed, ApplicableGrantIds = typedIds };
        var typedPlan = NativeVerifiedCombatDamage.Plan(pinned, health, mixed, damageOwner);
        Assert.Equal("resolved", typedPlan.Status);
        Assert.Equal(11, typedPlan.Mitigation!.FinalDamage);
        Assert.Equal(1, typedPlan.Health!.State!.CurrentHitPoints);
        saveOwner.Evidence = evidence with { ApplicableGrantIds = [typedIds[0]] };
        Assert.Equal("trait-save-evidence-required", NativeVerifiedSavingThrow.Resolve(pinned, save, saveOwner).Status);

        var actor = NativeCombatActivityResolution.Initialize("encounter", "mapped-actor",
            NativeActionBudgetExperiment.Independent).State!;
        var movement = new NativeMovementSpeedRequest("encounter", actor.ActorId, "climb-event", "movement.climb",
            actor.Revision, new(pinned.RulesetId, pinned.Fingerprint, "effects", 3, []), 15,
            [new("feature.speed-bonus", "bonus", NativeMovementSpeedOperation.Add, 5)], []);
        var climbGrant = Assert.Single(acquired, g => g.Movement?.Mode == "climb");
        var movementEvidence = new NativePersonalTraitMovementEvidence(movement, character, 7, projection,
            [climbGrant.GrantId], null, [dependency]);
        var movementOwner = new PersonalTraitMovementOwner(movementEvidence);
        NativeMovementSpeedPlan Speed(NativeMovementSpeedRequest r) =>
            NativeMovementSpeedResolution.Plan(pinned, actor, 3, r, movementOwner);
        var actualSpeed = Speed(movement);
        Assert.Equal("resolved", actualSpeed.Status);
        Assert.Equal(20m, actualSpeed.EffectiveSpeed);
        Assert.Equal(dependency, Assert.Single(actualSpeed.TraitReadRevisions!));
        var swim = movement with { MovementModeId = "movement.swim" };
        movementOwner.Current = movementEvidence with { Request = swim, ApplicableGrantIds = [swimGrant.GrantId] };
        Assert.Equal(20m, Speed(swim).EffectiveSpeed);
        movementOwner.Current = movementEvidence with { Request = swim, ApplicableGrantIds = [climbGrant.GrantId] };
        Assert.Equal("personal-trait-movement-required", Speed(swim).Status);
        movementOwner.Current = movementEvidence with { OtherBaseSpeed = 15 };
        Assert.Equal(20m, Speed(movement).EffectiveSpeed);
        movementOwner.Current = movementEvidence with { OtherBaseSpeed = 30 };
        Assert.Equal("unresolved-personal-movement", Speed(movement).Status);
        movementOwner.Current = movementEvidence with { ApplicableGrantIds = [] };
        Assert.Equal("unresolved-personal-movement", Speed(movement).Status);
        movementOwner.Current = movementEvidence with { ApplicableGrantIds = [], OtherBaseSpeed = 15 };
        Assert.Equal(20m, Speed(movement).EffectiveSpeed);
        movementOwner.Current = movementEvidence with { ApplicableGrantIds = ["wrong-grant"] };
        Assert.Equal("personal-trait-movement-required", Speed(movement).Status);
        movementOwner.Current = movementEvidence with { CharacterRevision = 8 };
        Assert.Equal("personal-trait-movement-required", Speed(movement).Status);
        movementOwner.Current = movementEvidence;
        Assert.Equal("personal-trait-movement-required", Speed(movement with { EventId = "wrong-event" }).Status);
        movementOwner.Current = null;
        Assert.Equal("personal-trait-movement-required", Speed(movement).Status);
        // The restored acquisition must reach actual spatial movement receiving,
        // with character and position reads retained in the atomic envelope.
        var mover = NativeCombatActivityResolution.Plan(actor, new("start-climb", actor.Revision,
            "encounter", actor.ActorId, "turn", "initiative", NativeCombatActivityKind.StartTurn), movementOwner).State!;
        var events = new NativeCombatEventState("encounter", 1, [
            new(new("climb", mover.ActorId, "movement", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var structured = movement with { ExpectedActivityRevision = mover.Revision };
        var timed = new NativeCombatTimedMovementRequest(structured.Scope,
            new("climb", mover.Revision, "encounter", mover.ActorId, "turn", "movement",
                NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 20),
            new("climb-commit", 1, "encounter", NativeCombatEventOperation.Provisional, "climb",
                EvidenceId: structured.EventId),
            15, new(NativeCombatMovementCause.OwnMovementOrAction, structured.EventId, []), structured);
        var positionRead = new NativeCombatExecutionRevision("position", "positions", 8, 8);
        var spatialEvidence = movementEvidence with { Request = structured, ReadRevisions = [dependency, positionRead] };
        movementOwner.Current = spatialEvidence;
        var spatial = new NativeMovementSpatialRequest("positions", 8, 4, 2, 3, "size.medium", timed,
            [new("segment", 5, 5, true, [])], true, [], [], []);
        NativeMovementSpatialPlan Traverse(NativeMovementSpatialRequest r) =>
            NativeMovementSpatialExecution.Plan(pinned, mover, events,
                new("encounter", 4, []), new("encounter", 2, []),
                new("encounter", pinned.RulesetId, pinned.Fingerprint, 3, []), [mover], 8, 3, r, movementOwner);
        var traversal = Traverse(spatial);
        Assert.Equal("ready-for-owner-commit", traversal.Status);
        Assert.Equal(5m, traversal.Movement!.Activity!.MovementSpent);
        Assert.Equal(20m, traversal.Movement.Effects!.Speed);
        Assert.Contains(dependency, traversal.Envelope!.Revisions);
        Assert.Equal(positionRead with { CandidateRevision = 9 },
            Assert.Single(traversal.Envelope.Revisions, v => v.Domain == "position"));
        Assert.Equal(0m, mover.MovementSpent);
        Assert.Equal("personal-trait-movement-required", Traverse(spatial with {
            TimedMovement = timed with { StructuredSpeed = null } }).Status);
        movementOwner.Current = spatialEvidence with { ReadRevisions = [dependency,
            positionRead with { ExpectedRevision = 7, CandidateRevision = 7 }] };
        Assert.Equal("stale-revision", Traverse(spatial).Status);
        movementOwner.Current = spatialEvidence;
        movementOwner.AllowSpatialReceive = false;
        var rejected = Traverse(spatial);
        Assert.Equal("owner-transaction-unavailable", rejected.Status);
        Assert.Null(rejected.Envelope);
        Assert.Null(rejected.Movement);
        Assert.Equal(0m, mover.MovementSpent);

        var lightGrant = Assert.Single(acquired, g => g.Light is not null);
        var lightScope = new NativePersonalLightScope(character, 7, pinned.RulesetId,
            pinned.Fingerprint, "observation", "dim");
        var lightEvidence = new NativePersonalLightEvidence(lightScope, projection,
            [lightGrant.GrantId], [], true, [dependency]);
        var lightOwner = new PersonalLightOwner(lightEvidence);
        NativePersonalLightResult Perceive(NativePersonalLightScope scope) =>
            projector.ProjectOwnerLoadedLightPerception(scope, lightOwner);
        var perceived = Perceive(lightScope);
        Assert.Equal("resolved", perceived.Status);
        Assert.Equal("bright", perceived.PerceivedLightLevel);
        Assert.Equal(lightGrant.GrantId, Assert.Single(perceived.ApplicableAcquiredGrantIds!));
        Assert.Equal(dependency, Assert.Single(perceived.ReadRevisions!));
        lightOwner.Current = lightEvidence with { OtherApplicableLowLightGrantIds = ["origin-occurrence"] };
        perceived = Perceive(lightScope);
        Assert.Equal("bright", perceived.PerceivedLightLevel);
        Assert.Equal("origin-occurrence", Assert.Single(perceived.OtherApplicableLowLightGrantIds!));
        lightOwner.Current = lightEvidence with { ApplicableAcquiredGrantIds = [] };
        Assert.Equal("dim", Perceive(lightScope).PerceivedLightLevel);
        lightOwner.Current = lightEvidence with { ApplicableAcquiredGrantIds = [],
            OtherApplicableLowLightGrantIds = ["origin-occurrence"] };
        Assert.Equal("bright", Perceive(lightScope).PerceivedLightLevel);
        lightOwner.Current = lightEvidence with { OrdinaryLightPerceptionApplicable = false };
        Assert.Equal("unavailable", Perceive(lightScope).Status);
        var darkness = lightScope with { ActualLightLevel = "darkness" };
        lightOwner.Current = lightEvidence with { Scope = darkness };
        Assert.Equal("darkness", Perceive(darkness).PerceivedLightLevel);
        Assert.Equal("unresolved", Perceive(lightScope).Status);
        lightOwner.Current = lightEvidence with { ApplicableAcquiredGrantIds = [climbGrant.GrantId] };
        Assert.Equal("unresolved", Perceive(lightScope).Status);
        lightOwner.Current = lightEvidence with { OtherApplicableLowLightGrantIds = [lightGrant.GrantId] };
        Assert.Equal("unresolved", Perceive(lightScope).Status);
        lightOwner.Current = lightEvidence with { ReadRevisions = [] };
        Assert.Equal("unresolved", Perceive(lightScope).Status);
        lightOwner.Current = lightEvidence;
        Assert.Equal("unresolved", Perceive(lightScope with { Fingerprint = "stale" }).Status);
        lightOwner.Current = null;
        Assert.Equal("unresolved", Perceive(lightScope).Status);

        var write = dependency with { CandidateRevision = 8 };
        Assert.Equal(write, Assert.Single(NativeCombatTimedActivity.MergeMovementReads([write], [dependency])!));
        Assert.Null(NativeCombatTimedActivity.MergeMovementReads([write], [dependency with
            { ExpectedRevision = 6, CandidateRevision = 6 }]));
        Assert.Null(projector.ProjectWithRestoredRecipients(request, character, 8,
            [track], restoredFeats: restored));
        Assert.Null(projector.ProjectWithRestoredRecipients(request, character, 7,
            [track, track], restoredFeats: restored));
        Assert.Null(projector.Project(request).AcquiredPassiveTraits);
    }

    private NativeEffectiveCreatureRequest Request(string occurrence = "runner-a",
        string definition = "monster.native-test-runner") =>
        new(catalog.RulesetId, catalog.Fingerprint, definition, occurrence, [],
            VerifiedFunctionalAnatomyIds: definition == "monster.native-test-runner" ? ["jaw"] : ["talons"]);

    private sealed class FoundationAuthority(NativeCreatureFoundationEvidence? evidence)
        : INativeCreatureFoundationReadAuthority
    {
        public NativeCreatureFoundationEvidence? Load(NativeCreatureFoundationScope scope) => evidence;
    }

    private NativeCreatureFoundationScope FoundationScope(NativeEffectiveCreatureRequest request) =>
        new(Guid.NewGuid(), request.RulesetId, request.Fingerprint, request.DefinitionId, request.OccurrenceId, 7);

    [Theory]
    [InlineData("monster.native-test-runner", 8, 14, 40)]
    [InlineData("monster.native-test-winged", 4, 6, 10)]
    public void GovernedCreationReplacesInnateDiceButPreservesCreatureIdentity(
        string definition, int faces, int strength, int walk)
    {
        var request = Request(definition: definition);
        var scope = FoundationScope(request);
        var original = projector.ProjectEffective(request);
        var contribution = new NativeCreatureFoundationContribution("source-a",
            [new("development", "foundation.fixture", faces, [2])],
            BaseAttackBonus: 0, ProficiencyBonus: 1);
        var result = projector.ProjectOwnerLoadedFoundation(scope, new FoundationAuthority(new(scope,
            NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, request, [contribution])));
        Assert.Equal("partial", result.Status);
        var creature = Assert.IsType<NativeEffectiveCreatureProjection>(result.Creature);
        Assert.Equal(original.DefinitionId, creature.DefinitionId);
        Assert.Equal(original.SizeId, creature.SizeId);
        Assert.Equal(strength, creature.Values["ability.strength.score"].Value);
        Assert.Equal(walk, creature.Values["movement.walk"].Value);
        Assert.Equal(1, creature.Values["hit-dice.maximum"].Value);
        Assert.Equal(faces, Assert.Single(creature.HitDice).Faces);
        Assert.Equal(0, creature.Values["combat.base-attack-bonus"].Value);
        Assert.Equal(1, creature.Values["proficiency.bonus"].Value);
        var next = contribution with { HitDice = [new("development", "foundation.fixture", faces, [2, 3])] };
        var advanced = projector.ProjectOwnerLoadedFoundation(scope, new FoundationAuthority(new(scope,
            NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, request, [next])));
        Assert.Equal("partial", advanced.Status);
        Assert.Equal(2, Assert.Single(advanced.Creature!.HitDice).Maximum);
        Assert.Equal(Assert.Single(creature.HitDice).OccurrenceId, Assert.Single(advanced.Creature.HitDice).OccurrenceId);
        Assert.Equal(Assert.Single(creature.HitDice).SourceId, Assert.Single(advanced.Creature.HitDice).SourceId);
    }

    [Fact]
    public void FoundationUsesSharedArithmeticAndPreservesIndividualAdditionalDice()
    {
        var request = Request() with
        {
            Permanent = new(AbilityAdditions: new Dictionary<string, int> { ["constitution"] = 2 },
                AdditionalHitDice: [new("learned", "training.fixture", 4, [3])])
        };
        var scope = FoundationScope(request);
        var contribution = new NativeCreatureFoundationContribution("source-a",
            [new("development", "foundation.fixture", 6, [4])],
            new Dictionary<string, int> { ["constitution"] = 14 });
        var result = projector.ProjectOwnerLoadedFoundation(scope, new FoundationAuthority(new(scope,
            NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, request, [contribution])));
        Assert.Equal("partial", result.Status);
        Assert.Equal(16, result.Creature!.Values["ability.constitution.score"].Value);
        Assert.Equal(2, result.Creature.Values["hit-dice.maximum"].Value);
        Assert.Equal(13, result.Creature.Values["hit-points.maximum"].Value);
        Assert.Equal(2, result.Creature.HitDice.Count);
    }

    [Fact]
    public void OrdinaryIndividualsCannotAcquireReplacementFoundationsByProjection()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var contribution = new NativeCreatureFoundationContribution("source-a",
            [new("development", "foundation.fixture", 4, [2])]);
        var refused = projector.ProjectOwnerLoadedFoundation(scope, new FoundationAuthority(new(scope,
            NativeCreatureFoundationEstablishment.Ordinary, request, [contribution])));
        Assert.Equal("unresolved", refused.Status);
        Assert.Null(refused.Creature);
        var ordinary = projector.ProjectOwnerLoadedFoundation(scope, new FoundationAuthority(new(scope,
            NativeCreatureFoundationEstablishment.Ordinary, request, [])));
        Assert.Equal("partial", ordinary.Status);
        Assert.Equal(2, ordinary.Creature!.Values["hit-dice.maximum"].Value);
        Assert.Equal(11, ordinary.Creature.Values["hit-points.maximum"].Value);
        var stale = projector.ProjectOwnerLoadedFoundation(scope with { StateRevision = 8 },
            new FoundationAuthority(new(scope, NativeCreatureFoundationEstablishment.Ordinary, request, [])));
        Assert.Equal("unresolved", stale.Status);
        var wrongOccurrence = projector.ProjectOwnerLoadedFoundation(scope,
            new FoundationAuthority(new(scope, NativeCreatureFoundationEstablishment.Ordinary,
                request with { OccurrenceId = "another" }, [])));
        Assert.Equal("unresolved", wrongOccurrence.Status);
    }

    [Fact]
    public void EquivalentPeerFoundationSourcesComposeOnceAndConflictsDoNotFallBack()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var one = new NativeCreatureFoundationContribution("source-a",
            [new("development", "foundation.fixture", 4, [2])], BaseAttackBonus: 1);
        var two = new NativeCreatureFoundationContribution("source-b",
            [new("development", "foundation.fixture", 4, [2])], BaseAttackBonus: 1);
        NativeCreatureFoundationReadResult Project(params NativeCreatureFoundationContribution[] contributions) =>
            projector.ProjectOwnerLoadedFoundation(scope, new FoundationAuthority(new(scope,
                NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, request, contributions)));
        var equal = Project(two, one);
        Assert.Equal("partial", equal.Status);
        Assert.Equal(new[] { "source-a", "source-b" }, equal.ContributionOccurrenceIds);
        Assert.Equal(1, equal.Creature!.Values["hit-dice.maximum"].Value);
        Assert.Equal("unresolved", Project(one, two with { BaseAttackBonus = 2 }).Status);
        Assert.Equal("unresolved", Project(one, two with { HitDice = [new("development", "foundation.fixture", 4, [3])] }).Status);
        Assert.Equal("unresolved", Project(one, one).Status);
        Assert.Equal("unresolved", Project().Status);
        Assert.Equal("unresolved", Project(one with { HitDice = [new("development", "foundation.fixture", 4, [5])] }).Status);
    }

    private sealed class AdvancementAuthority(NativeCreatureAdvancementEvidence? evidence)
        : INativeCreatureAdvancementReadAuthority
    {
        public NativeCreatureAdvancementEvidence? Load(NativeCreatureFoundationScope scope) => evidence;
    }

    private NativeCreatureAdvancementReadResult Advance(NativeCreatureFoundationScope scope,
        NativeEffectiveCreatureRequest request, NativeCreatureFoundationEstablishment establishment,
        NativeCreatureAdvancementSource[] sources, NativeCreatureAdvancementCharacterEvidence[]? characters = null) =>
        projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(new(scope, establishment,
            request, sources, characters ?? [])));

    private sealed class CreatureAttackCapacityOwner(NativeCreatureAttackCapacityBasis basis) :
        INativeCreatureAttackCapacityCommitmentAuthority, INativeCombatEventAuthority
    {
        internal NativeCreatureAttackCapacityBasis Basis = basis;
        internal bool Required = true, Atomic = true;
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;
        public bool Authorizes(NativeCombatEventState state, NativeCombatEventCommand command) => true;
        public bool RequiresCreatureAttackCapacity(NativeCombatActivityState state, NativeCombatActivityCommand command) => Required;
        public NativeCreatureAttackCapacityBasis? LoadCreatureAttackCapacity(NativeCombatActivityState state,
            NativeCombatActivityCommand command) => Basis;
        public bool CanReceiveCreatureAttackCapacityAtomically(NativeCombatActivityState activity, NativeCombatEventState events,
            NativeCombatActivityCommand command, NativeCombatEventCommand checkpoint, NativeCombatCommitmentPlan candidate) => Atomic;
    }

    [Fact]
    public void IntrinsicAndElectiveAttackCapacityUseExistingPaidAttackSequenceAndExactOwnerReads()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.attack-capacity";
        NativeCreatureAdvancementEvidence Evidence(int value) =>
            new(scope, NativeCreatureFoundationEstablishment.Ordinary, request,
                [new(id, "attack-development", Milestone: new(id, request.OccurrenceId, scope.StateRevision, value))], []);
        var early = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(Evidence(1))).Creature!;
        var current = Evidence(2);
        var before = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(current));
        var later = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(Evidence(3))).Creature!;
        Assert.Empty(early.AdvancementAttackCapacity!);
        var total = Assert.Single(before.Creature!.AdvancementAttackCapacity!);
        Assert.Equal(2, total.Count);
        Assert.False(total.Cumulative);
        Assert.Equal(total.OccurrenceId, Assert.Single(later.AdvancementAttackCapacity!).OccurrenceId);
        Assert.Equal(3, Assert.Single(later.AdvancementAttackCapacity!).Count);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, null, false, false,
            before.Creature.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var resources = before.Creature.Resources.Select(r => r with { Current = 1 }).ToArray();
        var opportunity = Assert.Single(before.ElectiveOpportunities!);
        var select = new NativeCreatureElectiveSelection("choose-attack", "attack-development", opportunity.OpportunityId, "additional-attack");
        var electiveScope = new NativeCreatureElectiveScope(scope, 3, select.EventId);
        var acquired = NativeCreatureElectiveReceiving.PlanOwnerLoaded(catalog, electiveScope,
            new ElectiveOwner(new(electiveScope, current, health, resources, select, [], [])));
        Assert.Equal("ready-for-owner-commit", acquired.Status);
        Assert.Null(acquired.Health);
        Assert.Null(acquired.Resources);
        var specialized = acquired.Creature!;
        Assert.Equal(2, specialized.AdvancementAttackCapacity!.Count);
        Assert.Equal(3, NativeCombatActivityResolution.ResolveAttackCapacity(specialized.AdvancementAttackCapacity).Capacity);
        var actor = request.OccurrenceId;
        var activity = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        var basis = new NativeCreatureAttackCapacityBasis(actor, specialized, 8,
            [new("creature-state", actor, 8, 8)]);
        var authority = new CreatureAttackCapacityOwner(basis);
        activity = NativeCombatActivityResolution.Plan(activity, new("start", activity.Revision, "encounter", actor,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var commitment = new NativeCombatActivityCommand("attack-action", activity.Revision, "encounter", actor,
            "turn", "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
            AttackCapacityGrants: specialized.AdvancementAttackCapacity);
        var checkpoint = new NativeCombatEventCommand("commit-attack", events.Revision, "encounter",
            NativeCombatEventOperation.Open, commitment.EventId,
            Opening: new(commitment.EventId, actor, "attack", NativeCombatEventKind.Activity, "opening"));
        NativeCombatCommitmentPlan Plan(NativeCombatActivityCommand command) =>
            NativeCombatCommitmentResolution.Plan(activity, events, command, checkpoint, authority, authority);
        Assert.Equal("creature-attack-capacity-unresolved", Plan(commitment with { AttackCapacityGrants = null }).Status);
        Assert.Equal("creature-attack-capacity-unresolved", Plan(commitment with
        { AttackCapacityGrants = [total with { Count = 10 }, specialized.AdvancementAttackCapacity!.Single(g => g.Cumulative)] }).Status);
        authority.Basis = basis with { CreatureStateRevision = 9 };
        Assert.Equal("creature-attack-capacity-unresolved", Plan(commitment).Status);
        authority.Basis = basis with { Creature = early };
        Assert.Equal("creature-attack-capacity-unresolved", Plan(commitment).Status);
        var ordinary = Plan(commitment with { AttackCapacityGrants = null });
        Assert.Equal("resolved", ordinary.Status);
        Assert.Equal(1, Assert.Single(ordinary.Activity!.AttackSequences).Remaining);
        authority.Basis = basis;
        authority.Required = false;
        Assert.Equal("unauthorized", Plan(commitment).Status);
        authority.Required = true;
        authority.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan(commitment).Status);
        authority.Atomic = true;
        var result = Plan(commitment);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(Assert.Single(basis.ReadRevisions), Assert.Single(result.AttackCapacityReadRevisions!));
        Assert.False(result.Activity!.PrimaryActionAvailable);
        Assert.True(result.Activity.Budget.BonusActionAvailable);
        Assert.Equal(3, Assert.Single(result.Activity.AttackSequences).InitialCapacity);
        // Ordinary and explicitly cumulative peer grants use the same
        // existing highest-plus-additional calculation, not a new formula.
        var withPeer = Plan(commitment with
        { AttackCapacityGrants = specialized.AdvancementAttackCapacity!.Append(new("verified-peer", 3)).ToArray() });
        Assert.Equal(4, Assert.Single(withPeer.Activity!.AttackSequences).Remaining);
        var spent = result.Activity;
        for (int i = 0; i < 3; i++)
        {
            var attack = new NativeCombatActivityCommand("strike-" + i, spent.Revision, "encounter", actor,
                "turn", "bite", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
                AttackSequenceId: commitment.EventId);
            var step = NativeCombatActivityResolution.Plan(spent, attack, authority);
            Assert.Equal("resolved", step.Status);
            spent = step.State!;
        }
        Assert.Equal(0, Assert.Single(spent.AttackSequences).Remaining);
        Assert.Equal("unavailable", NativeCombatActivityResolution.Plan(spent, new("fourth-strike", spent.Revision,
            "encounter", actor, "turn", "bite", NativeCombatActivityKind.IndividualAttack,
            NativeCombatPayment.AttackSlot, AttackSequenceId: commitment.EventId), authority).Status);
        Assert.True(spent.Budget.BonusActionAvailable);
        Assert.True(activity.PrimaryActionAvailable);
        Assert.Empty(activity.AttackSequences);
    }

    private sealed class ElectiveOwner(NativeCreatureElectiveEvidence evidence) : INativeCreatureElectiveReceivingAuthority
    {
        internal NativeCreatureElectiveEvidence Current = evidence;
        internal bool Allow = true, Atomic = true;
        public NativeCreatureElectiveEvidence? Load(NativeCreatureElectiveScope scope) => Current.Scope == scope ? Current : null;
        public bool AuthorizesAcquisition(NativeCatalogSnapshot catalog, NativeCreatureElectiveEvidence evidence) => Allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCreatureElectiveEvidence evidence,
            NativeCreatureAdvancementTransitionPlan candidate) => Atomic;
    }

    [Fact]
    public void MaintainedCharacterAdvancingCreatureReceivesElectiveThroughFullRoster()
    {
        var request = Request();
        var owner = Guid.NewGuid();
        var character = Guid.NewGuid();
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.progression-fixture.access",
            "class.progression-fixture", "track", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 5, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 2, [acquired]);
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var source = new NativeCreatureAdvancementSource("creature-advancement.roster-fixture", "binding", character, identity);
        var evidence = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary, request,
            [source], [new(character, 5, [track])]);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(evidence));
        var basis = projected.Creature!;
        var opportunity = Assert.Single(projected.ElectiveOpportunities!);
        var hp = basis.Values["hit-points.maximum"].Value!.Value;
        var individual = new NativeCompanionIndividualEvidence(request, 7,
            new(request.OccurrenceId, 3, hp, 5, null, false, false,
                basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray()),
            basis.Resources.Select(r => r with { Current = 1 }).ToArray(), evidence);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Dismissed, [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 5,
            new(character.ToString("D"), 1, [relationship]), [track], [], individual);
        var selection = new NativeCreatureElectiveSelection("select-stamina", source.OccurrenceId, opportunity.OpportunityId, "stamina");
        var command = new NativeCompanionElectiveReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 5, 1,
            new(request.OccurrenceId, 7, 3), selection, [], []);
        var ownerScope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint, 5, 1,
            command.Individual, selection.EventId, NativeCompanionOwnerOperation.Elective);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionElectiveReceivingRequest r)
        {
            authority.Loaded = new(ownerScope, state, Elective: r);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, ownerScope, authority);
        }
        authority.AllowElective = false;
        Assert.Equal("unauthorized", Plan(command).Status);
        authority.AllowElective = true;
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        authority.AllowReceive = true;
        authority.Claims.Add(selection.EventId);
        Assert.Equal("duplicate-event", Plan(command).Status);
        authority.Claims.Clear();
        var plan = Plan(command);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(hp + 2, plan.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, plan.EntitlementHealth.CurrentHitPoints);
        Assert.All(plan.EntitlementHealth.HitDice, d => Assert.Equal(0, d.Remaining));
        Assert.Null(plan.EntitlementResources);
        Assert.Equal("selected", Assert.Single(plan.EffectiveCreature!.ElectiveOpportunities!).Status);
        Assert.Equal(NativeCompanionDeployment.Dismissed, Assert.Single(plan.Relationships!.Maintained).Deployment);
        var next = Assert.Single(plan.NextAdvancements!);
        Assert.Equal(8, next.Scope.StateRevision);
        Assert.Equal("stamina", Assert.Single(Assert.Single(next.Sources).ElectiveReceipts!).OptionId);
        Assert.Equal(8, Assert.Single(plan.Revisions!, r => r.Domain == "creature-state").CandidateRevision);
        Assert.Equal("duplicate-acquisition", Plan(command with { ConsumedOpportunityIds = [opportunity.OpportunityId] }).Status);

        var reserve = selection with { OptionId = "reserves" };
        var staged = NativeCreatureElectives.Stage(catalog, evidence, reserve, [], [], out _)!;
        var proposed = projector.ProjectOwnerLoadedAdvancement(staged.Scope, new AdvancementAuthority(staged)).Creature!;
        var pool = Assert.Single(proposed.HitDice, p => !basis.HitDice.Any(old => old.OccurrenceId == p.OccurrenceId));
        var reserveCommand = command with { Selection = reserve };
        Assert.Equal("initial-balance-required", Plan(reserveCommand).Status);
        var received = Plan(reserveCommand with { NewBalances = new(
            new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
            new Dictionary<string, int> { ["resource.creature-advancement.elective-reserve"] = 2 }) });
        Assert.Equal("ready-for-owner-commit", received.Status);
        Assert.Equal(5, received.EntitlementHealth!.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(received.EntitlementHealth.HitDice, p => p.Entitlement == pool).Remaining);
        Assert.All(received.EntitlementHealth.HitDice.Where(p => p.Entitlement != pool), p => Assert.Equal(0, p.Remaining));
        Assert.Equal(2, Assert.Single(received.EntitlementResources!, r => r.Id == "resource.creature-advancement.elective-reserve").Current);
        Assert.Equal(1, Assert.Single(received.EntitlementResources!, r => r.Id == "resource.creature-advancement.roster").Current);

        // A class-level loss with no lost feature occurrence may deactivate
        // the already accepted elective, but must not erase or refill it.
        const string reserveId = "resource.creature-advancement.elective-reserve";
        const string intrinsicId = "resource.creature-advancement.roster";
        var chosen = Assert.Single(received.NextAdvancements!);
        var receipt = Assert.Single(chosen.Sources[0].ElectiveReceipts!);
        var selectedHealth = received.EntitlementHealth!;
        var selectedResources = received.EntitlementResources!;
        var intrinsicPool = Assert.Single(selectedHealth.HitDice, p => p.Entitlement.SourceId == source.DefinitionId &&
            p.Entitlement != pool);
        var parked = new NativeCreatureInactiveElective(receipt.EventId,
            [Assert.Single(selectedHealth.HitDice, p => p.Entitlement == pool)],
            [Assert.Single(selectedResources, p => p.Id == reserveId)]);
        var loweredTrack = track with { CharacterRevision = 6, ClassLevel = 1 };
        var lowered = chosen with { Scope = chosen.Scope with { StateRevision = 9 },
            Characters = [new(character, 6, [loweredTrack])],
            Sources = [chosen.Sources[0] with { InactiveElectives = [parked] }] };
        state = state with { CharacterRevision = 6, Acquisitions = [loweredTrack],
            Individual = individual with { StateRevision = 8, Advancement = chosen,
                Health = selectedHealth, Resources = selectedResources } };
        var down = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "lower-without-feature-loss", 5, 6, 1, new(request.OccurrenceId, 8, selectedHealth.Revision),
            [track], NextAdvancements: [lowered]);
        var losses = new NativeCompanionAcquisitionLoss([], new Dictionary<string, NativeCompanionEntitlementLoss>
        {
            [request.OccurrenceId] = new(new(5, new Dictionary<string, int?>
            { [intrinsicPool.Entitlement.OccurrenceId] = 0, [pool.OccurrenceId] = null }),
                new Dictionary<string, int?> { [intrinsicId] = 1, [reserveId] = null })
        });
        NativeCompanionLifecycleReceivingPlan Change(NativeCompanionAdvancementReceivingRequest change,
            NativeCompanionAcquisitionLoss? disposition = null)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                change.ExpectedCharacterRevision, 1, change.Individual, change.EventId, disposition is null ?
                NativeCompanionOwnerOperation.Advancement : NativeCompanionOwnerOperation.AcquisitionLoss);
            authority.Loaded = new(selector, state, Advancement: change, Loss: disposition);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("entitlement-transition-unresolved", Change(down).Status);
        Assert.Equal("retained-balance-required", Change(down with { NextAdvancements = [lowered with
        { Sources = [lowered.Sources[0] with { InactiveElectives = [parked with
        { Resources = [parked.Resources[0] with { Current = 3 }] }] }] }] }, losses).Status);
        var reduced = Change(down, losses);
        Assert.Equal("ready-for-owner-commit", reduced.Status);
        Assert.Equal("inactive", Assert.Single(reduced.EffectiveCreature!.ElectiveOpportunities!).Status);
        Assert.Equal(state.Relationships, reduced.Relationships);
        Assert.Equal(5, reduced.EntitlementHealth!.CurrentHitPoints);
        Assert.DoesNotContain(reduced.EntitlementResources!, p => p.Id == reserveId);
        Assert.Equal(receipt, Assert.Single(Assert.Single(reduced.NextAdvancements!).Sources[0].ElectiveReceipts!));

        var regainedTrack = track with { CharacterRevision = 7 };
        var regained = lowered with { Scope = lowered.Scope with { StateRevision = 10 },
            Characters = [new(character, 7, [regainedTrack])],
            Sources = [lowered.Sources[0] with { InactiveElectives = null }] };
        state = state with { CharacterRevision = 7, Acquisitions = [regainedTrack],
            Individual = state.Individual with { StateRevision = 9, Advancement = lowered,
                Health = reduced.EntitlementHealth, Resources = reduced.EntitlementResources! } };
        var up = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "regain-without-new-feature", 6, 7, 1, new(request.OccurrenceId, 9, reduced.EntitlementHealth.Revision),
            [loweredTrack], NextAdvancements: [regained], IncreasedHitDice: new Dictionary<string, IReadOnlyDictionary<string, int>>
            { [request.OccurrenceId] = new Dictionary<string, int> { [intrinsicPool.Entitlement.OccurrenceId] = 0 } });
        Assert.Equal("invalid-input", Change(up, new([], new Dictionary<string, NativeCompanionEntitlementLoss>())).Status);
        Assert.Equal("retained-balance-required", Change(up).Status);
        var restored = Change(up with { NewBalances = new(new Dictionary<string, int>
        { [pool.OccurrenceId] = 1 }, new Dictionary<string, int> { [reserveId] = 2 }) });
        Assert.Equal("ready-for-owner-commit", restored.Status);
        Assert.Equal("selected", Assert.Single(restored.EffectiveCreature!.ElectiveOpportunities!).Status);
        Assert.Equal(1, Assert.Single(restored.EntitlementHealth!.HitDice, p => p.Entitlement == pool).Remaining);
        Assert.Equal(0, Assert.Single(restored.EntitlementHealth.HitDice, p =>
            p.Entitlement.OccurrenceId == intrinsicPool.Entitlement.OccurrenceId).Remaining);
        Assert.Equal(2, Assert.Single(restored.EntitlementResources!, p => p.Id == reserveId).Current);
        Assert.Equal(1, Assert.Single(restored.EntitlementResources!, p => p.Id == intrinsicId).Current);
        Assert.Equal(receipt, Assert.Single(Assert.Single(restored.NextAdvancements!).Sources[0].ElectiveReceipts!));
        Assert.Equal(5, restored.EntitlementHealth.CurrentHitPoints);
    }

    [Fact]
    public void ElectiveEntitlementsUseDistinctPoolsAndExplicitInitialBalances()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.elective-entitlements";
        const string resource = "resource.creature-advancement.elective-reserve";
        var source = new NativeCreatureAdvancementSource(id, "development",
            Milestone: new(id, request.OccurrenceId, scope.StateRevision, 2));
        var current = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [source], []);
        var before = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(current));
        Assert.Equal("partial", before.Status);
        var basis = before.Creature!;
        var health = new NativeHealthState(request.OccurrenceId, 3, basis.Values["hit-points.maximum"].Value!.Value,
            5, new("temp", 2), false, false, basis.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var resources = basis.Resources.Select(p => p with { Current = 1 }).ToArray();
        var opportunity = Assert.Single(before.ElectiveOpportunities!);
        var command = new NativeCreatureElectiveScope(scope, 3, "choice-reserve");
        var selection = new NativeCreatureElectiveSelection(command.EventId, source.OccurrenceId,
            opportunity.OpportunityId, "reserves");
        var staged = NativeCreatureElectives.Stage(catalog, current, selection, [], [], out var stageStatus);
        Assert.NotNull(staged);
        var proposed = projector.ProjectOwnerLoadedAdvancement(staged!.Scope, new AdvancementAuthority(staged)).Creature!;
        var pool = Assert.Single(proposed.HitDice, p => !basis.HitDice.Any(old => old.OccurrenceId == p.OccurrenceId));
        Assert.Equal(id, pool.SourceId);
        Assert.Equal(2, pool.Maximum);
        var owner = new ElectiveOwner(new(command, current, health, resources, selection, [], []));
        NativeCreatureAdvancementTransitionPlan Plan() => NativeCreatureElectiveReceiving.PlanOwnerLoaded(catalog, command, owner);
        Assert.Equal("initial-balance-required", Plan().Status);
        owner.Current = owner.Current with { NewBalances = new(
            new Dictionary<string, int> { [pool.OccurrenceId] = 3 },
            new Dictionary<string, int> { [resource] = 1 }) };
        Assert.Equal("initial-balance-required", Plan().Status);
        owner.Current = owner.Current with { NewBalances = new(
            new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
            new Dictionary<string, int> { [resource] = 1 }) };
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        owner.Atomic = true;
        var accepted = Plan();
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(5, accepted.Health!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, accepted.Health.TemporaryHitPoints);
        Assert.Equal(1, Assert.Single(accepted.Health.HitDice, p => p.Entitlement == pool).Remaining);
        Assert.All(accepted.Health.HitDice.Where(p => p.Entitlement != pool), p => Assert.Equal(0, p.Remaining));
        Assert.Equal(1, Assert.Single(accepted.Resources!, p => p.Id == resource).Current);
        Assert.Equal(1, Assert.Single(accepted.Resources!, p => p.Id == "resource.test").Current);
        var reloaded = projector.ProjectOwnerLoadedAdvancement(accepted.Next!.Scope, new AdvancementAuthority(accepted.Next));
        Assert.Equal(pool, Assert.Single(reloaded.Creature!.HitDice, p => p.OccurrenceId == pool.OccurrenceId));

        // The same acquired choice becomes inactive below its earned milestone.
        var earned = accepted.Next!;
        var receipt = Assert.Single(earned.Sources[0].ElectiveReceipts!);
        var parked = new NativeCreatureInactiveElective(receipt.EventId,
            [Assert.Single(accepted.Health.HitDice, p => p.Entitlement == pool)],
            [Assert.Single(accepted.Resources!, p => p.Id == resource)]);
        var lower = earned with { Scope = earned.Scope with { StateRevision = earned.Scope.StateRevision + 1 },
            Sources = [earned.Sources[0] with { Milestone = earned.Sources[0].Milestone! with
            { Value = 1, Revision = earned.Scope.StateRevision + 1 }, InactiveElectives = [parked] }] };
        var inactive = projector.ProjectOwnerLoadedAdvancement(lower.Scope, new AdvancementAuthority(lower));
        Assert.Equal("partial", inactive.Status);
        Assert.Equal("inactive", Assert.Single(inactive.ElectiveOpportunities!).Status);
        Assert.DoesNotContain(inactive.Creature!.HitDice, p => p == pool);
        Assert.DoesNotContain(inactive.Creature.Resources, p => p.Id == resource);
        var lossCommand = new NativeCreatureAdvancementTransitionScope(earned.Scope, accepted.Health.Revision, "lose-milestone");
        var transition = new NativeCreatureAdvancementTransitionEvidence(lossCommand, earned, lower, accepted.Health, accepted.Resources!,
            HealthLoss: new(5, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
            ResourceLoss: new Dictionary<string, int?> { [resource] = null });
        var progressionOwner = new AdvancementTransitionOwner(transition);
        NativeCreatureAdvancementTransitionPlan Receive(NativeCreatureAdvancementTransitionScope c) =>
            NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, c, progressionOwner);
        progressionOwner.Current = transition with { Next = lower with { Sources = [lower.Sources[0] with
        { InactiveElectives = [parked with { HitDice = [parked.HitDice[0] with { Remaining = 2 }] }] }] } };
        Assert.Equal("retained-balance-required", Receive(lossCommand).Status);
        progressionOwner.Current = transition with { Next = lower with { Sources = [lower.Sources[0] with
        { InactiveElectives = null }] } };
        Assert.Equal("unresolved-individual-state", Receive(lossCommand).Status);
        progressionOwner.Current = transition;
        var lowered = Receive(lossCommand);
        Assert.Equal("ready-for-owner-commit", lowered.Status);
        Assert.Equal(5, lowered.Health!.CurrentHitPoints);
        Assert.Equal(receipt, Assert.Single(lowered.Next!.Sources[0].ElectiveReceipts!));
        var restored = lower with { Scope = lower.Scope with { StateRevision = lower.Scope.StateRevision + 1 },
            Sources = [lower.Sources[0] with { Milestone = lower.Sources[0].Milestone! with
            { Value = 2, Revision = lower.Scope.StateRevision + 1 }, InactiveElectives = null }] };
        var restoreCommand = new NativeCreatureAdvancementTransitionScope(lower.Scope, lowered.Health.Revision, "regain-milestone");
        var restore = new NativeCreatureAdvancementTransitionEvidence(restoreCommand, lower, restored, lowered.Health, lowered.Resources!);
        progressionOwner.Current = restore;
        Assert.Equal("retained-balance-required", Receive(restoreCommand).Status);
        progressionOwner.Current = restore with { NewHitDice = new Dictionary<string, int> { [pool.OccurrenceId] = 2 },
            NewResources = new Dictionary<string, int> { [resource] = 1 } };
        Assert.Equal("retained-balance-required", Receive(restoreCommand).Status);
        progressionOwner.Current = restore with { NewHitDice = new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
            NewResources = new Dictionary<string, int> { [resource] = 1 } };
        var returned = Receive(restoreCommand);
        Assert.Equal("ready-for-owner-commit", returned.Status);
        Assert.Equal(5, returned.Health!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, returned.Health.TemporaryHitPoints);
        Assert.Equal(1, Assert.Single(returned.Health.HitDice, p => p.Entitlement == pool).Remaining);
        Assert.Equal(1, Assert.Single(returned.Resources!, p => p.Id == resource).Current);
        Assert.Equal(receipt, Assert.Single(returned.Next!.Sources[0].ElectiveReceipts!));
    }

    [Fact]
    public void ElectiveCapabilityDevelopmentUsesCanonicalIntrinsicCompositionAndExactReceipts()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.elective-capabilities";
        var source = new NativeCreatureAdvancementSource(id, "development",
            Milestone: new(id, request.OccurrenceId, scope.StateRevision, 1));
        var current = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [source], []);
        NativeCreatureAdvancementReadResult Read(NativeCreatureAdvancementEvidence evidence) =>
            projector.ProjectOwnerLoadedAdvancement(evidence.Scope, new AdvancementAuthority(evidence));
        var before = Read(current);
        Assert.Equal("partial", before.Status);
        var basis = before.Creature!;
        Assert.Equal(16, basis.Values["ability.strength.score"].Value);
        Assert.Equal(40, basis.Values["movement.walk"].Value);
        Assert.Equal(60, basis.Senses!["sense.darkvision"]);
        Assert.Equal(50, Assert.Single(basis.DamageDefenses!, d => d.Id == "fire-resistance").Amount);
        var opportunity = Assert.Single(before.ElectiveOpportunities!);
        Assert.Equal("unspent", opportunity.Status);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, new("temp", 2), false, false,
            basis.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var resources = basis.Resources.Select(r => r with { Current = 1 }).ToArray();
        var command = new NativeCreatureElectiveScope(scope, 3, "choice-capability");
        var selection = new NativeCreatureElectiveSelection(command.EventId, source.OccurrenceId,
            opportunity.OpportunityId, "mobility");
        var owner = new ElectiveOwner(new(command, current, health, resources, selection, [], []));
        NativeCreatureAdvancementTransitionPlan Plan() => NativeCreatureElectiveReceiving.PlanOwnerLoaded(catalog, command, owner);
        owner.Current = owner.Current with { Selection = selection with { OptionId = "conflict" } };
        Assert.Equal("ineligible", Plan().Status);
        owner.Current = owner.Current with { Selection = selection };
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        owner.Atomic = true;
        var plan = Plan();
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Null(plan.Health);
        Assert.Null(plan.Resources);
        var next = plan.Next!;
        Assert.Equal(scope.StateRevision + 1, next.Scope.StateRevision);
        Assert.Equal(selection.EventId, Assert.Single(Assert.Single(next.Sources).ElectiveReceipts!).EventId);
        var reloaded = Read(next);
        Assert.Equal("partial", reloaded.Status);
        Assert.Equal("selected", Assert.Single(reloaded.ElectiveOpportunities!).Status);
        var developed = reloaded.Creature!;
        Assert.Equal(16, developed.Values["ability.strength.score"].Value);
        Assert.Equal(55, developed.Values["movement.walk"].Value);
        Assert.Equal(90, developed.Senses!["sense.darkvision"]);
        Assert.Equal(25, Assert.Single(developed.DamageDefenses!, d => d.Id == "fire-resistance").Amount);
        var absent = Assert.Single(developed.CapabilityStates!, c => c.TargetId == "fly");
        Assert.Equal(NativeCreatureCapabilityPossession.Absent, absent.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, absent.Availability);
        Assert.Equal("development", Assert.Single(Assert.Single(developed.CapabilityStates!,
            c => c.TargetId == "walk").SourceOccurrenceIds));
        Assert.Equal(5, health.CurrentHitPoints);
        Assert.All(health.HitDice, p => Assert.Equal(0, p.Remaining));
        const string invalid = "creature-advancement.elective-capabilities-repeatable";
        Assert.Equal("unresolved", Read(current with { Sources = [source with
        {
            DefinitionId = invalid, Milestone = new(invalid, request.OccurrenceId, scope.StateRevision, 1)
        }] }).Status);
    }

    [Fact]
    public void ElectiveAdvancementUsesEarnedOpportunitiesAndExplicitReceipts()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.elective-fixture";
        var source = new NativeCreatureAdvancementSource(id, "development", Milestone: new(id, request.OccurrenceId, 7, 2));
        var current = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary, request, [source], []);
        NativeCreatureAdvancementReadResult Read(NativeCreatureAdvancementEvidence e) =>
            projector.ProjectOwnerLoadedAdvancement(e.Scope, new AdvancementAuthority(e));
        var before = Read(current);
        Assert.Equal("partial", before.Status);
        Assert.All(before.ElectiveOpportunities!, o => Assert.Equal("unspent", o.Status));
        Assert.Equal(18, before.Creature!.Values["ability.strength.score"].Value);
        Assert.Equal(11, before.Creature.Values["hit-points.maximum"].Value);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, new("temp", 2), false, false,
            before.Creature.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var resources = before.Creature.Resources.Select(r => r with { Current = 1 }).ToArray();
        var first = before.ElectiveOpportunities!.Single(o => o.AuthoredOpportunityId == "first");
        var second = before.ElectiveOpportunities!.Single(o => o.AuthoredOpportunityId == "second");
        var third = before.ElectiveOpportunities!.Single(o => o.AuthoredOpportunityId == "third");
        var command = new NativeCreatureElectiveScope(scope, 3, "choice-first");
        var selection = new NativeCreatureElectiveSelection(command.EventId, source.OccurrenceId, first.OpportunityId, "stamina");
        var owner = new ElectiveOwner(new(command, current, health, resources, selection, [], []));
        NativeCreatureAdvancementTransitionPlan Plan(NativeCreatureElectiveScope s) =>
            NativeCreatureElectiveReceiving.PlanOwnerLoaded(catalog, s, owner);
        owner.Allow = false;
        Assert.Equal("unauthorized", Plan(command).Status);
        owner.Allow = true;
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        owner.Atomic = true;
        var accepted = Plan(command);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(13, accepted.Health!.MaximumHitPoints);
        Assert.Equal(5, accepted.Health.CurrentHitPoints);
        Assert.All(accepted.Health.HitDice, p => Assert.Equal(0, p.Remaining));
        var next = accepted.Next!;
        Assert.Equal(8, next.Scope.StateRevision);
        Assert.Equal("stamina", Assert.Single(Assert.Single(next.Sources).ElectiveReceipts!).OptionId);
        Assert.Equal("selected", Read(next).ElectiveOpportunities!.Single(o => o.OpportunityId == first.OpportunityId).Status);
        var command2 = new NativeCreatureElectiveScope(next.Scope, accepted.Health.Revision, "choice-second");
        owner.Current = new(command2, next, accepted.Health, resources,
            new(command2.EventId, source.OccurrenceId, second.OpportunityId, "stamina"), [command.EventId], [first.OpportunityId]);
        Assert.Equal("ineligible", Plan(command2).Status);
        owner.Current = owner.Current with { Selection = owner.Current.Selection with { OptionId = "advanced-study" } };
        Assert.Equal("ineligible", Plan(command2).Status);
        owner.Current = owner.Current with { Selection = owner.Current.Selection with { OptionId = "practice" } };
        var practiced = Plan(command2);
        Assert.Equal("ready-for-owner-commit", practiced.Status);
        var command3 = new NativeCreatureElectiveScope(practiced.Next!.Scope, accepted.Health.Revision, "choice-third");
        owner.Current = new(command3, practiced.Next, accepted.Health, resources,
            new(command3.EventId, source.OccurrenceId, third.OpportunityId, "practice"),
            [command.EventId, command2.EventId], [first.OpportunityId, second.OpportunityId]);
        var repeated = Plan(command3);
        Assert.Equal("ready-for-owner-commit", repeated.Status);
        Assert.Equal(before.Creature.Values["competency.test.level"].Value + 2, repeated.Creature!.Values["competency.test.level"].Value);
        owner.Current = owner.Current with { ConsumedOpportunityIds = [first.OpportunityId, second.OpportunityId, third.OpportunityId] };
        Assert.Equal("duplicate-acquisition", Plan(command3).Status);
        Assert.Equal("not-earned", Read(current with { Sources = [source with { Milestone = source.Milestone! with { Value = 1 } }] })
            .ElectiveOpportunities!.Single(o => o.OpportunityId == second.OpportunityId).Status);
    }

    [Fact]
    public void HistoricalStatisticalElectiveRemainsConsumedAcrossMilestoneLossAndReturn()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.elective-fixture";
        var source = new NativeCreatureAdvancementSource(id, "development",
            Milestone: new(id, request.OccurrenceId, scope.StateRevision, 2));
        var current = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [source], []);
        NativeCreatureAdvancementReadResult Read(NativeCreatureAdvancementEvidence e) =>
            projector.ProjectOwnerLoadedAdvancement(e.Scope, new AdvancementAuthority(e));
        var basis = Read(current);
        var opportunity = basis.ElectiveOpportunities!.Single(o => o.AuthoredOpportunityId == "second");
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, new("temp", 2), false, false,
            basis.Creature!.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var resources = basis.Creature.Resources.Select(r => r with { Current = 1 }).ToArray();
        var command = new NativeCreatureElectiveScope(scope, 3, "choose-second");
        var selection = new NativeCreatureElectiveSelection(command.EventId, source.OccurrenceId, opportunity.OpportunityId, "stamina");
        var chosen = NativeCreatureElectiveReceiving.PlanOwnerLoaded(catalog, command,
            new ElectiveOwner(new(command, current, health, resources, selection, [], [])));
        Assert.Equal("ready-for-owner-commit", chosen.Status);
        var earned = chosen.Next!;
        var receipt = Assert.Single(Assert.Single(earned.Sources).ElectiveReceipts!);
        Assert.Equal(2, receipt.AcceptedMilestone);
        Assert.Equal(13, chosen.Health!.MaximumHitPoints);
        NativeCreatureAdvancementEvidence At(NativeCreatureAdvancementEvidence prior, int value) =>
            prior with { Scope = prior.Scope with { StateRevision = prior.Scope.StateRevision + 1 },
                Sources = prior.Sources.Select(s => s with { Milestone = s.Milestone! with
                { Revision = prior.Scope.StateRevision + 1, Value = value } }).ToArray() };
        var inactive = At(earned, 1);
        var reduced = Read(inactive);
        Assert.Equal("partial", reduced.Status);
        var retained = reduced.ElectiveOpportunities!.Single(o => o.OpportunityId == receipt.OpportunityId);
        Assert.Equal("inactive", retained.Status);
        Assert.Equal("stamina", retained.SelectedOptionId);
        Assert.Equal(11, reduced.Creature!.Values["hit-points.maximum"].Value);
        var lossCommand = new NativeCreatureAdvancementTransitionScope(earned.Scope, chosen.Health.Revision, "lower-milestone");
        var owner = new AdvancementTransitionOwner(new(lossCommand, earned, inactive, chosen.Health, resources));
        NativeCreatureAdvancementTransitionPlan Plan(NativeCreatureAdvancementTransitionScope c) =>
            NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, c, owner);
        Assert.Equal("entitlement-transition-unresolved", Plan(lossCommand).Status);
        owner.Current = owner.Current with { HealthLoss = new(5, new Dictionary<string, int?>()) };
        var lowered = Plan(lossCommand);
        Assert.Equal("ready-for-owner-commit", lowered.Status);
        Assert.Equal(5, lowered.Health!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, lowered.Health.TemporaryHitPoints);
        Assert.Equal(receipt, Assert.Single(Assert.Single(lowered.Next!.Sources).ElectiveReceipts!));
        var restored = At(inactive, 2);
        var restoreCommand = new NativeCreatureAdvancementTransitionScope(inactive.Scope, lowered.Health.Revision, "restore-milestone");
        owner.Current = new(restoreCommand, inactive, restored, lowered.Health, resources);
        var returned = Plan(restoreCommand);
        Assert.Equal("ready-for-owner-commit", returned.Status);
        Assert.Equal(13, returned.Health!.MaximumHitPoints);
        Assert.Equal(5, returned.Health.CurrentHitPoints);
        Assert.All(returned.Health.HitDice, p => Assert.Equal(0, p.Remaining));
        Assert.Equal("selected", Read(restored).ElectiveOpportunities!.Single(o => o.OpportunityId == receipt.OpportunityId).Status);
        Assert.Null(NativeCreatureElectives.Stage(catalog, restored, selection with { EventId = "replay-choice" },
            [receipt.EventId], [receipt.OpportunityId], out var replayStatus));
        Assert.Equal("duplicate-acquisition", replayStatus);
        Assert.Equal("unresolved", Read(inactive with { Sources = [inactive.Sources[0] with
        { ElectiveReceipts = [receipt with { AcceptedMilestone = 1 }] }] }).Status);
        // Legacy receipts may still load at a currently qualifying milestone,
        // but cannot establish a past higher milestone by inference.
        Assert.Equal("partial", Read(earned with { Sources = [earned.Sources[0] with
        { ElectiveReceipts = [receipt with { AcceptedMilestone = null }] }] }).Status);
        Assert.Equal("unresolved", Read(inactive with { Sources = [inactive.Sources[0] with
        { ElectiveReceipts = [receipt with { AcceptedMilestone = null }] }] }).Status);
    }

    [Fact]
    public void AuthoredCombatFoundationAndTrainingComposeThroughNativeCalculations()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.foundation-combat";
        NativeCreatureAdvancementSource Source(string definition, int level) =>
            new(definition, definition, Milestone: new(definition, request.OccurrenceId, scope.StateRevision, level));
        var first = Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, [Source(id, 1)]);
        var later = Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, [Source(id, 2)]);
        Assert.Equal("partial", first.Status);
        Assert.Equal("partial", later.Status);
        var one = first.Creature!;
        var two = later.Creature!;
        Assert.Equal(1, one.DefenseContributions!["natural-armor"]);
        Assert.Equal(3, two.DefenseContributions!["natural-armor"]);
        Assert.Equal(2, two.Values["ac.base"].Value - one.Values["ac.base"].Value);
        Assert.Equal(3, one.Values["save.fortitude"].Value);
        Assert.Equal(4, two.Values["save.fortitude"].Value);
        Assert.Equal(3, one.Values["save.dexterity"].Value);
        Assert.Equal(4, two.Values["save.dexterity"].Value);
        Assert.Equal(0, one.Values["save.wisdom"].Value);
        Assert.Equal(3, two.Values["save.wisdom"].Value);
        Assert.Equal(4, one.Values["skill.test.total"].Value);
        Assert.Equal(5, two.Values["skill.test.total"].Value);
        Assert.Equal(6, two.Values["skill.training-fixture.total"].Value);
        Assert.Equal(3, one.Values["competency.test.level"].Value);
        Assert.Equal(4, two.Values["competency.test.level"].Value);
        Assert.Equal(2, two.Values["hit-dice.maximum"].Value);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary, [Source(id, 1)]).Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            [Source(id, 1), Source("creature-advancement.foundation-conflict", 1)]).Status);
        var overlapping = request with { Permanent = new(DefenseContributions: new Dictionary<string, int> { ["natural-armor"] = 4 }) };
        var conflict = Advance(scope, overlapping, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, [Source(id, 1)]);
        Assert.Equal("partial", conflict.Status);
        Assert.Equal("unsupported", conflict.Creature!.Values["ac.base"].Status);
    }

    private sealed class EstablishmentOwner(NativeCreatureEstablishmentEvidence evidence) : INativeCreatureEstablishmentAuthority
    {
        internal NativeCreatureEstablishmentEvidence Current = evidence;
        internal bool Unused = true, Allow = true, Claim = true, Atomic = true, AllowSync = false;
        public bool AuthorizesSynchronizedEstablishment(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence,
            IReadOnlyList<NativeCreatureSynchronizationDependency> dependencies) => AllowSync;
        public NativeCreatureEstablishmentEvidence? Load(NativeCreatureEstablishmentScope scope) =>
            Current.Scope == scope ? Current : null;
        public bool IsUnusedOccurrence(NativeCreatureFoundationScope individual) => Unused;
        public bool AuthorizesEstablishment(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence) => Allow;
        public bool CanClaimReceipt(NativeCreatureEstablishmentEvidence evidence, string eventId) => Claim;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence,
            NativeCreatureEstablishmentPlan candidate) => Atomic;
    }

    [Fact]
    public void SynchronizedGovernedCreationRequiresActualExternalSourceAndCarriesReadDependency()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: "monster.wolf") with { Fingerprint = catalog.Fingerprint };
        var scope = FoundationScope(request) with { StateRevision = 0 };
        const string id = "creature-advancement.sync-foundation";
        var next = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            request, [new(id, "bound", Milestone: new(id, "external", 10, 1))], []);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(next));
        var pool = Assert.Single(projected.Creature!.HitDice);
        var command = new NativeCreatureEstablishmentScope(scope, "establish-sync", NativeCreatureEstablishmentOperation.Create);
        var owner = new EstablishmentOwner(new(command, next, InitialHitPoints: 2,
            NewHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 0 }));
        Assert.Equal("unauthorized", NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, command, owner).Status);
        owner.AllowSync = true;
        var result = NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, command, owner);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(3, result.Health!.MaximumHitPoints);
        Assert.Equal(2, result.Health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(result.Health.HitDice).Remaining);
        Assert.Equal(Assert.Single(projected.SynchronizationDependencies!).ReadRevision, Assert.Single(result.Revisions!));
        Assert.True(result.RequiresUnusedOccurrence);
    }

    [Theory]
    [InlineData("monster.owl", 1, 4, 1, "fly", 60)]
    [InlineData("monster.wolf", 2, 8, 3, "walk", 40)]
    public void GovernedCreationUsesOrdinaryBestiaryAndRequiresUnusedOccurrenceAndBalances(
        string definition, int originalDice, int faces, int maximum, string mode, int speed)
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: definition) with { Fingerprint = catalog.Fingerprint };
        var scope = FoundationScope(request) with { StateRevision = 0 };
        const string id = "creature-advancement.establishment-fixture";
        var next = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            request, [new(id, "establish", Milestone: new(id, request.OccurrenceId, 0, 1))], []);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(next)).Creature!;
        var ordinary = projector.ProjectEffective(request);
        Assert.Equal(originalDice, ordinary.Values["hit-dice.maximum"].Value);
        var pool = Assert.Single(projected.HitDice);
        var command = new NativeCreatureEstablishmentScope(scope, "create-event", NativeCreatureEstablishmentOperation.Create);
        var evidence = new NativeCreatureEstablishmentEvidence(command, next, InitialHitPoints: maximum,
            NewHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 1 });
        var owner = new EstablishmentOwner(evidence);
        NativeCreatureEstablishmentPlan Plan() => NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, command, owner);
        owner.Unused = false;
        Assert.Equal("occurrence-already-established", Plan().Status);
        owner.Unused = true;
        owner.Current = evidence with { NewHitDice = null };
        Assert.Equal("initial-balance-required", Plan().Status);
        owner.Current = evidence;
        owner.Allow = false;
        Assert.Equal("unauthorized", Plan().Status);
        owner.Allow = true;
        owner.Claim = false;
        Assert.Equal("duplicate-event", Plan().Status);
        owner.Claim = true;
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        owner.Atomic = true;
        var plan = Plan();
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.True(plan.RequiresUnusedOccurrence);
        Assert.False(plan.Committed);
        Assert.Equal(0, plan.Health!.Revision);
        Assert.Equal(maximum, plan.Health.CurrentHitPoints);
        Assert.Equal(faces, Assert.Single(plan.Health.HitDice).Entitlement.Faces);
        Assert.Equal(1, Assert.Single(plan.Health.HitDice).Entitlement.Maximum);
        Assert.Equal(ordinary.SizeId, plan.Creature!.SizeId);
        Assert.Equal(ordinary.CreatureTypeId, plan.Creature.CreatureTypeId);
        Assert.Equal(ordinary.ChallengeRating, plan.Creature.ChallengeRating);
        Assert.Equal(speed, plan.Creature.Values["movement." + mode].Value);
        Assert.Equal(ordinary.Values["ability.strength.score"], plan.Creature.Values["ability.strength.score"]);
        Assert.Empty(plan.Resources!);
    }

    [Fact]
    public void ImportedImpProjectsGovernedFoundationButCreationRequiresNativeResourceCoverage()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: "monster.imp") with { Fingerprint = catalog.Fingerprint };
        var scope = FoundationScope(request) with { StateRevision = 0 };
        const string id = "creature-advancement.establishment-fixture";
        var next = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            request, [new(id, "establish", Milestone: new(id, request.OccurrenceId, 0, 1))], []);
        var ordinary = projector.ProjectEffective(request);
        Assert.Equal("partial", ordinary.Status);
        Assert.Equal(6, ordinary.Values["hit-dice.maximum"].Value);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(next));
        Assert.Equal("partial", projected.Status);
        var effective = projected.Creature!;
        var pool = Assert.Single(effective.HitDice);
        Assert.Equal(4, pool.Faces);
        Assert.Equal(1, pool.Maximum);
        Assert.Equal(3, effective.Values["hit-points.maximum"].Value);
        Assert.Equal(40, effective.Values["movement.fly"].Value);
        Assert.Equal(ordinary.CreatureTypeId, effective.CreatureTypeId);
        Assert.Equal(ordinary.SizeId, effective.SizeId);
        Assert.Equal(ordinary.Values["ability.strength.score"], effective.Values["ability.strength.score"]);
        Assert.Contains(effective.Issues, issue => issue.Code == "resource-entitlements-unresolved");
        var command = new NativeCreatureEstablishmentScope(scope, "create-imp", NativeCreatureEstablishmentOperation.Create);
        var evidence = new NativeCreatureEstablishmentEvidence(command, next, InitialHitPoints: 3,
            NewHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 1 });
        var plan = NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, command, new EstablishmentOwner(evidence));
        Assert.Equal("unresolved-individual-state", plan.Status);
    }

    [Fact]
    public void GovernedCreationUsesEarnedCharacterTrackAndIncludesItsReadRevision()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: "monster.wolf") with { Fingerprint = catalog.Fingerprint };
        var scope = FoundationScope(request) with { StateRevision = 0 };
        var characterId = Guid.NewGuid();
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.f.access", "class.f", "track-f", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var training = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog,
            new("class-feature.f.training", "class.f", "track-f", 2)));
        var history = new NativeCreatureAdvancementCharacterEvidence(characterId, 4,
            [new(characterId, 4, catalog.RulesetId, catalog.Fingerprint, "class.f", "track-f", 2, [acquired, training])]);
        var source = new NativeCreatureAdvancementSource("creature-advancement.class-fixture", "binding-f", characterId, identity);
        var next = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            request, [source], [history]);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(next)).Creature!;
        var pool = Assert.Single(projected.HitDice);
        var command = new NativeCreatureEstablishmentScope(scope, "class-create", NativeCreatureEstablishmentOperation.Create);
        var evidence = new NativeCreatureEstablishmentEvidence(command, next, InitialHitPoints: 6,
            NewHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 2 });
        var owner = new EstablishmentOwner(evidence);
        NativeCreatureEstablishmentPlan Plan() => NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, command, owner);
        owner.Current = evidence with { Next = next with { Characters = [] } };
        Assert.Equal("unresolved-establishment", Plan().Status);
        owner.Current = evidence;
        var plan = Plan();
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(6, plan.Health!.MaximumHitPoints);
        Assert.Equal(2, Assert.Single(plan.Health.HitDice).Remaining);
        Assert.Equal(new NativeCombatExecutionRevision("character", characterId.ToString("D"), 4, 4),
            Assert.Single(plan.Revisions!));
        Assert.Equal(2, plan.Creature!.Values["combat.base-attack-bonus"].Value);
        Assert.True(plan.RequiresUnusedOccurrence);
    }

    [Fact]
    public void CompoundGovernedManifestationAndReplacementReceiveUnusedIdentityAndFinalEntitlementsAtomically()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var owner = Guid.NewGuid();
        var character = Guid.NewGuid();
        var characterId = character.ToString("D");
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.f.access", "class.f", "track-f", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var training = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog,
            new("class-feature.f.training", "class.f", "track-f", 2)));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 2, [acquired, training]);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired, training]));
        var authority = new LifecycleReceivingAuthority();
        var roster = new NativeCompanionRelationshipState(characterId, 0, []);
        NativeCompanionIndividualEvidence? departing = null;
        NativeCompanionEstablishmentLifecycleEvidence Setup(string occurrence, string eventId, int hp, int newDice, int newResource)
        {
            var request = Request(occurrence, "monster.wolf") with { Fingerprint = catalog.Fingerprint };
            var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
                request.DefinitionId, occurrence, 0);
            var source = new NativeCreatureAdvancementSource("creature-advancement.class-fixture", occurrence + "-binding", character, identity);
            var evidence = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
                request, [source], [new(character, 4, [track])]);
            var basis = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(evidence)).Creature!;
            var innatePool = Assert.Single(basis.HitDice);
            var creation = new NativeCreatureEstablishmentScope(scope, eventId + "-creation", NativeCreatureEstablishmentOperation.Create);
            authority.Creation = new(creation, evidence, InitialHitPoints: hp,
                NewHitDice: new Dictionary<string, int> { [innatePool.OccurrenceId] = 0 });
            var relationship = new NativeCompanionRelationship(characterId, "relationship", request.DefinitionId, occurrence,
                NativeCompanionPersistence.Ephemeral, NativeCompanionDeployment.Deployed, [invocation.OccurrenceId]);
            var after = NativeCompanionRecipientBinding.ProjectRoster(catalog, character, 4,
                new(characterId, roster.Revision + 1, [relationship]), [request], [track], [], advancements: [evidence]);
            Assert.Equal("partial", after.Status);
            var gained = Assert.Single(after.Creatures![occurrence].HitDice, d => d.OccurrenceId != innatePool.OccurrenceId);
            var newRevision = new NativeCompanionIndividualRevision(occurrence, 0, 0);
            var oldRevision = departing is null ? newRevision :
                new(departing.Projection.OccurrenceId, departing.StateRevision, departing.Health.Revision);
            var command = new NativeCompanionLifecycleCommand(eventId, roster.Revision, characterId, relationship.RelationshipId,
                new(departing is null ? "bond" : "replace", invocation.OccurrenceId,
                    departing is null ? NativeCompanionLifecycleOperation.Acquire : NativeCompanionLifecycleOperation.Replace,
                    NativeCompanionPersistence.Ephemeral), relationship);
            var lifecycle = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 4,
                oldRevision, command, Replacement: departing is null ? null : newRevision,
                NewBalances: new(new Dictionary<string, int> { [gained.OccurrenceId] = newDice },
                    new Dictionary<string, int> { ["resource.fixture.granted"] = newResource }),
                RetainedIncomingAdvancementBindings: [source.OccurrenceId]);
            if (departing is { } old)
            {
                var oldPool = Assert.Single(old.Health.HitDice, d => d.Entitlement.SourceId != source.DefinitionId);
                lifecycle = lifecycle with
                {
                    DepartingAdvancement = [new(Assert.Single(old.Advancement!.Sources).OccurrenceId,
                        NativeCompanionDepartingAdvancementOperation.Retain)],
                    DepartingLoss = new(new(old.Health.CurrentHitPoints,
                        new Dictionary<string, int?> { [oldPool.Entitlement.OccurrenceId] = null }),
                        new Dictionary<string, int?> { ["resource.fixture.granted"] = null })
                };
            }
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                4, roster.Revision, oldRevision, eventId, NativeCompanionOwnerOperation.EstablishmentLifecycle);
            return new(selector, roster, [track], [], lifecycle, creation, departing);
        }
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionEstablishmentLifecycleEvidence e)
        {
            authority.Compound = e;
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, e.Scope, authority);
        }
        var acquire = Setup("manifested-a", "manifest", 2, 0, 1);
        authority.CreationUnused = false;
        Assert.Equal("occurrence-already-established", Plan(acquire).Status);
        authority.CreationUnused = true;
        authority.AllowCreation = false;
        Assert.Equal("unauthorized", Plan(acquire).Status);
        authority.AllowCreation = true;
        Assert.Equal("initial-balance-required", Plan(acquire with { Lifecycle = acquire.Lifecycle with { NewBalances = null } }).Status);
        authority.Claims.Add(acquire.Creation.EventId);
        Assert.Equal("duplicate-event", Plan(acquire).Status);
        authority.Claims.Clear();
        authority.AllowReceive = false;
        var rejected = Plan(acquire);
        Assert.Equal("owner-transaction-unavailable", rejected.Status);
        Assert.Null(rejected.CreatedIndividual);
        Assert.Null(rejected.Relationships);
        authority.AllowReceive = true;
        var created = Plan(acquire);
        Assert.True(created.Status == "ready-for-owner-commit", created.Status + ": " + created.Reason);
        var first = created.CreatedIndividual!;
        Assert.Equal(acquire.Creation.Individual, first.UnusedScope);
        Assert.Equal("manifested-a", first.Individual.Projection.OccurrenceId);
        Assert.Equal(1, first.Individual.StateRevision);
        Assert.Equal(1, first.Individual.Health.Revision);
        Assert.Equal(14, first.Individual.Health.MaximumHitPoints);
        Assert.Equal(2, first.Individual.Health.CurrentHitPoints);
        Assert.All(first.Individual.Health.HitDice, d => Assert.Equal(0, d.Remaining));
        Assert.Equal(1, Assert.Single(first.Individual.Resources).Current);
        Assert.Equal(1, first.Individual.Advancement!.Scope.StateRevision);
        Assert.DoesNotContain(created.Revisions!, r => r.OwnerId == "manifested-a");
        Assert.Contains(acquire.Creation.EventId, created.NewReceiptIds!);
        Assert.Contains(acquire.Scope.EventId, created.NewReceiptIds!);
        Assert.Null(created.EntitlementHealth);
        Assert.Null(created.EntitlementResources);
        Assert.Null(created.NextAdvancements);
        // Model the existing owner's atomic reception, then create an
        // independent replacement in the same relationship.
        roster = created.Relationships!;
        departing = first.Individual;
        var replacement = Setup("manifested-b", "replace", 4, 1, 2);
        Assert.Equal("entitlement-transition-unresolved", Plan(replacement with
        { Lifecycle = replacement.Lifecycle with { DepartingLoss = null } }).Status);
        var replaced = Plan(replacement);
        Assert.True(replaced.Status == "ready-for-owner-commit", replaced.Status + ": " + replaced.Reason);
        Assert.Equal("manifested-b", Assert.Single(replaced.Relationships!.Maintained).CreatureOccurrenceId);
        var second = replaced.CreatedIndividual!.Individual;
        Assert.Equal(4, second.Health.CurrentHitPoints);
        Assert.Equal(2, Assert.Single(second.Resources).Current);
        Assert.Equal(1, second.Health.HitDice.Sum(d => d.Remaining));
        Assert.Equal(6, replaced.DepartingEntitlements!.Health!.MaximumHitPoints);
        Assert.Equal(2, replaced.DepartingEntitlements.Health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(replaced.DepartingEntitlements.Health.HitDice).Remaining);
        Assert.Empty(replaced.DepartingEntitlements.Resources!);
        Assert.Equal("manifested-a", Assert.Single(replaced.NextAdvancements!).Scope.OccurrenceId);
        Assert.DoesNotContain(replaced.Revisions!, r => r.OwnerId == "manifested-b");
        Assert.Contains(replaced.Revisions!, r => r.OwnerId == "manifested-a" && r.Domain == "health");
        Assert.Equal(14, departing.Health.MaximumHitPoints);
        Assert.Equal(1, Assert.Single(departing.Resources).Current);
    }

    [Fact]
    public void AlreadyEstablishedCharacterGovernedCreatureBondsWithExplicitRetainedSource()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: "monster.wolf") with { Fingerprint = catalog.Fingerprint };
        var owner = Guid.NewGuid();
        var character = Guid.NewGuid();
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.f.access", "class.f", "track-f", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 1, [acquired]);
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 0);
        var source = new NativeCreatureAdvancementSource("creature-advancement.class-fixture", "binding-f", character, identity);
        var evidence = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            request, [source], [new(character, 4, [track])]);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(evidence)).Creature!;
        var pool = Assert.Single(projected.HitDice);
        var creation = new NativeCreatureEstablishmentScope(scope, "create", NativeCreatureEstablishmentOperation.Create);
        var creationEvidence = new NativeCreatureEstablishmentEvidence(creation, evidence, InitialHitPoints: 2,
            NewHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 0 });
        var established = NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, creation, new EstablishmentOwner(creationEvidence));
        Assert.Equal("ready-for-owner-commit", established.Status);
        // Model the owner's committed establishment, then a separate bond.
        var individual = new NativeCompanionIndividualEvidence(request, 0, established.Health!, established.Resources!, evidence);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship",
            request.DefinitionId, request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 4, new(character.ToString("D"), 0, []), [track], [], individual);
        var revision = new NativeCompanionIndividualRevision(request.OccurrenceId, 0, 0);
        var command = new NativeCompanionLifecycleCommand("bond", 0, character.ToString("D"), relationship.RelationshipId,
            new("bond", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Bond, NativeCompanionPersistence.Bonded), relationship);
        var lifecycle = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 4, revision, command);
        var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
            4, 0, revision, command.EventId, NativeCompanionOwnerOperation.Lifecycle);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleReceivingRequest operation)
        {
            authority.Loaded = new(selector, state, Lifecycle: operation);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("advancement-transition-required", Plan(lifecycle).Status);
        Assert.Equal("advancement-transition-required", Plan(lifecycle with
        {
            RetainedIncomingAdvancementBindings = ["wrong-binding"]
        }).Status);
        var plan = Plan(lifecycle with { RetainedIncomingAdvancementBindings = [source.OccurrenceId] });
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(3, plan.EffectiveCreature!.Values["hit-points.maximum"].Value);
        Assert.Equal(1, plan.EffectiveCreature.Values["hit-dice.maximum"].Value);
        Assert.Equal(pool, Assert.Single(plan.EffectiveCreature.HitDice));
        Assert.Null(plan.EntitlementHealth);
        Assert.Null(plan.EntitlementResources);
        Assert.Null(plan.NextAdvancements);
        Assert.Equal(0, Assert.Single(individual.Health.HitDice).Remaining);
        Assert.Equal(2, individual.Health.CurrentHitPoints);
        Assert.Equal(request.OccurrenceId, Assert.Single(plan.Relationships!.Maintained).CreatureOccurrenceId);

        // An already established successor has an independent identity,
        // health and spent dice. Retention does not transfer the old source.
        var successorInput = request with { OccurrenceId = "successor" };
        var successorScope = scope with { OccurrenceId = "successor" };
        var successorSource = source with { OccurrenceId = "successor-binding" };
        var successorEvidence = evidence with { Scope = successorScope, Projection = successorInput, Sources = [successorSource] };
        var successorProjection = projector.ProjectOwnerLoadedAdvancement(successorScope, new AdvancementAuthority(successorEvidence)).Creature!;
        var successorPool = Assert.Single(successorProjection.HitDice);
        var successor = new NativeCompanionIndividualEvidence(successorInput, 0,
            new("successor", 0, 3, 1, null, false, false, [new(successorPool, 0)]), [], successorEvidence);
        state = state with { Relationships = plan.Relationships!, Replacement = successor };
        var replaceCommand = new NativeCompanionLifecycleCommand("replace-governed", state.Relationships.Revision,
            character.ToString("D"), relationship.RelationshipId,
            new("replace", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Replace, NativeCompanionPersistence.Bonded),
            relationship with { CreatureOccurrenceId = successorInput.OccurrenceId });
        var replace = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 4, revision,
            replaceCommand, Replacement: new("successor", 0, 0),
            RetainedIncomingAdvancementBindings: [successorSource.OccurrenceId]);
        selector = selector with { RelationshipRevision = state.Relationships.Revision, EventId = replaceCommand.EventId };
        Assert.Equal("advancement-transition-required", Plan(replace).Status);
        Assert.Equal("advancement-transition-required", Plan(replace with
        { DepartingAdvancement = [new(source.OccurrenceId, NativeCompanionDepartingAdvancementOperation.Remove)] }).Status);
        var replaced = Plan(replace with
        { DepartingAdvancement = [new(source.OccurrenceId, NativeCompanionDepartingAdvancementOperation.Retain)] });
        Assert.Equal("ready-for-owner-commit", replaced.Status);
        Assert.Equal("successor", Assert.Single(replaced.Relationships!.Maintained).CreatureOccurrenceId);
        Assert.Equal(successorPool, Assert.Single(replaced.EffectiveCreature!.HitDice));
        Assert.NotEqual(pool.OccurrenceId, successorPool.OccurrenceId);
        Assert.Null(replaced.NextAdvancements);
        Assert.Null(replaced.DepartingEntitlements);
        Assert.Null(replaced.EntitlementHealth);
        Assert.Equal(2, individual.Health.CurrentHitPoints);
        Assert.Equal(1, successor.Health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(successor.Health.HitDice).Remaining);
    }

    [Fact]
    public void ExplicitTransformationOfExistingWolfPreservesIdentityHealthAndSpentDice()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: "monster.wolf") with { Fingerprint = catalog.Fingerprint };
        var scope = FoundationScope(request);
        const string id = "creature-advancement.establishment-fixture";
        var prior = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary, request, [], []);
        var basis = projector.ProjectEffective(request);
        var oldPool = Assert.Single(basis.HitDice);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 2, new("temp", 2), false, false,
            [new(oldPool, 1)]);
        var nextScope = scope with { StateRevision = 8 };
        var next = prior with { Scope = nextScope, Establishment = NativeCreatureFoundationEstablishment.ProgressionGovernedTransformation,
            Sources = [new(id, "transform", Milestone: new(id, request.OccurrenceId, 8, 1))] };
        var projected = projector.ProjectOwnerLoadedAdvancement(nextScope, new AdvancementAuthority(next)).Creature!;
        var newPool = Assert.Single(projected.HitDice);
        var command = new NativeCreatureEstablishmentScope(scope, "transform-event", NativeCreatureEstablishmentOperation.Transform, 3);
        var evidence = new NativeCreatureEstablishmentEvidence(command, next, prior, health, [],
            NewHitDice: new Dictionary<string, int> { [newPool.OccurrenceId] = 0 });
        var owner = new EstablishmentOwner(evidence);
        NativeCreatureEstablishmentPlan Plan() => NativeCreatureEstablishmentReceiving.PlanOwnerLoaded(catalog, command, owner);
        Assert.Equal("entitlement-transition-unresolved", Plan().Status);
        var loss = new NativeHealthResolution.EntitlementLoss(2,
            new Dictionary<string, int?> { [oldPool.OccurrenceId] = null });
        owner.Current = evidence with { HealthLoss = loss,
            NewHitDice = new Dictionary<string, int> { [newPool.OccurrenceId] = 1 } };
        Assert.Equal("retained-balance-required", Plan().Status);
        owner.Current = evidence with { HealthLoss = loss };
        var plan = Plan();
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(plan.RequiresUnusedOccurrence);
        Assert.Equal(request.OccurrenceId, plan.Individual!.Scope.OccurrenceId);
        Assert.Equal(NativeCreatureFoundationEstablishment.ProgressionGovernedTransformation, plan.Individual.Establishment);
        Assert.Equal(3, plan.Health!.MaximumHitPoints);
        Assert.Equal(2, plan.Health.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, plan.Health.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(plan.Health.HitDice).Remaining);
        Assert.Equal(8, plan.Individual.Scope.StateRevision);
        Assert.Equal(11, health.MaximumHitPoints);
        Assert.Equal(1, Assert.Single(health.HitDice).Remaining);
        Assert.Equal("unresolved", projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(
            prior with { Sources = [new(id, "transform", Milestone: new(id, request.OccurrenceId, 7, 1))] })).Status);
    }

    [Fact]
    public void MaintainedWolfTransformationComposesExistingRecipientEntitlementsAndPreservesSpentState()
    {
        var catalog = EstablishmentCatalog();
        var projector = new NativeCreatureProjector(catalog);
        var request = Request(definition: "monster.wolf") with { Fingerprint = catalog.Fingerprint };
        var scope = FoundationScope(request);
        var character = Guid.NewGuid();
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.f.access", "class.f", "track-f", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var training = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog,
            new("class-feature.f.training", "class.f", "track-f", 2)));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 2, [acquired, training]);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired, training]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Dismissed, [invocation.OccurrenceId]);
        var roster = new NativeCompanionRelationshipState(character.ToString("D"), 1, [relationship]);
        var prior = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary, request, [], []);
        var basis = NativeCompanionRecipientBinding.ProjectRoster(catalog, character, 4, roster, [request], [track], []).Creatures![request.OccurrenceId];
        var ordinary = projector.ProjectEffective(request);
        var oldPool = Assert.Single(ordinary.HitDice);
        var granted = Assert.Single(basis.HitDice, p => p != oldPool);
        var health = new NativeHealthState(request.OccurrenceId, 3, basis.Values["hit-points.maximum"].Value!.Value,
            2, new("temp", 2), false, false, basis.HitDice.Select(p => new NativeHitDiePool(p, p == oldPool ? 1 : 0)).ToArray());
        var resources = basis.Resources.Select(r => r with { Current = 1 }).ToArray();
        Assert.NotEmpty(resources);
        var individual = new NativeCompanionIndividualEvidence(request, 7, health, resources, prior);
        var state = new NativeCompanionLifecycleReceivingState(character, 4, roster, [track], [], individual);
        const string id = "creature-advancement.class-fixture";
        var next = prior with { Scope = scope with { StateRevision = 8 },
            Establishment = NativeCreatureFoundationEstablishment.ProgressionGovernedTransformation,
            Sources = [new(id, "transform", character, identity)], Characters = [new(character, 4, [track])] };
        var effective = NativeCompanionRecipientBinding.ProjectRoster(catalog, character, 4, roster, [request], [track], [],
            advancements: [next]).Creatures![request.OccurrenceId];
        var replacement = Assert.Single(effective.HitDice, p => p != granted);
        var transformation = new NativeCreatureEstablishmentScope(scope, "transform-roster", NativeCreatureEstablishmentOperation.Transform, 3);
        var command = new NativeCompanionTransformationReceivingRequest(catalog.RulesetId, catalog.Fingerprint, transformation.EventId,
            4, 1, new(request.OccurrenceId, 7, 3), transformation);
        var selector = new NativeCompanionOwnerScope(scope.OwnerId, character, catalog.RulesetId, catalog.Fingerprint, 4, 1,
            command.Individual, command.EventId, NativeCompanionOwnerOperation.Transformation);
        var loss = new NativeHealthResolution.EntitlementLoss(2, new Dictionary<string, int?> { [oldPool.OccurrenceId] = null });
        var establishment = new NativeCreatureEstablishmentEvidence(transformation, next, prior, health, resources,
            NewHitDice: new Dictionary<string, int> { [replacement.OccurrenceId] = 1 }, HealthLoss: loss);
        var authority = new LifecycleReceivingAuthority { Creation = establishment };
        NativeCompanionLifecycleReceivingPlan Plan()
        {
            authority.Loaded = new(selector, state, Transformation: command);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        authority.Creation = establishment with { NewHitDice = new Dictionary<string, int> { [replacement.OccurrenceId] = 2 } };
        Assert.Equal("retained-balance-required", Plan().Status);
        authority.Creation = establishment;
        authority.AllowCreation = false;
        Assert.Equal("unauthorized", Plan().Status);
        authority.AllowCreation = true;
        authority.Claims.Add(command.EventId);
        Assert.Equal("duplicate-event", Plan().Status);
        authority.Claims.Clear();
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        authority.AllowReceive = true;
        var result = Plan();
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(roster, result.Relationships);
        Assert.Equal(next, Assert.Single(result.NextAdvancements!));
        Assert.Equal(2, result.EntitlementHealth!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, result.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(result.EntitlementHealth.HitDice, p => p.Entitlement == granted).Remaining);
        Assert.Equal(1, Assert.Single(result.EntitlementHealth.HitDice, p => p.Entitlement == replacement).Remaining);
        Assert.Null(result.EntitlementResources);
        Assert.Null(result.CreatedIndividual);
        Assert.Equal(8, Assert.Single(result.Revisions!, r => r.Domain == "creature-state").CandidateRevision);
        Assert.Equal(1, Assert.Single(result.Revisions!, r => r.Domain == "companion-relationship").ExpectedRevision);
        Assert.Equal(4, Assert.Single(result.Revisions!, r => r.Domain == "character").ExpectedRevision);
        Assert.Equal(command.EventId, Assert.Single(result.NewReceiptIds!));
        Assert.Equal(1, Assert.Single(health.HitDice, p => p.Entitlement == oldPool).Remaining);
    }

    private sealed class AdvancementTransitionOwner(NativeCreatureAdvancementTransitionEvidence evidence)
        : INativeCreatureAdvancementReceivingAuthority
    {
        internal NativeCreatureAdvancementTransitionEvidence Current = evidence;
        internal bool Allow = true, Claim = true, Atomic = true, AllowSync = false;
        public bool AuthorizesSynchronization(NativeCatalogSnapshot catalog, NativeCreatureAdvancementTransitionEvidence evidence,
            IReadOnlyList<NativeCreatureSynchronizationDependency> prior, IReadOnlyList<NativeCreatureSynchronizationDependency> current) => AllowSync;
        public NativeCreatureAdvancementTransitionEvidence? Load(NativeCreatureAdvancementTransitionScope scope) =>
            Current.Scope == scope ? Current : null;
        public bool AuthorizesTransition(NativeCatalogSnapshot catalog, NativeCreatureAdvancementTransitionEvidence evidence) => Allow;
        public bool CanClaimReceipt(NativeCreatureAdvancementTransitionEvidence evidence, string eventId) => Claim;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCreatureAdvancementTransitionEvidence evidence,
            NativeCreatureAdvancementTransitionPlan candidate) => Atomic;
    }

    [Fact]
    public void SynchronizedAdditiveBindingRequiresExplicitOperationAndRetainsDepartingRead()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.sync-growth";
        var ordinary = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [], []);
        var source = new NativeCreatureAdvancementSource(id, "late-sync", Milestone: new(id, "external", 12, 2));
        var next = ordinary with { Scope = scope with { StateRevision = 8 }, Sources = [source] };
        NativeCreatureAdvancementReadResult Read(NativeCreatureAdvancementEvidence e) =>
            projector.ProjectOwnerLoadedAdvancement(e.Scope, new AdvancementAuthority(e));
        var basis = Read(ordinary).Creature!;
        var proposed = Read(next).Creature!;
        var pool = Assert.Single(proposed.HitDice, p => p.SourceId == id);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, new("temp", 2), false, false,
            basis.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var resources = basis.Resources.Select(r => r with { Current = 1 }).ToArray();
        var command = new NativeCreatureAdvancementTransitionScope(scope, 3, "bind-sync");
        var bind = new NativeCreatureSynchronizedBindingChange(NativeCreatureSynchronizedBindingOperation.Bind, source.OccurrenceId);
        var owner = new AdvancementTransitionOwner(new(command, ordinary, next, health, resources,
            NewHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
            NewResources: new Dictionary<string, int> { ["resource.creature-advancement.sync"] = 1 }));
        NativeCreatureAdvancementTransitionPlan Plan(NativeCreatureAdvancementTransitionScope c) =>
            NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, c, owner);
        Assert.Equal("synchronization-transition-unresolved", Plan(command).Status);
        owner.Current = owner.Current with { SynchronizationBinding = bind };
        Assert.Equal("unauthorized", Plan(command).Status);
        owner.AllowSync = true;
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        owner.Atomic = true;
        var accepted = Plan(command);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(5, accepted.Health!.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(accepted.Health.HitDice, p => p.Entitlement == pool).Remaining);
        var read = Assert.Single(accepted.Revisions!, x => x.Domain == "creature-progression");
        Assert.Equal(12, read.ExpectedRevision);
        var removed = ordinary with { Scope = next.Scope with { StateRevision = 9 } };
        var removeCommand = new NativeCreatureAdvancementTransitionScope(next.Scope, accepted.Health.Revision, "remove-sync");
        owner.Current = new(removeCommand, next, removed, accepted.Health, accepted.Resources!,
            SynchronizationBinding: bind with { Operation = NativeCreatureSynchronizedBindingOperation.Remove });
        Assert.Equal("entitlement-transition-unresolved", Plan(removeCommand).Status);
        owner.Current = owner.Current with
        {
            HealthLoss = new(5, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
            ResourceLoss = new Dictionary<string, int?> { ["resource.creature-advancement.sync"] = null }
        };
        var lost = Plan(removeCommand);
        Assert.Equal("ready-for-owner-commit", lost.Status);
        Assert.Empty(lost.Next!.Sources);
        Assert.Contains(read, lost.Revisions!);
        Assert.Equal(5, lost.Health!.CurrentHitPoints);
        Assert.All(lost.Health.HitDice, p => Assert.Equal(0, p.Remaining));
        Assert.Equal(1, Assert.Single(lost.Resources!).Current);
    }

    [Fact]
    public void IndependentProgressionCannotSilentlyRemoveCapabilityRestriction()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.capability-fixture";
        var before = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [new(id, "restricted", Milestone: new(id, request.OccurrenceId, scope.StateRevision, 1))], []);
        var after = before with { Scope = scope with { StateRevision = 8 }, Sources = [] };
        var basis = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(before)).Creature!;
        Assert.Equal(0, basis.Values["movement.walk"].Value);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, null, false, false,
            basis.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var command = new NativeCreatureAdvancementTransitionScope(scope, 3, "remove-restriction");
        var owner = new AdvancementTransitionOwner(new(command, before, after, health,
            basis.Resources.Select(r => r with { Current = 1 }).ToArray()));
        Assert.Equal("advancement-transition-required", NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, command, owner).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SynchronizedRosterReceivesEverySharedDependencyAndPreservesDistinctIndividualBalances(bool mixedRoster)
    {
        var owner = Guid.NewGuid();
        var character = Guid.NewGuid();
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a", "track-a", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 1, [acquired]);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        const string id = "creature-advancement.sync-growth";
        NativeCompanionIndividualEvidence Individual(string occurrence, int hp, int balance, int dice)
        {
            var request = Request(occurrence);
            var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
                request.DefinitionId, occurrence, 7);
            var advancement = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
                request, [new(id, occurrence + "-source", Milestone: new(id, "shared-source", 12, 1))], []);
            var basis = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(advancement)).Creature!;
            return new(request, 7, new(occurrence, 3, basis.Values["hit-points.maximum"].Value!.Value,
                hp, null, false, false, basis.HitDice.Select(p => new NativeHitDiePool(p, p.SourceId == id ? dice : 0)).ToArray()),
                basis.Resources.Select(r => r with { Current = balance }).ToArray(), advancement);
        }
        var a = Individual("runner-a", 5, 1, 0);
        var b = Individual("runner-b", 9, 0, 1);
        var first = new NativeCompanionRelationship(character.ToString("D"), "first", a.Projection.DefinitionId,
            a.Projection.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, [invocation.OccurrenceId]);
        var second = first with { RelationshipId = "second", CreatureOccurrenceId = b.Projection.OccurrenceId,
            Deployment = NativeCompanionDeployment.Dismissed };
        // Same ordinary definition, but this individual has never acquired
        // advancement. It has independent spent balances and no source read.
        var ordinaryRequest = Request("runner-ordinary");
        var ordinaryBasis = projector.ProjectEffective(ordinaryRequest);
        var ordinary = new NativeCompanionIndividualEvidence(ordinaryRequest, 6,
            new("runner-ordinary", 5, ordinaryBasis.Values["hit-points.maximum"].Value!.Value,
                4, new("ordinary-temp", 1), false, false,
                ordinaryBasis.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray()),
            ordinaryBasis.Resources.Select(p => p with { Current = 0 }).ToArray());
        var third = second with { RelationshipId = "third", CreatureOccurrenceId = ordinaryRequest.OccurrenceId };
        NativeCompanionRelationship[] relationships = mixedRoster ? [first, second, third] : [first, second];
        var roster = new NativeCompanionRelationshipState(character.ToString("D"), 2, relationships);
        NativeCompanionCapacityGrant[] capacity = [new(character.ToString("D"), "verified-capacity", new(mixedRoster ? 3 : 2, 1, 1))];
        NativeCompanionIndividualEvidence[] Others() => mixedRoster ? [b, ordinary] : [b];
        NativeCompanionIndividualRevision[] OtherRevisions() => Others().Select(i =>
            new NativeCompanionIndividualRevision(i.Projection.OccurrenceId, i.StateRevision, i.Health.Revision)).ToArray();
        var state = new NativeCompanionLifecycleReceivingState(character, 4, roster, [track], capacity, a, OtherIndividuals: Others());
        var readScope = new NativeCompanionRosterScope(owner, character, catalog.RulesetId, catalog.Fingerprint, 4, 2);
        var rosterOwner = new RosterOwner(new(readScope, roster, [track], capacity, Others().Prepend(a).ToArray()));
        var before = NativeCompanionRecipientBinding.ProjectOwnerLoaded(catalog, readScope, rosterOwner);
        Assert.Equal("partial", before.Status);
        var oldRead = Assert.Single(before.ReadRevisions!, r => r.Domain == "creature-progression");
        Assert.Equal(12, oldRead.ExpectedRevision);
        NativeCreatureAdvancementEvidence Update(NativeCompanionIndividualEvidence individual)
        {
            var current = individual.Advancement!;
            return current with { Scope = current.Scope with { StateRevision = 8 },
                Sources = [current.Sources[0] with { Milestone = current.Sources[0].Milestone! with { Revision = 13, Value = 2 } }] };
        }
        var nextA = Update(a);
        var nextB = Update(b);
        var aPool = Assert.Single(a.Health.HitDice, d => d.Entitlement.SourceId == id);
        var bPool = Assert.Single(b.Health.HitDice, d => d.Entitlement.SourceId == id);
        var command = new NativeCompanionSynchronizationReceivingRequest(catalog.RulesetId, catalog.Fingerprint, "sync-roster",
            4, 2, new("runner-a", 7, 3), [nextA, nextB], OtherIndividualRevisions: OtherRevisions(),
            IncreasedHitDice: new Dictionary<string, IReadOnlyDictionary<string, int>>
            {
                ["runner-a"] = new Dictionary<string, int> { [aPool.Entitlement.OccurrenceId] = 1 },
                ["runner-b"] = new Dictionary<string, int> { [bPool.Entitlement.OccurrenceId] = 0 }
            });
        var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint, 4, 2,
            command.Individual, command.EventId, NativeCompanionOwnerOperation.Synchronization);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionSynchronizationReceivingRequest r)
        {
            authority.Loaded = new(selector, state, Synchronization: r);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("unauthorized", Plan(command).Status);
        authority.AllowSync = true;
        Assert.Equal("incomplete-roster-evidence", Plan(command with { OtherIndividualRevisions = [] }).Status);
        Assert.Equal("unresolved-advancement-evidence", Plan(command with { NextAdvancements = [nextA],
            IncreasedHitDice = new Dictionary<string, IReadOnlyDictionary<string, int>>
            { ["runner-a"] = command.IncreasedHitDice!["runner-a"] } }).Status);
        Assert.Equal("entitlement-transition-unresolved", Plan(command with { IncreasedHitDice = null }).Status);
        authority.Claims.Add(command.EventId);
        Assert.Equal("duplicate-event", Plan(command).Status);
        authority.Claims.Clear();
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        authority.AllowReceive = true;
        var result = Plan(command);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(roster, result.Relationships);
        Assert.Equal(5, result.EntitlementHealth!.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(result.EntitlementHealth.HitDice, d => d.Entitlement.SourceId == id).Remaining);
        Assert.Equal(1, Assert.Single(result.EntitlementResources!, r => r.Id == "resource.creature-advancement.sync").Current);
        var other = result.OtherEntitlements![0];
        Assert.Equal(mixedRoster ? 2 : 1, result.OtherEntitlements.Count);
        void AssertOrdinaryUnchanged(NativeCompanionLifecycleReceivingPlan candidate)
        {
            if (!mixedRoster) return;
            var unchanged = candidate.OtherEntitlements![1];
            Assert.Null(unchanged.Health);
            Assert.Null(unchanged.Resources);
            Assert.Equal(ordinaryBasis.Values["hit-points.maximum"].Value,
                unchanged.EffectiveCreature.Values["hit-points.maximum"].Value);
            Assert.True(ordinaryBasis.HitDice.ToHashSet().SetEquals(unchanged.EffectiveCreature.HitDice));
            Assert.DoesNotContain(candidate.NextAdvancements!, e => e.Scope.OccurrenceId == ordinaryRequest.OccurrenceId);
            Assert.Equal(new NativeCombatExecutionRevision("creature-state", ordinaryRequest.OccurrenceId, 6, 6),
                Assert.Single(candidate.Revisions!, rev => rev.Domain == "creature-state" && rev.OwnerId == ordinaryRequest.OccurrenceId));
            Assert.Equal(new NativeCombatExecutionRevision("health", ordinaryRequest.OccurrenceId, 5, 5),
                Assert.Single(candidate.Revisions!, rev => rev.Domain == "health" && rev.OwnerId == ordinaryRequest.OccurrenceId));
        }
        AssertOrdinaryUnchanged(result);
        Assert.Equal(9, other.Health!.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(other.Health.HitDice, d => d.Entitlement.SourceId == id).Remaining);
        Assert.Equal(0, Assert.Single(other.Resources!, r => r.Id == "resource.creature-advancement.sync").Current);
        Assert.Equal(2, result.NextAdvancements!.Count);
        Assert.All(result.NextAdvancements, e => Assert.Equal(8, e.Scope.StateRevision));
        var newRead = Assert.Single(result.Revisions!, r => r.Domain == "creature-progression");
        Assert.Equal(oldRead.OwnerId, newRead.OwnerId);
        Assert.Equal(13, newRead.ExpectedRevision);
        Assert.Equal(13, newRead.CandidateRevision);
        Assert.Equal(0, aPool.Remaining);
        // Ordinary roster reads and lifecycle receiving carry the same
        // current dependency once after the existing owner commits.
        a = a with { StateRevision = 8, Advancement = nextA, Health = result.EntitlementHealth, Resources = result.EntitlementResources! };
        b = b with { StateRevision = 8, Advancement = nextB, Health = other.Health, Resources = other.Resources! };
        rosterOwner.Current = rosterOwner.Current with { Individuals = Others().Prepend(a).ToArray() };
        Assert.Contains(newRead, NativeCompanionRecipientBinding.ProjectOwnerLoaded(catalog, readScope, rosterOwner).ReadRevisions!);
        state = state with { Individual = a, OtherIndividuals = Others() };
        var dismissCommand = new NativeCompanionLifecycleCommand("dismiss-after-sync", 2, roster.CharacterId, first.RelationshipId,
            new("dismiss", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Dismiss, NativeCompanionPersistence.Bonded));
        var dismiss = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 4,
            new("runner-a", 8, a.Health.Revision), dismissCommand,
            OtherIndividualRevisions: OtherRevisions());
        var dismissScope = selector with { Operation = NativeCompanionOwnerOperation.Lifecycle,
            Individual = dismiss.Individual, EventId = dismissCommand.EventId };
        authority.Loaded = new(dismissScope, state, Lifecycle: dismiss);
        var dismissed = NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, dismissScope, authority);
        Assert.Equal("ready-for-owner-commit", dismissed.Status);
        Assert.Contains(newRead, dismissed.Revisions!);
        Assert.Null(dismissed.EntitlementHealth);
        Assert.Null(dismissed.EntitlementResources);

        // Explicit late binding is received against this same complete roster.
        // The earlier dismissal candidate was not committed.
        const string extraId = "creature-advancement.sync-fixture";
        var extra = new NativeCreatureAdvancementSource(extraId, "late-extra",
            Milestone: new(extraId, "second-external", 4, 3));
        var boundA = nextA with { Scope = nextA.Scope with { StateRevision = 9 },
            Sources = nextA.Sources.Append(extra).ToArray() };
        var bind = new NativeCreatureSynchronizedBindingChange(NativeCreatureSynchronizedBindingOperation.Bind, extra.OccurrenceId);
        var binding = new NativeCompanionSynchronizationReceivingRequest(catalog.RulesetId, catalog.Fingerprint, "bind-extra",
            4, 2, new("runner-a", 8, a.Health.Revision), [boundA],
            OtherIndividualRevisions: OtherRevisions(), BindingChange: bind);
        NativeCompanionLifecycleReceivingPlan PlanBinding(NativeCompanionSynchronizationReceivingRequest r)
        {
            var bindingScope = selector with { Individual = r.Individual, EventId = r.EventId };
            authority.Loaded = new(bindingScope, state, Synchronization: r);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, bindingScope, authority);
        }
        Assert.Equal("synchronization-transition-unresolved", PlanBinding(binding with { BindingChange = null }).Status);
        var bound = PlanBinding(binding);
        Assert.Equal("ready-for-owner-commit", bound.Status);
        Assert.Equal(18, bound.EffectiveCreature!.Values["ability.strength.score"].Value);
        Assert.Equal(2, bound.Revisions!.Count(r => r.Domain == "creature-progression"));
        Assert.Contains(newRead, bound.Revisions!);
        var extraRead = Assert.Single(bound.Revisions!, r => r.Domain == "creature-progression" && r != newRead);
        Assert.Equal(4, extraRead.ExpectedRevision);
        Assert.Equal(8, Assert.Single(bound.Revisions!, r => r.Domain == "creature-state" && r.OwnerId == "runner-b").CandidateRevision);
        Assert.Null(bound.EntitlementHealth);
        Assert.Null(bound.EntitlementResources);
        Assert.All(bound.OtherEntitlements!, change =>
        {
            Assert.Null(change.Health);
            Assert.Null(change.Resources);
        });
        AssertOrdinaryUnchanged(bound);
        a = a with { StateRevision = 9, Advancement = Assert.Single(bound.NextAdvancements!) };
        state = state with { Individual = a };
        var removedA = nextA with { Scope = nextA.Scope with { StateRevision = 10 } };
        var removed = PlanBinding(binding with { EventId = "remove-extra", Individual = new("runner-a", 9, a.Health.Revision),
            NextAdvancements = [removedA], BindingChange = bind with { Operation = NativeCreatureSynchronizedBindingOperation.Remove } });
        Assert.Equal("ready-for-owner-commit", removed.Status);
        Assert.Contains(extraRead, removed.Revisions!);
        Assert.Contains(newRead, removed.Revisions!);
        Assert.Equal(14, removed.EffectiveCreature!.Values["ability.strength.score"].Value);
        Assert.Null(removed.EntitlementHealth);
        Assert.Null(removed.EntitlementResources);
        Assert.Equal(8, Assert.Single(removed.Revisions!, r => r.Domain == "creature-state" && r.OwnerId == "runner-b").CandidateRevision);
        AssertOrdinaryUnchanged(removed);
    }

    [Fact]
    public void SynchronizedAdvancementReceivesActualExternalRevisionAndPreservesIndependentState()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.sync-growth";
        const string independentId = "creature-advancement.independent-fixture";
        NativeCreatureAdvancementEvidence Evidence(NativeCreatureFoundationScope individual, long externalRevision, int value) =>
            new(individual, NativeCreatureFoundationEstablishment.Ordinary, request,
                [new(id, "external-binding", Milestone: new(id, "party-development", externalRevision, value)),
                 new(independentId, "independent-binding", Milestone: new(independentId, individual.OccurrenceId, individual.StateRevision, 1))], []);
        var prior = Evidence(scope, 12, 1);
        var next = Evidence(scope with { StateRevision = 8 }, 13, 2);
        var priorRead = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(prior));
        var effective = priorRead.Creature!;
        var dependency = Assert.Single(priorRead.SynchronizationDependencies!);
        Assert.Equal(12, dependency.Revision);
        Assert.Equal("party-development", dependency.SubjectId);
        var health = new NativeHealthState(request.OccurrenceId, 3,
            effective.Values["hit-points.maximum"].Value!.Value, 5, new("temp", 2), false, false,
            effective.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var resources = effective.Resources.Select(r => r with { Current = 1 }).ToArray();
        var pool = Assert.Single(effective.HitDice, p => p.SourceId == id);
        var command = new NativeCreatureAdvancementTransitionScope(scope, 3, "external-update");
        var initial = new NativeCreatureAdvancementTransitionEvidence(command, prior, next, health, resources,
            IncreasedHitDice: new Dictionary<string, int> { [pool.OccurrenceId] = 1 });
        var owner = new AdvancementTransitionOwner(initial);
        NativeCreatureAdvancementTransitionPlan Plan() => NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, command, owner);
        Assert.Equal("unauthorized", Plan().Status);
        owner.AllowSync = true;
        owner.Current = initial with { Next = Evidence(next.Scope, 12, 2) };
        Assert.Equal("synchronization-transition-unresolved", Plan().Status);
        owner.Current = initial with { Next = Evidence(next.Scope, 11, 2) };
        Assert.Equal("synchronization-transition-unresolved", Plan().Status);
        owner.Current = initial with { Next = next with
        {
            Sources = [next.Sources[0] with { Milestone = next.Sources[0].Milestone! with { SubjectId = "other-party" } },
                next.Sources[1]]
        }};
        Assert.Equal("synchronization-transition-unresolved", Plan().Status);
        owner.Current = initial with { Next = next with
        {
            Sources = [next.Sources[0], next.Sources[1] with { Milestone = next.Sources[1].Milestone! with { Value = 2 } }]
        }};
        Assert.Equal("synchronization-transition-unresolved", Plan().Status);
        owner.Current = initial with { IncreasedHitDice = null };
        Assert.Equal("entitlement-transition-unresolved", Plan().Status);
        owner.Current = initial;
        owner.Claim = false;
        Assert.Equal("duplicate-event", Plan().Status);
        owner.Claim = true;
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        owner.Atomic = true;
        var plan = Plan();
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(5, plan.Health!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, plan.Health.TemporaryHitPoints);
        Assert.Equal(1, Assert.Single(plan.Health.HitDice, p => p.Entitlement.SourceId == id).Remaining);
        Assert.All(plan.Health.HitDice.Where(p => p.Entitlement.SourceId != id), p => Assert.Equal(0, p.Remaining));
        Assert.Equal(1, Assert.Single(plan.Resources!, r => r.Id == "resource.creature-advancement.sync").Current);
        Assert.Equal(3, Assert.Single(plan.Resources!, r => r.Id == "resource.creature-advancement.sync").Maximum);
        Assert.Equal(1, Assert.Single(plan.Resources!, r => r.Id == "resource.creature-advancement.practice").Current);
        var read = Assert.Single(plan.Revisions!, r => r.Domain == "creature-progression");
        Assert.Equal(dependency.ReadRevision.OwnerId, read.OwnerId);
        Assert.Equal(13, read.ExpectedRevision);
        Assert.Equal(13, read.CandidateRevision);
        Assert.Equal(8, plan.Next!.Scope.StateRevision);
        Assert.Equal(0, Assert.Single(health.HitDice, p => p.Entitlement.SourceId == id).Remaining);
        // Identical source/subject revisions cannot disagree even when
        // their selected authored row would be mechanically equal.
        var duplicate = prior with { Sources = [prior.Sources[0], prior.Sources[0] with
        { OccurrenceId = "peer", Milestone = prior.Sources[0].Milestone! with { Revision = 10 } }, prior.Sources[1]] };
        Assert.Equal("unresolved", projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(duplicate)).Status);
        // A source revision change within the same authored row still
        // updates the applied dependency, not the health or resource state.
        owner.Current = initial with { Next = Evidence(next.Scope, 13, 1), IncreasedHitDice = null };
        var unchangedRow = Plan();
        Assert.Equal("ready-for-owner-commit", unchangedRow.Status);
        Assert.Null(unchangedRow.Health);
        Assert.Null(unchangedRow.Resources);
        Assert.Equal(13, Assert.Single(unchangedRow.Revisions!, r => r.Domain == "creature-progression").ExpectedRevision);
    }

    [Fact]
    public void IndependentAdvancementSettlementRetainsSpentDiceAndBalancesAndRequiresExplicitDisposition()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var id = "creature-advancement.independent-fixture";
        NativeCreatureAdvancementEvidence Evidence(NativeCreatureFoundationScope individual, int milestone) =>
            new(individual, NativeCreatureFoundationEstablishment.Ordinary, request,
                milestone == 0 ? [] : [new(id, "practice-binding", Milestone: new(id,
                    request.OccurrenceId, individual.StateRevision, milestone))], []);
        var prior = Evidence(scope, 1);
        var next = Evidence(scope with { StateRevision = scope.StateRevision + 1 }, 2);
        var projected = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(prior)).Creature!;
        var pool = Assert.Single(projected.HitDice, p => p.SourceId == id);
        var health = new NativeHealthState(request.OccurrenceId, 3,
            projected.Values["hit-points.maximum"].Value!.Value, 5, new("temp", 2), false, false,
            projected.HitDice.Select(p => new NativeHitDiePool(p, p.SourceId == id ? 0 : 1)).ToArray());
        var resources = projected.Resources.Select(r => r with { Current = 1 }).ToArray();
        var command = new NativeCreatureAdvancementTransitionScope(scope, health.Revision, "earned-practice");
        var initial = new NativeCreatureAdvancementTransitionEvidence(command, prior, next, health, resources);
        var owner = new AdvancementTransitionOwner(initial);
        NativeCreatureAdvancementTransitionPlan Plan() => NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, command, owner);
        Assert.Equal("entitlement-transition-unresolved", Plan().Status);
        owner.Current = initial with { IncreasedHitDice = new Dictionary<string, int> { [pool.OccurrenceId] = 2 } };
        Assert.Equal("entitlement-transition-unresolved", Plan().Status);
        owner.Current = initial with { IncreasedHitDice = new Dictionary<string, int> { [pool.OccurrenceId] = 1 } };
        var accepted = Plan();
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.False(accepted.Committed);
        Assert.Equal(5, accepted.Health!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, accepted.Health.TemporaryHitPoints);
        Assert.Equal(27, accepted.Health.MaximumHitPoints);
        var retained = Assert.Single(accepted.Health.HitDice, d => d.Entitlement.OccurrenceId == pool.OccurrenceId);
        Assert.Equal(2, retained.Entitlement.Maximum);
        Assert.Equal(1, retained.Remaining);
        Assert.Equal(1, Assert.Single(accepted.Resources!, r => r.Id == "resource.creature-advancement.practice").Current);
        Assert.Equal(3, Assert.Single(accepted.Resources!, r => r.Id == "resource.creature-advancement.practice").Maximum);
        Assert.Equal(scope.StateRevision + 1, accepted.Next!.Scope.StateRevision);
        Assert.Equal("earned-practice", accepted.NewReceiptId);
        owner.Claim = false;
        Assert.Equal("duplicate-event", Plan().Status);
        owner.Claim = true;
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        owner.Atomic = true;
        owner.Allow = false;
        Assert.Equal("unauthorized", Plan().Status);
        owner.Allow = true;
        // Losing the source requires explicit HP/pool/resource disposition.
        owner.Current = initial with { Next = Evidence(next.Scope, 0) };
        Assert.Equal("entitlement-transition-unresolved", Plan().Status);
        owner.Current = owner.Current with
        {
            HealthLoss = new(5, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
            ResourceLoss = new Dictionary<string, int?> { ["resource.creature-advancement.practice"] = null }
        };
        var loss = Plan();
        Assert.Equal("ready-for-owner-commit", loss.Status);
        Assert.Equal(5, loss.Health!.CurrentHitPoints);
        Assert.Equal(11, loss.Health.MaximumHitPoints);
        Assert.DoesNotContain(loss.Health.HitDice, d => d.Entitlement.OccurrenceId == pool.OccurrenceId);
        Assert.DoesNotContain(loss.Resources!, r => r.Id == "resource.creature-advancement.practice");
        Assert.Equal(1, Assert.Single(loss.Resources!).Current);
        // The input snapshot has not been mutated.
        Assert.Equal(0, Assert.Single(health.HitDice, d => d.Entitlement.OccurrenceId == pool.OccurrenceId).Remaining);
    }

    [Fact]
    public void CharacterAdvancementReceivesRetainedSourceProgressionWithoutNewFeatureAndSettlesLoss()
    {
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var characterId = character.ToString("D");
        var request = Request();
        var id = "creature-advancement.roster-fixture";
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.progression-fixture.access",
            "class.progression-fixture", "track", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        NativeVerifiedRecipientAcquisitionProjection Track(long revision, int level) =>
            new(character, revision, catalog.RulesetId, catalog.Fingerprint, identity.SourceId,
                identity.ClassOccurrenceId, level, [acquired]);
        var priorTrack = Track(4, 1);
        var nextTrack = Track(5, 2);
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var source = new NativeCreatureAdvancementSource(id, "binding", character, identity);
        NativeCreatureAdvancementEvidence Evidence(NativeCreatureFoundationScope currentScope,
            NativeVerifiedRecipientAcquisitionProjection track) =>
            new(currentScope, NativeCreatureFoundationEstablishment.Ordinary, request, [source],
                [new(character, track.CharacterRevision, [track])]);
        var prior = Evidence(scope, priorTrack);
        var next = Evidence(scope with { StateRevision = 8 }, nextTrack);
        var projection = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(prior)).Creature!;
        var pool = Assert.Single(projection.HitDice, p => p.SourceId == id);
        var health = new NativeHealthState(request.OccurrenceId, 3, projection.Values["hit-points.maximum"].Value!.Value,
            5, new("temp", 2), false, false, projection.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 7, health,
            projection.Resources.Select(r => r with { Current = 1 }).ToArray(), prior);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(characterId, "relationship", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Dismissed,
            [invocation.OccurrenceId]);
        var roster = new NativeCompanionRelationshipState(characterId, 1, [relationship]);
        var state = new NativeCompanionLifecycleReceivingState(character, 5, roster, [nextTrack], [], individual);
        var revision = new NativeCompanionIndividualRevision(request.OccurrenceId, 7, 3);
        var command = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "class-level", 4, 5, 1, revision, [priorTrack], NextAdvancements: [next],
            IncreasedHitDice: new Dictionary<string, IReadOnlyDictionary<string, int>> {
                [request.OccurrenceId] = new Dictionary<string, int> { [pool.OccurrenceId] = 1 } });
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAdvancementReceivingRequest r,
            NativeCompanionAcquisitionLoss? loss = null)
        {
            var ownerScope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                r.ExpectedCharacterRevision, r.ExpectedRelationshipRevision, r.Individual, r.EventId,
                loss is null ? NativeCompanionOwnerOperation.Advancement : NativeCompanionOwnerOperation.AcquisitionLoss);
            authority.Loaded = new(ownerScope, state, Advancement: r, Loss: loss);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, ownerScope, authority);
        }
        Assert.Equal("unresolved-advancement-evidence", Plan(command with { NextAdvancements = null }).Status);
        Assert.Equal("unresolved-advancement-evidence", Plan(command with { NextAdvancements =
            [next with { Sources = [] }] }).Status);
        Assert.Equal("unresolved-advancement-evidence", Plan(command with { NextAdvancements =
            [next with { Characters = [new(character, 4, [priorTrack])] }] }).Status);
        Assert.Equal("entitlement-transition-unresolved", Plan(command with { IncreasedHitDice = null }).Status);
        var accepted = Plan(command);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(next, Assert.Single(accepted.NextAdvancements!));
        Assert.Equal(NativeCompanionDeployment.Dismissed, Assert.Single(accepted.Relationships!.Maintained).Deployment);
        Assert.Equal(5, accepted.EntitlementHealth!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, accepted.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(2, Assert.Single(accepted.EntitlementHealth.HitDice, d => d.Entitlement.OccurrenceId == pool.OccurrenceId).Entitlement.Maximum);
        Assert.Equal(1, Assert.Single(accepted.EntitlementHealth.HitDice, d => d.Entitlement.OccurrenceId == pool.OccurrenceId).Remaining);
        Assert.Equal(1, Assert.Single(accepted.EntitlementResources!, r => r.Id == "resource.creature-advancement.roster").Current);
        Assert.Equal(8, Assert.Single(accepted.Revisions!, r => r.Domain == "creature-state").CandidateRevision);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        authority.AllowReceive = true;
        authority.Claims.Add(command.EventId);
        Assert.Equal("duplicate-event", Plan(command).Status);
        authority.Claims.Clear();

        // The same retained source can return from dismissal without
        // applying the progression again or replenishing its balances.
        var advancedIndividual = individual with { StateRevision = 8, Health = accepted.EntitlementHealth,
            Resources = accepted.EntitlementResources!, Advancement = next };
        state = state with { Individual = advancedIndividual };
        var returnRevision = new NativeCompanionIndividualRevision(request.OccurrenceId, 8, advancedIndividual.Health.Revision);
        var returnCommand = new NativeCompanionLifecycleCommand("return-event", 1, characterId, relationship.RelationshipId,
            new("return", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Return, NativeCompanionPersistence.Bonded));
        var returnRequest = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            5, returnRevision, returnCommand);
        var returnScope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
            5, 1, returnRevision, returnCommand.EventId, NativeCompanionOwnerOperation.Lifecycle);
        authority.Loaded = new(returnScope, state, Lifecycle: returnRequest);
        var returned = NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, returnScope, authority);
        Assert.Equal("ready-for-owner-commit", returned.Status);
        Assert.Equal(NativeCompanionDeployment.Deployed, Assert.Single(returned.Relationships!.Maintained).Deployment);
        Assert.Equal(4, returned.EffectiveCreature!.Values["hit-dice.maximum"].Value);
        Assert.Null(returned.EntitlementHealth);
        Assert.Null(returned.EntitlementResources);
        Assert.Null(returned.NextAdvancements);

        // The existing acquisition-loss path settles the departure of the
        // same individual and removes only its exact dependent source.
        state = state with { CharacterRevision = 6, Acquisitions = [] };
        var removed = next with { Scope = next.Scope with { StateRevision = 9 }, Sources = [], Characters = [] };
        var removal = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "lose-access", 5, 6, 1, new(request.OccurrenceId, 8, accepted.EntitlementHealth.Revision),
            [nextTrack], NextAdvancements: [removed]);
        var disposition = new NativeCompanionAcquisitionLoss([relationship.RelationshipId],
            new Dictionary<string, NativeCompanionEntitlementLoss> {
                [request.OccurrenceId] = new(new(5, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
                    new Dictionary<string, int?> { ["resource.creature-advancement.roster"] = null }) });
        Assert.Equal("unresolved-advancement-evidence", Plan(removal with { NextAdvancements = null }, disposition).Status);
        var released = Plan(removal, disposition);
        Assert.Equal("ready-for-owner-commit", released.Status);
        Assert.Empty(released.Relationships!.Maintained);
        Assert.Equal(11, released.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, released.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(2, released.EntitlementHealth.HitDice.Sum(d => d.Entitlement.Maximum));
        Assert.Equal(removed, Assert.Single(released.NextAdvancements!));
    }

    [Fact]
    public void GovernedSourceSuspensionRetainsExactFoundationAndCapabilityRulesWithoutRefillingBalances()
    {
        var request = Request();
        var owner = Guid.NewGuid();
        var character = Guid.NewGuid();
        const string id = "creature-advancement.retained-fixture";
        const string resource = "resource.creature-advancement.retained";
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.retained-fixture.access",
            "class.retained-fixture", "track", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 5, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 1, [acquired]);
        var history = new NativeCreatureAdvancementCharacterEvidence(character, 5, [track]);
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var source = new NativeCreatureAdvancementSource(id, "retained-binding", character, identity);
        var evidence = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            request, [source], [history]);
        var basis = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(evidence)).Creature!;
        var foundation = Assert.Single(basis.HitDice, p => p.Faces == 8);
        var development = Assert.Single(basis.HitDice, p => p.Faces == 6);
        var health = new NativeHealthState(request.OccurrenceId, 3, basis.Values["hit-points.maximum"].Value!.Value,
            2, new("temp", 2), false, false, basis.HitDice.Select(p => new NativeHitDiePool(p, p == development ? 1 : 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 7, health,
            basis.Resources.Select(r => r with { Current = 1 }).ToArray(), evidence);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Dismissed, [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 5,
            new(character.ToString("D"), 1, [relationship]), [track], [], individual);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionAdvancementBindingRequest Command(NativeCompanionAdvancementBindingOperation op, string receipt) =>
            new(catalog.RulesetId, catalog.Fingerprint, receipt, 5, 1,
                new(request.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision),
                op, source.OccurrenceId, history);
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAdvancementBindingRequest command)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                5, 1, command.Individual, command.EventId, NativeCompanionOwnerOperation.AdvancementBinding);
            authority.Loaded = new(selector, state, AdvancementBinding: command);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        var suspend = Command(NativeCompanionAdvancementBindingOperation.Suspend, "suspend-governed");
        Assert.Equal("unsupported-advancement-binding", Plan(suspend).Status);
        authority.AllowAdvancement = true;
        suspend = suspend with { RetainFoundationAndCapabilities = true };
        Assert.Equal("entitlement-transition-unresolved", Plan(suspend).Status);
        var loss = new NativeCompanionEntitlementLoss(
            new(2, new Dictionary<string, int?> { [development.OccurrenceId] = null }),
            new Dictionary<string, int?> { [resource] = null });
        suspend = suspend with { Loss = loss };
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(suspend).Status);
        authority.AllowReceive = true;
        var suspended = Plan(suspend);
        Assert.Equal("ready-for-owner-commit", suspended.Status);
        var next = Assert.Single(suspended.NextAdvancements!);
        Assert.Equal(evidence.Establishment, next.Establishment);
        var retained = Assert.Single(next.Sources).Suspension!;
        Assert.Equal(1, retained.RetainedMilestone);
        Assert.Equal(1, Assert.Single(retained.HitDice).Remaining);
        Assert.Equal(1, Assert.Single(retained.Resources).Current);
        Assert.Equal(foundation, Assert.Single(suspended.EntitlementHealth!.HitDice).Entitlement);
        Assert.Equal(0, Assert.Single(suspended.EntitlementHealth.HitDice).Remaining);
        Assert.Equal(2, suspended.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, suspended.EntitlementHealth.TemporaryHitPoints);
        var read = projector.ProjectOwnerLoadedAdvancement(next.Scope, new AdvancementAuthority(next));
        Assert.Equal("partial", read.Status);
        Assert.True(Assert.Single(read.Sources!).Suspended);
        Assert.Equal(0, Assert.Single(read.Sources!).AppliedMilestone);
        Assert.Equal(1, Assert.Single(read.Sources!).RetainedMilestone);
        Assert.Equal(0, read.Creature!.Values["movement.walk"].Value);
        Assert.Equal(1, read.Creature.Values["combat.base-attack-bonus"].Value);
        Assert.Empty(read.Creature.NaturalAttackAccuracy);
        state = state with { Individual = individual with { StateRevision = next.Scope.StateRevision, Advancement = next,
            Health = suspended.EntitlementHealth, Resources = suspended.EntitlementResources! } };
        var restore = Command(NativeCompanionAdvancementBindingOperation.Restore, "restore-governed");
        Assert.Equal("retained-balance-required", Plan(restore).Status);
        var restored = Plan(restore with { NewBalances = new(
            new Dictionary<string, int> { [development.OccurrenceId] = 1 },
            new Dictionary<string, int> { [resource] = 1 }) });
        Assert.Equal("ready-for-owner-commit", restored.Status);
        Assert.Null(Assert.Single(Assert.Single(restored.NextAdvancements!).Sources).Suspension);
        Assert.Equal(0, Assert.Single(restored.EntitlementHealth!.HitDice, p => p.Entitlement == foundation).Remaining);
        Assert.Equal(1, Assert.Single(restored.EntitlementHealth.HitDice, p => p.Entitlement == development).Remaining);
        Assert.Equal(2, restored.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(restored.EntitlementResources!, r => r.Id == resource).Current);
        Assert.Equal(0, restored.EffectiveCreature!.Values["movement.walk"].Value);

        // The actual earning acquisition is subsequently lost. Retire the
        // previously suspended binding, not the established individual.
        state = state with { CharacterRevision = 6, Acquisitions = [] };
        var retired = next with { Scope = next.Scope with { StateRevision = next.Scope.StateRevision + 1 },
            Characters = [], Sources = [next.Sources[0] with
            { Retirement = new("retire-governed", 5, 1) }] };
        var removal = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "retire-governed", 5, 6, 1,
            new(request.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision),
            [track], NextAdvancements: [retired]);
        var disposition = new NativeCompanionAcquisitionLoss([relationship.RelationshipId],
            new Dictionary<string, NativeCompanionEntitlementLoss>());
        NativeCompanionLifecycleReceivingPlan Retire(NativeCreatureAdvancementEvidence candidate)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                6, 1, removal.Individual, removal.EventId, NativeCompanionOwnerOperation.AcquisitionLoss);
            authority.Loaded = new(selector, state, Advancement: removal with { NextAdvancements = [candidate] }, Loss: disposition);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("unresolved-advancement-evidence", Retire(retired with { Sources = [] }).Status);
        Assert.Equal("unresolved-advancement-evidence", Retire(retired with { Sources = [retired.Sources[0] with
        { Retirement = new("retire-governed", 5, 2) }] }).Status);
        Assert.Equal("unresolved-advancement-evidence", Retire(retired with { Sources = [retired.Sources[0] with
        { Suspension = retained with { HitDice = [Assert.Single(retained.HitDice) with { Remaining = 2 }] } }] }).Status);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Retire(retired).Status);
        authority.AllowReceive = true;
        var departed = Retire(retired);
        Assert.Equal("ready-for-owner-commit", departed.Status);
        Assert.Empty(departed.Relationships!.Maintained);
        Assert.Null(departed.EntitlementHealth);
        Assert.Null(departed.EntitlementResources);
        Assert.Equal(retired, Assert.Single(departed.NextAdvancements!));
        var historicalRead = projector.ProjectOwnerLoadedAdvancement(retired.Scope, new AdvancementAuthority(retired));
        Assert.Equal("partial", historicalRead.Status);
        var retiredSource = Assert.Single(historicalRead.Sources!);
        Assert.Equal(0, retiredSource.CurrentMilestone);
        Assert.Equal(0, retiredSource.AppliedMilestone);
        Assert.Equal(1, retiredSource.RetainedMilestone);
        Assert.Equal(retired.Sources[0].Retirement, retiredSource.Retirement);
        Assert.Equal(foundation, Assert.Single(historicalRead.Creature!.HitDice));
        Assert.Equal(0, historicalRead.Creature.Values["movement.walk"].Value);
        Assert.Empty(historicalRead.Creature.NaturalAttackAccuracy);
        // Reacquisition does not reactivate this historical binding or
        // authorize a second fresh binding of its development.
        var reacquired = retired with { Characters = [history] };
        Assert.Equal(0, Assert.Single(projector.ProjectOwnerLoadedAdvancement(reacquired.Scope,
            new AdvancementAuthority(reacquired)).Sources!).AppliedMilestone);
        var duplicate = reacquired with { Sources = [retired.Sources[0], source with { OccurrenceId = "fresh-copy" }] };
        Assert.Equal("unresolved", projector.ProjectOwnerLoadedAdvancement(duplicate.Scope,
            new AdvancementAuthority(duplicate)).Status);

        // The same acquisition can be lost while the source is active. Its
        // actual retained state and the ordinary health/resource disposition
        // must be received together, without an intermediate suspension.
        state = state with { Individual = individual };
        var direct = evidence with { Scope = scope with { StateRevision = scope.StateRevision + 1 }, Characters = [],
            Sources = [source with { Retirement = new("retire-active", 5, 1),
                Suspension = retained with { ReceiptId = "retire-active" } }] };
        var activeRemoval = removal with { EventId = "retire-active",
            Individual = new(request.OccurrenceId, individual.StateRevision, health.Revision), NextAdvancements = [direct] };
        var activeLoss = disposition with { IndividualLosses = new Dictionary<string, NativeCompanionEntitlementLoss>
        { [request.OccurrenceId] = loss } };
        NativeCompanionLifecycleReceivingPlan RetireActive(NativeCreatureAdvancementEvidence candidate, NativeCompanionAcquisitionLoss terms)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                6, 1, activeRemoval.Individual, activeRemoval.EventId, NativeCompanionOwnerOperation.AcquisitionLoss);
            authority.Loaded = new(selector, state, Advancement: activeRemoval with { NextAdvancements = [candidate] }, Loss: terms);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("entitlement-transition-unresolved", RetireActive(direct, disposition).Status);
        Assert.Equal("unresolved-advancement-evidence", RetireActive(direct with { Sources = [direct.Sources[0] with
        { Suspension = direct.Sources[0].Suspension! with { Resources = [] } }] }, activeLoss).Status);
        var directResult = RetireActive(direct, activeLoss);
        Assert.Equal("ready-for-owner-commit", directResult.Status);
        Assert.Empty(directResult.Relationships!.Maintained);
        Assert.Equal(foundation, Assert.Single(directResult.EntitlementHealth!.HitDice).Entitlement);
        Assert.Equal(0, Assert.Single(directResult.EntitlementHealth.HitDice).Remaining);
        Assert.Equal(2, directResult.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, directResult.EntitlementHealth.TemporaryHitPoints);
        Assert.DoesNotContain(directResult.EntitlementResources!, r => r.Id == resource);
        Assert.Equal(direct, Assert.Single(directResult.NextAdvancements!));

        // Former character history is no longer a live dependency of this
        // released individual. Its independent development can proceed.
        const string independentId = "creature-advancement.elective-fixture";
        var independent = direct with { Scope = direct.Scope with { StateRevision = 9 },
            Sources = direct.Sources.Append(new NativeCreatureAdvancementSource(independentId, "independent",
                Milestone: new(independentId, request.OccurrenceId, 9, 1))).ToArray() };
        var standaloneCommand = new NativeCreatureAdvancementTransitionScope(direct.Scope,
            directResult.EntitlementHealth.Revision, "independent-after-retirement");
        var standalone = new NativeCreatureAdvancementTransitionEvidence(standaloneCommand, direct, independent,
            directResult.EntitlementHealth, directResult.EntitlementResources!);
        var standaloneOwner = new AdvancementTransitionOwner(standalone);
        NativeCreatureAdvancementTransitionPlan AdvanceIndependent() =>
            NativeCreatureAdvancementReceiving.PlanOwnerLoaded(catalog, standaloneCommand, standaloneOwner);
        standaloneOwner.Current = standalone with { Next = independent with { Sources = [independent.Sources[1]] } };
        Assert.Equal("integrated-receiver-required", AdvanceIndependent().Status);
        standaloneOwner.Current = standalone;
        var developed = AdvanceIndependent();
        Assert.Equal("ready-for-owner-commit", developed.Status);
        Assert.DoesNotContain(developed.Revisions!, r => r.Domain == "character");
        Assert.Equal(0, developed.Creature!.Values["movement.walk"].Value);
        Assert.Equal(foundation, Assert.Single(developed.Creature.HitDice));
        var newChoice = developed.Creature.ElectiveOpportunities!.Single(o =>
            o.DefinitionId == independentId && o.AuthoredOpportunityId == "first");
        var choose = new NativeCreatureElectiveSelection("study-after-retirement", "independent",
            newChoice.OpportunityId, "study");
        var choiceScope = new NativeCreatureElectiveScope(independent.Scope, directResult.EntitlementHealth.Revision, choose.EventId);
        var choiceOwner = new ElectiveOwner(new(choiceScope, independent,
            directResult.EntitlementHealth, directResult.EntitlementResources!, choose, [], []));
        var learned = NativeCreatureElectiveReceiving.PlanOwnerLoaded(catalog, choiceScope, choiceOwner);
        Assert.Equal("ready-for-owner-commit", learned.Status);
        Assert.Equal(direct.Sources[0], learned.Next!.Sources[0]);
        Assert.Equal(0, learned.Creature!.Values["movement.walk"].Value);

        // Reacquisition and rebonding the same actual individual do not
        // themselves reactivate its retired advancement. Explicit receiving
        // must reconcile that original binding and its historical balances.
        var learnedEvidence = learned.Next!;
        var currentTrack = track with { CharacterRevision = 7 };
        var currentHistory = new NativeCreatureAdvancementCharacterEvidence(character, 7, [currentTrack]);
        var returningIndividual = individual with { StateRevision = learnedEvidence.Scope.StateRevision,
            Advancement = learnedEvidence, Health = learned.Health ?? directResult.EntitlementHealth,
            Resources = learned.Resources ?? directResult.EntitlementResources! };
        state = state with { CharacterRevision = 7, Acquisitions = [currentTrack],
            Relationships = directResult.Relationships!, Individual = returningIndividual };
        var rebondCommand = new NativeCompanionLifecycleCommand("rebond-retired", state.Relationships.Revision,
            character.ToString("D"), "relationship", new("bond", invocation.OccurrenceId,
                NativeCompanionLifecycleOperation.Bond, NativeCompanionPersistence.Bonded), relationship);
        NativeCompanionIndividualRevision CurrentRevision() =>
            new(request.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision);
        var rebond = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            7, CurrentRevision(), rebondCommand);
        var rebondScope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
            7, state.Relationships.Revision, rebond.Individual, rebondCommand.EventId, NativeCompanionOwnerOperation.Lifecycle);
        authority.Loaded = new(rebondScope, state, Lifecycle: rebond);
        var bonded = NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, rebondScope, authority);
        Assert.Equal("ready-for-owner-commit", bonded.Status);
        Assert.Null(bonded.EntitlementHealth);
        Assert.Null(bonded.EntitlementResources);
        Assert.Null(bonded.NextAdvancements);
        state = state with { Relationships = bonded.Relationships! };
        var reestablish = new NativeCompanionAdvancementBindingRequest(catalog.RulesetId, catalog.Fingerprint,
            "reestablish-governed", 7, state.Relationships.Revision, CurrentRevision(),
            NativeCompanionAdvancementBindingOperation.Reestablish, source.OccurrenceId, currentHistory);
        NativeCompanionLifecycleReceivingPlan Reestablish(NativeCompanionAdvancementBindingRequest command)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                7, state.Relationships.Revision, command.Individual, command.EventId, NativeCompanionOwnerOperation.AdvancementBinding);
            authority.Loaded = new(selector, state, AdvancementBinding: command);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("unsupported-advancement-binding", Reestablish(reestablish with
        { Operation = NativeCompanionAdvancementBindingOperation.Restore }).Status);
        Assert.Equal("retained-balance-required", Reestablish(reestablish).Status);
        var exact = new NativeCompanionNewEntitlementBalances(new Dictionary<string, int>
        { [development.OccurrenceId] = 1 }, new Dictionary<string, int> { [resource] = 1 });
        Assert.Equal("retained-balance-required", Reestablish(reestablish with { NewBalances = exact with
        { HitDice = new Dictionary<string, int> { [development.OccurrenceId] = 2 } } }).Status);
        authority.AllowAdvancement = false;
        Assert.Equal("unauthorized", Reestablish(reestablish with { NewBalances = exact }).Status);
        authority.AllowAdvancement = true;
        authority.Claims.Add(reestablish.EventId);
        Assert.Equal("duplicate-event", Reestablish(reestablish with { NewBalances = exact }).Status);
        authority.Claims.Clear();
        var reestablished = Reestablish(reestablish with { NewBalances = exact });
        Assert.Equal("ready-for-owner-commit", reestablished.Status);
        var final = Assert.Single(reestablished.NextAdvancements!);
        var returnedSource = final.Sources.Single(s => s.OccurrenceId == source.OccurrenceId);
        Assert.Null(returnedSource.Suspension);
        Assert.Null(returnedSource.Retirement);
        Assert.Equal(identity, returnedSource.CharacterAcquisition);
        Assert.Equal(learnedEvidence.Sources.Single(s => s.OccurrenceId == "independent").ElectiveReceipts,
            final.Sources.Single(s => s.OccurrenceId == "independent").ElectiveReceipts);
        Assert.Equal(1, Assert.Single(reestablished.EntitlementHealth!.HitDice, p => p.Entitlement == development).Remaining);
        Assert.Equal(0, Assert.Single(reestablished.EntitlementHealth.HitDice, p => p.Entitlement == foundation).Remaining);
        Assert.Equal(2, reestablished.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, reestablished.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(1, Assert.Single(reestablished.EntitlementResources!, p => p.Id == resource).Current);
        Assert.Equal(state.Relationships, reestablished.Relationships);
    }

    [Fact]
    public void SuspendedAdditiveSourceRestoresOnlyRetainedAndNewlyEarnedCapacityAfterCharacterProgression()
    {
        var request = Request();
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        const string id = "creature-advancement.roster-fixture";
        const string resource = "resource.creature-advancement.roster";
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.progression-fixture.access",
            "class.progression-fixture", "track", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        NativeVerifiedRecipientAcquisitionProjection Track(long revision, int level) =>
            new(character, revision, catalog.RulesetId, catalog.Fingerprint, identity.SourceId,
                identity.ClassOccurrenceId, level, [acquired]);
        var oldTrack = Track(5, 1);
        var newTrack = Track(6, 2);
        NativeCreatureAdvancementCharacterEvidence History(NativeVerifiedRecipientAcquisitionProjection track) =>
            new(character, track.CharacterRevision, [track]);
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var source = new NativeCreatureAdvancementSource(id, "growing-binding", character, identity);
        var evidence = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [source], [History(oldTrack)]);
        var basis = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(evidence)).Creature!;
        var pool = Assert.Single(basis.HitDice, p => p.SourceId == id);
        var health = new NativeHealthState(request.OccurrenceId, 3, basis.Values["hit-points.maximum"].Value!.Value,
            5, new("temp", 2), false, false, basis.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 7, health,
            basis.Resources.Select(r => r with { Current = 1 }).ToArray(), evidence);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Dismissed, [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 5,
            new(character.ToString("D"), 1, [relationship]), [oldTrack], [], individual);
        var authority = new LifecycleReceivingAuthority { AllowAdvancement = true };
        NativeCompanionIndividualRevision Revision() =>
            new(request.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision);
        NativeCompanionLifecycleReceivingPlan Binding(NativeCompanionAdvancementBindingRequest r)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                r.ExpectedCharacterRevision, 1, r.Individual, r.EventId, NativeCompanionOwnerOperation.AdvancementBinding);
            authority.Loaded = new(selector, state, AdvancementBinding: r);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        void Receive(NativeCompanionLifecycleReceivingPlan plan)
        {
            Assert.Equal("ready-for-owner-commit", plan.Status);
            var next = Assert.Single(plan.NextAdvancements!);
            state = state with { Individual = state.Individual with
            {
                Advancement = next, StateRevision = next.Scope.StateRevision,
                Health = plan.EntitlementHealth ?? state.Individual.Health,
                Resources = plan.EntitlementResources ?? state.Individual.Resources
            }};
        }
        var suspend = new NativeCompanionAdvancementBindingRequest(catalog.RulesetId, catalog.Fingerprint,
            "suspend-growing", 5, 1, Revision(), NativeCompanionAdvancementBindingOperation.Suspend,
            source.OccurrenceId, History(oldTrack), Loss: new(
                new(5, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
                new Dictionary<string, int?> { [resource] = null }));
        Receive(Binding(suspend));
        Assert.Equal(0, Assert.Single(Assert.Single(state.Individual.Advancement!.Sources).Suspension!.HitDice).Remaining);
        Assert.Equal("advancement-transition-required", Binding(suspend with {
            EventId = "erase-parked", Individual = Revision(), Operation = NativeCompanionAdvancementBindingOperation.Remove,
            Loss = null }).Status);
        var suspended = state.Individual.Advancement!;
        var advanced = suspended with { Scope = suspended.Scope with { StateRevision = suspended.Scope.StateRevision + 1 },
            Characters = [History(newTrack)] };
        state = state with { CharacterRevision = 6, Acquisitions = [newTrack] };
        var advancement = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "advance-while-suspended", 5, 6, 1, Revision(), [oldTrack], NextAdvancements: [advanced]);
        var advancementScope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
            6, 1, advancement.Individual, advancement.EventId, NativeCompanionOwnerOperation.Advancement);
        authority.Loaded = new(advancementScope, state, Advancement: advancement);
        var progressed = NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, advancementScope, authority);
        Assert.Equal("ready-for-owner-commit", progressed.Status);
        Assert.Null(progressed.EntitlementHealth);
        Assert.Null(progressed.EntitlementResources);
        Receive(progressed);
        var restore = new NativeCompanionAdvancementBindingRequest(catalog.RulesetId, catalog.Fingerprint,
            "restore-growing", 6, 1, Revision(), NativeCompanionAdvancementBindingOperation.Restore,
            source.OccurrenceId, History(newTrack));
        NativeCompanionNewEntitlementBalances Balances(int dice, int uses) =>
            new(new Dictionary<string, int> { [pool.OccurrenceId] = dice },
                new Dictionary<string, int> { [resource] = uses });
        Assert.Equal("retained-balance-required", Binding(restore with { NewBalances = Balances(0, 1) }).Status);
        restore = restore with { ReconcileRetainedGrowth = true };
        Assert.Equal("retained-balance-required", Binding(restore with { NewBalances = Balances(2, 1) }).Status);
        Assert.Equal("retained-balance-required", Binding(restore with { NewBalances = Balances(1, 2) }).Status);
        Assert.Equal("ready-for-owner-commit", Binding(restore with { NewBalances = Balances(0, 1) }).Status);
        var restored = Binding(restore with { NewBalances = Balances(1, 1) });
        Receive(restored);
        var retained = Assert.Single(state.Individual.Health.HitDice, p => p.Entitlement.OccurrenceId == pool.OccurrenceId);
        Assert.Equal(2, retained.Entitlement.Maximum);
        Assert.Equal(1, retained.Remaining);
        var uses = Assert.Single(state.Individual.Resources, p => p.Id == resource);
        Assert.Equal(3, uses.Maximum);
        Assert.Equal(1, uses.Current);
        Assert.Equal(5, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, state.Individual.Health.TemporaryHitPoints);
        Assert.Null(Assert.Single(state.Individual.Advancement!.Sources).Suspension);
    }

    [Fact]
    public void AlreadyEarnedSourceBindsLateAndSuspensionRestoresOnlyRetainedBalances()
    {
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var request = Request();
        var id = "creature-advancement.roster-fixture";
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.progression-fixture.access",
            "class.progression-fixture", "track", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var track = new NativeVerifiedRecipientAcquisitionProjection(character, 5, catalog.RulesetId, catalog.Fingerprint,
            identity.SourceId, identity.ClassOccurrenceId, 2, [acquired]);
        var history = new NativeCreatureAdvancementCharacterEvidence(character, 5, [track]);
        var source = new NativeCreatureAdvancementSource(id, "late-binding", character, identity);
        var basis = projector.ProjectEffective(request);
        var individual = new NativeCompanionIndividualEvidence(request, 7,
            new(request.OccurrenceId, 3, 11, 5, new("temp", 2), false, false,
                basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray()),
            basis.Resources.Select(r => r with { Current = 1 }).ToArray());
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship",
            request.DefinitionId, request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 5,
            new(character.ToString("D"), 1, [relationship]), [track], [], individual);
        var authority = new LifecycleReceivingAuthority();
        var expectedScope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 8);
        var expected = new NativeCreatureAdvancementEvidence(expectedScope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [source], [history]);
        var effective = projector.ProjectOwnerLoadedAdvancement(expectedScope, new AdvancementAuthority(expected)).Creature!;
        var pool = Assert.Single(effective.HitDice, d => d.SourceId == id);
        const string resource = "resource.creature-advancement.roster";
        var initial = new NativeCompanionNewEntitlementBalances(
            new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
            new Dictionary<string, int> { [resource] = 1 });
        NativeCompanionAdvancementBindingRequest Command(NativeCompanionAdvancementBindingOperation op, string receipt) =>
            new(catalog.RulesetId, catalog.Fingerprint, receipt, 5, 1,
                new(request.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision),
                op, source.OccurrenceId, history);
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAdvancementBindingRequest command)
        {
            var scope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                5, 1, command.Individual, command.EventId, NativeCompanionOwnerOperation.AdvancementBinding);
            authority.Loaded = new(scope, state, AdvancementBinding: command);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, scope, authority);
        }
        void Receive(NativeCompanionLifecycleReceivingPlan plan)
        {
            Assert.Equal("ready-for-owner-commit", plan.Status);
            var next = Assert.Single(plan.NextAdvancements!);
            state = state with { Individual = state.Individual with
            {
                Advancement = next, StateRevision = next.Scope.StateRevision,
                Health = plan.EntitlementHealth ?? state.Individual.Health,
                Resources = plan.EntitlementResources ?? state.Individual.Resources
            }};
        }
        var bind = Command(NativeCompanionAdvancementBindingOperation.Bind, "bind-late") with { Source = source };
        Assert.Equal("initial-balance-required", Plan(bind).Status);
        authority.AllowAdvancement = false;
        Assert.Equal("unauthorized", Plan(bind with { NewBalances = initial }).Status);
        authority.AllowAdvancement = true;
        var applied = Plan(bind with { NewBalances = initial });
        Receive(applied);
        Assert.Equal(4, applied.EffectiveCreature!.Values["hit-dice.maximum"].Value);
        Assert.Equal(5, state.Individual.Health.CurrentHitPoints);
        Assert.Equal("unsupported-advancement-binding", Plan(Command(NativeCompanionAdvancementBindingOperation.Bind,
            "duplicate-binding") with { Source = source, NewBalances = initial }).Status);

        var suspend = Command(NativeCompanionAdvancementBindingOperation.Suspend, "suspend");
        Assert.Equal("entitlement-transition-unresolved", Plan(suspend).Status);
        var loss = new NativeCompanionEntitlementLoss(
            new(5, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
            new Dictionary<string, int?> { [resource] = null });
        Receive(Plan(suspend with { Loss = loss }));
        var suspended = Assert.Single(state.Individual.Advancement!.Sources).Suspension!;
        Assert.Equal("suspend", suspended.ReceiptId);
        Assert.Equal(1, Assert.Single(suspended.HitDice).Remaining);
        Assert.Equal(1, Assert.Single(suspended.Resources).Current);
        Assert.Equal(11, state.Individual.Health.MaximumHitPoints);
        Assert.DoesNotContain(state.Individual.Health.HitDice, p => p.Entitlement.SourceId == id);
        var read = projector.ProjectOwnerLoadedAdvancement(state.Individual.Advancement.Scope,
            new AdvancementAuthority(state.Individual.Advancement));
        Assert.True(Assert.Single(read.Sources!).Suspended);
        Assert.Equal(0, Assert.Single(read.Sources!).AppliedMilestone);
        var restore = Command(NativeCompanionAdvancementBindingOperation.Restore, "restore");
        Assert.Equal("retained-balance-required", Plan(restore).Status);
        Assert.Equal("retained-balance-required", Plan(restore with { NewBalances = initial with
        {
            HitDice = new Dictionary<string, int> { [pool.OccurrenceId] = 2 }
        }}).Status);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(restore with { NewBalances = initial }).Status);
        authority.AllowReceive = true;
        var restored = Plan(restore with { NewBalances = initial });
        Receive(restored);
        Assert.Null(Assert.Single(state.Individual.Advancement!.Sources).Suspension);
        Assert.Equal(1, Assert.Single(state.Individual.Health.HitDice, d => d.Entitlement.SourceId == id).Remaining);
        Assert.Equal(1, Assert.Single(state.Individual.Resources, r => r.Id == resource).Current);
        Assert.Equal(5, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(new NativeTemporaryHitPoints("temp", 2), state.Individual.Health.TemporaryHitPoints);
        Assert.All(state.Individual.Health.HitDice.Where(d => d.Entitlement.SourceId != id),
            d => Assert.Equal(0, d.Remaining));
        // Departure must explicitly retain or remove the actual source.
        // Candidate planning does not mutate the maintained state.
        var releaseCommand = new NativeCompanionLifecycleCommand("release-with-source", 1, character.ToString("D"),
            relationship.RelationshipId,
            new("release", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Release, NativeCompanionPersistence.Bonded));
        var release = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 5,
            new(request.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision), releaseCommand);
        NativeCompanionLifecycleReceivingPlan Depart(NativeCompanionLifecycleReceivingRequest operation)
        {
            var selector = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                5, 1, operation.Individual, operation.Command.EventId, NativeCompanionOwnerOperation.Lifecycle);
            authority.Loaded = new(selector, state, Lifecycle: operation);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority);
        }
        Assert.Equal("advancement-transition-required", Depart(release).Status);
        Assert.Equal("advancement-transition-required", Depart(release with
        { DepartingAdvancement = [new("wrong-source", NativeCompanionDepartingAdvancementOperation.Remove)] }).Status);
        var retained = Depart(release with
        { DepartingAdvancement = [new(source.OccurrenceId, NativeCompanionDepartingAdvancementOperation.Retain)] });
        Assert.Equal("ready-for-owner-commit", retained.Status);
        Assert.Empty(retained.Relationships!.Maintained);
        Assert.Null(retained.NextAdvancements);
        Assert.Null(retained.EntitlementHealth);
        Assert.Null(retained.EntitlementResources);
        var removeOnRelease = release with
        { DepartingAdvancement = [new(source.OccurrenceId, NativeCompanionDepartingAdvancementOperation.Remove)] };
        Assert.Equal("entitlement-transition-unresolved", Depart(removeOnRelease).Status);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Depart(removeOnRelease with { DepartingLoss = loss }).Status);
        authority.AllowReceive = true;
        var removedOnRelease = Depart(removeOnRelease with { DepartingLoss = loss });
        Assert.Equal("ready-for-owner-commit", removedOnRelease.Status);
        Assert.Empty(removedOnRelease.Relationships!.Maintained);
        Assert.Empty(Assert.Single(removedOnRelease.NextAdvancements!).Sources);
        Assert.Equal(state.Individual.StateRevision + 1, Assert.Single(removedOnRelease.NextAdvancements!).Scope.StateRevision);
        Assert.Equal(11, removedOnRelease.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, removedOnRelease.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(state.Individual.Health.TemporaryHitPoints, removedOnRelease.EntitlementHealth.TemporaryHitPoints);
        Assert.All(removedOnRelease.EntitlementHealth.HitDice, d => Assert.Equal(0, d.Remaining));
        Assert.DoesNotContain(removedOnRelease.EntitlementResources!, r => r.Id == resource);
        Assert.Single(state.Relationships.Maintained);
        Assert.Single(state.Individual.Advancement!.Sources);

        var remove = Command(NativeCompanionAdvancementBindingOperation.Remove, "remove");
        authority.Claims.Add(remove.EventId);
        Assert.Equal("duplicate-event", Plan(remove with { Loss = loss }).Status);
        authority.Claims.Clear();
        Receive(Plan(remove with { Loss = loss }));
        Assert.Empty(state.Individual.Advancement!.Sources);
        Assert.Equal(11, state.Individual.Health.MaximumHitPoints);
        Assert.Single(state.Relationships.Maintained);
    }

    [Fact]
    public void LearnedTrainingRetainsIndependentAdvancementAndRebasesItsEvidence()
    {
        var request = Request();
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var id = "creature-advancement.independent-fixture";
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var advancement = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [new(id, "practice", Milestone: new(id, request.OccurrenceId, 7, 2))], []);
        var projection = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(advancement)).Creature!;
        var health = new NativeHealthState(request.OccurrenceId, 3, 27, 5, null, false, false,
            projection.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 7, health,
            projection.Resources.Select(r => r with { Current = 1 }).ToArray(), advancement);
        var access = NativeRecipientFeatureGrants.Read(catalog,
            new("class-feature.a.access", "class.a", "track", 1))!;
        var training = NativeRecipientFeatureGrants.Read(catalog,
            new("class-feature.a.training", "class.a", "track", 2))!;
        var verified = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId, catalog.Fingerprint,
            "class.a", "track", 2, [access, training]);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [access, training]));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship",
            request.DefinitionId, request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 4,
            new(character.ToString("D"), 1, [relationship]), [verified], [], individual);
        var revision = new NativeCompanionIndividualRevision(request.OccurrenceId, 7, 3);
        var learned = Assert.Single(training.Grants, g => g.Identity.GrantId == "learned");
        var command = new NativeCompanionTrainingReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "learn-event", 4, 1, revision, learned.Identity);
        var ownerScope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
            4, 1, revision, command.EventId, NativeCompanionOwnerOperation.Training);
        var authority = new LifecycleReceivingAuthority { Loaded = new(ownerScope, state, Training: command) };
        var plan = NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, ownerScope, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(27, plan.EffectiveCreature!.Values["hit-points.maximum"].Value);
        Assert.Equal(4, plan.EffectiveCreature.Values["hit-dice.maximum"].Value);
        Assert.Contains(plan.EffectiveCreature.SubmittedContributionOccurrenceKeys!, k => k == plan.Training!.OccurrenceKey);
        var updated = Assert.Single(plan.NextAdvancements!);
        Assert.Equal(8, updated.Scope.StateRevision);
        Assert.Equal(plan.Training!.Projection, updated.Projection);
        Assert.Equal(2, Assert.Single(updated.Sources).Milestone!.Value);
        Assert.Equal(8, Assert.Single(updated.Sources).Milestone!.Revision);
        Assert.Equal(0, Assert.Single(individual.Health.HitDice, d => d.Entitlement.SourceId == id).Remaining);
        var nextIndividual = individual with { Projection = updated.Projection, StateRevision = 8, Advancement = updated };
        var rosterScope = new NativeCompanionRosterScope(owner, character, catalog.RulesetId, catalog.Fingerprint, 4, 1);
        var rosterOwner = new RosterOwner(new(rosterScope, state.Relationships, [verified], [], [nextIndividual]));
        var read = NativeCompanionRecipientBinding.ProjectOwnerLoaded(catalog, rosterScope, rosterOwner);
        Assert.Equal("partial", read.Status);
        Assert.Equal(9, plan.EffectiveCreature.Values["skill.training-fixture.total"].Value);
        Assert.Equal(plan.EffectiveCreature.Values["skill.training-fixture.total"].Value,
            read.Projection!.Creatures![request.OccurrenceId].Values["skill.training-fixture.total"].Value);
    }

    [Fact]
    public void IndependentAdvancementSurvivesOwnerLoadedBondDismissReturnAndRelease()
    {
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var characterId = character.ToString("D");
        var request = Request();
        var foundationScope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var id = "creature-advancement.independent-fixture";
        var gate = "creature-advancement.capability-fixture";
        var advancement = new NativeCreatureAdvancementEvidence(foundationScope,
            NativeCreatureFoundationEstablishment.Ordinary, request,
            [new(id, "practice", Milestone: new(id, request.OccurrenceId, 7, 2)),
             new(gate, "capability", Milestone: new(gate, request.OccurrenceId, 7, 1))], []);
        var projection = projector.ProjectOwnerLoadedAdvancement(foundationScope, new AdvancementAuthority(advancement)).Creature!;
        var health = new NativeHealthState(request.OccurrenceId, 3, 27, 5, new("temp", 2), false, false,
            projection.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 7, health,
            projection.Resources.Select(r => r with { Current = 1 }).ToArray(), advancement);
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a", "track-a", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var verified = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId, catalog.Fingerprint,
            "class.a", "track-a", 1, [acquired]);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquired]));
        var relationship = new NativeCompanionRelationship(characterId, "relationship", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(character, 4, new(characterId, 0, []), [verified], [], individual);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleOperation op, string procedure,
            NativeCompanionRelationship? proposed = null)
        {
            var revision = new NativeCompanionIndividualRevision(request.OccurrenceId, 7, 3);
            var command = new NativeCompanionLifecycleCommand(procedure + "-event", state.Relationships.Revision,
                characterId, relationship.RelationshipId,
                new(procedure, invocation.OccurrenceId, op, NativeCompanionPersistence.Bonded), proposed);
            var lifecycle = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
                4, revision, command);
            var scope = new NativeCompanionOwnerScope(owner, character, catalog.RulesetId, catalog.Fingerprint,
                4, state.Relationships.Revision, revision, command.EventId, NativeCompanionOwnerOperation.Lifecycle);
            authority.Loaded = new(scope, state, Lifecycle: lifecycle);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, scope, authority);
        }
        void Receive(NativeCompanionLifecycleReceivingPlan plan)
        {
            Assert.Equal("ready-for-owner-commit", plan.Status);
            Assert.Null(plan.EntitlementHealth);
            Assert.Null(plan.EntitlementResources);
            Assert.Equal(27, plan.EffectiveCreature!.Values["hit-points.maximum"].Value);
            Assert.Equal(4, plan.EffectiveCreature.Values["hit-dice.maximum"].Value);
            Assert.Equal(0, plan.EffectiveCreature.Values["movement.walk"].Value);
            Assert.Empty(plan.EffectiveCreature.NaturalAttackAccuracy);
            Assert.Equal(projection.HitDice.ToArray(), plan.EffectiveCreature.HitDice.ToArray());
            Assert.Equal(projection.Resources.ToArray(), plan.EffectiveCreature.Resources.ToArray());
            state = state with { Relationships = plan.Relationships! };
        }
        Receive(Plan(NativeCompanionLifecycleOperation.Bond, "bond", relationship));
        Receive(Plan(NativeCompanionLifecycleOperation.Dismiss, "dismiss"));
        Receive(Plan(NativeCompanionLifecycleOperation.Return, "return"));
        var release = Plan(NativeCompanionLifecycleOperation.Release, "release");
        Assert.Equal("ready-for-owner-commit", release.Status);
        Assert.Null(release.EffectiveCreature); // Existing release contract has no companion projection.
        Assert.Null(release.EntitlementHealth);
        Assert.Null(release.EntitlementResources);
        state = state with { Relationships = release.Relationships! };
        Assert.Empty(state.Relationships.Maintained);
        Assert.Equal(5, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(new NativeTemporaryHitPoints("temp", 2), state.Individual.Health.TemporaryHitPoints);
        Assert.All(state.Individual.Health.HitDice, d => Assert.Equal(0, d.Remaining));
        state = state with { Individual = individual with { Advancement = advancement with
        {
            Scope = foundationScope with { OwnerId = Guid.NewGuid() }
        } } };
        Assert.Equal("unresolved-advancement-evidence",
            Plan(NativeCompanionLifecycleOperation.Bond, "bond", relationship).Status);
    }

    [Fact]
    public void AdvancementEligibilityKeepsDefinitionFoundationAndEffectiveFactsDistinct()
    {
        var request = Request();
        var scope = FoundationScope(request);
        NativeCreatureAdvancementSource Source(string name) =>
            new("creature-advancement." + name, name, Milestone: new("creature-advancement." + name,
                request.OccurrenceId, scope.StateRevision, 1));
        Assert.Equal("unresolved", Advance(scope, request,
            NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, [Source("eligibility-definition")]).Status);
        var foundation = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("eligibility-foundation")]);
        Assert.Equal("partial", foundation.Status);
        Assert.Equal(3, foundation.Creature!.Values["hit-dice.maximum"].Value);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("eligibility-effective")]).Status);
    }

    [Fact]
    public void OwnerLoadedRosterComposesAdvancementAndOrdinaryRecipientGrantsWithoutFallback()
    {
        var request = Request();
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var scope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            request.DefinitionId, request.OccurrenceId, 7);
        var access = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a", "track-a", 1);
        var training = new NativeFeatureAcquisitionIdentity("class-feature.a.training", "class.a", "track-a", 2);
        var acquired = new[] { NativeRecipientFeatureGrants.Read(catalog, access)!,
            NativeRecipientFeatureGrants.Read(catalog, training)! };
        var verified = new NativeVerifiedRecipientAcquisitionProjection(character, 4, catalog.RulesetId,
            catalog.Fingerprint, "class.a", "track-a", 2, acquired);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, acquired));
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship",
            request.DefinitionId, request.OccurrenceId, NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, [invocation.OccurrenceId]);
        var id = "creature-advancement.capability-fixture";
        var advancement = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            request, [new(id, "binding", Milestone: new(id, request.OccurrenceId, scope.StateRevision, 1))], []);
        var basis = projector.ProjectEffective(request);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, null, false, false,
            basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 7, health,
            basis.Resources.Select(r => r with { Current = 1 }).ToArray(), advancement);
        var rosterScope = new NativeCompanionRosterScope(owner, character, catalog.RulesetId, catalog.Fingerprint, 4, 1);
        var rosterOwner = new RosterOwner(new(rosterScope, new(character.ToString("D"), 1, [relationship]),
            [verified], [], [individual]));
        NativeCompanionOwnerRosterProjection Read() =>
            NativeCompanionRecipientBinding.ProjectOwnerLoaded(catalog, rosterScope, rosterOwner);
        var read = Read();
        Assert.Equal("partial", read.Status);
        var effective = read.Projection!.Creatures![request.OccurrenceId];
        Assert.Equal(5, effective.Values["skill.test.total"].Value);
        Assert.Equal(0, effective.Values["movement.walk"].Value);
        Assert.Empty(effective.NaturalAttackAccuracy);
        Assert.Empty(effective.Senses!);
        Assert.Equal(3, effective.CapabilityStates!.Count);
        rosterOwner.Current = rosterOwner.Current with { Individuals = [individual with
        {
            Advancement = advancement with { Scope = scope with { StateRevision = 6 } }
        }] };
        Assert.Equal("unresolved-advancement-evidence", Read().Status);
        rosterOwner.Current = rosterOwner.Current with { Individuals = [individual with
        {
            Advancement = advancement with { Sources = [new(id, "binding",
                Milestone: new(id, "different-subject", scope.StateRevision, 1))] }
        }] };
        Assert.Equal("unresolved-advancement-evidence", Read().Status);
    }

    private sealed class PersonalLightOwner(NativePersonalLightEvidence evidence) : INativePersonalLightReadAuthority
    {
        internal NativePersonalLightEvidence? Current = evidence;
        public NativePersonalLightEvidence? Load(NativePersonalLightScope scope) => Current;
    }

    private sealed class PersonalTraitMovementOwner(NativePersonalTraitMovementEvidence evidence)
        : INativePersonalTraitMovementAuthority, INativeMovementSpatialAuthority
    {
        internal NativePersonalTraitMovementEvidence? Current = evidence;
        public bool RequiresPersonalTraitMovement(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            string eventId) => true;
        public NativePersonalTraitMovementEvidence? LoadPersonalTraitMovement(NativeCatalogSnapshot catalog,
            NativeCombatActivityState actor, NativeMovementSpeedRequest request) => Current;
        public bool AuthorizesSpeed(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            long revision, NativeMovementSpeedRequest request) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest request) => true;
        public bool Authorizes(NativeEffectTimingOccurrence occurrence, NativeEffectTimingObservation observation) => true;
        internal bool AllowSpatialReceive = true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand cp) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, decimal speed) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, NativeCombatTimedActivityPlan p) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r, NativeCombatTimedActivityPlan p) => true;
        public bool AuthorizesSpatial(NativeCatalogSnapshot c, NativeCombatActivityState mover,
            NativeCombatEventState e, NativeMountedState mounted, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
            long pos, long effects, NativeMovementSpatialRequest r) => true;
        public bool CanReceiveSpatialAtomically(NativeCatalogSnapshot c, NativeCombatActivityState mover,
            NativeCombatEventState e, NativeMountedState mounted, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
            long pos, long effects, NativeMovementSpatialRequest r, NativeMovementSpatialPlan candidate) => AllowSpatialReceive;
    }

    private sealed class PersonalTraitDamageOwner(NativePersonalTraitDamageEvidence evidence) : INativePersonalTraitDamageAuthority
    {
        internal NativePersonalTraitDamageEvidence? Current = evidence;
        internal bool Allow = true, Grouped = true;
        public bool RequiresPersonalTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => true;
        public NativePersonalTraitDamageEvidence? LoadPersonalTraitDamage(NativeCatalogSnapshot catalog,
            NativeHealthState health, NativeVerifiedDamageRequest request) => Current;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health, NativeVerifiedDamageRequest request) => Allow;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => Allow;
        public bool Authorizes(NativeHealthState health, NativeHealthCommand command) => Allow;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => Grouped;
    }

    private sealed class MagicTraitDamageOwner : INativeMagicTraitDamageAuthority, INativeMagicalLifecycleAuthority
    {
        internal NativeMagicTraitDamageRead? Current;
        internal NativeMagicLifecycleSnapshot? Retained;
        internal bool Required = true, Allow = true;
        public bool RequiresMagicTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => Required;
        public NativeMagicTraitDamageRead? LoadMagicTraitDamage(NativeCatalogSnapshot catalog,
            NativeHealthState health, NativeVerifiedDamageRequest request) =>
            Allow && Current?.Magic == Retained ? Current : null;
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicLifecycleEvent command) =>
            Allow && snapshot == Retained;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => Allow;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => Allow;
        public bool Authorizes(NativeHealthState health, NativeHealthCommand command) => Allow;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => Allow;
    }

    [Fact]
    public void MagicalTraitDefenseUsesActualLifecycleWithoutPermanentAcquisitionOrNewStacking()
    {
        // Synthetic spell assignment to the same canonical typed defense
        // used by the personal and creature regression fixtures. No new
        // production spell, casting access, or duration policy is implied.
        _ = PassiveTraitCatalog("[]");
        var native = Path.Combine(root, "first-party-001", "native");
        File.WriteAllText(Path.Combine(native, "magic-trait-fixture.json"), """
            {"id":"spell.fixture-ward","kind":"spell","name":"Fixture ward","level":1,
             "components":{},"time":[{"unit":"action","number":1}],
             "traitGrants":[{"traitId":"trait.fixture-acid-resistance"}]}
            """);
        var pinned = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        const string target = "warded-target";
        var health = new NativeHealthState("actual-health", 3, 30, 25, new("temporary", 2), false, false, []);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", target, health.OwnerId,
            health.Revision, pinned.RulesetId, pinned.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new("acid", [8], Resistances: [25]), new("fire", [2])]);
        var empty = new NativeMagicLifecycleSnapshot(pinned.RulesetId, pinned.Fingerprint, target, 0, 0, [], [], []);
        var owner = new MagicTraitDamageOwner { Retained = empty };
        NativeMagicTraitDamageRead Read(NativeMagicLifecycleSnapshot magic) =>
            new(damage, health, magic, [new("magic", magic.ScopeId, magic.Revision, magic.Revision)]);
        NativeVerifiedDamagePlan Receive(NativeVerifiedDamageRequest? request = null) =>
            NativeVerifiedCombatDamage.Plan(pinned, health, request ?? damage, owner);
        void Expect(int amount)
        {
            var result = Receive();
            Assert.True(result.Status == "resolved", result.Status + ": " + result.Reason);
            Assert.Equal(amount, result.Mitigation!.FinalDamage);
            Assert.Equal(25 - Math.Max(0, amount - 2), result.Health!.State!.CurrentHitPoints);
            Assert.Equal(owner.Retained!.Revision, Assert.Single(result.DefenseReadRevisions!,
                r => r.Domain == "magic").ExpectedRevision);
            Assert.Equal(25, health.CurrentHitPoints);
        }
        owner.Current = Read(empty);
        Expect(8);
        var occurrence = new NativeMagicEffectOccurrence("ward-a", "trait.fixture-acid-resistance",
            "spell.fixture-ward", "verified-cast-source", "establish-a", "caster", [target], 1, 1,
            NativeMagicEffectPhase.Active, 0, 60, [], null, null, []);
        var establish = new NativeMagicLifecycleEvent("establish-a", 0, NativeMagicLifecycleEventKind.Establish,
            0, "caster", "fixture-policy", Establishment: occurrence, Coexistence: NativeMagicCoexistence.Independent,
            EvidenceId: "actual-delivery-a");
        var staged = NativeMagicalPersistence.Plan(empty, establish, owner);
        Assert.Equal("resolved", staged.Status);
        owner.Current = Read(staged.Snapshot!);
        Assert.Equal("magic-trait-defense-required", Receive().Status); // candidate not received
        owner.Retained = staged.Snapshot;
        Expect(6);
        NativeMagicLifecycleSnapshot Transition(NativeMagicLifecycleEvent command)
        {
            var old = owner.Retained!;
            var result = NativeMagicalPersistence.Plan(old, command, owner);
            Assert.True(result.Status == "resolved", result.Status + ": " + result.Reason);
            owner.Retained = result.Snapshot!;
            owner.Current = Read(owner.Retained);
            return owner.Retained;
        }
        var second = occurrence with { Id = "ward-b", CreationEventId = "establish-b",
            SourceOccurrenceId = "other-cast-source", ExpiresAt = 90 };
        var both = Transition(establish with { EventId = "establish-b", ExpectedRevision = 1,
            Establishment = second, EvidenceId = "actual-delivery-b" });
        Expect(6); // same canonical 50%, not 100%
        Assert.Equal(2, both.Occurrences.Count);
        var suppressed = Transition(new("suppress-a", both.Revision, NativeMagicLifecycleEventKind.Suppress,
            0, "caster", "fixture-policy", "ward-a", SuppressionId: "suppression-a", EvidenceId: "suppression"));
        Expect(6); // independent second source remains active
        var dispelled = Transition(new("dispel-b", suppressed.Revision, NativeMagicLifecycleEventKind.Dispel,
            0, "caster", "fixture-policy", "ward-b", Disposition: NativeMagicDisposition.Terminate, EvidenceId: "dispel"));
        Expect(8);
        var resumed = Transition(new("resume-a", dispelled.Revision, NativeMagicLifecycleEventKind.Resume,
            0, "caster", "fixture-policy", "ward-a", SuppressionId: "suppression-a", EvidenceId: "resume"));
        Expect(6);
        Assert.Equal(60, Assert.Single(resumed.Occurrences, o => o.Id == "ward-a").ExpiresAt);
        var activeRead = owner.Current!;
        owner.Current = activeRead with { ReadRevisions = [] };
        Assert.Equal("magic-trait-defense-required", Receive().Status);
        owner.Current = activeRead with { ReadRevisions = [new("magic", target, resumed.Revision - 1, resumed.Revision - 1)] };
        Assert.Equal("magic-trait-defense-required", Receive().Status);
        owner.Current = activeRead with { Request = damage with { EventId = "other-damage" } };
        Assert.Equal("magic-trait-defense-required", Receive().Status);
        owner.Current = activeRead;
        Assert.Equal("magic-trait-defense-required", Receive(damage with { DamageGroups = null }).Status);
        // Even a structurally valid lifecycle snapshot cannot supply an
        // unauthored source or an effect without its creation receipt.
        void Reject(NativeMagicLifecycleSnapshot forged)
        {
            owner.Retained = forged;
            owner.Current = Read(forged);
            Assert.Equal("magic-trait-defense-required", Receive().Status);
        }
        Reject(resumed with { Receipts = resumed.Receipts.Where(r => r.EventId != "establish-a").ToArray() });
        Reject(resumed with { Occurrences = resumed.Occurrences.Select(o => o.Id == "ward-a"
            ? o with { SourceId = "spell.fixture" } : o).ToArray() });
        Reject(resumed with { Occurrences = resumed.Occurrences.Select(o => o.Id == "ward-a"
            ? o with { EffectId = "trait.fixture-piercing-reduction" } : o).ToArray() });
        owner.Retained = resumed;
        owner.Current = activeRead;
        var expired = Transition(new("clock", resumed.Revision, NativeMagicLifecycleEventKind.AdvanceTime,
            60, "caster", "fixture-policy", EvidenceId: "actual-clock"));
        Assert.All(expired.Occurrences, o => Assert.Equal(NativeMagicEffectPhase.Terminated, o.Phase));
        Expect(8);
        Assert.Equal("duplicate", NativeMagicalPersistence.Plan(expired, new("clock", expired.Revision,
            NativeMagicLifecycleEventKind.AdvanceTime, 60, "caster", "fixture-policy", EvidenceId: "actual-clock"), owner).Status);
    }

    private sealed class CreatureDamageOwner(NativeCreatureDamageTargetEvidence evidence) : INativeCreatureDamageAuthority
    {
        internal NativeCreatureDamageTargetEvidence Current = evidence;
        internal bool Required = true, Allow = true, Grouped = true;
        public bool RequiresCreatureDefenseTarget(NativeCatalogSnapshot catalog, NativeHealthState health, NativeVerifiedDamageRequest request) => Required;
        public NativeCreatureDamageTargetEvidence? LoadCreatureDefenseTarget(NativeCreatureDamageTargetScope scope) =>
            Current.Scope == scope ? Current : null;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health, NativeVerifiedDamageRequest request) => Allow;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => Allow;
        public bool Authorizes(NativeHealthState health, NativeHealthCommand command) => Allow;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => Grouped;
    }

    private sealed class RegenerationOwner(NativeCreatureRegenerationBasis basis) : INativeCreatureRegenerationAuthority,
        INativeCompanionBoundaryAuthority
    {
        public bool AuthorizesCompanionBoundary(NativeCatalogSnapshot c, NativeCompanionCommandExecutionState s,
            NativeCombatBoundaryExecutionState actor, NativeCompanionBoundaryRequest r) => Allow;
        public bool CanReceiveCompanionBoundaryAtomically(NativeCatalogSnapshot c, NativeCompanionCommandExecutionState s,
            NativeCombatBoundaryExecutionState actor, NativeCompanionBoundaryRequest r, NativeCompanionBoundaryPlan p) =>
            Atomic && p.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
        internal NativeCreatureRegenerationBasis Basis = basis;
        internal bool Allow = true, Atomic = true, Suppressed = false;
        internal HashSet<string> Claimed = [];
        public bool RequiresRegeneration(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            NativeCombatBoundaryExecutionRequest r) => true;
        public NativeCreatureRegenerationBasis? LoadRegeneration(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            NativeCombatBoundaryExecutionRequest r) => Basis;
        public bool AuthorizesRegenerationDecision(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            NativeCombatBoundaryExecutionRequest r, NativeCreatureRegenerationProfile profile,
            NativeCreatureRegenerationDecision d) => Allow && d.Suppressed == Suppressed;
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d, NativeTurnBoundaryCommand c) => true;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeReadyState r, NativeCombatActivityState a, NativeReadyCommand c) => true;
        public bool Authorizes(NativeDelayState d, NativeCombatActivityState a, NativeDelayCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeHealthState s, NativeHealthCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState s, NativeCombatRecoveryRequest r, NativeHealthResult result) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r, NativeCombatBoundaryExecutionPlan p) =>
            Atomic && p.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
    }

    [Fact]
    public void GovernedRegenerationUsesOrdinaryHealthAndActualLogicalBoundaryWithoutRefreshingResources()
    {
        var request = Request(definition: "monster.native-test-regeneration");
        var scope = FoundationScope(request);
        const string id = "creature-advancement.regeneration-fixture";
        NativeCreatureAdvancementEvidence Evidence(int level) =>
            new(scope, NativeCreatureFoundationEstablishment.Ordinary, request,
                [new(id, "development", Milestone: new(id, request.OccurrenceId, scope.StateRevision, level))], []);
        var earlyEvidence = Evidence(1);
        var lateEvidence = Evidence(2);
        var early = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(earlyEvidence)).Creature!;
        var late = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(lateEvidence)).Creature!;
        Assert.Empty(early.Regeneration!);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, Assert.Single(early.CapabilityStates!).Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, Assert.Single(early.CapabilityStates!).Availability);
        Assert.Equal(5, Assert.Single(late.Regeneration!).Amount);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 8, new("temp", 2), false, false,
            late.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, scope.StateRevision, health,
            late.Resources.Select(r => r with { Current = 0 }).ToArray(), lateEvidence);
        var actor = request.OccurrenceId;
        var activity = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        var ready = NativeReadyResolution.Initialize("encounter", actor).State!;
        var delay = NativeDelayResolution.Initialize("encounter", actor).State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 0, 0, [], [], []);
        var current = new NativeCombatBoundaryExecutionState(activity, ready, delay, events, magic);
        var basis = new NativeCreatureRegenerationBasis(actor, individual, late,
            [new("creature-state", actor, scope.StateRevision, scope.StateRevision)]);
        var owner = new RegenerationOwner(basis);
        var start = new NativeEffectBoundary(actor, "turn", NativeEffectBoundaryPhase.Start);
        var boundary = new NativeTurnBoundaryCommand("start", "encounter", "initiative", start, 6,
            activity.Revision, ready.Revision, delay.Revision, []);
        var decision = new NativeCreatureRegenerationDecision("renewal", "regen");
        var command = new NativeCombatBoundaryExecutionRequest(catalog.RulesetId, catalog.Fingerprint,
            NativeDelayInitiativeMode.Standard, "schedule", 2, events.Revision, "effects", 3, magic.Revision, boundary,
            Regeneration: new("turn", health.Revision, [decision]));
        NativeCombatBoundaryExecutionPlan Plan(NativeCombatBoundaryExecutionRequest r) =>
            NativeCombatBoundaryExecution.Plan(catalog, current, 2, 3, r, owner);
        var result = Plan(command);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(11, result.RegeneratedHealth!.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, result.RegeneratedHealth.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(result.RegeneratedHealth.HitDice).Remaining);
        Assert.Equal(0, Assert.Single(individual.Resources).Current);
        Assert.Equal(3, Assert.Single(result.RegenerationOutcomes!).HitPointsRestored);
        Assert.True(result.Boundary!.Activity!.Budget.OnTurn);
        Assert.Contains("regen", result.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("health", actor, 3, 4), result.Envelope.Revisions);
        Assert.Contains(Assert.Single(basis.ReadRevisions), result.Envelope.Revisions);
        Assert.Equal("regeneration-evidence-required", Plan(command with { Regeneration = null }).Status);
        Assert.Equal("stale-revision", Plan(command with { Regeneration = command.Regeneration! with { ExpectedHealthRevision = 2 } }).Status);
        Assert.Equal("regeneration-evidence-required", Plan(command with { Regeneration = command.Regeneration! with { Decisions = [] } }).Status);
        owner.Suppressed = true;
        Assert.Equal("unauthorized", Plan(command).Status);
        var suppressed = Plan(command with { Regeneration = command.Regeneration! with { Decisions = [decision with { Suppressed = true }] } });
        Assert.Equal("ready-for-owner-commit", suppressed.Status);
        Assert.Null(suppressed.RegeneratedHealth);
        Assert.Equal("suppressed", Assert.Single(suppressed.RegenerationOutcomes!).Status);
        owner.Suppressed = false;
        owner.Basis = basis with { Individual = individual with { Advancement = earlyEvidence }, Creature = early };
        Assert.Equal("regeneration-evidence-required", Plan(command).Status);
        var withheld = Plan(command with { Regeneration = command.Regeneration! with { Decisions = [] } });
        Assert.Equal("ready-for-owner-commit", withheld.Status);
        Assert.Null(withheld.RegeneratedHealth);
        owner.Basis = basis with { Individual = individual with { Health = health with { CurrentHitPoints = 0 } } };
        Assert.Equal("regeneration-evidence-required", Plan(command).Status);
        Assert.Null(Plan(command with { Regeneration = command.Regeneration! with { Decisions = [] } }).RegeneratedHealth);
        owner.Basis = basis;
        owner.Claimed.Add("regen");
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        owner.Claimed.Clear();
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan(command).Status);
        Assert.Equal(8, health.CurrentHitPoints);
        Assert.False(current.Activity.Budget.OnTurn);
    }

    [Theory]
    [InlineData(NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeDelayInitiativeMode.Block)]
    public void GovernedRegenerationReceivesOriginalDelayBoundaryOnce(NativeDelayInitiativeMode mode)
    {
        var input = Request(definition: "monster.native-test-regeneration");
        var scope = FoundationScope(input);
        const string id = "creature-advancement.regeneration-fixture";
        var advancement = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            input, [new(id, "development", Milestone: new(id, input.OccurrenceId, scope.StateRevision, 2))], []);
        var creature = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(advancement)).Creature!;
        var health = new NativeHealthState(input.OccurrenceId, 3, 11, 2, new("temp", 2), false, false,
            creature.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(input, scope.StateRevision, health,
            creature.Resources.Select(p => p with { Current = 0 }).ToArray(), advancement);
        var actor = input.OccurrenceId;
        var basis = new NativeCreatureRegenerationBasis(actor, individual, creature,
            [new("creature-state", actor, scope.StateRevision, scope.StateRevision)]);
        var owner = new RegenerationOwner(basis);
        var activity = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        var ready = NativeReadyResolution.Initialize("encounter", actor).State!;
        var delay = NativeDelayResolution.Initialize("encounter", actor).State!;
        var declaration = new NativeDelayDeclaration(mode,
            new("p1", "original", 2, 1, mode == NativeDelayInitiativeMode.Block ? "group" : null),
            new("p2", "destination", 2, 3, mode == NativeDelayInitiativeMode.Block ? "group" : null));
        var declared = NativeDelayResolution.Plan(delay, activity,
            new("delay", delay.Revision, activity.Revision, NativeDelayOperation.Declare, declaration), owner);
        Assert.Equal("resolved", declared.Status);
        delay = declared.State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 0, 0, [], [], []);
        var current = new NativeCombatBoundaryExecutionState(activity, ready, delay, events, magic);
        long schedule = 2, effects = 3;
        NativeCombatBoundaryExecutionRequest Command(string turn, NativeEffectBoundaryPhase phase, NativeDelayOperation op,
            string receipt, IReadOnlyList<NativeCreatureRegenerationDecision> decisions) =>
            new(catalog.RulesetId, catalog.Fingerprint, mode, "schedule", schedule, current.Events.Revision, "effects",
                effects, current.Magic.Revision,
                new(receipt, "encounter", "initiative", new(actor, turn, phase), 6,
                    current.Activity.Revision, current.Ready.Revision, current.Delay.Revision, [], op),
                Regeneration: new(turn, owner.Basis.Individual.Health.Revision, decisions));
        NativeCombatBoundaryExecutionPlan Plan(NativeCombatBoundaryExecutionRequest command) =>
            NativeCombatBoundaryExecution.Plan(catalog, current, schedule, effects, command, owner);
        void Receive(NativeCombatBoundaryExecutionPlan plan)
        {
            Assert.True(plan.Status == "ready-for-owner-commit", plan.Status + ": " + plan.Reason);
            foreach (var receipt in plan.Envelope!.NewReceiptIds) Assert.True(owner.Claimed.Add(receipt));
            current = new(plan.Boundary!.Activity!, plan.Boundary.Ready!, plan.Boundary.Delay!, current.Events, plan.Magic!);
            schedule = plan.Envelope.Revisions.Single(r => r.Domain == "schedule").CandidateRevision;
            effects = plan.Envelope.Revisions.Single(r => r.Domain == "timed-effects").CandidateRevision;
            if (plan.RegeneratedHealth is { } next)
                owner.Basis = owner.Basis with { Individual = owner.Basis.Individual with { Health = next } };
        }
        var original = Command("original", NativeEffectBoundaryPhase.Start, NativeDelayOperation.OriginalStart,
            "original-start", [new("renewal", "regen-original")]);
        owner.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan(original).Status);
        owner.Atomic = true;
        var first = Plan(original);
        Receive(first);
        Assert.Equal(7, owner.Basis.Individual.Health.CurrentHitPoints);
        Assert.Equal(5, Assert.Single(first.RegenerationOutcomes!).HitPointsRestored);
        Assert.False(current.Activity.Budget.OnTurn);
        Assert.Contains("regen-original", owner.Claimed);
        Assert.NotEqual("ready-for-owner-commit", Plan(original).Status);
        var originalEnd = Plan(Command("original", NativeEffectBoundaryPhase.End, NativeDelayOperation.OriginalEnd,
            "original-end", []));
        Receive(originalEnd);
        Assert.Null(originalEnd.RegeneratedHealth);
        var destination = Command("destination", NativeEffectBoundaryPhase.Start, NativeDelayOperation.DestinationStart,
            "destination-start", []);
        Assert.Equal("regeneration-evidence-required", Plan(destination with { Regeneration = destination.Regeneration! with
        { Decisions = [new("renewal", "regen-duplicate")] } }).Status);
        var destStart = Plan(destination);
        Receive(destStart);
        Assert.Null(destStart.RegeneratedHealth);
        Assert.True(current.Activity.Budget.OnTurn);
        var destEnd = Plan(Command("destination", NativeEffectBoundaryPhase.End, NativeDelayOperation.DestinationEnd,
            "destination-end", []));
        Receive(destEnd);
        Assert.Null(destEnd.RegeneratedHealth);
        Assert.True(current.Delay.Occurrence!.DestinationEnded);
        Assert.Equal(7, owner.Basis.Individual.Health.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, owner.Basis.Individual.Health.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(owner.Basis.Individual.Health.HitDice).Remaining);
        Assert.Equal(0, Assert.Single(owner.Basis.Individual.Resources).Current);
        Assert.DoesNotContain("regen-duplicate", owner.Claimed);
    }

    private sealed class RegenerationEncounterOwner(NativeCompanionEncounterEvidence<NativeCompanionOwnerBoundaryInput> evidence)
        : INativeCompanionEncounterOwner<NativeCompanionOwnerBoundaryInput>
    {
        public NativeCompanionEncounterEvidence<NativeCompanionOwnerBoundaryInput>? Load(NativeCompanionEncounterScope scope) =>
            scope == evidence.Scope ? evidence : null;
    }

    [Fact]
    public void MaintainedRegenerationComposesCanonicalRosterAndBoundaryDependenciesOnce()
    {
        var input = Request(definition: "monster.native-test-regeneration");
        var scope = FoundationScope(input);
        const string id = "creature-advancement.regeneration-fixture";
        var advancement = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            input, [new(id, "development", Milestone: new(id, input.OccurrenceId, scope.StateRevision, 2))], []);
        var character = Guid.NewGuid();
        var characterId = character.ToString("D");
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.f.access", "class.f", "track-f", 1);
        var acquisition = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        NativeVerifiedRecipientAcquisitionProjection[] tracks = [
            new(character, 4, catalog.RulesetId, catalog.Fingerprint, identity.SourceId, identity.ClassOccurrenceId, 1, [acquisition]) ];
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(character, [acquisition]));
        var relationship = new NativeCompanionRelationship(characterId, "bond", input.DefinitionId, input.OccurrenceId,
            NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, [invocation.OccurrenceId]);
        var roster = new NativeCompanionRelationshipState(characterId, 1, [relationship]);
        var projected = NativeCompanionRecipientBinding.ProjectRoster(catalog, character, 4, roster, [input], tracks, [],
            advancements: [advancement]);
        Assert.Equal("partial", projected.Status);
        var creature = projected.Creatures![input.OccurrenceId];
        var health = new NativeHealthState(input.OccurrenceId, 3, 11, 2, new("temp", 2), false, false,
            creature.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(input, scope.StateRevision, health,
            creature.Resources.Select(p => p with { Current = 0 }).ToArray(), advancement);
        const string actor = "companion-actor";
        var companion = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        var controller = NativeCombatActivityResolution.Initialize("encounter", "owner-actor", NativeActionBudgetExperiment.Independent).State!;
        var ready = NativeReadyResolution.Initialize("encounter", actor).State!;
        var delay = NativeDelayResolution.Initialize("encounter", actor).State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 0, 0, [], [], []);
        var actorState = new NativeCombatBoundaryExecutionState(companion, ready, delay, events, magic);
        var command = new NativeCompanionCommandExecutionState(roster, [], controller, companion, events, "schedule", 2,
            NativeDelayInitiativeMode.Standard, NativeCompanionRecipientBinding.Facts(creature), [invocation], [],
            new("encounter", "schedule", 2, NativeDelayInitiativeMode.Standard, "block", [actor],
                controller.ActorId, actor, controller.ActorId, 12, 12, null, null, "bond", input.OccurrenceId));
        var current = new NativeCompanionCooperativeSkillState(command, character, 4, tracks, input,
            scope.StateRevision, 3, Advancement: advancement);
        var read = new NativeCombatExecutionRevision("creature-state", input.OccurrenceId, scope.StateRevision, scope.StateRevision);
        var characterRead = new NativeCombatExecutionRevision("character", characterId, 4, 4);
        var basis = new NativeCreatureRegenerationBasis(actor, individual, creature, [read, characterRead]);
        var authority = new RegenerationOwner(basis);
        var start = new NativeTurnBoundaryCommand("start", "encounter", "initiative",
            new(actor, "turn", NativeEffectBoundaryPhase.Start), 6, companion.Revision, ready.Revision, delay.Revision, []);
        var request = new NativeCompanionBoundaryRequest("bond", 1, controller.Revision,
            new(catalog.RulesetId, catalog.Fingerprint, NativeDelayInitiativeMode.Standard, "schedule", 2, events.Revision,
                "effects", 3, magic.Revision, start, Regeneration: new("turn", health.Revision, [new("renewal", "regen")])));
        var commandScope = new NativeCompanionCommandExecutionScope(catalog.RulesetId, catalog.Fingerprint, "bond", 1,
            controller.Revision, companion.Revision, 2, NativeDelayInitiativeMode.Standard);
        var selector = new NativeCompanionEncounterScope(scope.OwnerId, character, commandScope, "encounter", input.OccurrenceId,
            4, scope.StateRevision, 3, events.Revision, start.EventId, NativeCompanionEncounterOperation.Boundary);
        var owner = new RegenerationEncounterOwner(new(selector, current, new(actorState, request)));
        NativeCompanionBoundaryPlan Plan() => NativeCompanionEncounterReceiving.Boundary(catalog, selector, owner, authority);
        authority.Basis = basis with { ReadRevisions = [read, characterRead with { ExpectedRevision = 3, CandidateRevision = 3 }] };
        Assert.Equal("stale-revision", Plan().Status);
        authority.Basis = basis;
        authority.Atomic = false;
        Assert.Equal("owner-transaction-unavailable", Plan().Status);
        authority.Atomic = true;
        var result = Plan();
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(7, result.Boundary!.RegeneratedHealth!.CurrentHitPoints);
        Assert.Equal(read, Assert.Single(result.Envelope!.Revisions, r => r.Domain == "creature-state"));
        Assert.Equal(characterRead, Assert.Single(result.Envelope.Revisions, r => r.Domain == "character"));
        Assert.Equal(result.Envelope.Revisions.Count,
            result.Envelope.Revisions.Select(r => (r.Domain, r.OwnerId)).Distinct().Count());
        Assert.Contains("regen", result.Envelope.NewReceiptIds);
        Assert.Equal(health.TemporaryHitPoints, result.Boundary.RegeneratedHealth.TemporaryHitPoints);
        Assert.Equal(2, individual.Health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(individual.Resources).Current);
    }

    private sealed class ConditionRiderOwner(NativeCreatureConditionRiderBasis basis, bool receive = true)
        : NativeConditionOccurrenceResolutionTests.ExecutionAuthority(receive: receive),
          INativeCreatureConditionRiderAuthority, INativeContextualAttackAuthority,
          INativeProjectedCombatAttackAuthority, INativeGroupedCombatDamageAuthority
    {
        internal NativeCreatureConditionRiderBasis Basis = basis;
        internal bool AllowRider = true;
        public bool RequiresCreatureRiders(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
            NativeCombatHealthExecutionRequest request) => true;
        public NativeCreatureConditionRiderBasis? LoadCreatureRiderBasis(NativeCatalogSnapshot catalog,
            NativeCombatHealthExecutionState current, NativeCombatHealthExecutionRequest request) => Basis;
        public bool AuthorizesRiderDecision(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
            NativeCombatHealthExecutionRequest request, NativeCreatureAttackConditionRider rider,
            NativeCreatureConditionRiderDecision decision) => AllowRider;
        public bool AuthorizesProfile(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest attack,
            NativeContextualAttackProfile profile) =>
            Basis.Creature.NaturalAttackProfiles?.SingleOrDefault(p => p.ProfileId == profile.ProfileOccurrenceId)?.Matches(profile) == true;
        public bool AuthorizesProjectedProgression(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request,
            NativeProjectedAttackProgression progression) => progression.IndividualOccurrenceId == Basis.Creature.OccurrenceId;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => true;
    }

    [Fact]
    public void SaveDependentConditionRiderReceivesExactRootAndHealthInOneExistingTransaction()
    {
        var request = Request(definition: "monster.native-test-condition-rider") with { VerifiedFunctionalAnatomyIds = ["jaw"] };
        var scope = FoundationScope(request);
        const string id = "creature-advancement.condition-rider-fixture";
        NativeCreatureAdvancementReadResult Read(int level) =>
            Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
                [new(id, "condition-development", Milestone: new(id, request.OccurrenceId, scope.StateRevision, level))]);
        var early = Read(1).Creature!;
        var late = Read(2).Creature!;
        Assert.Empty(early.AttackConditionRiders!);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, Assert.Single(early.CapabilityStates!).Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, Assert.Single(early.CapabilityStates!).Availability);
        Assert.Equal(15, Assert.Single(late.AttackConditionRiders!).SaveDc);
        var resolved = Assert.Single(late.NaturalAttackProfiles!);
        var profile = new NativeContextualAttackProfile("encounter", "attack", request.OccurrenceId, "target",
            "bite-source", "bite", NativeContextualAttackKind.Natural, "strength", 5,
            resolved.DamageDice, ReachFeet: 5, FunctionalAnatomyOccurrenceIds: ["jaw-instance"]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", request.OccurrenceId, "target",
            "bite-source", catalog.RulesetId, catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new("owner-projected", null, NativeCombatAttackSourceKind.Natural, 2, 0,
                ProjectedProgression: new(request.OccurrenceId, 3, 2)), 15, null,
            NativeDefenseProfile.Normal, new Dictionary<string, int>(), ContextualProfile: profile);
        var health = new NativeHealthState("target", 3, 30, 20, new("temp", 2), false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 0, 0, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var grapples = new NativeGrappleState("encounter", 0, []);
        var events = new NativeCombatEventState("encounter", 4,
            [new(new("attack", request.OccurrenceId, "bite-source", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        var activities = new[] { request.OccurrenceId, "target" }.Select(actor =>
            NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!).ToArray();
        var current = new NativeCombatHealthExecutionState(health, magic, conditions, grapples, events, activities);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "bite-source", "target", "target",
            3, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, 5,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DamageGroups: [new("piercing", [5])], ContextualProfileRolls: [[3]]);
        var save = new NativeVerifiedSavingThrowRequest("encounter", "rider-save", "target", "rider-event",
            catalog.RulesetId, catalog.Fingerprint, "fortitude", 15,
            new("constitution", 1, 0, ExtendedSaveModifier: 0), 9, null, false, []);
        var decision = new NativeCreatureConditionRiderDecision("venom-condition", "rider-event", save);
        var root = new NativeConditionOccurrence("target", "condition.rider-fixture", decision.EventId);
        var consequence = new NativeConditionRelationshipRequest(
            new(new("condition-event", "encounter", 0, [new(root, true)]), "magic", 0, []), 0, []);
        var command = new NativeCombatHealthExecutionRequest(
            new("checkpoint", 4, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            "magic", 0, 0, 0, Damage: new(damage, "magic", 0, []), Consequences: consequence,
            CreatureRiders: new("attack", [decision]));
        var basis = new NativeCreatureConditionRiderBasis("attack", late,
            [new("creature-state", request.OccurrenceId, scope.StateRevision, scope.StateRevision)]);
        var owner = new ConditionRiderOwner(basis);
        NativeCombatHealthExecutionPlan Plan(NativeCombatHealthExecutionRequest r, ConditionRiderOwner? verifier = null) =>
            NativeCombatHealthExecution.Plan(catalog, current, r, verifier ?? owner);
        var plan = Plan(command);
        Assert.True(plan.Status == "ready-for-owner-commit", plan.Status + ": " + plan.Reason);
        Assert.Equal(17, plan.Health!.CurrentHitPoints);
        Assert.Contains(root, plan.Conditions!.Snapshot!.Roots);
        var outcome = Assert.Single(plan.CreatureRiderOutcomes!);
        Assert.Equal("applied", outcome.Status);
        Assert.Equal(2, outcome.DurationRounds);
        Assert.Equal(false, outcome.Save!.Succeeded);
        Assert.Contains(decision.EventId, plan.Envelope!.NewReceiptIds);
        Assert.Contains(save.EventId, plan.Envelope.NewReceiptIds);
        Assert.Contains(Assert.Single(basis.ReadRevisions), plan.Envelope.Revisions);
        Assert.Equal("creature-rider-evidence-required", Plan(command with { CreatureRiders = null }).Status);
        Assert.Equal("adjudication-required", Plan(command with { Consequences = null }).Status);
        Assert.Equal("creature-rider-evidence-required", Plan(command with
        { CreatureRiders = new("attack", [decision with { Save = save with { Dc = 12 } }]) }).Status);
        var saved = Plan(command with { Consequences = null,
            CreatureRiders = new("attack", [decision with { Save = save with { FirstDie = 16 } }]) });
        Assert.Equal("ready-for-owner-commit", saved.Status);
        Assert.Equal("saved", Assert.Single(saved.CreatureRiderOutcomes!).Status);
        Assert.Null(saved.Conditions);
        var suppressed = Plan(command with { Consequences = null,
            CreatureRiders = new("attack", [decision with { Save = null, Suppressed = true }]) });
        Assert.Equal("ready-for-owner-commit", suppressed.Status);
        Assert.Equal("suppressed", Assert.Single(suppressed.CreatureRiderOutcomes!).Status);
        owner.AllowRider = false;
        Assert.Equal("unauthorized", Plan(command).Status);
        owner.AllowRider = true;
        owner.Basis = basis with { Creature = early };
        Assert.Equal("creature-rider-evidence-required", Plan(command).Status);
        var withheld = Plan(command with { Consequences = null, CreatureRiders = new("attack", []) });
        Assert.Equal("ready-for-owner-commit", withheld.Status);
        Assert.Empty(withheld.CreatureRiderOutcomes!);
        Assert.Equal("owner-transaction-unavailable", Plan(command, new ConditionRiderOwner(basis, receive: false)).Status);
        Assert.Equal(20, health.CurrentHitPoints);
        Assert.Empty(conditions.Roots);
    }

    private sealed class OriginatingRiderDamageOwner(NativeEffectiveCreatureProjection effective) :
        INativeGroupedCombatDamageAuthority, INativeContextualAttackAuthority, INativeProjectedCombatAttackAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => true;
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health, NativeVerifiedDamageRequest request) => true;
        public bool AuthorizesProfile(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest attack,
            NativeContextualAttackProfile profile) =>
            effective.NaturalAttackProfiles?.SingleOrDefault(p => p.ProfileId == profile.ProfileOccurrenceId)?.Matches(profile) == true;
        public bool AuthorizesProjectedProgression(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request,
            NativeProjectedAttackProgression progression) => progression.IndividualOccurrenceId == effective.OccurrenceId &&
            progression.BaseAttackBonus == effective.Values["combat.base-attack-bonus"].Value &&
            progression.ProficiencyModifier == effective.Values["proficiency.bonus"].Value;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) =>
            request.Attack?.ContextualProfile?.DamageDice.Count ==
                request.DamageGroups?.Sum(g => g.Contributions.Count); // no additional sources in this fixture
    }

    [Fact]
    public void OriginatingDamageRidersGovernOrdinaryAndCriticalProfileThroughExistingReceivers()
    {
        var request = Request(definition: "monster.native-test-rider") with { VerifiedFunctionalAnatomyIds = ["jaw"] };
        var scope = FoundationScope(request);
        const string id = "creature-advancement.rider-fixture";
        NativeCreatureAdvancementSource Source(string definition, int level) =>
            new(definition, definition, Milestone: new(definition, request.OccurrenceId, scope.StateRevision, level));
        NativeCreatureAdvancementReadResult Read(params NativeCreatureAdvancementSource[] sources) =>
            Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary, sources);
        var ordinary = projector.ProjectEffective(request);
        Assert.Equal(new NativeContextualDamageDice("poison", 1, 4), Assert.Single(Assert.Single(ordinary.AttackDamageRiders!).DamageDice));
        var early = Read(Source(id, 1)).Creature!;
        var late = Read(Source(id, 2)).Creature!;
        Assert.Empty(early.AttackDamageRiders!);
        Assert.Single(Assert.Single(early.NaturalAttackProfiles!).DamageDice);
        var rider = Assert.Single(late.AttackDamageRiders!);
        Assert.Equal(new NativeContextualDamageDice("poison", 2, 6), Assert.Single(rider.DamageDice));
        var resolved = Assert.Single(late.NaturalAttackProfiles!);
        Assert.Equal(2, resolved.DamageDice.Count);
        Assert.Equal(new NativeContextualDamageDice("piercing", 1, 4, 2), resolved.DamageDice[0]);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, Assert.Single(early.CapabilityStates!).Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, Assert.Single(early.CapabilityStates!).Availability);
        Assert.Equal(NativeCreatureCapabilityAvailability.Available, Assert.Single(late.CapabilityStates!).Availability);
        var parentClosed = Read(Source(id, 3)).Creature!;
        Assert.Empty(parentClosed.AttackDamageRiders!);
        Assert.Null(parentClosed.NaturalAttackProfiles);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable,
            Assert.Single(parentClosed.CapabilityStates!, s => s.Kind == NativeCreatureCapabilityKind.AttackDamageRider).Availability);
        Assert.Equal("unresolved", Read(Source(id, 2), Source("creature-advancement.rider-conflict", 1)).Status);
        var profile = new NativeContextualAttackProfile("encounter", "attack", request.OccurrenceId, "target",
            "bite-source", "bite", NativeContextualAttackKind.Natural, "strength", 5,
            resolved.DamageDice, ReachFeet: 5, FunctionalAnatomyOccurrenceIds: ["jaw-instance"]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", request.OccurrenceId, "target",
            "bite-source", catalog.RulesetId, catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new("owner-projected", null, NativeCombatAttackSourceKind.Natural, 2, 0,
                ProjectedProgression: new(request.OccurrenceId, 3, 2)),
            15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>(), ContextualProfile: profile);
        var health = new NativeHealthState("target", 3, 30, 20, new("temp", 2), false, false, []);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "bite-source", "target", "target",
            3, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, 12,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DamageGroups: [new("piercing", [5]), new("poison", [7])], ContextualProfileRolls: [[3], [3, 4]]);
        var owner = new OriginatingRiderDamageOwner(late);
        var actual = NativeVerifiedCombatDamage.Plan(catalog, health, damage, owner);
        Assert.Equal("resolved", actual.Status);
        Assert.Equal(12, actual.Mitigation!.FinalDamage);
        Assert.Equal(10, actual.Health!.State!.CurrentHitPoints);
        Assert.Equal("unauthorized", NativeVerifiedCombatDamage.Plan(catalog, health, damage, new OriginatingRiderDamageOwner(early)).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatDamage.Plan(catalog, health, damage with
        { IncomingDamage = 5, DamageGroups = [new("piercing", [5])], ContextualProfileRolls = [[3]] }, owner).Status);
        var critical = new NativeTypedCriticalDamage(1, [
            new("piercing", [new(1, 4, [])], 2, []), new("poison", [new(2, 6, [])], 0, [])]);
        Assert.True(NativeContextualAttackProfiles.MatchesCriticalDamage(profile, critical));
        Assert.False(NativeContextualAttackProfiles.MatchesCriticalDamage(profile, critical with { Groups = [critical.Groups[0]] }));
        Assert.Equal(20, health.CurrentHitPoints);
    }

    [Fact]
    public void InnateSpellAvailabilityGovernsActualCastingAndRetainsDistinctGrantIdentity()
    {
        var request = Request(definition: "monster.native-test-winged");
        var scope = FoundationScope(request);
        const string id = "creature-advancement.innate-magic";
        NativeCreatureAdvancementEvidence Evidence(int level) =>
            new(scope, NativeCreatureFoundationEstablishment.Ordinary, request,
                [new(id, "magic-development", Milestone: new(id, request.OccurrenceId, scope.StateRevision, level))], []);
        var ordinary = projector.ProjectEffective(request);
        var original = Assert.Single(ordinary.RecipientSpellAccess!);
        var early = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(Evidence(1))).Creature!;
        var late = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(Evidence(2))).Creature!;
        Assert.Null(early.RecipientSpellAccess);
        var state = Assert.Single(early.CapabilityStates!);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, state.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, state.Availability);
        var grant = Assert.Single(late.RecipientSpellAccess!);
        Assert.Equal(original.Scope.GrantId, grant.Scope.GrantId);
        Assert.Equal(request.DefinitionId, grant.Scope.SourceId);
        Assert.Equal("inherent-cantrip", grant.InnateCapabilityId);
        Assert.Equal("eligible", grant.Access.Status);
        Assert.False(grant.Access.Executable);
        Assert.Empty(late.Resources);
        var cast = new NativeCastingRequest(new(request.OccurrenceId, "cast-innate", catalog.RulesetId, catalog.Fingerprint,
            grant.Scope.GrantId, grant.Scope.OccurrenceId, "spell.fixture", "base", NativeCastingMethod.Component,
            0, 0, request.OccurrenceId, null, NativeCastingPaymentRoute.AtWill), 7, NativeCastingPhase.Initiate);
        var authority = new TestRecipientCastingAuthority(grant.Scope);
        NativeCastingTransition Plan(NativeCastingRequest r) => NativeCastingLifecycle.Resolve(catalog, r, authority);
        Assert.Equal("unauthorized", Plan(cast).Status);
        authority.CreatureSpellBasis = new(6, late);
        Assert.Equal("unauthorized", Plan(cast).Status);
        authority.CreatureSpellBasis = new(7, early);
        Assert.Equal("unauthorized", Plan(cast).Status);
        authority.CreatureSpellBasis = new(7, late);
        authority.AllowAction = false;
        Assert.Equal("ineligible", Plan(cast).Status);
        authority.AllowAction = true;
        var started = Plan(cast);
        Assert.Equal("resolved", started.Status);
        Assert.False(started.Committed);
        authority.Prior = started.NextEvent;
        var completion = cast with { ExpectedRevision = 8, Phase = NativeCastingPhase.Complete };
        authority.CreatureSpellBasis = new(8, early);
        Assert.Equal("unauthorized", Plan(completion).Status);
        authority.CreatureSpellBasis = new(8, late);
        var completed = Plan(completion);
        Assert.Equal("resolved", completed.Status);
        Assert.NotNull(completed.CompletionHandoff);
        Assert.Null(completed.CompletionPayment);
        // The existing casting and effect owners still receive the handoff.
        Assert.False(completed.Committed);
    }

    [Fact]
    public void GovernedDamageDefensesReceiveThroughOrdinaryTypedDamageAndHealth()
    {
        var request = Request();
        var scope = FoundationScope(request);
        const string id = "creature-advancement.defense-capabilities";
        NativeCreatureAdvancementEvidence Evidence(int level) =>
            new(scope, NativeCreatureFoundationEstablishment.Ordinary, request,
                [new(id, "defenses", Milestone: new(id, request.OccurrenceId, scope.StateRevision, level))], []);
        var low = Evidence(1);
        var high = Evidence(2);
        var first = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementAuthority(low)).Creature!;
        Assert.Equal(25, Assert.Single(first.DamageDefenses!, d => d.Id == "fire-resistance").Amount);
        Assert.Equal(2, first.DamageDefenses!.Count);
        var immunity = Assert.Single(first.CapabilityStates!, c => c.TargetId == "cold-immunity");
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, immunity.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, immunity.Availability);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 10, new("temp", 2), false, false,
            first.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, scope.StateRevision, health,
            first.Resources.Select(r => r with { Current = 1 }).ToArray(), low);
        var damageScope = new NativeCreatureDamageTargetScope(scope);
        var owner = new CreatureDamageOwner(new(damageScope, individual));
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "source", request.OccurrenceId,
            health.OwnerId, health.Revision, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Other, 16,
            DamageGroups: [new("fire", [8]), new("cold", [4]), new("piercing", [4])],
            CreatureDefenseTarget: damageScope);
        NativeVerifiedDamagePlan Plan(NativeVerifiedDamageRequest r) =>
            NativeVerifiedCombatDamage.Plan(catalog, health, r, owner);
        Assert.Equal("creature-defense-target-required", Plan(damage with { CreatureDefenseTarget = null }).Status);
        Assert.Equal("creature-defense-target-required", Plan(damage with { DamageGroups = null }).Status);
        Assert.Equal("stale-revision", Plan(damage with { CreatureDefenseTarget = new(scope with { StateRevision = scope.StateRevision + 1 }) }).Status);
        var early = Plan(damage);
        Assert.Equal("resolved", early.Status);
        Assert.Equal(13, early.Mitigation!.FinalDamage);
        Assert.Equal(6, Assert.Single(early.GroupedMitigation!.Groups!, g => g.DamageTypeId == "fire").ModifiedDamage);
        Assert.Equal(4, Assert.Single(early.GroupedMitigation.Groups!, g => g.DamageTypeId == "cold").RemainingDamage);
        Assert.Equal(scope.StateRevision, Assert.Single(early.DefenseReadRevisions!).ExpectedRevision);
        owner.Current = owner.Current with { Individual = individual with { Advancement = high } };
        var later = Plan(damage);
        Assert.Equal("resolved", later.Status);
        Assert.Equal(6, later.Mitigation!.FinalDamage); // 8 * 60% floors to 4, cold immune, piercing -2.
        Assert.Equal(6, later.Health!.State!.CurrentHitPoints);
        Assert.Null(later.Health.State.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(later.GroupedMitigation!.Groups!, g => g.DamageTypeId == "cold").RemainingDamage);
        Assert.Equal(40, Assert.Single(later.GroupedMitigation.Groups!, g => g.DamageTypeId == "fire").EffectivePercentage);
        Assert.All(later.Health.State.HitDice, d => Assert.Equal(0, d.Remaining));
        Assert.Equal(10, health.CurrentHitPoints);
        Assert.Equal("unresolved-creature-defense", Plan(damage with { DamageGroups =
            [new("fire", [8], SourceDefinedPercentage: 20), new("cold", [4]), new("piercing", [4])] }).Status);
        owner.Grouped = false;
        Assert.Equal("unauthorized", Plan(damage).Status);
        owner.Grouped = true;
        owner.Allow = false;
        Assert.Equal("unauthorized", Plan(damage).Status);
        owner.Allow = true;
        owner.Required = false;
        Assert.Equal("unauthorized", Plan(damage).Status);
    }

    [Fact]
    public void TypedCapabilityEligibilityDistinguishesPossessionAvailabilityAbsenceAndUnknown()
    {
        var request = Request();
        var scope = FoundationScope(request);
        NativeCreatureAdvancementSource Source(string id, int level) =>
            new(id, id, Milestone: new(id, request.OccurrenceId, scope.StateRevision, level));
        var gate = "creature-advancement.capability-fixture";
        var possessed = "creature-advancement.possession-eligibility";
        var available = "creature-advancement.availability-eligibility";
        var closed = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source(gate, 1), Source(possessed, 1)]);
        Assert.Equal("partial", closed.Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source(gate, 1), Source(available, 1)]).Status);
        var opened = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source(gate, 2), Source(available, 1)]);
        Assert.Equal("partial", opened.Status);
        NativeCompanionEligibilityStatus Test(NativeEffectiveCreatureProjection projection,
            NativeCreatureCapabilityKind kind, string target, NativeCreatureCapabilityRequirement requirement) =>
            NativeCompanionRelationships.Evaluate(new(CapabilityPredicates: [new(kind, target, requirement)]),
                NativeCompanionRecipientBinding.Facts(projection));
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, Test(closed.Creature!,
            NativeCreatureCapabilityKind.NaturalAttack, "bite", NativeCreatureCapabilityRequirement.Possessed));
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, Test(closed.Creature!,
            NativeCreatureCapabilityKind.NaturalAttack, "bite", NativeCreatureCapabilityRequirement.Unavailable));
        Assert.Equal(NativeCompanionEligibilityStatus.Ineligible, Test(closed.Creature!,
            NativeCreatureCapabilityKind.NaturalAttack, "bite", NativeCreatureCapabilityRequirement.Absent));
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, Test(opened.Creature!,
            NativeCreatureCapabilityKind.Movement, "fly", NativeCreatureCapabilityRequirement.Absent));
        var missingAnatomy = projector.ProjectEffective(request with { VerifiedFunctionalAnatomyIds = [] });
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, Test(missingAnatomy,
            NativeCreatureCapabilityKind.NaturalAttack, "bite", NativeCreatureCapabilityRequirement.Possessed));
        Assert.Equal(NativeCompanionEligibilityStatus.Unresolved, Test(missingAnatomy,
            NativeCreatureCapabilityKind.NaturalAttack, "bite", NativeCreatureCapabilityRequirement.Unavailable));
        var native = EstablishmentCatalog();
        var owl = new NativeCreatureProjector(native).ProjectEffective(Request(definition: "monster.owl") with
        { Fingerprint = native.Fingerprint });
        Assert.Equal(NativeCompanionEligibilityStatus.Unresolved, Test(owl,
            NativeCreatureCapabilityKind.NaturalAttack, "talons", NativeCreatureCapabilityRequirement.Absent));
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, Test(owl,
            NativeCreatureCapabilityKind.Movement, "fly", NativeCreatureCapabilityRequirement.Available));
    }

    [Fact]
    public void CapabilityProgressionWithholdsNativeOutputsWithoutRemovingPossessionOrResources()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var id = "creature-advancement.capability-fixture";
        NativeCreatureAdvancementReadResult At(int milestone, NativeEffectiveCreatureRequest? input = null) =>
            Advance(scope, input ?? request, NativeCreatureFoundationEstablishment.Ordinary,
                [new(id, "capability-binding", Milestone: new(id, request.OccurrenceId, scope.StateRevision, milestone))]);
        var original = projector.ProjectEffective(request);
        var closed = Assert.IsType<NativeEffectiveCreatureProjection>(At(1).Creature);
        Assert.Equal(3, closed.CapabilityStates!.Count);
        Assert.All(closed.CapabilityStates, s =>
        {
            Assert.Equal(NativeCreatureCapabilityPossession.Possessed, s.Possession);
            Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, s.Availability);
        });
        Assert.Empty(closed.NaturalAttackAccuracy);
        Assert.Null(closed.NaturalAttackProfiles);
        Assert.Equal(0, closed.Values["movement.walk"].Value);
        Assert.Equal(0, closed.Values["movement.walk.base"].Value);
        Assert.Empty(closed.Senses!);
        Assert.Equal(original.Resources.ToArray(), closed.Resources.ToArray());
        Assert.Equal(original.HitDice.ToArray(), closed.HitDice.ToArray());
        var opened = Assert.IsType<NativeEffectiveCreatureProjection>(At(2).Creature);
        Assert.Single(opened.NaturalAttackAccuracy);
        Assert.Single(opened.NaturalAttackProfiles!);
        Assert.Equal(40, opened.Values["movement.walk"].Value);
        Assert.Equal(60, opened.Senses!["sense.darkvision"]);
        var absent = Assert.Single(opened.CapabilityStates!, s => s.TargetId == "fly");
        Assert.Equal(NativeCreatureCapabilityPossession.Absent, absent.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, absent.Availability);
        Assert.False(opened.Values.ContainsKey("movement.fly"));
        var noAnatomy = Assert.IsType<NativeEffectiveCreatureProjection>(
            At(2, request with { VerifiedFunctionalAnatomyIds = [] }).Creature);
        var attack = Assert.Single(noAnatomy.CapabilityStates!, s => s.Kind == NativeCreatureCapabilityKind.NaturalAttack);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, attack.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unresolved, attack.Availability);
        Assert.Empty(noAnatomy.NaturalAttackAccuracy);
        Assert.Null(noAnatomy.NaturalAttackProfiles);
    }

    [Fact]
    public void CapabilityPeerAgreementRetainsProvenanceAndConflictsFailClosed()
    {
        var request = Request();
        var scope = FoundationScope(request);
        NativeCreatureAdvancementSource Source(string name, int milestone) =>
            new("creature-advancement." + name, name, Milestone: new("creature-advancement." + name,
                request.OccurrenceId, scope.StateRevision, milestone));
        var agree = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("capability-peer", 1), Source("capability-fixture", 1)]);
        Assert.Equal("partial", agree.Status);
        var bite = Assert.Single(agree.Creature!.CapabilityStates!, s => s.TargetId == "bite");
        Assert.Equal(new[] { "capability-fixture", "capability-peer" }, bite.SourceOccurrenceIds);
        var conflict = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("capability-peer", 1), Source("capability-fixture", 2)]);
        Assert.Equal("unresolved", conflict.Status);
        Assert.Null(conflict.Creature);
        var unsupported = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("capability-invalid", 1)]);
        Assert.Equal("unresolved", unsupported.Status);
        Assert.Null(unsupported.Creature);
    }

    [Fact]
    public void CapabilityEffectivenessUsesNativeDamageAndMovementComposition()
    {
        var request = Request();
        var scope = FoundationScope(request);
        NativeCreatureAdvancementSource Source(string name, int milestone) =>
            new("creature-advancement." + name, name, Milestone: new("creature-advancement." + name,
                request.OccurrenceId, scope.StateRevision, milestone));
        var first = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("effectiveness-fixture", 1)]);
        var second = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("effectiveness-fixture", 2)]);
        Assert.Equal("partial", first.Status);
        Assert.Equal("partial", second.Status);
        Assert.Equal(20, first.Creature!.Values["movement.walk"].Value);
        Assert.Equal(50, second.Creature!.Values["movement.walk"].Value);
        Assert.Equal(30, first.Creature.Senses!["sense.darkvision"]);
        Assert.Equal(90, second.Creature.Senses!["sense.darkvision"]);
        Assert.Equal(new NativeContextualDamageDice("piercing", 1, 2, 2),
            Assert.Single(Assert.Single(first.Creature.NaturalAttackProfiles!).DamageDice));
        Assert.Equal(new NativeContextualDamageDice("piercing", 2, 6, 2),
            Assert.Single(Assert.Single(second.Creature.NaturalAttackProfiles!).DamageDice));
        Assert.Equal(Assert.Single(first.Creature.NaturalAttackAccuracy), Assert.Single(second.Creature.NaturalAttackAccuracy));
        var conflict = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [Source("effectiveness-fixture", 1), Source("effectiveness-peer", 1)]);
        Assert.Equal("unresolved", conflict.Status);
        var conflictingSpeed = Advance(scope, request with
        {
            Permanent = new(MovementSpeeds: new Dictionary<string, int> { ["walk"] = 25 })
        }, NativeCreatureFoundationEstablishment.Ordinary, [Source("effectiveness-fixture", 1)]);
        Assert.Equal("partial", conflictingSpeed.Status);
        Assert.Equal("unsupported", conflictingSpeed.Creature!.Values["movement.walk"].Status);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unresolved,
            Assert.Single(conflictingSpeed.Creature.CapabilityStates!, s => s.TargetId == "walk").Availability);
    }

    [Fact]
    public void CanonicalClassAdvancementUsesEarnedTrackInsteadOfCallerSelectedLevel()
    {
        var request = Request(definition: "monster.native-test-winged");
        var scope = FoundationScope(request);
        var characterId = Guid.NewGuid();
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.f.access", "class.f", "track-f", 1);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        NativeCreatureAdvancementCharacterEvidence History(int level) => new(characterId, 4,
            [new(characterId, 4, catalog.RulesetId, catalog.Fingerprint, "class.f", "track-f", level, [acquired])]);
        var source = new NativeCreatureAdvancementSource("creature-advancement.class-fixture", "binding-f",
            characterId, identity);
        var first = Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            [source], [History(1)]);
        var second = Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            [source], [History(2)]);
        Assert.Equal("partial", first.Status);
        Assert.Equal("partial", second.Status);
        Assert.Equal(1, first.Creature!.Values["hit-dice.maximum"].Value);
        Assert.Equal(2, second.Creature!.Values["hit-dice.maximum"].Value);
        Assert.Equal(4, Assert.Single(second.Creature.HitDice).Faces);
        Assert.Equal(Assert.Single(first.Creature.HitDice).OccurrenceId, Assert.Single(second.Creature.HitDice).OccurrenceId);
        Assert.Equal(12, second.Creature.Values["ability.strength.score"].Value);
        Assert.Equal(2, Assert.Single(second.Sources!).CurrentMilestone);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [source], [History(2)]).Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            [source]).Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            [source with { Milestone = new("class.f", characterId.ToString("D"), 4, 9) }], [History(2)]).Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.ProgressionGovernedCreation,
            [source, source with { OccurrenceId = "duplicate-binding" }], [History(2)]).Status);
    }

    [Fact]
    public void IndependentAdvancementKeepsOrdinaryFoundationAndUsesSharedHealthArithmetic()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var id = "creature-advancement.independent-fixture";
        var source = new NativeCreatureAdvancementSource(id, "practice-binding",
            Milestone: new(id, request.OccurrenceId, scope.StateRevision, 2));
        var result = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary, [source]);
        Assert.Equal("partial", result.Status);
        Assert.Equal(4, result.Creature!.Values["hit-dice.maximum"].Value);
        Assert.Equal(16, result.Creature.Values["ability.constitution.score"].Value);
        Assert.Equal(27, result.Creature.Values["hit-points.maximum"].Value);
        Assert.Equal(2, result.Creature.HitDice.Count);
        Assert.Contains(result.Creature.HitDice, p => p.SourceId == request.DefinitionId && p.Maximum == 2);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [source with { Milestone = source.Milestone! with { SubjectId = "another-individual" } }]).Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [source with { Milestone = source.Milestone! with { Revision = scope.StateRevision - 1 } }]).Status);
    }

    [Fact]
    public void SynchronizedMilestonesSelectAuthoredRowsAndRetainPeerProvenance()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var id = "creature-advancement.sync-fixture";
        var a = new NativeCreatureAdvancementSource(id, "sync-a", Milestone: new(id, "party-a", 12, 3));
        var b = new NativeCreatureAdvancementSource(id, "sync-b", Milestone: new(id, "party-b", 18, 4));
        var result = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary, [a, b]);
        Assert.Equal("partial", result.Status);
        Assert.Equal(18, result.Creature!.Values["ability.strength.score"].Value);
        Assert.Equal(2, result.Sources!.Count);
        Assert.All(result.Sources, s => Assert.Equal(3, s.AppliedMilestone));
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [a, b with { Milestone = b.Milestone! with { Value = 1 } }]).Status);
    }

    [Fact]
    public void FeatureAdvancementRequiresExactRestoredFeatRatherThanCatalogPresence()
    {
        var request = Request();
        var scope = FoundationScope(request);
        var id = Guid.NewGuid();
        var featScope = new NativeRecipientFeatScope(scope.OwnerId, id, 4, catalog.RulesetId, catalog.Fingerprint);
        var receipt = new NativeRecipientFeatReceipt("earned-feat", "feat.advancement-fixture", "opportunity", "source", 3);
        var nonClass = new NativeNonClassAcquisitionIdentity("feat", receipt.EventId, receipt.AcceptedRevision);
        var identity = new NativeFeatureAcquisitionIdentity(receipt.FeatId, receipt.FeatId, null, 0, NonClass: nonClass);
        var acquired = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var restored = new NativeRestoredRecipientFeats(featScope,
            [new(id, 4, catalog.RulesetId, catalog.Fingerprint, null, null, 0, [acquired], nonClass)]);
        var source = new NativeCreatureAdvancementSource("creature-advancement.feat-fixture", "feat-binding", id, identity);
        var result = Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [source], [new(id, 4, [], restored)]);
        Assert.Equal("partial", result.Status);
        Assert.Equal(15, result.Creature!.Values["ability.dexterity.score"].Value);
        Assert.Equal(13, result.Creature.Values["hit-points.maximum"].Value);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [source], [new(id, 4, [])]).Status);
        Assert.Equal("unresolved", Advance(scope, request, NativeCreatureFoundationEstablishment.Ordinary,
            [source], [new(id, 5, [], restored)]).Status);
    }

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
        var originalProfile = Assert.Single(basis.NaturalAttackProfiles!);
        var updatedProfile = Assert.Single(effective.NaturalAttackProfiles!);
        Assert.Equal("jaw", updatedProfile.FunctionalAnatomyId);
        Assert.Equal(5m, updatedProfile.ReachFeet);
        Assert.Equal(new NativeContextualDamageDice("piercing", 1, 4, 2), Assert.Single(originalProfile.DamageDice));
        Assert.Equal(new NativeContextualDamageDice("piercing", 1, 4, 5), Assert.Single(updatedProfile.DamageDice));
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

    [Theory]
    [InlineData("""{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":1}""")]
    [InlineData("""{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":1}],"reachFeet":5}""")]
    [InlineData("""{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"normalRangeFeet":5,"maximumRangeFeet":10}""")]
    public void InvalidAuthoredNaturalDamageNeverFallsBackToAccuracyOnly(string invalid)
    {
        const string original = """{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}""";
        var path = Path.Combine(root, "first-party-001", "native", "creatures.json");
        var content = File.ReadAllText(path);
        Assert.Contains(original, content);
        File.WriteAllText(path, content.Replace(original, invalid, StringComparison.Ordinal));
        var native = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var projection = new NativeCreatureProjector(native).ProjectEffective(Request() with
            { RulesetId = native.RulesetId, Fingerprint = native.Fingerprint });
        Assert.Equal("partial", projection.Status);
        Assert.Empty(projection.NaturalAttackAccuracy);
        Assert.Null(projection.NaturalAttackProfiles);
        Assert.Contains(projection.Issues, issue => issue.Code == "attack-damage-profile-unresolved");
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

    private sealed class RosterOwner(NativeCompanionRosterEvidence evidence) : INativeCompanionRosterReadAuthority
    {
        internal NativeCompanionRosterEvidence Current = evidence;
        public NativeCompanionRosterEvidence? Load(NativeCompanionRosterScope scope) =>
            scope == Current.Scope ? Current : null;
    }

    private sealed class FeatOwner(NativeRecipientFeatEvidence current) : INativeRecipientFeatAcquisitionAuthority
    {
        internal NativeRecipientFeatEvidence Current = current;
        internal bool Allow = true;
        public NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope) =>
            Current.Scope == scope ? Current : null;
        public bool AuthorizesAcquisition(NativeRecipientFeatEvidence state, NativeRecipientFeatCommand command) =>
            Allow && ReferenceEquals(state, Current) && command.SourceOccurrenceId == "earned-opportunity-source";
        internal void Receive(NativeRecipientFeatAcquisitionPlan p)
        {
            Assert.Equal("ready-for-owner-commit", p.Status);
            Assert.False(p.Committed);
            Assert.Equal(Current.Scope, p.Scope);
            var receipt = p.Receipt!;
            Current = Current with {
                Scope = Current.Scope with { CharacterRevision = receipt.AcceptedRevision },
                ActiveReceipts = Current.ActiveReceipts.Append(receipt).ToArray(),
                AcceptedEventIds = Current.AcceptedEventIds.Append(receipt.EventId).ToArray(),
                ConsumedOpportunityIds = Current.ConsumedOpportunityIds.Append(receipt.OpportunityId).ToArray()
            };
        }
    }

    [Fact]
    public void FeatAcquisitionRequiresActualOwnerOpportunityAndRestoredPersonalAndCompanionGrants()
    {
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var scope = new NativeRecipientFeatScope(owner, character, 4, catalog.RulesetId, catalog.Fingerprint);
        var authority = new FeatOwner(new(scope, [], [], []));
        NativeRecipientFeatCommand Command(string feat, string id, string opportunity) =>
            new(authority.Current.Scope, id, feat, opportunity, "earned-opportunity-source");
        NativeRecipientFeatAcquisitionPlan Plan(NativeRecipientFeatCommand c) =>
            NativeRecipientFeatAcquisition.Plan(catalog, c, authority);
        NativeRestoredRecipientFeats Restore() =>
            Assert.IsType<NativeRestoredRecipientFeats>(
                NativeRecipientFeatAcquisition.Restore(catalog, authority.Current.Scope, authority).Restored);
        var bond = Command("feat.test-bond", "bond-receipt", "first-opportunity");
        Assert.Equal("ineligible", Plan(Command("feat.test-training", "training-receipt", "second-opportunity")).Status);
        authority.Allow = false;
        Assert.Equal("unauthorized", Plan(bond).Status);
        authority.Allow = true;
        Assert.Equal("unauthorized", Plan(bond with { SourceOccurrenceId = "invented" }).Status);
        Assert.Equal("unauthorized", Plan(bond with { Scope = scope with { OwnerId = Guid.NewGuid() } }).Status);
        var candidate = Plan(bond);
        Assert.Equal("ready-for-owner-commit", candidate.Status);
        Assert.Empty(Restore().Scopes); // no entitlement from a plan
        authority.Receive(candidate);
        Assert.Equal("unauthorized", Plan(bond).Status);
        Assert.Equal("duplicate-acquisition", Plan(Command("feat.test-training", "other", "first-opportunity")).Status);
        Assert.Equal("duplicate-acquisition", Plan(Command("feat.test-bond", "other", "second-opportunity")).Status);
        var first = Restore();
        Assert.Single(first.Scopes);
        var extension = Plan(Command("feat.test-training", "training-receipt", "second-opportunity"));
        authority.Receive(extension);
        var restored = Restore();
        Assert.Equal(2, restored.Scopes.Count);
        Assert.Equal(6, restored.Scope.CharacterRevision);
        Assert.Equal(new long[] { 5, 6 }, restored.Scopes.Select(s => s.NonClass!.AcceptedRevision));
        var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12, ["constitution"] = 12,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
            [new("class.f", 1, "class-occurrence")],
            Skills: new Dictionary<string, NativeSkillTraining> { ["skill.test"] = new() });
        var characterProjector = new NativeCharacterProjector(catalog);
        Assert.Null(characterProjector.ProjectWithRestoredRecipients(primary, character, 6, restored.Scopes));
        Assert.Null(characterProjector.ProjectWithRestoredRecipients(primary, character, 6, [], restoredFeats: first));
        Assert.Null(characterProjector.ProjectWithRestoredRecipients(primary, owner, 6, [], restoredFeats: restored));
        var ordinary = characterProjector.Project(primary);
        var projected = characterProjector.ProjectWithRestoredRecipients(primary, character, 6, [], restoredFeats: restored);
        Assert.NotNull(projected);
        Assert.NotEqual("invalid", projected.Status);
        Assert.Equal(1, projected.Values["skill.test.proficient"].Value);
        Assert.Equal(0, ordinary.Values["skill.test.proficient"].Value);
        Assert.Contains(projected.RecipientFeatureAcquisitions!, a => a.Identity.FeatureId == "feat.test-training");
        // Class scope is independently restored by the existing class owner.
        // The fixture uses the exact catalog candidate identity as its saved receipt.
        var classScope = new NativeVerifiedRecipientAcquisitionProjection(character, 6,
            catalog.RulesetId, catalog.Fingerprint, "class.f", "class-occurrence", 1,
            [Assert.Single(ordinary.RecipientFeatureAcquisitions!)]);
        var mixed = characterProjector.ProjectWithRestoredRecipients(primary, character, 6,
            [classScope], restoredFeats: restored);
        Assert.NotNull(mixed);
        Assert.Equal(1, mixed.Values["skill.test.proficient"].Value);
        Assert.Equal(3, mixed.RecipientFeatureAcquisitions!.Count);
        var allScopes = new[] { classScope }.Concat(restored.Scopes).ToArray();
        var rosterScope = new NativeCompanionRosterScope(owner, character, catalog.RulesetId, catalog.Fingerprint, 6, 0);
        var rosterOwner = new RosterOwner(new(rosterScope, new(character.ToString("D"), 0, []),
            [classScope], [], [], RestoredFeats: restored));
        NativeCompanionOwnerRosterProjection ReadRoster(NativeCompanionRosterScope query) =>
            NativeCompanionRecipientBinding.ProjectOwnerLoaded(catalog, query, rosterOwner);
        var unbound = ReadRoster(rosterScope);
        Assert.Equal("unbound", unbound.Status);
        var entitlements = unbound.Projection!.Entitlements!;
        Assert.Equal(3, entitlements.Count);
        Assert.Null(unbound.Projection.Creatures);
        Assert.Equal("unauthorized", ReadRoster(rosterScope with { OwnerId = Guid.NewGuid() }).Status);
        var relationship = new NativeCompanionRelationship(character.ToString("D"), "relationship-a",
            "monster.native-test-runner", "runner-a", NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, entitlements.Select(e => e.OccurrenceId).ToArray());
        var roster = NativeCompanionRecipientBinding.Project(catalog, character, 6,
            new(character.ToString("D"), 1, [relationship]), Request(), allScopes, []);
        Assert.Equal(5, roster.Creature!.Values["skill.test.total"].Value);
        var request = Request();
        var basis = projector.ProjectEffective(request);
        var health = new NativeHealthState(request.OccurrenceId, 3, 11, 5, null, false, false,
            basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 4, health,
            basis.Resources.Select(r => r with { Current = 1 }).ToArray());
        rosterScope = rosterScope with { RelationshipRevision = 1 };
        rosterOwner.Current = new(rosterScope, new(character.ToString("D"), 1, [relationship]),
            [classScope], [], [individual], RestoredFeats: restored);
        var read = ReadRoster(rosterScope);
        Assert.Equal("partial", read.Status);
        Assert.Equal(5, read.Projection!.Creatures![request.OccurrenceId].Values["skill.test.total"].Value);
        Assert.Equal(4, read.ReadRevisions!.Count);
        Assert.All(read.ReadRevisions, rev => Assert.Equal(rev.ExpectedRevision, rev.CandidateRevision));
        var actual = rosterOwner.Current;
        rosterOwner.Current = actual with { Individuals = [] };
        Assert.Equal("invalid-recipient", ReadRoster(rosterScope).Status);
        rosterOwner.Current = actual with { Individuals = [individual with { Health = health with { MaximumHitPoints = 12 } }] };
        Assert.Equal("unresolved-individual-state", ReadRoster(rosterScope).Status);
        rosterOwner.Current = actual;
        // Historical claims survive removal. A broken prerequisite chain is
        // refused rather than silently treating missing prior access as valid.
        var saved = authority.Current;
        authority.Current = saved with { ActiveReceipts = [saved.ActiveReceipts[1]] };
        Assert.Equal("unresolved-feat-history",
            NativeRecipientFeatAcquisition.Restore(catalog, authority.Current.Scope, authority).Status);
        authority.Current = saved with { ActiveReceipts = [] };
        Assert.Equal("duplicate-acquisition", Plan(Command("feat.test-bond", "bond-receipt", "new-opportunity")).Status);
        Assert.Equal("duplicate-acquisition", Plan(Command("feat.test-bond", "new-receipt", "first-opportunity")).Status);
    }

    [Fact]
    public void IndependentlyRestoredFeatReceiptsComposeWithClassOnSameOrdinaryCreature()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        NativeVerifiedRecipientAcquisitionProjection Feat(string id, string receipt, long revision)
        {
            var source = new NativeNonClassAcquisitionIdentity("feat", receipt, revision);
            var identity = new NativeFeatureAcquisitionIdentity(id, id, null, 0, NonClass: source);
            return new(owner, 7, catalog.RulesetId, catalog.Fingerprint, null, null, 0,
                [NativeRecipientFeatureGrants.Read(catalog, identity)!], source);
        }
        var access = Feat("feat.test-bond", "receipt.bond", 2);
        var extension = Feat("feat.test-training", "receipt.training", 4);
        var classAccess = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a",
            "occurrence.a", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var classTraining = new NativeFeatureAcquisitionIdentity("class-feature.a.training", "class.a",
            "occurrence.a", 2, NativeAutomaticClassAcquisition.DecisionId, 2);
        var classScope = new NativeVerifiedRecipientAcquisitionProjection(owner, 7, catalog.RulesetId,
            catalog.Fingerprint, "class.a", "occurrence.a", 2,
            [NativeRecipientFeatureGrants.Read(catalog, classAccess)!, NativeRecipientFeatureGrants.Read(catalog, classTraining)!]);
        Assert.NotNull(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, [access]));
        Assert.Null(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, [extension]));
        Assert.Null(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, [access, access]));
        Assert.Null(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 8, [access, extension]));
        Assert.Null(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7,
            [access, Feat("feat.test-training", "receipt.early", 1)]));
        Assert.Null(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7,
            [access, Feat("feat.test-training", "receipt.bond", 4)]));
        Assert.Null(NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7,
            [access, Feat("feat.test-training", "receipt.future", 8)]));
        var scopes = new[] { extension, classScope, access };
        var canonical = NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, scopes)!;
        Assert.Equal(4, canonical.Count);
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner, canonical);
        Assert.Equal(3, entitlements.Count);
        var relationship = new NativeCompanionRelationship(ownerId, "relationship-a",
            "monster.native-test-runner", "runner-a", NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, entitlements.Select(e => e.OccurrenceId).ToArray());
        var state = new NativeCompanionRelationshipState(ownerId, 1, [relationship]);
        var result = NativeCompanionRecipientBinding.Project(catalog, owner, 7, state, Request(), scopes, []);
        Assert.Equal("partial", result.Status);
        Assert.Equal(5, result.Creature!.Values["skill.test.total"].Value);
        Assert.Equal(2, Assert.Single(result.Grants!.Contributions, g =>
            g.Recipient == "companion" && g.EffectKind == "skill-modifier").Provenance.Count);
        Assert.Contains(result.Grants.Contributions, g => g.Recipient == "character");
        Assert.Equal(3, Assert.Single(state.Maintained).InvocationOccurrenceIds.Count);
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
        Assert.Equal("invalid-acquisition-scope",
            NativeCompanionRecipientBinding.Project(catalog, owner, 8, state, Request(), [scopes[0]], []).Status);
        // This independent composition fixture represents the roster after
        // the lost invocation reference has been settled by its owner.
        var dState = state with { Maintained = [rel with
        {
            InvocationOccurrenceIds = [Assert.Single(entitlements, e => e.SourceId == "class.d").OccurrenceId]
        }] };
        var dOnly = NativeCompanionRecipientBinding.Project(catalog, owner, 8, dState, Request(), [scopes[0]], []);
        Assert.Equal(18, dOnly.Creature!.Values["ability.strength.score"].Value);
        Assert.Equal(14, dOnly.Creature.Values["ability.dexterity.score"].Value);
        Assert.Equal(4, dOnly.Creature.Values["skill.test.total"].Value);
        var duplicate = dOnly.Grants!.Contributions.First(g => g.EffectKind == "ability-addition" && g.Recipient == "companion");
        var replay = NativeCompanionRecipientBinding.Project(catalog, owner, 8, dState,
            Request() with { ApplicableRecipientOccurrenceId = "runner-a",
                Applicable = new(AbilityAdditions: new Dictionary<string,int> { ["strength"] = 2 },
                    SourceOccurrenceKeys: [duplicate.OccurrenceKey]) }, [scopes[0]], []);
        Assert.Equal("unresolved-creature", replay.Status);
        Assert.Contains(replay.Creature!.Issues, i => i.Code == "duplicate-creature-recipient-statistic");
    }

    private NativeVerifiedRecipientAcquisitionProjection EntitlementScope(Guid owner, string suffix, bool accessOnly = false)
    {
        var source = "class." + suffix;
        var occurrence = "occurrence." + suffix;
        NativeFeatureAcquisitionIdentity Id(string name, int level) =>
            new("class-feature." + suffix + "." + name, source, occurrence, level,
                NativeAutomaticClassAcquisition.DecisionId, level);
        var grants = new List<NativeRecipientFeatureAcquisition> {
            Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, Id("access", 1)))
        };
        if (!accessOnly) grants.Add(Assert.IsType<NativeRecipientFeatureAcquisition>(
            NativeRecipientFeatureGrants.Read(catalog, Id("training", 2))));
        return new(owner, 8, catalog.RulesetId, catalog.Fingerprint, source, occurrence, accessOnly ? 1 : 2, grants);
    }

    private NativeCompanionRelationship EntitlementRelationship(Guid owner,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> scopes, string individual = "runner-a") =>
        new(owner.ToString("D"), "bond", "monster.native-test-runner", individual, NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, NativeCompanionRecipientBinding.Entitlements(owner,
                NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 8, scopes)!).Select(e => e.OccurrenceId).ToArray());

    [Fact]
    public void DirectedHealthDefenseMovementResourcesAndSpellAccessUseOrdinaryProjection()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var f = EntitlementScope(owner, "f");
        var scopes = new[] { f };
        var relationship = EntitlementRelationship(owner, scopes);
        var state = new NativeCompanionRelationshipState(ownerId, 1, [relationship]);
        var projected = NativeCompanionRecipientBinding.Project(catalog, owner, 8, state, Request(), scopes, []);
        Assert.Equal("partial", projected.Status);
        var effective = projected.Creature!;
        Assert.Equal(19, effective.Values["hit-points.maximum"].Value);
        Assert.Equal(3, effective.Values["hit-dice.maximum"].Value);
        Assert.Equal(14, effective.Values["ac.normal"].Value);
        Assert.Equal(45, effective.Values["movement.walk"].Value);
        Assert.Equal(30, effective.Values["movement.fly"].Value);
        Assert.Equal(2, effective.HitDice.Count);
        var extra = Assert.Single(effective.HitDice, d => d.Maximum == 1);
        Assert.Equal(8, extra.Faces);
        var resource = Assert.Single(effective.Resources, r => r.Id == "resource.fixture.granted");
        Assert.Equal(3, resource.Maximum);
        Assert.Null(resource.Current);
        Assert.Equal(0, NativeResourceResolution.Spend(resource, 1, 1).Current);
        Assert.Equal(1, NativeResourceResolution.Recover(resource, 1, NativeRecoveryEvent.ShortRest).Current);
        var spell = Assert.Single(effective.RecipientSpellAccess!);
        Assert.Equal("eligible", spell.Access.Status);
        Assert.False(spell.Access.Executable);
        Assert.Equal("runner-a", spell.Scope.OccurrenceId);
        Assert.Equal("class-feature.f.training", spell.Scope.SourceId);
        Assert.Equal("wisdom", spell.Scope.CastingAbility);
        Assert.Single(spell.Provenance);
        Assert.Equal("ineligible", NativeSpellAccess.Evaluate(catalog, spell.Scope with { SpellIds = [] }, "spell.fixture").Status);
        // Use the actual projected grant at the existing casting owner
        // boundary. A fixture has no authored effect delivery; these are
        // staged native casting transitions, not committed spell effects.
        var casting = new TestRecipientCastingAuthority(spell.Scope);
        var cast = new NativeCastingRequest(new("runner-a", "cast-test", catalog.RulesetId, catalog.Fingerprint,
            spell.Scope.GrantId, spell.Scope.OccurrenceId, "spell.fixture", "base", NativeCastingMethod.Component,
            0, 0, "runner-a", null, NativeCastingPaymentRoute.AtWill), 1, NativeCastingPhase.Initiate);
        Assert.Equal("unauthorized", NativeCastingLifecycle.Resolve(catalog, cast with
        {
            Identity = cast.Identity with { CasterId = "runner-b" }
        }, casting).Status);
        casting.AllowAction = false;
        Assert.Equal("ineligible", NativeCastingLifecycle.Resolve(catalog, cast, casting).Status);
        casting.AllowAction = true;
        var started = NativeCastingLifecycle.Resolve(catalog, cast, casting);
        Assert.Equal("resolved", started.Status);
        Assert.False(started.Committed);
        Assert.Null(started.PaymentPreview);
        casting.Prior = started.NextEvent;
        var completed = NativeCastingLifecycle.Resolve(catalog,
            cast with { Phase = NativeCastingPhase.Complete, ExpectedRevision = 2 }, casting);
        Assert.Equal("resolved", completed.Status);
        Assert.False(completed.Committed);
        Assert.NotNull(completed.CompletionHandoff);
        Assert.Null(completed.CompletionPayment);
        Assert.Equal(spell.Scope.SourceId, completed.CompletionHandoff.Context.SourceId);
        casting.Prior = completed.NextEvent;
        Assert.Equal("conflict", NativeCastingLifecycle.Resolve(catalog,
            cast with { Phase = NativeCastingPhase.Complete, ExpectedRevision = 3 }, casting).Status);

        var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12, ["constitution"] = 12,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10 },
            [new("class.f", 2, f.ClassOccurrenceId!)], DefenseContributions: new Dictionary<string, int> { ["size"] = 0 },
            CurrentResources: new Dictionary<string, int> { ["resource.fixture.personal"] = 1 },
            HitPointGains: new Dictionary<string, int> { ["first"] = 4, ["second"] = 5 }, BaseWalkSpeed: 30);
        var character = new NativeCharacterProjector(catalog).ProjectWithRestoredRecipients(primary, owner, 8, scopes);
        Assert.NotNull(character);
        Assert.Equal(19, character.Values["hit-points.maximum"].Value);
        Assert.Equal(12, character.Values["ac.normal"].Value);
        Assert.Equal(35, character.Values["movement.walk"].Value);
        Assert.Equal(3, character.HitDieEntitlements!.Pools.Sum(p => p.Maximum));
        Assert.Equal(2, character.HitDieEntitlements.Pools.Count);
        Assert.Equal(1, Assert.Single(character.Resources, r => r.Id == "resource.fixture.personal").Current);
        Assert.Equal(ownerId, Assert.Single(character.RecipientSpellAccess!).Scope.OccurrenceId);
        Assert.Equal("eligible", Assert.Single(character.RecipientSpellAccess!).Access.Status);
        var preview = new NativeCharacterProjector(catalog).Project(primary);
        Assert.Equal(11, preview.Values["hit-points.maximum"].Value);
        Assert.Null(preview.RecipientSpellAccess);
        Assert.DoesNotContain(preview.Resources, r => r.Id == "resource.fixture.personal");

        var peers = new[] { f, EntitlementScope(owner, "g") };
        var overlap = NativeCompanionRecipientBinding.Project(catalog, owner, 8,
            state with { Maintained = [EntitlementRelationship(owner, peers)] }, Request(), peers, []);
        Assert.Equal("partial", overlap.Status);
        Assert.Equal(19, overlap.Creature!.Values["hit-points.maximum"].Value);
        Assert.Equal(3, overlap.Creature.Values["hit-dice.maximum"].Value);
        Assert.Equal("unsupported", overlap.Creature.Values["ac.normal"].Status);
        Assert.Equal("unsupported", overlap.Creature.Values["movement.walk"].Status);
        Assert.Contains(overlap.Creature.Issues, i => i.Code == "resource-entitlements-unresolved");
        Assert.Empty(overlap.Creature.Resources);
        Assert.Equal(2, overlap.Creature.RecipientSpellAccess!.Count);
        Assert.Single(overlap.Creature.RecipientSpellAccess.Select(p => p.Scope.GrantId).Distinct());
        Assert.Equal(2, Assert.Single(overlap.Grants!.Contributions, p =>
            p.Recipient == "companion" && p.EffectKind == "hit-die-pool").Provenance.Count);
        var cycle = new[] { f, EntitlementScope(owner, "h", true) };
        var unresolved = NativeCompanionRecipientBinding.Project(catalog, owner, 8,
            state with { Maintained = [EntitlementRelationship(owner, cycle)] }, Request(), cycle, []);
        Assert.Equal("unresolved-eligibility-composition", unresolved.Status);
        Assert.Null(unresolved.Creature);
        Assert.Null(unresolved.Grants);
    }

    // Test-only current scope and lifecycle evidence. Production owners
    // must load the bound projection and prove action/effect/target claims.
    private sealed class TestRecipientCastingAuthority(NativeSpellGrantScope scope) : INativeCastingAuthority
    {
        public bool AllowAction = true;
        public NativeCastingEvent? Prior;
        public NativeCreatureCastingBasis? CreatureSpellBasis;
        public NativeCastingEvidence? Load(NativeCastingRequest request)
        {
            if (request.Identity.CasterId != scope.OccurrenceId ||
                request.Identity.OccurrenceId != scope.OccurrenceId || request.Identity.GrantId != scope.GrantId)
                return null;
            return new(request, request.ExpectedRevision, scope, new(
                Action: AllowAction ? NativeCastingGate.Allowed : NativeCastingGate.Denied,
                ConditionsAndOtherRequirements: NativeCastingGate.Allowed, Target: NativeCastingGate.Allowed,
                TierAndPaymentRoute: NativeCastingGate.Allowed, Completion: NativeCastingGate.Allowed,
                EffectHandoff: NativeCastingGate.Allowed), Prior, "cast-action", null,
                ActionBudget: new("cast-action", scope.OccurrenceId, request.Identity.EventId, null, 0, "action", 1),
                ConditionIds: [], CreatureSpellBasis: CreatureSpellBasis);
        }
    }

    [Fact]
    public void BondWithEarnedEntitlementGrowthPreservesExistingHealthAndBalances()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var scopes = new[] { EntitlementScope(owner, "f") };
        var relationship = EntitlementRelationship(owner, scopes);
        var invocation = Assert.Single(relationship.InvocationOccurrenceIds);
        var request = Request();
        var basis = projector.ProjectEffective(request);
        var hp = new NativeHealthState(request.OccurrenceId, 3, 11, 4, new("temp", 2), false, false,
            [new(Assert.Single(basis.HitDice), 0)]);
        var oldResource = Assert.Single(basis.Resources) with { Current = 1 };
        var individual = new NativeCompanionIndividualEvidence(request, 5, hp, [oldResource]);
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, new(ownerId, 0, []), scopes, [], individual);
        var proposed = NativeCompanionRecipientBinding.Project(catalog, owner, 8, new(ownerId, 1, [relationship]), request, scopes, []);
        var pool = Assert.Single(proposed.Creature!.HitDice, d => d.Maximum == 1);
        var command = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 8,
            new(request.OccurrenceId, 5, 3), new("bond-event", 0, ownerId, relationship.RelationshipId,
                new("bond", invocation, NativeCompanionLifecycleOperation.Bond, NativeCompanionPersistence.Bonded), relationship));
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleReceivingRequest c) =>
            NativeCompanionLifecycleReceiving.Plan(catalog, state, c, authority);
        Assert.Equal("initial-balance-required", Plan(command).Status);
        var explicitBalances = command with { NewBalances = new(
            new Dictionary<string, int> { [pool.OccurrenceId] = 0 },
            new Dictionary<string, int> { ["resource.fixture.granted"] = 1 }) };
        authority.AllowReceive = false;
        var refusal = Plan(explicitBalances);
        Assert.Equal("owner-transaction-unavailable", refusal.Status);
        Assert.Null(refusal.EntitlementHealth);
        Assert.Null(refusal.EntitlementResources);
        authority.AllowReceive = true;
        var plan = Plan(explicitBalances);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(19, plan.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(4, plan.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(hp.TemporaryHitPoints, plan.EntitlementHealth.TemporaryHitPoints);
        Assert.All(plan.EntitlementHealth.HitDice, d => Assert.Equal(0, d.Remaining));
        Assert.All(plan.EntitlementResources!, r => Assert.Equal(1, r.Current));
        Assert.Equal(11, hp.MaximumHitPoints);
        Assert.Equal(4, hp.CurrentHitPoints);
        Assert.Equal(1, oldResource.Current);
        Assert.Equal(4, Assert.Single(plan.Revisions!, r => r.Domain == "health").CandidateRevision);
        Assert.Equal(6, Assert.Single(plan.Revisions!, r => r.Domain == "creature-state").CandidateRevision);

        // A changed maximum is not recovery, and removing a live entitlement
        // requires an explicit loss/clamping policy rather than a refill.
        var increased = NativeResourceResolution.ReceiveEntitlementIncrease([oldResource],
            [oldResource with { Maximum = 4, Current = null }], new Dictionary<string, int>());
        Assert.Equal("resolved", increased.Status);
        Assert.Equal(1, Assert.Single(increased.Resources!).Current);
        Assert.Equal("entitlement-transition-unresolved", NativeResourceResolution.ReceiveEntitlementIncrease([oldResource],
            [oldResource with { Maximum = 1, Current = null }], new Dictionary<string, int>()).Status);
        Assert.Equal("entitlement-transition-unresolved", NativeHealthResolution.ReceiveEntitlementIncrease(hp, 10,
            basis.HitDice, new Dictionary<string, int>()).Status);

        // Simulate receiving the exact candidate under the existing owner,
        // then independently bind a replacement, with a new explicit pool.
        authority.Claims.Add(command.Command.EventId);
        state = state with { Relationships = plan.Relationships!, Individual = individual with
        {
            StateRevision = 6, Health = plan.EntitlementHealth, Resources = plan.EntitlementResources!
        }};
        var release = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 8,
            new(request.OccurrenceId, 6, 4), new("release-event", 1, ownerId, relationship.RelationshipId,
                new("release", invocation, NativeCompanionLifecycleOperation.Release, NativeCompanionPersistence.Bonded)));
        Assert.Equal("entitlement-transition-unresolved", Plan(release).Status);
        var loss = new NativeCompanionEntitlementLoss(
            new(4, new Dictionary<string, int?> { [pool.OccurrenceId] = null }),
            new Dictionary<string, int?> { ["resource.fixture.granted"] = null });
        var releaseWithLoss = release with { DepartingLoss = loss };
        Assert.Equal("entitlement-transition-unresolved", Plan(releaseWithLoss with
        {
            DepartingLoss = loss with { Health = loss.Health! with { CurrentHitPoints = 5 } }
        }).Status);
        Assert.Equal("entitlement-transition-unresolved", Plan(releaseWithLoss with
        {
            DepartingLoss = loss with { Resources = new Dictionary<string, int?> { ["resource.fixture.granted"] = 0 } }
        }).Status);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(releaseWithLoss).Status);
        authority.AllowReceive = true;
        var released = Plan(releaseWithLoss);
        Assert.Equal("ready-for-owner-commit", released.Status);
        Assert.Empty(released.Relationships!.Maintained);
        Assert.Equal(11, released.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(4, released.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(hp.TemporaryHitPoints, released.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(released.EntitlementHealth.HitDice).Remaining);
        Assert.Equal(oldResource, Assert.Single(released.EntitlementResources!));
        Assert.Equal(5, Assert.Single(released.Revisions!, rev => rev.Domain == "health").CandidateRevision);
        Assert.Equal(7, Assert.Single(released.Revisions!, rev => rev.Domain == "creature-state").CandidateRevision);
        Assert.Equal(19, state.Individual.Health.MaximumHitPoints);
        var successorRequest = Request("runner-b");
        var successorBasis = projector.ProjectEffective(successorRequest);
        var successor = new NativeCompanionIndividualEvidence(successorRequest, 10,
            new("runner-b", 7, 11, 7, null, false, false, [new(Assert.Single(successorBasis.HitDice), 1)]),
            [Assert.Single(successorBasis.Resources) with { Current = 0 }]);
        var replacement = relationship with { CreatureOccurrenceId = "runner-b" };
        var newEffective = NativeCompanionRecipientBinding.Project(catalog, owner, 8,
            new(ownerId, 2, [replacement]), successorRequest, scopes, []);
        var successorPool = Assert.Single(newEffective.Creature!.HitDice, d => d.Maximum == 1);
        Assert.NotEqual(pool.OccurrenceId, successorPool.OccurrenceId);
        state = state with { Replacement = successor };
        var replace = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 8,
            new("runner-a", 6, 4), new("replace-event", 1, ownerId, relationship.RelationshipId,
                new("replace", invocation, NativeCompanionLifecycleOperation.Replace, NativeCompanionPersistence.Bonded), replacement),
            new("runner-b", 10, 7), NewBalances: new(
                new Dictionary<string, int> { [successorPool.OccurrenceId] = 1 },
                new Dictionary<string, int> { ["resource.fixture.granted"] = 2 }));
        // The departing runner would lose active HP, HD and resources;
        // do not report success without its actual loss settlement.
        Assert.Equal("entitlement-transition-unresolved", Plan(replace).Status);
        var replacedWithLoss = Plan(replace with { DepartingLoss = loss });
        Assert.Equal("ready-for-owner-commit", replacedWithLoss.Status);
        Assert.Equal("runner-a", replacedWithLoss.DepartingEntitlements!.EffectiveCreature.OccurrenceId);
        Assert.Equal(released.EntitlementHealth!.MaximumHitPoints, replacedWithLoss.DepartingEntitlements.Health!.MaximumHitPoints);
        Assert.Equal(4, replacedWithLoss.DepartingEntitlements.Health.CurrentHitPoints);
        Assert.Equal(oldResource, Assert.Single(replacedWithLoss.DepartingEntitlements.Resources!));
        Assert.Equal("runner-b", replacedWithLoss.EntitlementHealth!.OwnerId);
        Assert.Equal(7, replacedWithLoss.EntitlementHealth.CurrentHitPoints);
        Assert.Null(replacedWithLoss.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(1, Assert.Single(replacedWithLoss.EntitlementHealth.HitDice, die => die.Entitlement == successorPool).Remaining);
        Assert.Equal(0, Assert.Single(replacedWithLoss.EntitlementResources!, resource => resource.Id == oldResource.Id).Current);
        Assert.Equal(2, Assert.Single(replacedWithLoss.EntitlementResources!, resource => resource.Id == "resource.fixture.granted").Current);
        Assert.Equal(5, Assert.Single(replacedWithLoss.Revisions!, rev => rev.Domain == "health" && rev.ExpectedRevision == 4).CandidateRevision);
        Assert.Equal(8, Assert.Single(replacedWithLoss.Revisions!, rev => rev.Domain == "health" && rev.ExpectedRevision == 7).CandidateRevision);
        Assert.Equal(4, state.Individual.Health.CurrentHitPoints);
        Assert.All(state.Individual.Health.HitDice, d => Assert.Equal(0, d.Remaining));


        // A separate owner-verified relationship has an eligible broad
        // replacement procedure and an inapplicable medium-only peer.
        // Its departing tiny creature has no recipient health/resource
        // entitlements to remove; its successor can receive F's benefits.
        var mixed = new[] { scopes[0], EntitlementScope(owner, "i", true) };
        var peerIds = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 8, mixed)!);
        var oldRequest = Request("winged-old", "monster.native-test-winged");
        var oldBasis = projector.ProjectEffective(oldRequest);
        var priorIndividual = new NativeCompanionIndividualEvidence(oldRequest, 6,
            new("winged-old", 4, 3, 2, new("winged-temp", 1), false, false,
                [new(Assert.Single(oldBasis.HitDice), 0)]), []);
        var priorRelationship = relationship with { DefinitionId = oldRequest.DefinitionId,
            CreatureOccurrenceId = oldRequest.OccurrenceId, InvocationOccurrenceIds = peerIds.Select(e => e.OccurrenceId).ToArray() };
        state = state with { Acquisitions = mixed, Relationships = new(ownerId, 1, [priorRelationship]),
            Individual = priorIndividual };
        replacement = replacement with { InvocationOccurrenceIds = priorRelationship.InvocationOccurrenceIds };
        replace = replace with { Individual = new("winged-old", 6, 4), Command = replace.Command with
        {
            Procedure = replace.Command.Procedure with { InvocationOccurrenceId = peerIds.Single(e => e.SourceId == "class.i").OccurrenceId },
            ProposedRelationship = replacement
        }};
        var replaced = Plan(replace);
        Assert.Equal("ready-for-owner-commit", replaced.Status);
        Assert.Equal("winged-old", replaced.PreviousCreatureOccurrenceId);
        Assert.Equal("runner-b", replaced.EntitlementHealth!.OwnerId);
        Assert.Equal(19, replaced.EntitlementHealth.MaximumHitPoints);
        Assert.Equal(7, replaced.EntitlementHealth.CurrentHitPoints);
        Assert.Null(replaced.EntitlementHealth.TemporaryHitPoints);
        Assert.All(replaced.EntitlementHealth.HitDice, d => Assert.Equal(1, d.Remaining));
        Assert.Equal(0, Assert.Single(replaced.EntitlementResources!, r => r.Id == oldResource.Id).Current);
        Assert.Equal(2, Assert.Single(replaced.EntitlementResources!, r => r.Id == "resource.fixture.granted").Current);
        Assert.Equal(2, state.Individual.Health.CurrentHitPoints);
        Assert.All(state.Individual.Health.HitDice, d => Assert.Equal(0, d.Remaining));
    }

    [Fact]
    public void CommittedClassAdvancementReceivesNewEntitlementsOnSameIndividual()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var prior = EntitlementScope(owner, "f", true) with { CharacterRevision = 7 };
        var current = EntitlementScope(owner, "f");
        var relationship = EntitlementRelationship(owner, [current]);
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [relationship]);
        var request = Request();
        var basis = projector.ProjectEffective(request);
        var hp = new NativeHealthState(request.OccurrenceId, 3, 11, 5, null, false, false,
            [new(Assert.Single(basis.HitDice), 0)]);
        var resource = Assert.Single(basis.Resources) with { Current = 1 };
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, [current], [],
            new(request, 4, hp, [resource]));
        var effective = NativeCompanionRecipientBinding.Project(catalog, owner, 8, roster, request, [current], []);
        var pool = Assert.Single(effective.Creature!.HitDice, d => d.Maximum == 1);
        var advance = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "advance-receipt", 7, 8, 2, new(request.OccurrenceId, 4, 3), [prior],
            new(new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
                new Dictionary<string, int> { ["resource.fixture.granted"] = 0 }));
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAdvancementReceivingRequest r) =>
            NativeCompanionLifecycleReceiving.PlanAdvancement(catalog, state, r, authority);
        Assert.Equal("invalid-acquisition-scope", Plan(advance with { PriorAcquisitions = [current] }).Status);
        Assert.Equal("stale-revision", Plan(advance with { ExpectedCharacterRevision = 9 }).Status);
        Assert.Equal("initial-balance-required", Plan(advance with { NewBalances = null }).Status);
        authority.AllowAdvancement = false;
        Assert.Equal("unauthorized", Plan(advance).Status);
        authority.AllowAdvancement = true;
        authority.AllowReceive = false;
        var denied = Plan(advance);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.EntitlementHealth);
        Assert.Null(denied.EntitlementResources);
        authority.AllowReceive = true;
        var candidate = Plan(advance);
        Assert.Equal("ready-for-owner-commit", candidate.Status);
        Assert.Same(roster, candidate.Relationships);
        Assert.Equal(19, candidate.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, candidate.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(candidate.EntitlementHealth.HitDice, d => d.Entitlement.Maximum == 2).Remaining);
        Assert.Equal(1, Assert.Single(candidate.EntitlementHealth.HitDice, d => d.Entitlement.Maximum == 1).Remaining);
        Assert.Equal(1, Assert.Single(candidate.EntitlementResources!, r => r.Id == resource.Id).Current);
        Assert.Equal(0, Assert.Single(candidate.EntitlementResources!, r => r.Id == "resource.fixture.granted").Current);
        Assert.Equal("eligible", Assert.Single(candidate.EffectiveCreature!.RecipientSpellAccess!).Access.Status);
        Assert.All(candidate.Revisions!.Where(r => r.Domain is "character" or "companion-relationship"),
            r => Assert.Equal(r.ExpectedRevision, r.CandidateRevision));
        Assert.Equal(11, state.Individual.Health.MaximumHitPoints);
        Assert.Equal(5, state.Individual.Health.CurrentHitPoints);
        authority.Claims.Add(advance.EventId);
        Assert.Equal("duplicate-event", Plan(advance).Status);
        state = state with { Individual = state.Individual with { StateRevision = 5,
            Health = candidate.EntitlementHealth, Resources = candidate.EntitlementResources! } };
        Assert.Equal("stale-revision", Plan(advance).Status);
    }

    [Fact]
    public void PermanentStatisticAndTimedEntitlementUseExistingOwnersIncludingExpiryAfterRelease()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = EntitlementScope(owner, "a");
        var feat = new NativeNonClassAcquisitionIdentity("feat", "learning-receipt", 6);
        var identity = new NativeFeatureAcquisitionIdentity("feat.test-learning", "feat.test-learning", null, 0, NonClass: feat);
        var earned = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var scope = new NativeVerifiedRecipientAcquisitionProjection(owner, 8, catalog.RulesetId, catalog.Fingerprint,
            null, null, 0, [earned], feat);
        var scopes = new[] { access, scope };
        var rel = EntitlementRelationship(owner, scopes);
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [rel]);
        var input = Request();
        var basis = projector.ProjectEffective(input);
        var health = new NativeHealthState(input.OccurrenceId, 3, 11, 5, new("other-temp-hp", 2), false, false,
            basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, scopes, [],
            new(input, 4, health, basis.Resources.Select(r => r with { Current = 1 }).ToArray()));
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionStatisticReceivingRequest Change(string receipt, NativeCompanionStatisticOperation operation,
            NativeRecipientGrantIdentity? grant = null) => new(catalog.RulesetId, catalog.Fingerprint, receipt,
                state.CharacterRevision, state.Relationships.Revision,
                new(input.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision), operation, grant);
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionStatisticReceivingRequest r) =>
            NativeCompanionLifecycleReceiving.PlanStatistic(catalog, state, r, authority);
        void Receive(NativeCompanionLifecycleReceivingPlan p)
        {
            Assert.Equal("ready-for-owner-commit", p.Status);
            foreach (var id in p.NewReceiptIds!) Assert.True(authority.Claims.Add(id));
            state = state with { Individual = state.Individual with {
                Projection = p.Statistic!.Projection, StateRevision = state.Individual.StateRevision + 1,
                Health = p.EntitlementHealth ?? state.Individual.Health,
                Resources = p.EntitlementResources ?? state.Individual.Resources } };
        }
        var permanent = Assert.Single(earned.Grants, g => g.Identity.GrantId == "permanent-constitution");
        var p = Change("permanent", NativeCompanionStatisticOperation.Permanent, permanent.Identity);
        authority.AllowStatistic = false;
        Assert.Equal("unauthorized", Plan(p).Status);
        authority.AllowStatistic = true;
        var trained = Plan(p);
        Assert.Equal("ready-for-owner-commit", trained.Status);
        Assert.Equal(13, trained.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, trained.EntitlementHealth.CurrentHitPoints);
        Receive(trained);
        Assert.Equal("already-materialized", Plan(Change("another", NativeCompanionStatisticOperation.Permanent,
            permanent.Identity)).Status);
        var temporary = Assert.Single(earned.Grants, g => g.Identity.GrantId == "temporary-hp-limit");
        var contribution = new NativeApplicableRecipientGrant("companion", input.OccurrenceId,
            temporary.EffectKind, temporary.EffectId, temporary.Amount, null, null, [temporary]);
        var timing = new NativeEffectTimingOccurrence("timed-hp", "effect-scope", identity.FeatureId,
            contribution.OccurrenceKey, input.OccurrenceId, "activate", 10,
            [new("duration", NativeEffectCriterionKind.FixedTime, 30)]);
        state = state with { StatisticTiming = new("effect-owner", 2) };
        var activate = Change("activate", NativeCompanionStatisticOperation.Activate, temporary.Identity) with {
            Establishment = timing, Observation = new("effect-scope", "activate", 10, []), ExpectedEffectRevision = 2 };
        Assert.Equal("invalid-input", Plan(activate with { Establishment = timing with { TargetId = "runner-b" } }).Status);
        var enlarged = Plan(activate);
        Assert.Equal("ready-for-owner-commit", enlarged.Status);
        Assert.Equal(18, enlarged.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, enlarged.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(3, Assert.Single(enlarged.Revisions!, rev => rev.Domain == "timed-effects").CandidateRevision);
        Receive(enlarged);
        // The source and its access have been lost via the existing owner
        // reconciliation, but actual individual and timed effect still exist.
        state = state with { CharacterRevision = 9, Acquisitions = [], StatisticTiming = null };
        var loss = NativeCompanionLifecycleReceiving.PlanAcquisitionLoss(catalog, state,
            new(catalog.RulesetId, catalog.Fingerprint, "release-sources", 8, 9, 2,
                new(input.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision), scopes),
            new([rel.RelationshipId], new Dictionary<string, NativeCompanionEntitlementLoss>()), authority);
        Assert.Equal("ready-for-owner-commit", loss.Status);
        Assert.Empty(loss.Relationships!.Maintained);
        Assert.Null(loss.EntitlementHealth);
        state = state with { Relationships = loss.Relationships, StatisticTiming = new("effect-owner", 3, timing) };
        var expire = Change("expire", NativeCompanionStatisticOperation.Expire) with {
            Observation = new("effect-scope", "expire", 39, []), ExpectedEffectRevision = 3,
            Loss = new(new(5, new Dictionary<string, int?>()), null) };
        Assert.Equal("effect-not-expired", Plan(expire).Status);
        expire = expire with { Observation = expire.Observation! with { ElapsedWorldSeconds = 40 } };
        Assert.Equal("entitlement-transition-unresolved", Plan(expire with { Loss = null }).Status);
        authority.AllowReceive = false;
        var denied = Plan(expire);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Statistic);
        Assert.Null(denied.EntitlementHealth);
        authority.AllowReceive = true;
        var expired = Plan(expire);
        Assert.Equal("ready-for-owner-commit", expired.Status);
        Assert.Equal(13, expired.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, expired.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, expired.EntitlementHealth.TemporaryHitPoints);
        Assert.Single(expired.Statistic!.Projection.PermanentOccurrences!);
        Assert.Empty(expired.Statistic.Projection.TemporaryOccurrences!);
        Assert.Null(expired.EntitlementResources);
        Assert.Equal(18, state.Individual.Health.MaximumHitPoints);
        Receive(expired);
        Assert.Equal("stale-revision", Plan(expire).Status);
        Assert.Equal(11, projector.ProjectEffective(Request("runner-b")).Values["hit-points.maximum"].Value);
    }

    [Fact]
    public void ExplicitIndividualTrainingSurvivesSourceLossAndDoesNotTransferOnReplacement()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var classScope = EntitlementScope(owner, "a");
        var feat = new NativeNonClassAcquisitionIdentity("feat", "learning-receipt", 6);
        var identity = new NativeFeatureAcquisitionIdentity("feat.test-learning", "feat.test-learning", null, 0, NonClass: feat);
        var learning = Assert.IsType<NativeRecipientFeatureAcquisition>(NativeRecipientFeatureGrants.Read(catalog, identity));
        var featScope = new NativeVerifiedRecipientAcquisitionProjection(owner, 8, catalog.RulesetId, catalog.Fingerprint,
            null, null, 0, [learning], feat);
        var scopes = new[] { classScope, featScope };
        var rel = EntitlementRelationship(owner, scopes);
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [rel]);
        NativeCompanionIndividualEvidence Individual(string id)
        {
            var request = Request(id);
            var basis = projector.ProjectEffective(request);
            return new(request, 4, new(id, 3, 11, 5, null, false, false,
                basis.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray()),
                basis.Resources.Select(resource => resource with { Current = 1 }).ToArray());
        }
        var individual = Individual("runner-a");
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, scopes, [], individual);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionTrainingReceivingRequest Train(string id) => new(catalog.RulesetId, catalog.Fingerprint,
            "train-" + id, state.CharacterRevision, state.Relationships.Revision,
            new(state.Individual.Projection.OccurrenceId, state.Individual.StateRevision, state.Individual.Health.Revision),
            Assert.Single(learning.Grants, g => g.Identity.GrantId == id).Identity);
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionTrainingReceivingRequest r)
        {
            var scope = new NativeCompanionOwnerScope(owner, owner, r.RulesetId, r.Fingerprint,
                r.ExpectedCharacterRevision, r.ExpectedRelationshipRevision, r.Individual,
                r.EventId, NativeCompanionOwnerOperation.Training);
            authority.Loaded = new(scope, state, Training: r);
            return NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, scope, authority);
        }
        void Receive(NativeCompanionLifecycleReceivingPlan candidate)
        {
            Assert.Equal("ready-for-owner-commit", candidate.Status);
            foreach (var receipt in candidate.NewReceiptIds!) Assert.True(authority.Claims.Add(receipt));
            state = state with { Individual = state.Individual with
            {
                Projection = candidate.Training!.Projection,
                StateRevision = state.Individual.StateRevision + 1
            }};
        }
        var before = NativeCompanionRecipientBinding.Project(catalog, owner, 8, roster, individual.Projection, scopes, []);
        Assert.Equal(5, before.Creature!.Values["skill.test.total"].Value);
        Assert.Equal(1, before.Creature.Values["competency.test.level"].Value);
        Assert.Null(individual.Projection.SkillModifierGrants);
        var trainSkill = Train("learned-skill");
        var selector = new NativeCompanionOwnerScope(owner, owner, catalog.RulesetId, catalog.Fingerprint,
            8, 2, trainSkill.Individual, trainSkill.EventId, NativeCompanionOwnerOperation.Training);
        Assert.Equal("unauthorized", NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority).Status);
        authority.Loaded = new(selector, state, Training: trainSkill with { EventId = "wrong-event" });
        Assert.Equal("receiver-required", NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog, selector, authority).Status);
        Assert.Equal("unauthorized", NativeCompanionLifecycleReceiving.PlanOwnerLoaded(catalog,
            selector with { OwnerId = Guid.NewGuid() }, authority).Status);
        authority.AllowTraining = false;
        Assert.Equal("unauthorized", Plan(trainSkill).Status);
        authority.AllowTraining = true;
        authority.AllowReceive = false;
        Assert.Null(Plan(trainSkill).Training);
        authority.AllowReceive = true;
        var learned = Plan(trainSkill);
        Assert.Equal("ready-for-owner-commit", learned.Status);
        Assert.Equal(5, learned.EffectiveCreature!.Values["skill.test.total"].Value);
        Assert.Equal(learned.Training!.OccurrenceKey, Assert.Single(learned.Training.Projection.SkillModifierGrants!).OccurrenceId);
        Assert.Equal(5, Assert.Single(learned.Revisions!, rev => rev.Domain == "creature-state").CandidateRevision);
        Receive(learned);
        Assert.Equal("stale-revision", Plan(trainSkill).Status);
        Assert.Equal("already-materialized", Plan(Train("learned-skill") with { EventId = "new-receipt" }).Status);
        var permanent = Plan(Train("permanent-competency"));
        Assert.Equal("ready-for-owner-commit", permanent.Status);
        Assert.Equal(3, permanent.EffectiveCreature!.Values["competency.test.level"].Value);
        Receive(permanent);
        Assert.Equal(5, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(state.Individual.Resources).Current);
        // Remove the source which supplied the permanent training. The
        // ordinary stored occurrences are independent from the active bond.
        state = state with { CharacterRevision = 9, Acquisitions = [classScope with { CharacterRevision = 9 }] };
        var lossRequest = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "lose-learning", 8, 9, 2, new("runner-a", 6, 3), scopes);
        var lost = NativeCompanionLifecycleReceiving.PlanAcquisitionLoss(catalog, state, lossRequest,
            new([], new Dictionary<string, NativeCompanionEntitlementLoss>()), authority);
        Assert.Equal("ready-for-owner-commit", lost.Status);
        Assert.Equal(3, lost.EffectiveCreature!.Values["competency.test.level"].Value);
        Assert.Equal(5, lost.EffectiveCreature.Values["skill.test.total"].Value);
        Assert.Null(lost.EntitlementHealth);
        Assert.Null(lost.EntitlementResources);
        state = state with { Relationships = lost.Relationships!, Replacement = Individual("runner-b") };
        var current = Assert.Single(state.Relationships.Maintained);
        var replace = new NativeCompanionLifecycleReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 9,
            new("runner-a", 6, 3), new("replace-trained", state.Relationships.Revision, ownerId, current.RelationshipId,
                new("replace", Assert.Single(current.InvocationOccurrenceIds), NativeCompanionLifecycleOperation.Replace,
                    current.Persistence), current with { CreatureOccurrenceId = "runner-b" }),
            new("runner-b", 4, 3));
        var replaced = NativeCompanionLifecycleReceiving.Plan(catalog, state, replace, authority);
        Assert.Equal("ready-for-owner-commit", replaced.Status);
        Assert.Equal(1, replaced.EffectiveCreature!.Values["competency.test.level"].Value);
        Assert.Equal(5, replaced.EffectiveCreature.Values["skill.test.total"].Value);
        Assert.Single(state.Individual.Projection.CompetencyGrants!);
        Assert.Single(state.Individual.Projection.SkillModifierGrants!);
        Assert.Null(state.Replacement.Projection.CompetencyGrants);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AcquisitionLossRetainsPeerAccessOrRequiresExplicitReleaseWithoutTransferringState(bool peer)
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var removed = EntitlementScope(owner, "f");
        var retained = EntitlementScope(owner, "a", true);
        NativeVerifiedRecipientAcquisitionProjection[] prior = (peer ? new[] { removed, retained } : [removed])
            .Select(scope => scope with { CharacterRevision = 7 }).ToArray();
        NativeVerifiedRecipientAcquisitionProjection[] current = peer ? [retained] : [];
        var rel = EntitlementRelationship(owner, peer ? [removed, retained] : [removed]);
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [rel]);
        var request = Request();
        var effective = NativeCompanionRecipientBinding.Project(catalog, owner, 7, roster, request, prior, []).Creature!;
        var health = new NativeHealthState(request.OccurrenceId, 3, 19, 12, new("temp", 2), false, false,
            effective.HitDice.Select(p => new NativeHitDiePool(p, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 4, health,
            effective.Resources.Select(resource => resource with { Current = 1 }).ToArray());
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, current, [], individual);
        Assert.Equal("invalid-acquisition-scope", NativeCompanionRecipientBinding.Project(catalog, owner, 8,
            roster, request, current, []).Status);
        var lostPool = Assert.Single(effective.HitDice, die => die.Maximum == 1);
        var dispositions = new NativeCompanionEntitlementLoss(
            new(11, new Dictionary<string, int?> { [lostPool.OccurrenceId] = null }),
            new Dictionary<string, int?> { ["resource.fixture.granted"] = null });
        var loss = new NativeCompanionAcquisitionLoss(peer ? [] : [rel.RelationshipId],
            new Dictionary<string, NativeCompanionEntitlementLoss> { [request.OccurrenceId] = dispositions });
        var r = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "loss-receipt", 7, 8, 2, new(request.OccurrenceId, 4, 3), prior);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAcquisitionLoss l) =>
            NativeCompanionLifecycleReceiving.PlanAcquisitionLoss(catalog, state, r, l, authority);
        Assert.Equal("entitlement-transition-unresolved",
            NativeCompanionLifecycleReceiving.PlanAdvancement(catalog, state, r, authority).Status);
        authority.AllowAcquisitionLoss = false;
        Assert.Equal("unauthorized", Plan(loss).Status);
        authority.AllowAcquisitionLoss = true;
        Assert.Equal("relationship-disposition-required",
            Plan(loss with { ReleaseRelationshipIds = peer ? [rel.RelationshipId] : [] }).Status);
        Assert.Equal("entitlement-transition-unresolved",
            Plan(loss with { IndividualLosses = new Dictionary<string, NativeCompanionEntitlementLoss>() }).Status);
        authority.AllowReceive = false;
        var denied = Plan(loss);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Relationships);
        Assert.Null(denied.EntitlementHealth);
        Assert.Null(denied.EntitlementResources);
        authority.AllowReceive = true;
        var candidate = Plan(loss);
        Assert.Equal("ready-for-owner-commit", candidate.Status);
        if (peer)
        {
            var remaining = Assert.Single(candidate.Relationships!.Maintained);
            Assert.Equal(rel.CreatureOccurrenceId, remaining.CreatureOccurrenceId);
            Assert.Equal(rel.RelationshipId, remaining.RelationshipId);
            Assert.Equal(rel.Deployment, remaining.Deployment);
            Assert.Equal(Assert.Single(EntitlementRelationship(owner, [retained]).InvocationOccurrenceIds),
                Assert.Single(remaining.InvocationOccurrenceIds));
        }
        else Assert.Empty(candidate.Relationships!.Maintained);
        Assert.Equal(3, candidate.Relationships.Revision);
        Assert.Equal(11, candidate.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(11, candidate.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(health.TemporaryHitPoints, candidate.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(candidate.EntitlementHealth.HitDice).Remaining);
        Assert.Equal(1, Assert.Single(candidate.EntitlementResources!).Current);
        Assert.Equal("resource.test", Assert.Single(candidate.EntitlementResources!).Id);
        Assert.Null(candidate.EffectiveCreature!.RecipientSpellAccess);
        Assert.Equal(19, individual.Health.MaximumHitPoints);
        Assert.Equal(12, individual.Health.CurrentHitPoints);
        Assert.Equal(2, individual.Resources.Count);
        authority.Claims.Add(r.EventId);
        Assert.Equal("duplicate-event", Plan(loss).Status);
    }

    [Fact]
    public void OneCommittedAdvancementReceivesDistinctEntitlementsAcrossTheMaintainedRoster()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var current = EntitlementScope(owner, "f");
        var prior = EntitlementScope(owner, "f", true) with { CharacterRevision = 7 };
        var first = EntitlementRelationship(owner, [current]);
        var second = first with { RelationshipId = "second-bond", CreatureOccurrenceId = "runner-b",
            Deployment = NativeCompanionDeployment.Dismissed };
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [first, second]);
        NativeCompanionIndividualEvidence Individual(string id, int hp, int remaining, int resource)
        {
            var request = Request(id);
            var basis = projector.ProjectEffective(request);
            return new(request, 4, new(id, 3, 11, hp, null, false, false,
                [new(Assert.Single(basis.HitDice), remaining)]),
                [Assert.Single(basis.Resources) with { Current = resource }]);
        }
        var a = Individual("runner-a", 5, 0, 1);
        var b = Individual("runner-b", 9, 2, 0);
        NativeCompanionCapacityGrant[] capacity = [new(ownerId, "verified-capacity", new(2, 1, 1))];
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, [current], capacity, a,
            OtherIndividuals: [b]);
        var choices = current.Acquisitions.SelectMany(x => x.Grants).Where(g => g.Recipient == "companion")
            .Select(g => new NativeCompanionRecipientSelection(g.Identity,
                g.Identity.GrantId is "dice" or "resource" ? second.RelationshipId : first.RelationshipId)).ToArray();
        var projected = NativeCompanionRecipientBinding.ProjectRoster(catalog, owner, 8, roster,
            [a.Projection, b.Projection], [current], capacity, choices);
        Assert.Equal("partial", projected.Status);
        var pool = Assert.Single(projected.Creatures!["runner-b"].HitDice, d => d.Maximum == 1);
        var balances = new NativeCompanionNewEntitlementBalances(new Dictionary<string, int> { [pool.OccurrenceId] = 0 },
            new Dictionary<string, int> { ["resource.fixture.granted"] = 2 });
        var r = new NativeCompanionAdvancementReceivingRequest(catalog.RulesetId, catalog.Fingerprint,
            "advance-roster", 7, 8, 2, new("runner-a", 4, 3), [prior],
            OtherIndividualRevisions: [new("runner-b", 4, 3)], NextSelections: choices,
            OtherNewBalances: new Dictionary<string, NativeCompanionNewEntitlementBalances> { ["runner-b"] = balances });
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAdvancementReceivingRequest request) =>
            NativeCompanionLifecycleReceiving.PlanAdvancement(catalog, state, request, authority);
        Assert.Equal("incomplete-roster-evidence", Plan(r with { OtherIndividualRevisions = [] }).Status);
        Assert.Equal("recipient-selection-required", Plan(r with { NextSelections = [] }).Status);
        Assert.Equal("initial-balance-required", Plan(r with { OtherNewBalances = null }).Status);
        authority.AllowReceive = false;
        var denied = Plan(r);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.OtherEntitlements);
        Assert.Null(denied.EntitlementHealth);
        authority.AllowReceive = true;
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(14, result.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(5, result.EntitlementHealth.CurrentHitPoints);
        Assert.Null(result.EntitlementResources);
        var other = Assert.Single(result.OtherEntitlements!);
        Assert.Equal("runner-b", other.EffectiveCreature.OccurrenceId);
        Assert.Equal(16, other.Health!.MaximumHitPoints);
        Assert.Equal(9, other.Health.CurrentHitPoints);
        Assert.Equal(2, Assert.Single(other.Health.HitDice, d => d.Entitlement.Maximum == 2).Remaining);
        Assert.Equal(0, Assert.Single(other.Health.HitDice, d => d.Entitlement.Maximum == 1).Remaining);
        Assert.Equal(0, Assert.Single(other.Resources!, resource => resource.Id == "resource.test").Current);
        Assert.Equal(2, Assert.Single(other.Resources!, resource => resource.Id == "resource.fixture.granted").Current);
        Assert.Equal(6, result.Revisions!.Count);
        Assert.Equal(11, a.Health.MaximumHitPoints);
        Assert.Equal(11, b.Health.MaximumHitPoints);
        authority.Claims.Add(r.EventId);
        Assert.Equal("duplicate-event", Plan(r).Status);
    }

    [Fact]
    public void AttachmentUsesCompleteRosterWithoutChangingAnotherIndividual()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var f = EntitlementScope(owner, "f");
        var i = EntitlementScope(owner, "i", true);
        var scopes = new[] { f, i };
        var first = EntitlementRelationship(owner, [i]);
        var second = first with { RelationshipId = "second-bond", CreatureOccurrenceId = "runner-b",
            Deployment = NativeCompanionDeployment.Dismissed };
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [first, second]);
        NativeCompanionIndividualEvidence Individual(string id, int hp)
        {
            var request = Request(id);
            var basis = projector.ProjectEffective(request);
            return new(request, 5, new(id, 3, 11, hp, null, false, false,
                [new(Assert.Single(basis.HitDice), 1)]), [Assert.Single(basis.Resources) with { Current = 0 }]);
        }
        var a = Individual("runner-a", 4);
        var b = Individual("runner-b", 8);
        NativeCompanionCapacityGrant[] capacity = [new(ownerId, "verified-capacity", new(2, 1, 1))];
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, scopes, capacity, a,
            OtherIndividuals: [b]);
        var choices = f.Acquisitions.SelectMany(x => x.Grants).Where(g => g.Recipient == "companion")
            .Select(g => new NativeCompanionRecipientSelection(g.Identity, first.RelationshipId)).ToArray();
        var both = EntitlementRelationship(owner, scopes);
        var projected = NativeCompanionRecipientBinding.ProjectRoster(catalog, owner, 8,
            roster with { Maintained = [both, second] }, [a.Projection, b.Projection], scopes, capacity, choices);
        var pool = Assert.Single(projected.Creatures!["runner-a"].HitDice, d => d.Maximum == 1);
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 8, scopes)!), e => e.SourceId == "class.f");
        var command = new NativeCompanionInvocationAttachmentCommand("attach-roster", 2, ownerId, first.RelationshipId,
            [invocation.OccurrenceId]);
        var r = new NativeCompanionAttachmentReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 8,
            new("runner-a", 5, 3), command,
            new(new Dictionary<string, int> { [pool.OccurrenceId] = 1 },
                new Dictionary<string, int> { ["resource.fixture.granted"] = 0 }),
            [new("runner-b", 5, 3)], choices);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAttachmentReceivingRequest request) =>
            NativeCompanionLifecycleReceiving.PlanAttachment(catalog, state, request, authority);
        Assert.Equal("incomplete-roster-evidence", Plan(r with { OtherIndividualRevisions = [] }).Status);
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(19, result.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(4, result.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(second, Assert.Single(result.Relationships!.Maintained, rel => rel.RelationshipId == second.RelationshipId));
        Assert.All(result.Revisions!.Where(rev => rev.OwnerId == "runner-b"),
            rev => Assert.Equal(rev.ExpectedRevision, rev.CandidateRevision));
        Assert.Equal(8, b.Health.CurrentHitPoints);
        Assert.Equal(11, b.Health.MaximumHitPoints);
    }

    [Fact]
    public void AttachmentReceivesPeerEntitlementsWithoutReplacingTheIndividual()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var f = EntitlementScope(owner, "f");
        var i = EntitlementScope(owner, "i", true);
        var scopes = new[] { f, i };
        var all = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 8, scopes)!);
        var relationship = EntitlementRelationship(owner, [i]);
        var roster = new NativeCompanionRelationshipState(ownerId, 2, [relationship]);
        var request = Request();
        var basis = projector.ProjectEffective(request);
        var hp = new NativeHealthState(request.OccurrenceId, 3, 11, 4, new("temp", 2), false, false,
            [new(Assert.Single(basis.HitDice), 1)]);
        var resource = Assert.Single(basis.Resources) with { Current = 0 };
        var state = new NativeCompanionLifecycleReceivingState(owner, 8, roster, scopes, [],
            new(request, 5, hp, [resource]));
        var both = EntitlementRelationship(owner, scopes);
        var effective = NativeCompanionRecipientBinding.Project(catalog, owner, 8, new(ownerId, 3, [both]),
            request, scopes, []);
        var pool = Assert.Single(effective.Creature!.HitDice, d => d.Maximum == 1);
        var command = new NativeCompanionInvocationAttachmentCommand("attach", 2, ownerId, relationship.RelationshipId,
            [all.Single(x => x.SourceId == "class.f").OccurrenceId]);
        var receiving = new NativeCompanionAttachmentReceivingRequest(catalog.RulesetId, catalog.Fingerprint, 8,
            new(request.OccurrenceId, 5, 3), command, new(
                new Dictionary<string, int> { [pool.OccurrenceId] = 0 },
                new Dictionary<string, int> { ["resource.fixture.granted"] = 2 }));
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionAttachmentReceivingRequest r) =>
            NativeCompanionLifecycleReceiving.PlanAttachment(catalog, state, r, authority);
        Assert.Equal("unauthorized", Plan(receiving with { Command = command with { InvocationOccurrenceIds = ["not-earned"] } }).Status);
        Assert.Equal("initial-balance-required", Plan(receiving with { NewBalances = null }).Status);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(receiving).Status);
        authority.AllowReceive = true;
        var candidate = Plan(receiving);
        Assert.Equal("ready-for-owner-commit", candidate.Status);
        var attached = Assert.Single(candidate.Relationships!.Maintained);
        Assert.Equal(relationship.RelationshipId, attached.RelationshipId);
        Assert.Equal(relationship.CreatureOccurrenceId, attached.CreatureOccurrenceId);
        Assert.Equal(2, attached.InvocationOccurrenceIds.Count);
        Assert.Equal(19, candidate.EntitlementHealth!.MaximumHitPoints);
        Assert.Equal(4, candidate.EntitlementHealth.CurrentHitPoints);
        Assert.Equal(hp.TemporaryHitPoints, candidate.EntitlementHealth.TemporaryHitPoints);
        Assert.Equal(0, Assert.Single(candidate.EntitlementResources!, r => r.Id == resource.Id).Current);
        Assert.Equal(2, Assert.Single(candidate.EntitlementResources!, r => r.Id == "resource.fixture.granted").Current);
        authority.Claims.Add(command.EventId);
        Assert.Equal("duplicate-event", Plan(receiving).Status);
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
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible, NativeCompanionRelationships.Evaluate(
            new(Types: ["creature-type.beast"], MaximumChallengeRating: 0, MaximumHitDice: 1), facts));
        Assert.Equal(NativeCompanionEligibilityStatus.Unresolved, NativeCompanionRelationships.Evaluate(
            new(RequiredCapabilities: ["flyby"]), facts));
        Assert.Equal(1, owl.Values["hit-points.maximum"].Value);
        Assert.Equal(11, wolf.Values["hit-points.maximum"].Value);
        Assert.Equal(1, Assert.Single(owl.HitDice).Maximum);
        Assert.Equal(4, Assert.Single(owl.HitDice).Faces);
        Assert.Equal(2, Assert.Single(wolf.HitDice).Maximum);
        Assert.Equal(8, Assert.Single(wolf.HitDice).Faces);
        Assert.Equal("unsupported", owl.Values["ac.normal"].Status);
        Assert.Equal("unsupported", wolf.Values["combat.base-attack-bonus"].Status);
        Assert.Empty(owl.NaturalAttackAccuracy);
        Assert.Empty(wolf.NaturalAttackAccuracy);
        Assert.Equal(12, wolf.SourceCombat!.NormalArmorClass);
        Assert.Equal(5, wolf.SourceCombat.SkillTotals["perception"]);
        var bite = Assert.Single(wolf.SourceCombat.Attacks);
        Assert.Equal(4, bite.Accuracy);
        Assert.Equal(5m, bite.ReachFeet);
        Assert.Equal(new NativeContextualDamageDice("piercing", 1, 6, 2), bite.Damage);
        Assert.True(bite.HasUnconvertedConsequences);
        var talons = Assert.Single(owl.SourceCombat!.Attacks);
        Assert.Equal(new NativeContextualDamageDice("slashing", 0, 0, 1), talons.Damage);
        // A third real catalog creature has no separate effective profile.
        // It resolves through the same ordinary input and projection path.
        var bear = p.ProjectEffective(new(native.RulesetId, native.Fingerprint, "monster.brown-bear", "bear-a", []));
        Assert.Equal("partial", bear.Status);
        Assert.Equal(22, bear.Values["hit-points.maximum"].Value);
        Assert.Equal(3, Assert.Single(bear.HitDice).Maximum);
        Assert.Equal(10, Assert.Single(bear.HitDice).Faces);
        Assert.Equal(30, bear.Values["movement.climb"].Value);
        Assert.Equal("creature-type.beast", bear.CreatureTypeId);
        Assert.Equal("size.large", bear.SizeId);
        Assert.Equal(2, bear.SourceCombat!.Attacks.Count);
        Assert.Equal("unsupported", bear.Values["ac.normal"].Status);
        Assert.Equal("unsupported", bear.Values["combat.base-attack-bonus"].Status);
        Assert.Equal(2,bear.Values["proficiency.bonus"].Value);
        Assert.Equal(8,bear.TypeDefaults!.HitDieFaces);
        Assert.Equal(new[]{"fortitude","reflex"},bear.TypeDefaults.StrongSaves);
        Assert.Equal(10,Assert.Single(bear.HitDice).Faces); // explicit statblock override
        Assert.Contains(bear.Issues, issue => issue.Code == "resource-entitlements-unresolved");
        var improvedBear = p.ProjectEffective(new(native.RulesetId, native.Fingerprint, "monster.brown-bear", "bear-b", [],
            Permanent: new(AbilityAdditions: new Dictionary<string, int> { ["constitution"] = 2 })));
        Assert.Equal(25, improvedBear.Values["hit-points.maximum"].Value);
        // Existing HP arithmetic uses the selected fixed base pool rather
        // than inventing rolls; ordinary Constitution improvements still work.
        var stronger = p.ProjectEffective(new(native.RulesetId, native.Fingerprint, "monster.wolf", "wolf-b", [],
            Permanent: new(AbilityAdditions: new Dictionary<string, int> { ["constitution"] = 2 })));
        Assert.Equal(13, stronger.Values["hit-points.maximum"].Value);
        Assert.NotEqual(Assert.Single(wolf.HitDice).OccurrenceId, Assert.Single(stronger.HitDice).OccurrenceId);
        var health = new NativeHealthState("wolf-a", 0, 11, 4, null, false, false,
            [new(Assert.Single(wolf.HitDice), 1)]);
        var restored = NativeHealthResolution.Apply(health, new("native-wolf-heal", 0, NativeHealthOperation.Heal, 2),
            new TestHealthAuthority("wolf-a", "native-wolf-heal"));
        Assert.Equal("resolved", restored.Status);
        Assert.Equal(6, restored.State!.CurrentHitPoints);
        Assert.Equal(4, health.CurrentHitPoints);
        Assert.Equal(NativeCompanionEligibilityStatus.Ineligible, NativeCompanionRelationships.Evaluate(
            new(Sizes: ["size.tiny"]), NativeCompanionRecipientBinding.Facts(wolf)));
    }

    [Theory]
    [InlineData("owl", 1, "fly", 60)]
    [InlineData("wolf", 11, "walk", 40)]
    public void RealNativeCreatureCanBondDismissAndReturnWithIndependentHealth(string species, int maximum,
        string mode, int speed)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native", "bestiary", "owl.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var source = Path.Combine(dir!.FullName, "data", "rulesets", "first-party-001", "native");
        var destination = Path.Combine(root, "first-party-001", "native");
        File.Copy(Path.Combine(source, "bestiary", species + ".json"), Path.Combine(destination, "ordinary-monster.json"));
        File.Copy(Path.Combine(source, "creature-types.json"), Path.Combine(destination, "ordinary-types.json"));
        // Only the granting feature is synthetic. The creature definition
        // and taxonomy are the exact selected native records, not copies
        // with invented combat or companion-specific characteristics.
        File.WriteAllText(Path.Combine(destination, "ordinary-access.json"), """
            {"id":"class-feature.native-bond.access","name":"Test ordinary access","kind":"classFeature",
             "parentClass":"class.native-bond","classLevel":1,
             "companionInvocation":{"integration":"limited","establishesAccess":true,
               "eligibility":{"types":["creature-type.beast"],"maximumChallengeRating":0.25,"maximumHitDice":2},
               "procedureIds":["bond","dismiss","return"]}}
            """);
        var native = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.native-bond.access", "class.native-bond",
            "ordinary-track", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 1, native.RulesetId, native.Fingerprint, "class.native-bond", "ordinary-track", 1,
                [NativeRecipientFeatureGrants.Read(native, identity)!])
        };
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(native, owner, 1, acquisitions)!));
        var request = new NativeEffectiveCreatureRequest(native.RulesetId, native.Fingerprint, "monster." + species,
            "ordinary-a", []);
        var projected = new NativeCreatureProjector(native).ProjectEffective(request);
        var health = new NativeHealthState(request.OccurrenceId, 1, maximum, 1, null, false, false,
            projected.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 1, health, []);
        var state = new NativeCompanionLifecycleReceivingState(owner, 1, new(ownerId, 0, []), acquisitions, [], individual);
        var relationship = new NativeCompanionRelationship(ownerId, "ordinary-bond", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleOperation op, string procedure,
            NativeCompanionRelationship? proposed = null) =>
            NativeCompanionLifecycleReceiving.Plan(native, state, new(native.RulesetId, native.Fingerprint, 1,
                new(request.OccurrenceId, 1, 1),
                new(procedure + "-event", state.Relationships.Revision, ownerId, relationship.RelationshipId,
                    new(procedure, invocation.OccurrenceId, op, NativeCompanionPersistence.Bonded), proposed)), authority);
        var bond = Plan(NativeCompanionLifecycleOperation.Bond, "bond", relationship);
        Assert.Equal("ready-for-owner-commit", bond.Status);
        Assert.Equal(speed, bond.EffectiveCreature!.Values["movement." + mode].Value);
        Assert.Null(bond.EntitlementHealth);
        state = state with { Relationships = bond.Relationships! };
        var dismiss = Plan(NativeCompanionLifecycleOperation.Dismiss, "dismiss");
        Assert.Equal("ready-for-owner-commit", dismiss.Status);
        state = state with { Relationships = dismiss.Relationships! };
        var returned = Plan(NativeCompanionLifecycleOperation.Return, "return");
        Assert.Equal("ready-for-owner-commit", returned.Status);
        Assert.Equal(request.OccurrenceId, Assert.Single(returned.Relationships!.Maintained).CreatureOccurrenceId);
        Assert.Null(returned.EntitlementHealth);
        Assert.Equal(1, state.Individual.Health.CurrentHitPoints);
        Assert.All(state.Individual.Health.HitDice, d => Assert.Equal(0, d.Remaining));
        // The actual second bond uses a complete independent roster. An
        // explicit increase permits another maintained slot; neither slot
        // gains an extra deployed allowance or transfers its personal state.
        var secondRequest = request with { OccurrenceId = "ordinary-b" };
        var secondProjection = new NativeCreatureProjector(native).ProjectEffective(secondRequest);
        var second = new NativeCompanionIndividualEvidence(secondRequest, 2,
            new("ordinary-b", 2, maximum, maximum, null, false, false,
                secondProjection.HitDice.Select(d => new NativeHitDiePool(d, d.Maximum)).ToArray()), []);
        var secondRelationship = relationship with { RelationshipId = "ordinary-second-bond",
            CreatureOccurrenceId = "ordinary-b", Deployment = NativeCompanionDeployment.Dismissed };
        var rosterState = state with { Relationships = returned.Relationships!, Individual = second,
            OtherIndividuals = [individual] };
        var secondBond = new NativeCompanionLifecycleReceivingRequest(native.RulesetId, native.Fingerprint, 1,
            new("ordinary-b", 2, 2), new("second-bond", rosterState.Relationships.Revision, ownerId,
                secondRelationship.RelationshipId,
                new("bond", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Bond, NativeCompanionPersistence.Bonded),
                secondRelationship), OtherIndividualRevisions: [new("ordinary-a", 1, 1)]);
        var rejected = NativeCompanionLifecycleReceiving.Plan(native, rosterState, secondBond, authority);
        Assert.NotEqual("ready-for-owner-commit", rejected.Status);
        var expanded = rosterState with { CapacityGrants = [new(ownerId, "verified-capacity", new(2, 1, 1))] };
        Assert.Equal("incomplete-roster-evidence", NativeCompanionLifecycleReceiving.Plan(native,
            expanded, secondBond with { OtherIndividualRevisions = [] }, authority).Status);
        var secondPlan = NativeCompanionLifecycleReceiving.Plan(native, expanded, secondBond, authority);
        Assert.Equal("ready-for-owner-commit", secondPlan.Status);
        Assert.Equal(2, secondPlan.Relationships!.Maintained.Count);
        Assert.Equal(1, secondPlan.Relationships.Maintained.Count(r => r.Deployment == NativeCompanionDeployment.Deployed));
        Assert.Null(secondPlan.EntitlementHealth);
        Assert.Equal(1, Assert.Single(secondPlan.Revisions!, r => r.Domain == "health" &&
            r.OwnerId == "ordinary-a").CandidateRevision);
    }

    private sealed class LifecycleReceivingAuthority : INativeCompanionAttachmentReceivingAuthority,
        INativeCompanionStatisticReceivingAuthority, INativeCompanionEstablishmentLifecycleAuthority,
        INativeCompanionTransformationReceivingAuthority
    {
        public bool CanReceiveTransformationAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionTransformationReceivingRequest request, NativeCreatureEstablishmentEvidence establishment,
            NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        internal NativeCompanionEstablishmentLifecycleEvidence? Compound;
        internal NativeCreatureEstablishmentEvidence? Creation;
        internal bool CreationUnused = true, AllowCreation = true;
        internal bool AllowSync = false;
        public bool AuthorizesSynchronization(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionSynchronizationReceivingRequest request, IReadOnlyList<NativeCreatureSynchronizationDependency> prior,
            IReadOnlyList<NativeCreatureSynchronizationDependency> current) => AllowSync;
        public bool CanReceiveSynchronizationAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionSynchronizationReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        public NativeCompanionEstablishmentLifecycleEvidence? LoadCompound(NativeCompanionOwnerScope scope) =>
            Compound?.Scope == scope ? Compound : null;
        public NativeCreatureEstablishmentEvidence? Load(NativeCreatureEstablishmentScope scope) =>
            Creation?.Scope == scope ? Creation : null;
        public bool IsUnusedOccurrence(NativeCreatureFoundationScope scope) => CreationUnused;
        public bool AuthorizesEstablishment(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence) => AllowCreation;
        public bool CanClaimReceipt(NativeCreatureEstablishmentEvidence evidence, string eventId) => !Claims.Contains(eventId);
        // This fixture only accepts compound establishment: no separate
        // establishment transaction can be received.
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCreatureEstablishmentEvidence evidence,
            NativeCreatureEstablishmentPlan candidate) => false;
        internal NativeCompanionOwnerEvidence? Loaded;
        public NativeCompanionOwnerEvidence? Load(NativeCompanionOwnerScope scope) =>
            Loaded?.Scope == scope ? Loaded : null;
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
        public bool AuthorizesAdvancement(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAdvancementReceivingRequest request) => AllowAdvancement;
        public bool CanReceiveAdvancementAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAdvancementReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        public bool AuthorizesAdvancementBinding(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAdvancementBindingRequest request) => AllowAdvancement;
        public bool CanReceiveAdvancementBindingAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAdvancementBindingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        internal bool AllowElective = true;
        public bool AuthorizesElective(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionElectiveReceivingRequest request) => AllowElective;
        public bool CanReceiveElectiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionElectiveReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        internal bool AllowAdvancement = true;
        internal bool AllowAcquisitionLoss = true;
        internal bool AllowTraining = true;
        internal bool AllowStatistic = true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation observation) => AllowStatistic;
        public bool AuthorizesStatistic(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionStatisticReceivingRequest request) => AllowStatistic;
        public bool CanReceiveStatisticAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionStatisticReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        public bool AuthorizesTraining(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionTrainingReceivingRequest request) => AllowTraining;
        public bool CanReceiveTrainingAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionTrainingReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        public bool AuthorizesAcquisitionLoss(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAdvancementReceivingRequest request, NativeCompanionAcquisitionLoss loss) => AllowAcquisitionLoss;
        public bool CanReceiveAcquisitionLossAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAdvancementReceivingRequest request, NativeCompanionAcquisitionLoss loss,
            NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
        internal bool AllowAttachment = true;
        public bool Authorizes(NativeCompanionRelationshipState state, NativeCompanionInvocationAttachmentCommand command,
            NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> entitlements,
            IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants) => AllowAttachment;
        public bool AuthorizesAttachment(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAttachmentReceivingRequest request) => AllowAttachment;
        public bool CanReceiveAttachmentAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionAttachmentReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => AllowReceive;
    }

    private sealed class ComposedLifecycleAuthority(bool receive = true, bool healthReceive = true,
        bool mapping = true, bool mappingReceive = true)
        : NativeConditionOccurrenceResolutionTests.ExecutionAuthority(receive: healthReceive,
            allowMapping: mapping, allowTargetReceive: mappingReceive),
            INativeCompanionLifecycleReceivingAuthority
    {
        internal HashSet<string> Claims = new(StringComparer.Ordinal);
        public bool Authorizes(NativeCompanionRelationshipState state, NativeCompanionLifecycleCommand command,
            NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> entitlements,
            IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants) => true;
        public bool AuthorizesLifecycle(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionLifecycleReceivingRequest request) => true;
        public bool CanClaimReceipts(NativeCompanionLifecycleReceivingState state, IReadOnlyList<string> ids) =>
            ids.All(id => !Claims.Contains(id));
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionLifecycleReceivingState state,
            NativeCompanionLifecycleReceivingRequest request, NativeCompanionLifecycleReceivingPlan candidate) => receive;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompanionRecoveryFromZeroReceivesExactHealthConditionMagicAndEventCandidate(bool mappedActor)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native", "conditions.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var source = Path.Combine(dir!.FullName, "data", "rulesets", "first-party-001", "native");
        var destination = Path.Combine(root, "first-party-001", "native");
        File.Copy(Path.Combine(source, "conditions.json"), Path.Combine(destination, "conditions.json"));
        var native = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var identity = new NativeFeatureAcquisitionIdentity("class-feature.a.access", "class.a", "track-a", 1,
            NativeAutomaticClassAcquisition.DecisionId, 1);
        NativeVerifiedRecipientAcquisitionProjection[] scopes = [
            new(owner, 7, native.RulesetId, native.Fingerprint, "class.a", "track-a", 1,
                [NativeRecipientFeatureGrants.Read(native, identity)!])
        ];
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(native, owner, 7, scopes)!));
        var request = new NativeEffectiveCreatureRequest(native.RulesetId, native.Fingerprint,
            "monster.native-test-runner", "runner-a", []);
        var projected = new NativeCreatureProjector(native).ProjectEffective(request);
        var h = new NativeHealthState(request.OccurrenceId, 5, 11, 0, null, false, false,
            projected.HitDice.Select(d => new NativeHitDiePool(d, 0)).ToArray());
        var individual = new NativeCompanionIndividualEvidence(request, 3, h,
            projected.Resources.Select(r => r with { Current = 1 }).ToArray());
        var rel = new NativeCompanionRelationship(ownerId, "relationship-a", request.DefinitionId,
            request.OccurrenceId, NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var targetActorId = mappedActor ? "encounter-runner" : h.OwnerId;
        var zero = new NativeConditionOccurrence(targetActorId, "condition.unconscious", "hp");
        var independent = new NativeConditionOccurrence(targetActorId, "condition.helpless", "spell");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", native.RulesetId, native.Fingerprint,
            0, [zero, independent]);
        var magic = new NativeMagicLifecycleSnapshot(native.RulesetId, native.Fingerprint, "magic", 2, 1, [], [], []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var events = new NativeCombatEventState("encounter", 2,
            [new(new("heal", ownerId, "healing-source", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var mapping = mappedActor ? new NativeCombatTargetContext(native.RulesetId, native.Fingerprint, "encounter",
            "mapping", 2, new(ownerId, "combatant-model.standard", "size.medium"),
            new(targetActorId, "combatant-model.standard", "size.medium"),
            new(targetActorId, targetActorId, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                h.OwnerId, h.Revision)) : null;
        var activities = mappedActor ? new[] {
            NativeCombatActivityResolution.Initialize("encounter", ownerId, NativeActionBudgetExperiment.Independent).State!,
            NativeCombatActivityResolution.Initialize("encounter", targetActorId, NativeActionBudgetExperiment.Independent).State!
        } : [];
        var execution = new NativeCombatHealthExecutionState(h, magic, conditions, grapples, events, activities);
        var state = new NativeCompanionLifecycleReceivingState(owner, 7, new(ownerId, 1, [rel]), scopes, [],
            individual, CombatRecoveryState: execution, CombatRecoveryMappingRevision: mappedActor ? 2 : null);
        var command = new NativeHealthCommand("heal", h.Revision, NativeHealthOperation.Heal, 4);
        var recovery = new NativeCombatRecoveryRequest("encounter", targetActorId, h.OwnerId, "healing-source",
            native.RulesetId, native.Fingerprint, command, "hp");
        var cm = new NativeConditionMagicRequest(new("condition", conditions.ScopeId, conditions.Revision,
            [new(zero, false)]), magic.ScopeId, magic.Revision, []);
        var combat = new NativeCombatHealthExecutionRequest(new("checkpoint", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "heal", EvidenceId: "healed", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, grapples.Revision,
            Recovery: recovery, Consequences: new(cm, grapples.Revision, []));
        var r = new NativeCompanionLifecycleReceivingRequest(native.RulesetId, native.Fingerprint, 7,
            new(h.OwnerId, 3, h.Revision), new("restore-event", 1, ownerId, rel.RelationshipId,
                new("restore", invocation.OccurrenceId, NativeCompanionLifecycleOperation.Restore, rel.Persistence)),
            Recovery: command, CombatRecovery: combat, CombatRecoveryMapping: mapping);
        var authority = new ComposedLifecycleAuthority();
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleReceivingRequest req,
            ComposedLifecycleAuthority? verifier = null) =>
            NativeCompanionLifecycleReceiving.Plan(native, state, req, verifier ?? authority);
        var accepted = Plan(r);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(4, accepted.Recovery!.State!.CurrentHitPoints);
        Assert.Same(accepted.Recovery.State, accepted.ComposedRecovery!.Health);
        Assert.Equal(6, Assert.Single(accepted.Revisions!, x => x.Domain == "health").CandidateRevision);
        Assert.Contains(independent, accepted.ComposedRecovery.Conditions!.Snapshot!.Roots);
        Assert.Contains(new NativeConditionOccurrence(targetActorId, "condition.prone", "hp"),
            accepted.ComposedRecovery.Conditions.Snapshot.Roots);
        if (mappedActor)
        {
            Assert.Contains(accepted.Revisions!, v => v.Domain == "target-mapping" &&
                v.OwnerId == "mapping" && v.ExpectedRevision == 2 && v.CandidateRevision == 2);
            Assert.Equal("unauthorized", Plan(r, new ComposedLifecycleAuthority(mapping: false)).Status);
            Assert.Null(Plan(r, new ComposedLifecycleAuthority(mappingReceive: false)).Recovery);
            Assert.Equal("stale-revision", Plan(r with { CombatRecoveryMapping = mapping! with { ExpectedMappingRevision = 1 } }).Status);
            Assert.Equal("invalid-input", Plan(r with { CombatRecoveryMapping = null }).Status);
            Assert.Equal("invalid-input", Plan(r with { CombatRecoveryMapping = mapping! with {
                Target = mapping.Target with { ReceiverOwnerId = "unrelated" } } }).Status);
        }
        Assert.DoesNotContain(zero, accepted.ComposedRecovery.Conditions.Snapshot.Roots);
        Assert.Contains("condition", accepted.NewReceiptIds!);
        Assert.Contains("checkpoint", accepted.NewReceiptIds!);
        Assert.Contains("restore-event", accepted.NewReceiptIds!);
        Assert.Contains("heal", accepted.NewReceiptIds!);
        Assert.Equal(4, accepted.NewReceiptIds!.Count);
        Assert.Equal(rel, Assert.Single(accepted.Relationships!.Maintained));
        Assert.Equal(0, h.CurrentHitPoints);
        Assert.Contains(zero, conditions.Roots);
        Assert.Null(Plan(r, new ComposedLifecycleAuthority(receive: false)).ComposedRecovery);
        Assert.Null(Plan(r, new ComposedLifecycleAuthority(healthReceive: false)).Recovery);
        Assert.Equal("invalid-input", Plan(r with { CombatRecovery = combat with
        {
            Recovery = recovery with { TargetId = "unrelated" }
        }}).Status);
        Assert.Equal("invalid-input", Plan(r with { CombatRecovery = combat with
        {
            Consequences = new(cm with { Conditions = cm.Conditions with { Changes = [new(independent, false)] } },
                grapples.Revision, [])
        }}).Status);
        authority.Claims.Add("condition");
        Assert.Equal("duplicate-event", Plan(r).Status);
    }

    [Fact]
    public void ExplicitEphemeralManifestationRetainsIndividualUntilAuthorizedReplacementOrRelease()
    {
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var source = new NativeNonClassAcquisitionIdentity("feat", "receipt.manifest", 2);
        var identity = new NativeFeatureAcquisitionIdentity("feat.test-bond", "feat.test-bond", null, 0, NonClass: source);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 7, catalog.RulesetId, catalog.Fingerprint, null, null, 0,
                [NativeRecipientFeatureGrants.Read(catalog, identity)!], source)
        };
        var invocation = Assert.Single(NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 7, acquisitions)!));
        NativeCompanionIndividualEvidence Individual(string id, int hp, int dice, int resource)
        {
            var request = Request(id);
            var projected = projector.ProjectEffective(request);
            return new(request, 5, new(id, 3, projected.Values["hit-points.maximum"].Value!.Value,
                hp, null, false, false, projected.HitDice.Select(d => new NativeHitDiePool(d, dice)).ToArray()),
                projected.Resources.Select(r => r with { Current = resource }).ToArray());
        }
        var individual = Individual("runner-a", 4, 0, 1);
        var successor = Individual("runner-b", 7, 1, 2);
        var relationship = new NativeCompanionRelationship(ownerId, "ephemeral-a", individual.Projection.DefinitionId,
            individual.Projection.OccurrenceId, NativeCompanionPersistence.Ephemeral, NativeCompanionDeployment.Deployed,
            [invocation.OccurrenceId]);
        var state = new NativeCompanionLifecycleReceivingState(owner, 7, new(ownerId, 0, []), acquisitions, [], individual);
        var authority = new LifecycleReceivingAuthority();
        NativeCompanionIndividualRevision Revision(NativeCompanionIndividualEvidence e) =>
            new(e.Projection.OccurrenceId, e.StateRevision, e.Health.Revision);
        NativeCompanionLifecycleReceivingRequest Command(NativeCompanionLifecycleOperation operation, string procedure,
            NativeCompanionRelationship? proposed = null, NativeCompanionManifestationContinuity? continuity = null) =>
            new(catalog.RulesetId, catalog.Fingerprint, state.CharacterRevision, Revision(state.Individual),
                new(procedure + "-" + state.Relationships.Revision, state.Relationships.Revision, ownerId,
                    relationship.RelationshipId, new(procedure, invocation.OccurrenceId, operation,
                        NativeCompanionPersistence.Ephemeral, continuity), proposed),
                state.Replacement is { } next ? Revision(next) : null);
        NativeCompanionLifecycleReceivingPlan Plan(NativeCompanionLifecycleReceivingRequest command) =>
            NativeCompanionLifecycleReceiving.Plan(catalog, state, command, authority);
        void Receive(NativeCompanionLifecycleReceivingPlan plan)
        {
            Assert.Equal("ready-for-owner-commit", plan.Status);
            Assert.Null(plan.Recovery);
            Assert.Null(plan.EntitlementHealth);
            Assert.Null(plan.EntitlementResources);
            foreach (var receipt in plan.NewReceiptIds!) Assert.True(authority.Claims.Add(receipt));
            state = state with { Relationships = plan.Relationships!,
                Individual = state.Replacement ?? state.Individual, Replacement = null };
        }
        Receive(Plan(Command(NativeCompanionLifecycleOperation.Acquire, "manifest", relationship)));
        Assert.Equal("unresolved-lifecycle", Plan(Command(NativeCompanionLifecycleOperation.Dismiss, "dismiss")).Status);
        var dismiss = Command(NativeCompanionLifecycleOperation.Dismiss, "dismiss",
            continuity: NativeCompanionManifestationContinuity.RetainIndividual);
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(dismiss).Status);
        authority.AllowReceive = true;
        Receive(Plan(dismiss));
        Assert.Equal(NativeCompanionDeployment.Dismissed, Assert.Single(state.Relationships.Maintained).Deployment);
        Assert.Equal("stale-revision", Plan(dismiss).Status);
        Receive(Plan(Command(NativeCompanionLifecycleOperation.Return, "return",
            continuity: NativeCompanionManifestationContinuity.RetainIndividual)));
        Assert.Equal(relationship, Assert.Single(state.Relationships.Maintained));
        Assert.Same(individual, state.Individual);
        Assert.Equal(4, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(0, Assert.Single(state.Individual.Health.HitDice).Remaining);
        Assert.Equal(1, Assert.Single(state.Individual.Resources).Current);
        state = state with { Replacement = successor };
        Receive(Plan(Command(NativeCompanionLifecycleOperation.Replace, "replace",
            relationship with { CreatureOccurrenceId = successor.Projection.OccurrenceId })));
        Assert.Same(successor, state.Individual);
        Assert.Equal(7, state.Individual.Health.CurrentHitPoints);
        Assert.Equal(1, Assert.Single(state.Individual.Health.HitDice).Remaining);
        Assert.Equal(2, Assert.Single(state.Individual.Resources).Current);
        Receive(Plan(Command(NativeCompanionLifecycleOperation.Release, "release")));
        Assert.Empty(state.Relationships.Maintained);
        Assert.Same(successor, state.Individual);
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

    private sealed class TestHealthAuthority(string owner = "runner-a", string eventId = "heal-a") : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) =>
            state.OwnerId == owner && command.EventId == eventId;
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
    private static System.Text.Json.JsonElement FlatPayload(NativeRuleEntity? definition)
    {
        Assert.True(NativeTraitDefinitionCatalog.TryReadFlatMechanicalPayload(definition, out var payload));
        return payload;
    }
}
