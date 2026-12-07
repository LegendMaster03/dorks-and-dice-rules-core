using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatAttackConditionIntegrationTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(),
            "rulescore-combat-check-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }

        public Fixture()
        {
            var pkg = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(pkg, "native"));
            File.WriteAllText(Path.Combine(pkg, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(pkg, "native", "conditions.json"), """
                {"conditions":[
                  {"id":"condition.fear-a","name":"Fear A","kind":"condition","effects":[{"type":"roll-modifier","appliesTo":"saving-throw","operation":"add","value":-2,"nonStackingGroup":"fear"}]},
                  {"id":"condition.fear-b","name":"Fear B","kind":"condition","effects":[{"type":"roll-modifier","appliesTo":"saving-throw","operation":"add","value":-2,"nonStackingGroup":"fear"}]},
                  {"id":"condition.auto-fail","name":"Automatic Failure","kind":"condition","effects":[{"type":"saving-throw","ability":"dexterity","result":"automatic-failure"}]},
                  {"id":"condition.save-hindered","name":"Save Hindered","kind":"condition","effects":[{"type":"roll-mode","appliesTo":"saving-throw","mode":"disadvantage","ability":"dexterity"}]},
                  {"id":"condition.attacker-hindered","name":"Attacker Hindered","kind":"condition",
                   "effects":[{"type":"roll-mode","appliesTo":"attack-roll","mode":"disadvantage"}]},
                  {"id":"condition.attacker-assisted","name":"Attacker Assisted","kind":"condition",
                   "effects":[{"type":"roll-mode","appliesTo":"attack-roll","mode":"advantage"}]},
                  {"id":"condition.defender-protected","name":"Defender Protected","kind":"condition",
                   "effects":[{"type":"roll-mode","appliesTo":"attack-roll","mode":"disadvantage",
                    "subject":"attacks-against-affected-creature"}]},
                  {"id":"condition.defender-exposed","name":"Defender Exposed","kind":"condition",
                   "effects":[{"type":"roll-mode","appliesTo":"attack-roll","mode":"advantage",
                    "subject":"attacks-against-affected-creature"}]},
                  {"id":"condition.flat-footed-fixture","name":"Flat-Footed Fixture","kind":"condition",
                   "effects":[{"type":"defense-adjustment","operation":"suppress-contributions",
                    "contributions":["positive-dexterity","dodge"]}]},
                  {"id":"condition.prone-fixture","name":"Prone Fixture","kind":"condition",
                   "effects":[
                     {"type":"defense-adjustment","operation":"add-modifier",
                      "defense":"armor-class","value":-4,
                      "when":{"incomingAttackType":"melee"}},
                     {"type":"defense-adjustment","operation":"add-modifier",
                      "defense":"armor-class","value":4,
                      "when":{"incomingAttackType":"ranged"}}
                   ]},
                  {"id":"condition.unknown-fixture","name":"Unknown Fixture","kind":"condition",
                   "effects":[{"type":"roll-mode","appliesTo":"attack-roll",
                    "mode":"advantage","when":{"notImplemented":true}}]}
                ]}
                """);
            Catalog = NativeCatalogLoader.Load(
                NativeRulesetLayout.Resolve(root, "first-party-001"));
        }

        public NativeCombatAttackRequest Attack(
            string kind = "melee", NativeDefenseProfile profile = NativeDefenseProfile.Normal,
            IReadOnlyList<string>? attacker = null, IReadOnlyList<string>? defender = null,
            NativeRollMode baseMode = NativeRollMode.Normal,
            NativeEffectContext? defenderFacts = null) =>
            new("first-party-001", Catalog.Fingerprint, kind,
                2, 12, null, profile,
                new Dictionary<string, int> { ["armor"] = 2, ["dexterity"] = 3 },
                attacker, defender, baseMode, DefenderFacts: defenderFacts);

        public void Dispose() => Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void OppositeConditionRollModesCancelBeforeUsingDice()
    {
        using var fixture = new Fixture();
        var resolution = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(attacker: ["condition.attacker-hindered"],
                defender: ["condition.defender-exposed"]));
        Assert.Equal("resolved", resolution.Status);
        Assert.Equal(NativeRollMode.Normal, resolution.RollMode);
        Assert.Equal(15, resolution.ArmorClass);
        Assert.False(resolution.Hit);
    }

    [Theory]
    [InlineData(true, NativeRollMode.Normal)]
    [InlineData(false, NativeRollMode.Normal)]
    [InlineData(true, NativeRollMode.Advantage)]
    [InlineData(false, NativeRollMode.Disadvantage)]
    public void CancellationWithinOneRoleStillCancelsOtherRoleAndBaseGrants(
        bool attackerHasBoth, NativeRollMode baseMode)
    {
        using var fixture = new Fixture();
        var result = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(
                attacker: attackerHasBoth
                    ? ["condition.attacker-hindered", "condition.attacker-assisted"]
                    : ["condition.attacker-hindered"],
                defender: attackerHasBoth
                    ? ["condition.defender-exposed"]
                    : ["condition.defender-exposed", "condition.defender-protected"],
                baseMode: baseMode));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeRollMode.Normal, result.RollMode);
    }

    [Fact]
    public void EmphasisCompositionCancelsDirectionalGrantsFirst()
    {
        using var fixture = new Fixture();
        var result = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(attacker: ["condition.attacker-hindered", "condition.attacker-assisted"],
                baseMode: NativeRollMode.Emphasis));
        Assert.Equal("roll-required", result.Status);
        Assert.Equal(NativeRollMode.Emphasis, NativeRolls.Compose(true, true, true));
        Assert.Equal(NativeRollMode.Emphasis, NativeRolls.Compose(false, false, true));
        Assert.Equal(NativeRollMode.Advantage, NativeRolls.Compose(true, false, true));
        Assert.Equal(NativeRollMode.Disadvantage, NativeRolls.Compose(false, true, true));
    }

    [Fact]
    public void ApprovedTouchAndFlatFootedProfilesUseSharedDefenseFormula()
    {
        using var fixture = new Fixture();
        var touch = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(profile: NativeDefenseProfile.Touch));
        Assert.Equal(13, touch.ArmorClass);
        Assert.True(touch.Hit);
        var flat = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(profile: NativeDefenseProfile.FlatFooted));
        Assert.Equal(12, flat.ArmorClass);
        var combined = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(profile: NativeDefenseProfile.TouchFlatFooted));
        Assert.Equal(10, combined.ArmorClass);
    }

    [Theory]
    [InlineData(NativeDefenseProfile.Normal, 16)]
    [InlineData(NativeDefenseProfile.Touch, 8)]
    [InlineData(NativeDefenseProfile.FlatFooted, 16)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, 8)]
    public void DenialOfActiveAvoidanceRetainsOnlyTheApplicableArmorContributions(
        NativeDefenseProfile profile, int expected)
    {
        using var fixture = new Fixture();
        var request = fixture.Attack(profile: profile, defender: ["condition.flat-footed-fixture"]) with
        {
            DefenderContributions = new Dictionary<string, int>
            {
                ["armor"] = 6, ["armor-avoidance"] = -2, ["dexterity"] = 3, ["dodge"] = 2
            }
        };
        var result = NativeCombatAttackResolver.Resolve(fixture.Catalog, request);
        Assert.Equal(expected, result.ArmorClass);
    }

    [Fact]
    public void DefenderProneAttackTypeChangesDefenseInCorrectDirection()
    {
        using var fixture = new Fixture();
        var melee = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(defender: ["condition.prone-fixture"]));
        var ranged = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(kind: "ranged", defender: ["condition.prone-fixture"]));
        Assert.Equal(11, melee.ArmorClass);
        Assert.Equal(19, ranged.ArmorClass);
        Assert.True(melee.Hit);
        Assert.False(ranged.Hit);
    }

    [Fact]
    public void FactsCannotOverrideAuthoritativeAttackType()
    {
        using var fixture = new Fixture();
        var result = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(defenderFacts: new NativeEffectContext(
                Qualifiers: new Dictionary<string, string> { ["incomingAttackType"] = "ranged" })));
        Assert.Equal("invalid-input", result.Status);
        Assert.Null(result.Hit);
    }

    [Fact]
    public void UnknownConditionsAndPredicatesDoNotResolveAsNormalHits()
    {
        using var fixture = new Fixture();
        var unknown = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(attacker: ["condition.no-such-condition"]));
        Assert.Equal("unsupported", unknown.Status);
        Assert.NotEmpty(unknown.Issues);
        var predicate = NativeCombatAttackResolver.Resolve(fixture.Catalog,
            fixture.Attack(attacker: ["condition.unknown-fixture"]));
        Assert.Equal("unsupported", predicate.Status);
    }

    [Fact]
    public void VersionOrDefenseMismatchIsRejected()
    {
        using var fixture = new Fixture();
        var request = fixture.Attack();
        Assert.Equal("ruleset-version-mismatch",
            NativeCombatAttackResolver.Resolve(fixture.Catalog,
                request with { Fingerprint = "old" }).Status);
        Assert.Equal("invalid-input",
            NativeCombatAttackResolver.Resolve(fixture.Catalog,
                request with { DefenderContributions = new Dictionary<string, int>
                    { ["unverified-ac"] = 2 } }).Status);
    }

    private sealed class AttackAuthority(bool allowed = true) : INativeCombatAttackAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => allowed;
    }

    private static NativeVerifiedCombatAttackRequest Verified(Fixture fixture,
        NativeDefenseProfile profile = NativeDefenseProfile.Normal) =>
        new("encounter", "attack-event", "attacker", "defender", "weapon",
            fixture.Catalog.RulesetId, fixture.Catalog.Fingerprint, "melee",
            "size.huge", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [new("class", 36)],
                NativeCombatAttackSourceKind.Weapon, 3, 1, NativeCombatWeaponQualification.Proficient),
            12, null, profile,
            new Dictionary<string, int> { ["armor"] = 2, ["dexterity"] = 3, ["size"] = -4 });

    [Theory]
    [InlineData(NativeDefenseProfile.Normal, 17)]
    [InlineData(NativeDefenseProfile.Touch, 15)]
    [InlineData(NativeDefenseProfile.FlatFooted, 14)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, 12)]
    public void VerifiedAttackReplacesAbsoluteSizeAcrossAllProfiles(NativeDefenseProfile profile, int ac)
    {
        using var fixture = new Fixture();
        var r = Verified(fixture, profile);
        var result = NativeVerifiedCombatAttack.Resolve(fixture.Catalog, r, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(2, result.RelativeSizeModifier);
        Assert.Equal(ac, result.Attack!.ArmorClass);
        Assert.Equal(25, result.Attack.AttackTotal);
        Assert.Equal(-4, r.DefenderContributions!["size"]);
        Assert.Equal(9, result.Training!.BaseAttackBonus);
        Assert.Equal(5, result.Training.ProficiencyModifier);
        Assert.Equal(13, result.Training.AttackBonus);
    }

    [Theory]
    [InlineData(NativeDefenseProfile.Normal, 29)]
    [InlineData(NativeDefenseProfile.Touch, 21)]
    [InlineData(NativeDefenseProfile.FlatFooted, 23)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, 15)]
    public void VerifiedAttackDerivesFromIntrinsicBaseWithRelativeSizeAndTypedDefenses(NativeDefenseProfile profile, int expected)
    {
        using var fixture = new Fixture();
        var parts = new Dictionary<string, int>
        {
            ["natural-armor"] = 2, ["external-natural-armor"] = 2,
            ["size"] = -1, ["intrinsic-deflection"] = 1, ["deflection"] = 2,
            ["armor"] = 3, ["shield"] = 1, ["dexterity"] = 3, ["dodge"] = 3
        };
        // Intrinsic Base 12; replace -1 with +2 only in the derived profile.
        Assert.Equal(12, NativeDefenses.EvaluateBase(parts));
        var r = Verified(fixture, profile) with { DefenderContributions = parts };
        var result = NativeVerifiedCombatAttack.Resolve(fixture.Catalog, r, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.Attack!.ArmorClass);
        Assert.Equal(12, NativeDefenses.EvaluateBase(parts));
        Assert.Equal(-1, parts["size"]);
    }

    [Theory]
    [InlineData("size.small", "size.colossal", -5)]
    [InlineData("size.fine", "size.fine", 0)]
    [InlineData("size.colossal", "size.fine", 8)]
    public void RelativeSizeAndConditionDefenseCompose(string attacker, string defender, int difference)
    {
        using var fixture = new Fixture();
        var r = Verified(fixture) with
        {
            AttackerSizeId = attacker, DefenderSizeId = defender,
            DefenderConditionIds = ["condition.prone-fixture"]
        };
        var result = NativeVerifiedCombatAttack.Resolve(fixture.Catalog, r, new AttackAuthority());
        Assert.Equal(difference, result.RelativeSizeModifier);
        Assert.Equal(11 + difference, result.Attack!.ArmorClass);
    }

    [Theory]
    [InlineData(NativeCombatAttackSourceKind.Weapon, NativeCombatWeaponQualification.Proficient, 13)]
    [InlineData(NativeCombatAttackSourceKind.Weapon, NativeCombatWeaponQualification.Nonproficient, 8)]
    [InlineData(NativeCombatAttackSourceKind.Spell, NativeCombatWeaponQualification.Unknown, 13)]
    [InlineData(NativeCombatAttackSourceKind.Unarmed, NativeCombatWeaponQualification.Unknown, 13)]
    [InlineData(NativeCombatAttackSourceKind.Natural, NativeCombatWeaponQualification.Unknown, 13)]
    public void ApprovedTrainingDoesNotStackBabAndProficiency(NativeCombatAttackSourceKind kind,
        NativeCombatWeaponQualification qualification, int expected)
    {
        var result = NativeCombatAttackModifiers.Resolve(new(NativeProficiencyPlaytest.PolicyId,
            [new("class-a", 20), new("class-b", 16)], kind, 3, 1, qualification));
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.AttackBonus);
    }

    [Fact]
    public void VerifiedAttackRequiresCompleteQualificationAndExplicitPolicy()
    {
        using var fixture = new Fixture();
        var r = Verified(fixture);
        var authority = new AttackAuthority();
        Assert.Equal("unauthorized", NativeVerifiedCombatAttack.Resolve(fixture.Catalog, r, new AttackAuthority(false)).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(fixture.Catalog,
            r with { AttackerSizeId = "unknown" }, authority).Status);
        Assert.Equal("ruleset-version-mismatch", NativeVerifiedCombatAttack.Resolve(fixture.Catalog,
            r with { Fingerprint = "old" }, authority).Status);
        Assert.Equal("qualification-required", NativeVerifiedCombatAttack.Resolve(fixture.Catalog,
            r with { Training = r.Training with { WeaponQualification = NativeCombatWeaponQualification.Unknown } }, authority).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(fixture.Catalog,
            r with { Training = r.Training with { PolicyId = "default" } }, authority).Status);
        Assert.Equal("invalid-input", NativeCombatAttackModifiers.Resolve(
            r.Training with { AbilityModifier = int.MaxValue }).Status);
        Assert.Equal("invalid-input", NativeCombatAttackModifiers.Resolve(
            r.Training with { Kind = NativeCombatAttackSourceKind.Spell }).Status);
    }

    [Theory]
    [InlineData(NativeCombatAttackSourceKind.Unarmed, NativeCombatWeaponQualification.Proficient)]
    [InlineData(NativeCombatAttackSourceKind.Unarmed, NativeCombatWeaponQualification.Nonproficient)]
    [InlineData(NativeCombatAttackSourceKind.Natural, NativeCombatWeaponQualification.Proficient)]
    [InlineData(NativeCombatAttackSourceKind.Natural, NativeCombatWeaponQualification.Nonproficient)]
    public void AnatomicalAttackDoesNotAcceptEquipmentQualification(NativeCombatAttackSourceKind kind,
        NativeCombatWeaponQualification qualification)
    {
        var result = NativeCombatAttackModifiers.Resolve(new(NativeProficiencyPlaytest.PolicyId,
            [new("class", 36)], kind, 3, 1, qualification));
        Assert.Equal("invalid-input", result.Status);
    }

    [Fact]
    public void VerifiedPostureModifiersComposeBeforeDefenseProfileSuppression()
    {
        using var f = new Fixture();
        var r = Verified(f);
        var attacker = new NativeDefensePosture("partial", "defense", NativeDefensePostureMode.Partial,
            new(r.AttackerId, "next-attacker-turn", NativeEffectBoundaryPhase.Start));
        var defender = new NativeDefensePosture("total", "defense", NativeDefensePostureMode.Total,
            new(r.DefenderId, "next-defender-turn", NativeEffectBoundaryPhase.Start));
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { AttackerPosture = attacker, DefenderPosture = defender }, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(21, result.Attack!.AttackTotal);
        Assert.Equal(21, result.Attack.ArmorClass);
        result = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { DefenderPosture = defender, DefenseProfile = NativeDefenseProfile.FlatFooted }, new AttackAuthority());
        Assert.Equal(14, result.Attack!.ArmorClass);
        Assert.Equal("incompatible-activity", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { AttackerPosture = attacker with { Mode = NativeDefensePostureMode.Total } }, new AttackAuthority()).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { DefenderPosture = attacker }, new AttackAuthority()).Status);
    }

    [Theory]
    [InlineData("dexterity", NativeRollMode.Advantage)]
    [InlineData("reflex", NativeRollMode.Advantage)]
    [InlineData("constitution", NativeRollMode.Normal)]
    [InlineData("fortitude", NativeRollMode.Normal)]
    [InlineData("will", NativeRollMode.Normal)]
    public void TotalDefenseGrantsAdvantageOnlyToDexterityAndReflexSaves(string save, NativeRollMode expected)
    {
        using var f = new Fixture();
        var posture = new NativeDefensePosture("total", "defense", NativeDefensePostureMode.Total,
            new("actor", "next-turn", NativeEffectBoundaryPhase.Start));
        var result = NativeDefensePostureEffects.ResolveSaveMode(f.Catalog, "actor", posture, save, []);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.Mode);
        result = NativeDefensePostureEffects.ResolveSaveMode(f.Catalog, "actor",
            posture with { Mode = NativeDefensePostureMode.Partial }, save, []);
        Assert.Equal(NativeRollMode.Normal, result.Mode);
    }

    [Fact]
    public void TotalDefenseSaveAdvantageCancelsDisadvantageWithoutErasingRawGrantFlags()
    {
        using var f = new Fixture();
        var posture = new NativeDefensePosture("total", "defense", NativeDefensePostureMode.Total,
            new("actor", "next-turn", NativeEffectBoundaryPhase.Start));
        Assert.Equal(NativeRollMode.Normal, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", posture, "dexterity", ["condition.save-hindered"], otherAdvantageGranted: true).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", posture, "reflex", [], otherDisadvantageGranted: true).Mode);
        Assert.Equal(NativeRollMode.Advantage, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", posture, "reflex", [], emphasis: true).Mode);
        Assert.Equal(NativeRollMode.Emphasis, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", posture, "reflex", [], otherDisadvantageGranted: true, emphasis: true).Mode);
        Assert.Equal("invalid-input", NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "other", posture, "reflex", []).Status);
    }

    [Theory]
    [InlineData(NativeDefenseProfile.Normal, 15)]
    [InlineData(NativeDefenseProfile.Touch, 13)]
    [InlineData(NativeDefenseProfile.FlatFooted, 12)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, 10)]
    public void ChargeBonusIsExactAndExposureAppliesAcrossDefenseProfiles(NativeDefenseProfile profile, int expectedAc)
    {
        using var f = new Fixture();
        var r = Verified(f, profile);
        var grant = new NativeOffensiveAttackGrant("charge", r.EncounterId, r.EventId,
            r.AttackerId, r.DefenderId, r.SourceId, NativeOffensiveFullTurnKind.Charge);
        var exposure = new NativeChargeExposure("other-charge", "charge-source",
            new(r.DefenderId, "next", NativeEffectBoundaryPhase.Start));
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { OffensiveGrant = grant, DefenderChargeExposure = exposure }, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(27, result.Attack!.AttackTotal);
        Assert.Equal(expectedAc, result.Attack.ArmorClass);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { OffensiveGrant = grant with { EventId = "another-attack" } }, new AttackAuthority()).Status);
        Assert.Equal("automatic-critical-required", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { OffensiveGrant = grant with { Kind = NativeOffensiveFullTurnKind.CoupDeGrace } }, new AttackAuthority()).Status);
    }

    [Fact]
    public void FeintSuppressesOnlyPositiveDexterityAndDodgeForExactMeleeAttempt()
    {
        using var f = new Fixture();
        var r = Verified(f);
        var grant = new NativeFeintAttackGrant("feint", r.EncounterId, r.AttackerId, r.DefenderId, r.EventId);
        var defense = new NativeDefensePosture("defense", "source", NativeDefensePostureMode.Total,
            new(r.DefenderId, "next", NativeEffectBoundaryPhase.Start));
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { FeintGrant = grant, DefenderPosture = defense }, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(14, result.Attack!.ArmorClass);
        Assert.Equal(25, result.Attack.AttackTotal);
        result = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { FeintGrant = grant, DefenderContributions = new Dictionary<string, int>
                { ["armor"] = 2, ["dexterity"] = -2, ["dodge"] = 3 } }, new AttackAuthority());
        Assert.Equal(12, result.Attack!.ArmorClass);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { FeintGrant = grant, AttackKind = "ranged" }, new AttackAuthority()).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { FeintGrant = grant with { AttackEventId = "wrong" } }, new AttackAuthority()).Status);
    }

    [Fact]
    public void SqueezingUsesSeparateAttackAndDefenseGrantsAndPreservesCancellation()
    {
        using var f = new Fixture();
        var r = Verified(f);
        var defender = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = new(DefenderSqueezing: true) }, new AttackAuthority());
        Assert.Equal("resolved", defender.Status);
        Assert.Equal(14, defender.Attack!.ArmorClass);
        Assert.Equal(NativeRollMode.Normal, defender.Attack.RollMode);
        var attacker = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = new(AttackerSqueezing: true), SecondDie = 5 }, new AttackAuthority());
        Assert.Equal(NativeRollMode.Disadvantage, attacker.Attack!.RollMode);
        Assert.Equal(5, attacker.Attack.NaturalDie);
        var cancelled = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = new(AttackerSqueezing: true), BaseRollMode = NativeRollMode.Advantage }, new AttackAuthority());
        Assert.Equal(NativeRollMode.Normal, cancelled.Attack!.RollMode);
        Assert.Equal(NativeRollMode.Disadvantage, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", null, "reflex", [], verifiedSqueezing: true).Mode);
        Assert.Equal(NativeRollMode.Normal, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", null, "dexterity", [], verifiedSqueezing: true).Mode);
        var posture = new NativeDefensePosture("defense", "source", NativeDefensePostureMode.Total,
            new("actor", "next", NativeEffectBoundaryPhase.Start));
        Assert.Equal(NativeRollMode.Normal, NativeDefensePostureEffects.ResolveSaveMode(f.Catalog,
            "actor", posture, "reflex", [], verifiedSqueezing: true).Mode);
    }

    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    public void RangedPenaltiesComposeWithoutCancellingLongRange(bool longRange, bool threat,
        bool suppressClose, bool disadvantage)
    {
        using var f = new Fixture();
        var r = Verified(f) with
        {
            AttackKind = "ranged",
            PositionFacts = new(RangedPenalties: new(longRange, threat, suppressClose)),
            SecondDie = disadvantage ? 5 : null
        };
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog, r, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(disadvantage ? NativeRollMode.Disadvantage : NativeRollMode.Normal, result.Attack!.RollMode);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { AttackKind = "melee" }, new AttackAuthority()).Status);
    }

    [Theory]
    [InlineData(NativeDefenseProfile.Normal, 19)]
    [InlineData(NativeDefenseProfile.Touch, 17)]
    [InlineData(NativeDefenseProfile.FlatFooted, 16)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted, 14)]
    public void UnwillingMountMeleeWeaponHalfCoverIsNotDodge(NativeDefenseProfile profile, int expectedAc)
    {
        using var f = new Fixture();
        var r = Verified(f, profile);
        var mounted = new NativeMountedRelationship("mounted", r.DefenderId, r.AttackerId, NativeMountType.Unwilling);
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = new(DefenderMountedRelationship: mounted, MountAttackCanReachRider: true) }, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expectedAc, result.Attack!.ArmorClass);
    }

    [Fact]
    public void MountedCoverDependsOnActualAttackerAttackKindAndAccessibility()
    {
        using var f = new Fixture();
        var r = Verified(f);
        var mount = new NativeMountedRelationship("mounted", r.DefenderId, r.AttackerId, NativeMountType.Unwilling);
        var facts = new NativeAttackPositionFacts(DefenderMountedRelationship: mount, MountAttackCanReachRider: true);
        var authority = new AttackAuthority();
        Assert.Equal("total-cover", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { FirstDie = 20, PositionFacts = facts with { MountAttackCanReachRider = false } }, authority).Status);
        Assert.Equal("evidence-required", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = facts with { MountAttackCanReachRider = null } }, authority).Status);
        Assert.Equal("adjudication-required", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = facts with { AdditionalCoverApplies = true } }, authority).Status);
        Assert.Equal(17, NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { AttackKind = "ranged", PositionFacts = facts }, authority).Attack!.ArmorClass);
        Assert.Equal(17, NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = facts with { DefenderMountedRelationship = mount with { Type = NativeMountType.Controlled } } }, authority).Attack!.ArmorClass);
        Assert.Equal(17, NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = new(DefenderMountedRelationship: mount with { MountId = "other" }) }, authority).Attack!.ArmorClass);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { PositionFacts = facts with { DefenderMountedRelationship = mount with { RiderId = "wrong" } } }, authority).Status);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void ExactSourceResolvedDefensiveAcDoesNotChangeStoredDefense(int bonus)
    {
        using var f = new Fixture();
        var r = Verified(f);
        var grant = new NativeDefensiveEffectGrant(r.EncounterId, "parry-event", r.DefenderId,
            r.AttackerId, r.DefenderId, r.EventId, "parry-source", "parry-grant",
            NativeDefensiveEffectKind.AttackArmorClass, bonus, "settled", EquipmentOccurrenceId: "weapon");
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog, r with { DefensiveAcGrant = grant }, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(17 + bonus, result.Attack!.ArmorClass);
        Assert.Equal(17, NativeVerifiedCombatAttack.Resolve(f.Catalog, r, new AttackAuthority()).Attack!.ArmorClass);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { DefensiveAcGrant = grant with { AttackEventId = "another" } }, new AttackAuthority()).Status);
    }

    private sealed class SaveAuthority(bool allow = true) : INativeSavingThrowAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => allow;
    }
    private static NativeVerifiedSavingThrowRequest Save(Fixture f, string id = "dexterity") =>
        new("encounter", "save-event", "target", "source", f.Catalog.RulesetId, f.Catalog.Fingerprint, id, 15,
            id == "reflex" ? new("dexterity", 3, 1, ExtendedSaveModifier: 2) :
                new("dexterity", 3, 1, true, NativeProficiencyPlaytest.PolicyId, [new("class", 36)]),
            9, null, false, []);

    [Fact]
    public void AbilityAndExtendedSavesUseIndependentTrainingAndSharedAbility()
    {
        using var f = new Fixture();
        var ability = Save(f);
        var extended = Save(f, "reflex");
        var a = NativeVerifiedSavingThrow.Resolve(f.Catalog, ability, new SaveAuthority());
        var b = NativeVerifiedSavingThrow.Resolve(f.Catalog, extended, new SaveAuthority());
        Assert.Equal("resolved", a.Status);
        Assert.Equal(18, a.Total);
        Assert.True(a.Succeeded);
        Assert.Equal(15, b.Total);
        Assert.True(b.Succeeded);
        var untrained = NativeVerifiedSavingThrow.Resolve(f.Catalog,
            ability with { Training = ability.Training with { Proficient = false } }, new SaveAuthority());
        Assert.Equal(13, untrained.Total);
        Assert.False(untrained.Succeeded);
        Assert.Equal("invalid-input", NativeVerifiedSavingThrow.Resolve(f.Catalog,
            extended with { Training = ability.Training }, new SaveAuthority()).Status);
    }

    [Fact]
    public void SaveConditionEffectsRespectExactIdentityAndNonstackingGroup()
    {
        using var f = new Fixture();
        var r = Save(f) with { ConditionIds = ["condition.fear-a", "condition.fear-b", "condition.save-hindered"],
            SecondDie = 4 };
        var result = NativeVerifiedSavingThrow.Resolve(f.Catalog, r, new SaveAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeRollMode.Disadvantage, result.Mode);
        Assert.Equal(11, result.Total);
        Assert.False(result.Succeeded);
        var cancelled = NativeVerifiedSavingThrow.Resolve(f.Catalog,
            r with { AdvantageGranted = true, SecondDie = null }, new SaveAuthority());
        Assert.Equal(NativeRollMode.Normal, cancelled.Mode);
        Assert.Equal(16, cancelled.Total);
        var automatic = NativeVerifiedSavingThrow.Resolve(f.Catalog,
            r with { ConditionIds = ["condition.auto-fail"], FirstDie = null, SecondDie = null }, new SaveAuthority());
        Assert.Equal("resolved", automatic.Status);
        Assert.True(automatic.AutomaticFailure);
        Assert.False(automatic.Succeeded);
        Assert.Null(automatic.NaturalFace);
        var reflex = NativeVerifiedSavingThrow.Resolve(f.Catalog,
            Save(f, "reflex") with { ConditionIds = ["condition.auto-fail"] }, new SaveAuthority());
        Assert.Equal("resolved", reflex.Status);
        Assert.False(reflex.AutomaticFailure);
        Assert.Equal(15, reflex.Total);
    }

    [Fact]
    public void SaveRejectsUnknownEvidenceAndDoesNotInventCriticalOutcome()
    {
        using var f = new Fixture();
        var r = Save(f);
        Assert.Equal("unauthorized", NativeVerifiedSavingThrow.Resolve(f.Catalog, r, new SaveAuthority(false)).Status);
        Assert.Equal("unsupported", NativeVerifiedSavingThrow.Resolve(f.Catalog,
            r with { ConditionIds = ["condition.unknown"] }, new SaveAuthority()).Status);
        var critical = NativeVerifiedSavingThrow.Resolve(f.Catalog,
            r with { FirstDie = 20, CriticalExtremesEnabled = true }, new SaveAuthority());
        Assert.Equal("critical-resolution-required", critical.Status);
        Assert.Null(critical.Succeeded);
        Assert.Equal("reroll-required", NativeVerifiedSavingThrow.Resolve(f.Catalog,
            r with { FirstDie = 1, SecondDie = 20, Emphasis = true }, new SaveAuthority()).Status);
    }
    [Theory]
    [InlineData(NativeDefenseProfile.Normal)]
    [InlineData(NativeDefenseProfile.Touch)]
    [InlineData(NativeDefenseProfile.FlatFooted)]
    [InlineData(NativeDefenseProfile.TouchFlatFooted)]
    public void CoverIsIndependentOfDefenseProfileAndFlankAddsOnce(NativeDefenseProfile profile)
    {
        using var f = new Fixture();
        var r = Verified(f, profile);
        var authority = new AttackAuthority();
        var baseline = NativeVerifiedCombatAttack.Resolve(f.Catalog, r, authority);
        var adjusted = NativeVerifiedCombatAttack.Resolve(f.Catalog, r with
        {
            PositionFacts = new(EffectiveCover: NativeCoverDegree.ThreeQuarters, QualifyingFlank: true)
        }, authority);
        Assert.Equal("resolved", adjusted.Status);
        Assert.Equal(baseline.Attack!.ArmorClass + 5, adjusted.Attack!.ArmorClass);
        Assert.Equal(baseline.Attack.AttackTotal + 2, adjusted.Attack.AttackTotal);
        Assert.Equal("total-cover", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { FirstDie = 20, PositionFacts = new(EffectiveCover: NativeCoverDegree.Total) }, authority).Status);
        Assert.Equal("invalid-input", NativeVerifiedCombatAttack.Resolve(f.Catalog,
            r with { AttackKind = "ranged", PositionFacts = new(QualifyingFlank: true) }, authority).Status);
    }

    [Theory]
    [InlineData(false, true, NativeRollMode.Disadvantage)]
    [InlineData(true, false, NativeRollMode.Advantage)]
    [InlineData(false, false, NativeRollMode.Normal)]
    public void PerceptionUsesOrdinaryRollModeComposition(bool attackerPerceives,
        bool defenderPerceives, NativeRollMode expected)
    {
        using var f = new Fixture();
        var r = Verified(f) with
        {
            PositionFacts = new(Perception: new(attackerPerceives, defenderPerceives)),
            SecondDie = expected == NativeRollMode.Normal ? null : 7
        };
        var result = NativeVerifiedCombatAttack.Resolve(f.Catalog, r, new AttackAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(expected, result.Attack!.RollMode);
    }
}
