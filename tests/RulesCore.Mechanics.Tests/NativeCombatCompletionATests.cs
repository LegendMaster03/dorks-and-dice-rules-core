using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatCompletionATests
{
    private sealed class Authority(bool grouped = true, bool profile = true, bool defeat = true,
        bool direct = true, bool health = true) : INativeCombatTargetExecutionAuthority,
        INativeCombatActivityAuthority, INativeSpecializedGroupedDamageAuthority, INativeCriticalAttackEvidenceAuthority,
        INativeSpecializedZeroAuthority, INativeCombatSurvivalResourceAuthority,
        INativeGroupedCombatDamageAuthority, INativeContextualAttackAuthority,
        INativeCombatDefeatAuthority, INativeCombatRecoveryAuthority, INativeDirectZeroAuthority, INativeDmDefeatAuthority,
        INativeCoupDeGraceHealthExecutionAuthority, INativeBreathWeaponActivationAuthority,
        INativeBreathWeaponDeliveryAuthority, INativeBreathWeaponCompletionAuthority,
        INativeCreatureBreathActivationAuthority, INativeLifeSiphonAuthority, INativeFlamesRetaliationAuthority
    {
        public NativeFlamesRetaliationBasis? FlamesRetaliation { get; set; }
        public NativeProtectiveFlamesOccurrence? RetainedFlames { get; set; }
        public bool ReceiveRetaliation { get; set; } = true;
        public HashSet<(string, string)> RetaliatedHits { get; } = [];
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) =>
            RetainedFlames?.Timing == o;
        public NativeProtectiveFlamesRead? LoadProtectiveFlames(string encounterId, string occurrenceId, string observationId) =>
            FlamesRetaliation?.Flames;
        public NativeFlamesRetaliationBasis? LoadFlamesRetaliation(NativeCatalogSnapshot catalog,
            NativeCombatHealthExecutionState current, NativeFlamesRetaliationRequest request) => FlamesRetaliation;
        public bool AuthorizesFlamesRetaliation(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
            NativeFlamesRetaliationRequest request, NativeFlamesRetaliationBasis basis) =>
            basis.Hit == CommittedTrigger && Claimed.Contains(request.HitEventId) &&
            basis.Flames.Occurrence == RetainedFlames &&
            !RetaliatedHits.Contains((request.FlameOccurrenceId, request.HitEventId));
        public bool CanReceiveFlamesRetaliationAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
            NativeFlamesRetaliationRequest request, NativeCombatHealthExecutionPlan candidate) =>
            AllowCommit && ReceiveRetaliation && candidate.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
        public NativeLifeSiphonBasis? SiphonBasis { get; set; }
        public NativeTriggeredDamageHistory? CommittedTrigger { get; set; }
        public bool ReceiveSiphon { get; set; } = true;
        public NativeLifeSiphonBasis? LoadLifeSiphon(NativeCatalogSnapshot catalog,
            NativeCombatHealthExecutionState current, NativeLifeSiphonRequest request) => SiphonBasis;
        public bool AuthorizesLifeSiphon(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
            NativeLifeSiphonRequest request, NativeLifeSiphonBasis basis) =>
            basis == SiphonBasis && basis.Damage == CommittedTrigger &&
            Claimed.Contains(request.DamageEventId);
        public bool CanReceiveLifeSiphonAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
            NativeLifeSiphonRequest request, NativeLifeSiphonPlan candidate) =>
            AllowCommit && ReceiveSiphon && candidate.Recovery!.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
        public NativeCreatureBreathBasis? CreatureBreath { get; set; }
        public NativeCreatureBreathBasis? LoadCreatureBreath(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeBreathWeaponActivationRequest request) => CreatureBreath;
        public bool AuthorizesCreatureBreathActivation(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeBreathWeaponActivationRequest request, NativeCreatureBreathBasis basis,
            NativeCreatureBreathTerms terms) => basis == CreatureBreath;
        public bool CanReceiveCreatureBreathActivationAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeBreathWeaponActivationRequest request, NativeBreathWeaponActivationPlan candidate) =>
            AllowCommit && candidate.Commitment!.Envelope.NewReceiptIds.All(id => !Claimed.Contains(id));
        public NativeBreathWeaponBasis? BreathBasis { get; set; }
        public NativeOriginProfile? VerifiedOrigin { get; set; }
        public NativeBreathWeaponCommitment? PaidBreath { get; set; }
        public NativeBreathWeaponDelivery? VerifiedDelivery { get; set; }
        public IReadOnlyList<NativeCombatExecutionRevision>? BreathReads { get; set; }
        public IReadOnlyList<NativeCombatExecutionRevision>? LoadBreathWeaponDeliveryReads(NativeCatalogSnapshot catalog,
            NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request) => BreathReads;
        public bool AuthorizesParentCompletion(NativeCombatEventState events, NativeCombatParentCompletionRequest request) => true;
        public bool CanReceiveParentCompletionAtomically(NativeCombatEventState events,
            NativeCombatParentCompletionRequest request, NativeCombatParentCompletionPlan candidate) =>
            AllowCommit && candidate.ReceiptIds!.All(id => !Claimed.Contains(id));
        public bool AuthorizesBreathWeaponCompletion(NativeCatalogSnapshot catalog, NativeCombatEventState events,
            NativeBreathWeaponCompletionRequest request) => request.Delivery == VerifiedDelivery &&
            request.Delivery.Targets.All(x => Claimed.Contains(x.ActivityId) && Claimed.Contains(x.SaveEventId)) &&
            request.Completion.Constituents.All(x => Claimed.Contains(x.ClosureReceiptId!));
        public bool CanReceiveBreathWeaponCompletionAtomically(NativeCatalogSnapshot catalog, NativeCombatEventState events,
            NativeBreathWeaponCompletionRequest request, NativeCombatParentCompletionPlan candidate) =>
            AllowCommit && candidate.ReceiptIds!.All(id => !Claimed.Contains(id));
        public bool AuthorizesBaseline(string characterId, NativeOriginProfile profile) =>
            (characterId == BreathBasis?.CharacterId.ToString("D") ||
                characterId == SiphonBasis?.CharacterId.ToString("D") ||
                characterId == FlamesRetaliation?.Flames.Occurrence.CharacterId.ToString("D")) && VerifiedOrigin is { } expected &&
            System.Text.Json.JsonElement.DeepEquals(System.Text.Json.JsonSerializer.SerializeToElement(expected),
                System.Text.Json.JsonSerializer.SerializeToElement(profile));
        public bool AuthorizesGrant(string characterId, NativeOriginProfile profile, NativeOriginEffectiveGrant grant) =>
            AuthorizesBaseline(characterId, profile) && VerifiedOrigin!.Underlying.InherentGrants.Any(g =>
                System.Text.Json.JsonElement.DeepEquals(System.Text.Json.JsonSerializer.SerializeToElement(g),
                    System.Text.Json.JsonSerializer.SerializeToElement(grant)));
        public NativeBreathWeaponBasis? LoadBreathWeapon(NativeCatalogSnapshot catalog,
            NativeCombatActivityState actor, NativeCombatEventState events, NativeBreathWeaponActivationRequest request) =>
            BreathBasis;
        public bool AuthorizesBreathWeaponActivation(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeBreathWeaponActivationRequest request,
            NativeBreathWeaponBasis basis, NativeBreathWeaponProfile profile) => basis == BreathBasis;
        public bool CanReceiveBreathWeaponActivationAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeBreathWeaponActivationRequest request, NativeBreathWeaponActivationPlan candidate) =>
            AllowCommit && candidate.Commitment!.Envelope.NewReceiptIds.All(id => !Claimed.Contains(id));
        public bool AuthorizesBreathWeaponDelivery(NativeCatalogSnapshot catalog,
            NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request) =>
            request.Delivery.Commitment == PaidBreath && request.Delivery == VerifiedDelivery &&
            !Claimed.Contains(request.Save.EventId);
        public bool CanReceiveBreathWeaponDeliveryAtomically(NativeCatalogSnapshot catalog,
            NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request,
            NativeCombatTargetExecutionPlan candidate) =>
            AllowCommit && candidate.Ordinary!.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
        public NativeVerifiedCombatAttackRequest? HistoricalAttack { get; set; }
        public bool AllowCommit { get; set; } = true;
        public HashSet<string> Claimed { get; } = [];
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) =>
            HistoricalAttack is null || HistoricalAttack == r;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand r) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand r) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
        public bool Authorizes(NativeCriticalChainRequest r) => true;
        public bool AuthorizesSurvival(NativeCatalogSnapshot c, NativeHealthState h,
            NativeCombatDefeatEvidence e, NativeCombatSurvivalSpend spend) =>
            defeat && spend.Before.ResourceOwnerId == "resource-owner" && spend.Before.ExpectedRevision == 11;
        public bool AuthorizesCriticalAttack(NativeCatalogSnapshot c, NativeVerifiedCriticalAttackRequest r) =>
            r.CriticalEvidenceId == "critical-receipt";
        public bool AuthorizesSpecializedZero(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long rev, NativeCombatSpecializedZeroRequest r) => direct;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) =>
            AllowCommit && p.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r,
            NativeCombatHealthExecutionPlan p) => AllowCommit;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long rev, NativeCombatSpecializedDamageRequest r) => true;
        public bool AuthorizesSpecializedGroupedDamage(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long rev, NativeCombatSpecializedDamageRequest r, NativeGroupedCombatDamageResult m,
            NativeTypedCriticalResult? critical) => grouped;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCoupDeGraceRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeHealthState s, NativeHealthCommand c) => health;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot c, NativeHealthState h,
            NativeVerifiedDamageRequest r, NativeGroupedCombatDamageResult m, NativeTypedCriticalResult? critical) => grouped;
        public bool AuthorizesProfile(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest a,
            NativeContextualAttackProfile p) => profile;
        public bool AuthorizesDefeat(NativeCatalogSnapshot c, NativeHealthState h,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan d, NativeCombatDefeatEvidence e) => defeat;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan d) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence e) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult o) => true;
        public bool AuthorizesDmDefeat(NativeCatalogSnapshot c, NativeHealthState h,
            NativeCombatRecoveryRequest r, NativeHealthResult o) => defeat;
        public bool AuthorizesDirectZero(NativeCatalogSnapshot c, NativeHealthState h,
            NativeCombatRecoveryRequest r, NativeHealthResult o) => direct;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "combat-a-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public Fixture()
        {
            var pkg = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(pkg, "native"));
            File.WriteAllText(Path.Combine(pkg, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(pkg, "native", "conditions.json"),
                """{"conditions":[{"id":"condition.fixture","name":"Fixture","kind":"condition","effects":[]}]}""");
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        public NativeVerifiedCombatAttackRequest Attack(int die = 15,
            NativeCombatAttackSourceKind kind = NativeCombatAttackSourceKind.Weapon) =>
            new("encounter", "attack", "attacker", "target", "source", Catalog.RulesetId, Catalog.Fingerprint,
                "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [new("earned", 4)], kind, 2, 0,
                    kind == NativeCombatAttackSourceKind.Weapon ? NativeCombatWeaponQualification.Proficient :
                        NativeCombatWeaponQualification.Unknown),
                die, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        public NativeContextualAttackProfile Unarmed() =>
            new("encounter", "attack", "attacker", "target", "source", "ordinary-profile",
                NativeContextualAttackKind.OrdinaryUnarmed, "strength", 5,
                [new("bludgeoning", 1, 4, 2)], ReachFeet: 5, FunctionalAnatomyOccurrenceIds: ["functional-arm"]);
        public NativeVerifiedDamageRequest Damage(int amount, NativeVerifiedCombatAttackRequest? attack = null,
            NativeDamageAttackDisposition? disposition = null) =>
            new("encounter", "damage", "source", "target", "hp-owner", 5, Catalog.RulesetId,
                Catalog.Fingerprint, attack is null ? NativeDamageOriginKind.Other : NativeDamageOriginKind.Attack,
                amount, Attack: attack, AttackDisposition: disposition);
        public NativeMagicLifecycleSnapshot Magic() =>
            new(Catalog.RulesetId, Catalog.Fingerprint, "magic", 2, 1, [], [], []);
        public NativeCombatHealthSettlementRequest Settlement(NativeVerifiedDamageRequest damage) =>
            new(damage, "magic", 2, []);
        public void Dispose() => Directory.Delete(root, true);
    }

    private static NativeCriticalChainRequest Chain(NativeVerifiedCombatAttackRequest attack,
        bool enabled = false, IReadOnlyList<int>? followups = null) =>
        new(attack.EncounterId, attack.EventId, attack.AttackerId, NativeCriticalRollScope.Attack,
            enabled, enabled, attack.FirstDie, true, attack.CriticalThreatMinimum, followups ?? [], attack.DefenderId);

    private static NativeCombatSurvivalUse SurvivalUse(string grant = "trait-use", int current = 1) =>
        new("resource-owner", 11, new(grant, "species.fixture", "source/trait",
            "reduced-to-zero-hit-points-but-not-killed-outright", 1, 1, "long-rest"),
            new("actual-resource", 1, current, "long-rest"));

    private static NativeHealthState Health(int hp = 12, int temporary = 7) =>
        new("hp-owner", 5, 30, hp, temporary > 0 ? new("temp", temporary) : null, false, false, []);

    [Fact]
    public void GroupedAttackAppliesStrongestOpposingPercentagesThenScopedAndGeneralReductionOnce()
    {
        using var f = new Fixture();
        var attack = f.Attack();
        var r = f.Damage(40, attack, NativeDamageAttackDisposition.OrdinaryHit) with
        {
            DamageGroups = [
                new("bludgeoning", [4, 7], [25, 50], [25], TypeDamageReduction: [1], ScopedDamageReduction: [1]),
                new("fire", [9], Vulnerabilities: [50], TypeDamageReduction: [2]),
                new("cold", [20], Vulnerabilities: [100], Immune: true)],
            ApplicableDamageReduction = [4],
            DefensiveDamageGrant = new("encounter", "response", "ally", "attacker", "target", "attack",
                "shield-source", "shield-grant", NativeDefensiveEffectKind.FlatDamageReduction, 2, "rolled", "damage", "shield"),
            DefensiveGroupId = "bludgeoning"
        };
        var plan = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority());
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(21, plan.GroupedMitigation!.ModifiedDamage);
        Assert.Equal(11, plan.Mitigation!.FinalDamage);
        Assert.Equal(4, plan.GroupedMitigation.GeneralReduction);
        Assert.Equal(7, plan.Triggers!.TemporaryHitPointsLost);
        Assert.Equal(4, plan.Triggers.OrdinaryHitPointsLost);
        Assert.True(plan.Triggers.SuccessfulHit);
        Assert.True(plan.Triggers.DamagingHit);
        Assert.True(plan.Triggers.DamageTaken);
        Assert.Equal(8, plan.Health!.State!.CurrentHitPoints);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { DefensiveGroupId = "unrelated" }, new Authority()).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority(grouped: false)).Health);
        var miss = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { Attack = attack with { FirstDie = 2 }, AttackDisposition = NativeDamageAttackDisposition.OrdinaryMiss,
                DefensiveDamageGrant = null, DefensiveGroupId = null }, new Authority());
        Assert.Equal("miss", miss.Status);
        Assert.Null(miss.Health);
    }

    [Fact]
    public void UnarmedDamageUsesExactFunctionalProfileAndVerifiedRoll()
    {
        using var f = new Fixture();
        var attack = f.Attack(kind: NativeCombatAttackSourceKind.Unarmed) with { ContextualProfile = f.Unarmed() };
        var r = f.Damage(5, attack, NativeDamageAttackDisposition.OrdinaryHit) with
        {
            DamageGroups = [new("bludgeoning", [5])], ContextualProfileRolls = [[3]]
        };
        var plan = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(12, 0), r, new Authority());
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(3, plan.Attack!.Training!.AttackBonus);
        Assert.Equal(7, plan.Health!.State!.CurrentHitPoints);
        Assert.Equal("profile-required", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { Attack = attack with { ContextualProfile = null }, ContextualProfileRolls = null }, new Authority()).Status);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { ContextualProfileRolls = [[5]] }, new Authority()).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { Attack = attack with { ContextualProfile = f.Unarmed() with { DistanceFeet = 6 } } }, new Authority()).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority(profile: false)).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            r with { Attack = attack with { ContextualProfile = f.Unarmed() with { FunctionalAnatomyOccurrenceIds = [] } } },
            new Authority()).Health);
    }

    [Fact]
    public void TypedCriticalIncludesOriginatingDiceAndOnceOnlySupplementalDice()
    {
        using var f = new Fixture();
        var attack = f.Attack(20, NativeCombatAttackSourceKind.Unarmed) with { ContextualProfile = f.Unarmed() };
        var typed = new NativeTypedCriticalDamage(1, [
            new("bludgeoning", [new(1, 4, [[3]])], 2, []),
            new("fire", [new(1, 6, [[2]])], 0, [new(4, [3])])]);
        var request = f.Damage(20, attack, NativeDamageAttackDisposition.ResolvedCriticalHit) with
        {
            CriticalEvidenceId = "critical-receipt", TypedCritical = typed, CriticalChain = Chain(attack),
            DamageGroups = [new("bludgeoning", [9]), new("fire", [11])], ApplicableDamageReduction = [2]
        };
        var plan = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(30, 0), request, new Authority());
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(18, plan.Mitigation!.FinalDamage);
        Assert.Equal(12, plan.Health!.State!.CurrentHitPoints);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            request with { DamageGroups = [new("bludgeoning", [8]), new("fire", [12])] }, new Authority()).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            request with { TypedCritical = typed with { Tier = 2 } }, new Authority()).Health);
        var doubled = request with
        {
            CriticalChain = Chain(attack, true, [20, 5]),
            TypedCritical = new(2, [new("bludgeoning", [new(1, 4, [[3], [2]])], 2, []),
                new("fire", [new(1, 6, [[2], [4]])], 0, [new(4, [3])])]),
            IncomingDamage = 26, DamageGroups = [new("bludgeoning", [11]), new("fire", [15])]
        };
        Assert.Equal(24, NativeVerifiedCombatDamage.Plan(f.Catalog, Health(30, 0), doubled, new Authority()).Mitigation!.FinalDamage);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), doubled with
            { CriticalChain = Chain(attack, true, [20, 20]) }, new Authority()).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), request with
            { CriticalChain = Chain(attack) with { RollEventId = "unrelated" } }, new Authority()).Health);
        var contact = attack with { ContextualProfile = f.Unarmed() with
            { Kind = NativeContextualAttackKind.AnatomicalContact, DamageDice = [] } };
        Assert.Equal("critical-resolution-required", NativeVerifiedCombatAttack.Resolve(f.Catalog, contact, new Authority()).Status);
        Assert.Empty(NativeTypedCriticalResolution.Resolve(new(1, [])).Groups!);
        Assert.Equal("no-damage", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            request with { Attack = contact, IncomingDamage = 0, DamageGroups = [], TypedCritical = new(1, []) }, new Authority()).Status);
    }

    [Fact]
    public void NaturalAndImprovisedProfilesPreserveAuthorizedDiceAndNoFallback()
    {
        using var f = new Fixture();
        var natural = f.Unarmed() with { Kind = NativeContextualAttackKind.Natural,
            ProfileOccurrenceId = "draconic-claws", DamageDice = [new("slashing", 1, 6, 2)], ReachFeet = 10, DistanceFeet = 10 };
        var attack = f.Attack(kind: NativeCombatAttackSourceKind.Natural) with { ContextualProfile = natural };
        var r = f.Damage(8, attack, NativeDamageAttackDisposition.OrdinaryHit) with
        { DamageGroups = [new("slashing", [8])], ContextualProfileRolls = [[6]] };
        Assert.Equal(8, NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority()).Mitigation!.FinalDamage);
        var improvised = natural with { Kind = NativeContextualAttackKind.Improvised,
            ProfileOccurrenceId = "contextual-object-profile", ObjectOccurrenceId = "actual-object",
            DmAuthorizationId = "dm-ruling", FunctionalAnatomyOccurrenceIds = null };
        var objectAttack = f.Attack() with { ContextualProfile = improvised };
        var objectRequest = r with { Attack = objectAttack };
        Assert.Equal("resolved", NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), objectRequest, new Authority()).Status);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), objectRequest with
        { Attack = objectAttack with { ContextualProfile = improvised with { DmAuthorizationId = null } } }, new Authority()).Health);
    }

    [Fact]
    public void ImmunityDoesNotEraseSuccessfulHitButPreventsDamageTriggers()
    {
        using var f = new Fixture();
        var r = f.Damage(12, f.Attack(), NativeDamageAttackDisposition.OrdinaryHit) with
        { DamageGroups = [new("fire", [12], Immune: true)] };
        var result = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), r, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Triggers!.SuccessfulHit);
        Assert.False(result.Triggers.DamagingHit);
        Assert.False(result.Triggers.DamageTaken);
        Assert.Equal(0, result.Triggers.OrdinaryHitPointsLost);
        Assert.Equal(0, result.Triggers.TemporaryHitPointsLost);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void PositiveDamageAtZeroCountsEvenWhenEntirelyAbsorbed(bool critical, int failures)
    {
        using var f = new Fixture();
        var h = Health(0, 40) with { StableAtZero = true };
        var damage = f.Damage(31, f.Attack(critical ? 20 : 15),
            critical ? NativeDamageAttackDisposition.ResolvedCriticalHit : NativeDamageAttackDisposition.OrdinaryHit)
            with { CriticalEvidenceId = critical ? "critical" : null };
        var request = f.Settlement(damage) with
        { AtZero = new("zero-failure", NativeHealthResolution.OrdinaryDeathSavePolicy, critical) };
        var plan = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(), request, new Authority());
        Assert.Equal("resolved", plan.Status);
        Assert.False(plan.Health!.Dead);
        Assert.False(plan.Health.StableAtZero);
        Assert.Equal(failures, plan.Health.DeathSaveFailures);
        Assert.Equal(9, plan.Health.TemporaryHitPoints!.Remaining);
        Assert.Equal(0, plan.Damage!.Health!.ExcessDamage);
    }

    [Theory]
    [InlineData(5, 10, 45)]
    [InlineData(0, 10, 40)]
    public void MassiveDeathUsesActualExcessAfterTemporaryAndOrdinaryHp(int hp, int temp, int amount)
    {
        using var f = new Fixture();
        var h = Health(hp, temp);
        var request = f.Settlement(f.Damage(amount)) with
        {
            Defeat = new("defeat", NativeCombatDefeatKind.MassiveDamage),
            OrdinaryZeroPolicyId = hp > 0 ? NativeHealthResolution.OrdinaryDeathSavePolicy : null,
            ZeroConditionOccurrenceId = hp > 0 ? "zero-root" : null
        };
        var result = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(), request, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Health!.Dead);
        Assert.Equal(30, result.Damage!.Health!.ExcessDamage);
        Assert.Equal(0, result.Health.CurrentHitPoints);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(), request, new Authority(defeat: false)).Health);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            request with { Damage = request.Damage with { IncomingDamage = amount - 1 } }, new Authority()).Health);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            request with { Defeat = null }, new Authority()).Health);
    }

    [Fact]
    public void KnockoutDmDefeatAndRelentlessEnduranceUseExplicitMutuallyExclusiveReceiving()
    {
        using var f = new Fixture();
        var h = Health(5, 0);
        var request = f.Settlement(f.Damage(7, f.Attack(), NativeDamageAttackDisposition.OrdinaryHit)) with
        {
            OrdinaryZeroPolicyId = NativeHealthResolution.OrdinaryDeathSavePolicy, ZeroConditionOccurrenceId = "zero-root",
            Defeat = new("defeat", NativeCombatDefeatKind.Knockout)
        };
        var knockout = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(), request, new Authority());
        Assert.Equal("resolved", knockout.Status);
        Assert.True(knockout.Health!.StableAtZero);
        Assert.False(knockout.Health.Dead);
        Assert.NotNull(knockout.Condition);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(), request with
        { Damage = request.Damage with { Attack = f.Attack() with { AttackKind = "ranged" } } }, new Authority()).Health);
        var dm = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            request with { Defeat = new("defeat", NativeCombatDefeatKind.DmDefeat) }, new Authority());
        Assert.True(dm.Health!.Dead);
        var survival = request with { OrdinaryZeroPolicyId = null, ZeroConditionOccurrenceId = null,
            Defeat = new("defeat", NativeCombatDefeatKind.RelentlessEndurance, "actual-available-trait-use", SurvivalUse("actual-available-trait-use")) };
        var saved = NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(), survival, new Authority());
        Assert.Equal("resolved", saved.Status);
        Assert.Equal(1, saved.Health!.CurrentHitPoints);
        Assert.Equal(0, saved.SurvivalSpend!.Change.Current);
        Assert.Equal(1, saved.SurvivalSpend.Before.Resource.Current);
        Assert.Equal(0, NativeResourceResolution.Recover(saved.SurvivalSpend.Before.Resource, 0, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(1, NativeResourceResolution.Recover(saved.SurvivalSpend.Before.Resource, 0, NativeRecoveryEvent.LongRest).Current);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            survival with { Defeat = survival.Defeat! with { SurvivalUse = SurvivalUse("actual-available-trait-use", 0) } },
            new Authority()).Health);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            survival with { Defeat = survival.Defeat! with { SurvivalUse = SurvivalUse("actual-available-trait-use") with { ExpectedRevision = 10 } } },
            new Authority()).Health);
        Assert.Null(saved.Condition);
        Assert.False(saved.Damage!.Triggers!.ReachedZero);
        Assert.Equal(4, saved.Damage.Triggers.OrdinaryHitPointsLost);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            survival with { Damage = survival.Damage with { IncomingDamage = 35 } }, new Authority()).Health);
        Assert.Null(NativeCombatHealthSettlement.PlanDamage(f.Catalog, h, f.Magic(),
            survival with { Defeat = survival.Defeat! with { SourceOccurrenceId = "damage" } }, new Authority()).Health);
    }

    [Fact]
    public void DirectZeroIsNotDamageAndKeepsTemporaryHpAndRecoveryUsesExactRoot()
    {
        using var f = new Fixture();
        var h = Health(12, 7);
        var request = new NativeCombatRecoveryRequest("encounter", "target", "hp-owner", "source",
            f.Catalog.RulesetId, f.Catalog.Fingerprint,
            new("direct-zero", 5, NativeHealthOperation.ReduceToZero), "zero-root",
            DirectZero: new("attack", "triple-critical-receipt"));
        var zero = NativeCombatRecoverySettlement.Plan(f.Catalog, h, request, new Authority());
        Assert.Equal("resolved", zero.Status);
        Assert.True(zero.Health!.ReachedZero);
        Assert.False(zero.Health.DamagedAtZero);
        Assert.Equal(7, zero.Health.State!.TemporaryHitPoints!.Remaining);
        Assert.Equal(0, zero.Health.State.DeathSaveFailures);
        Assert.False(zero.Health.State.Dead);
        Assert.True(zero.Condition!.Add);
        Assert.Null(NativeCombatRecoverySettlement.Plan(f.Catalog, h, request, new Authority(direct: false)).Health);
        var recovery = NativeCombatRecoverySettlement.Plan(f.Catalog, zero.Health.State,
            request with { Health = new("heal", 6, NativeHealthOperation.Heal, 3), DirectZero = null }, new Authority());
        Assert.Equal("resolved", recovery.Status);
        Assert.Equal(3, recovery.Health!.State!.CurrentHitPoints);
        Assert.False(recovery.Condition!.Add);
        Assert.Equal("zero-root", recovery.Condition.SourceOccurrenceId);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void PaidAttackSettlesGroupedDamageForEitherCombatantModelWithoutReplayingReceipts(string policy, bool reverse)
    {
        using var f = new Fixture();
        var c = f.Catalog;
        var authority = new Authority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        a = NativeCombatActivityResolution.Plan(a,
            new("start", a.Revision, "encounter", "attacker", "turn", "initiative", NativeCombatActivityKind.StartTurn),
            authority).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        var begin = new NativeCombatActivityCommand("attack-action", a.Revision, "encounter", "attacker",
            a.TurnId, "source", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction);
        var opened = NativeCombatCommitmentResolution.Plan(a, e, begin,
            new("open-action", e.Revision, "encounter", NativeCombatEventOperation.Open, begin.EventId,
                Opening: new(begin.EventId, "attacker", "source", NativeCombatEventKind.Activity, "open-evidence")),
            authority, authority);
        Assert.Equal("resolved", opened.Status);
        a = opened.Activity!;
        e = NativeCombatEventResolution.Plan(opened.Events!,
            new("action-provisional", opened.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                begin.EventId, EvidenceId: "action-evidence"), authority).State!;
        var strike = new NativeCombatActivityCommand("attack", a.Revision, "encounter", "attacker",
            a.TurnId, "source", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot,
            AttackSequenceId: begin.EventId);
        var paid = NativeCombatCommitmentResolution.Plan(a, e, strike,
            new("open-attack", e.Revision, "encounter", NativeCombatEventOperation.Open, strike.EventId,
                Opening: new(strike.EventId, "attacker", "source", NativeCombatEventKind.Activity,
                    "strike-evidence", ParentId: begin.EventId, Timing: NativeCombatEventPhase.During)),
            authority, authority);
        Assert.Equal("resolved", paid.Status);
        a = paid.Activity!;
        Assert.False(a.PrimaryActionAvailable);
        Assert.Equal(0, Assert.Single(a.AttackSequences).Remaining);
        var attack = f.Attack(kind: NativeCombatAttackSourceKind.Unarmed) with { ContextualProfile = f.Unarmed() };
        Assert.Equal("resolved", NativeVerifiedCombatAttack.Resolve(c, attack, authority).Status);
        authority.HistoricalAttack = attack;
        e = NativeCombatEventResolution.Plan(paid.Events!,
            new("roll", paid.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                strike.EventId, EvidenceId: "exact-roll"), authority).State!;
        var h = Health();
        var m = f.Magic();
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var g = NativeGrappleResolution.Initialize("encounter");
        var state = new NativeCombatHealthExecutionState(h, m, conditions, g, e, [a, t]);
        var standard = "combatant-model.standard";
        var complex = "combatant-model.complex";
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", reverse ? complex : standard, "size.medium"),
            new("target", reverse ? standard : complex, "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                h.OwnerId, h.Revision));
        var damage = f.Damage(9, attack, NativeDamageAttackDisposition.OrdinaryHit) with
        {
            DamageGroups = [new("bludgeoning", [5]), new("fire", [4])],
            ContextualProfileRolls = [[3]]
        };
        var request = new NativeCombatHealthExecutionRequest(
            new("settle", e.Revision, "encounter", NativeCombatEventOperation.Resolve, strike.EventId,
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, conditions.Revision, g.Revision, Damage: f.Settlement(damage));
        var plan = NativeCombatTargetExecution.PlanOrdinary(c, mapping, 4, state, request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal(10, plan.Ordinary!.Health!.CurrentHitPoints);
        Assert.Equal(7, plan.Ordinary.DamageTriggers!.TemporaryHitPointsLost);
        Assert.Equal(2, plan.Ordinary.DamageTriggers.OrdinaryHitPointsLost);
        Assert.DoesNotContain("attack", plan.Ordinary.Envelope!.NewReceiptIds);
        Assert.Contains("damage", plan.Ordinary.Envelope.NewReceiptIds);
        Assert.Contains("settle", plan.Ordinary.Envelope.NewReceiptIds);
        var forged = request with { Damage = f.Settlement(damage with { Attack = attack with { FirstDie = 19 } }) };
        Assert.Null(NativeCombatTargetExecution.PlanOrdinary(c, mapping, 4, state, forged, authority).Ordinary);
        authority.AllowCommit = false;
        Assert.Null(NativeCombatTargetExecution.PlanOrdinary(c, mapping, 4, state, request, authority).Ordinary);
        authority.AllowCommit = true;
        authority.Claimed.UnionWith(plan.Ordinary.Envelope.NewReceiptIds);
        Assert.Null(NativeCombatTargetExecution.PlanOrdinary(c, mapping, 4, state, request, authority).Ordinary);
        Assert.Equal(12, state.Health.CurrentHitPoints);
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpecializedTypedCriticalRetainsExactComponentOrAlternativeReceiverWithoutHpMutation(bool component)
    {
        using var f = new Fixture();
        var c = f.Catalog;
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", NativeActionBudgetExperiment.Independent).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var targetId = component ? "component" : "target";
        var attack = f.Attack(20) with { DefenderId = targetId };
        var authority = new Authority { HistoricalAttack = attack };
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("attack", "attacker", "source", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.complex", "size.medium"),
            new(targetId, "target", component ? NativeCombatTargetKind.Component : NativeCombatTargetKind.Creature,
                NativeCombatDamageReceiverKind.SourceSpecific, "special-owner", 7, "authored-procedure"));
        var request = new NativeCombatSpecializedDamageRequest("damage", "source", targetId,
            new(c.RulesetId, c.Fingerprint, 10, ApplicableDamageReduction: [1]),
            new("settle", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            attack, DamageGroups: [new("slashing", [10], [50])],
            AttackDisposition: NativeDamageAttackDisposition.ResolvedCriticalHit, CriticalEvidenceId: "critical-receipt",
            TypedCritical: new(1, [new("slashing", [new(1, 6, [[3]])], 1, [])]), CriticalChain: Chain(attack));
        var result = NativeCombatTargetExecution.PrepareSpecializedDamage(c, mapping, 4, a, t, e, 7, request, authority);
        Assert.Equal("receiver-required", result.Status);
        Assert.Null(result.Ordinary);
        Assert.Equal(4, result.Specialized!.Mitigation.FinalDamage);
        Assert.Equal(request, result.Specialized.ExactEvidence);
        Assert.Equal(targetId, result.Specialized.Context.Target.TargetId);
        Assert.Equal(7, result.Specialized.ReadDependencies.Single(x => x.Domain == "specialized-receiver").ExpectedRevision);
        Assert.All(result.Specialized.ReadDependencies, x => Assert.Equal(x.ExpectedRevision, x.CandidateRevision));
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDamage(c, mapping, 4, a, t, e, 8, request, authority).Specialized);
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDamage(c, mapping, 4, a, t, e, 7,
            request with { Attack = attack with { FirstDie = 19 } }, authority).Specialized);
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDamage(c, mapping, 4, a, t, e, 7,
            request with { CriticalEvidenceId = "damage" }, authority).Specialized);
    }


    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void IndependentDmDefeatUsesExistingZeroRootAndAtomicOwnerGate(string policy)
    {
        using var f = new Fixture();
        var c = f.Catalog;
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var h = Health(0, 7) with { StableAtZero = true };
        var m = f.Magic();
        var g = NativeGrappleResolution.Initialize("encounter");
        var root = new NativeConditionOccurrence("target", "condition.unconscious", "existing-root");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, [root]);
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("defeat", "attacker", "dm-source", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "adjudicated")]);
        var state = new NativeCombatHealthExecutionState(h, m, conditions, g, e, [a,t]);
        var recovery = new NativeCombatRecoveryRequest("encounter", "target", h.OwnerId, "dm-source",
            c.RulesetId, c.Fingerprint, new("defeat", h.Revision, NativeHealthOperation.ResolveDmDefeat),
            "existing-root", DmDefeat: new("dm-authorization"));
        var request = new NativeCombatHealthExecutionRequest(
            new("settle", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "defeat",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, conditions.Revision, g.Revision, Recovery: recovery);
        var authority = new Authority();
        var result = NativeCombatHealthExecution.Plan(c, state, request, authority);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.True(result.Health!.Dead);
        Assert.False(result.Health.StableAtZero);
        Assert.Equal(h.TemporaryHitPoints, result.Health.TemporaryHitPoints);
        Assert.Equal(h.DeathSaveFailures, result.Health.DeathSaveFailures);
        Assert.Null(result.DamageTriggers);
        Assert.Null(result.Mitigation);
        Assert.Null(result.Conditions);
        Assert.Equal(NativeCombatDefeatKind.DmDefeat, result.Defeat!.Kind);
        Assert.DoesNotContain("dm-authorization", result.Envelope!.NewReceiptIds);
        Assert.Contains("defeat", result.Envelope.NewReceiptIds);
        Assert.False(state.Health.Dead);
        Assert.Null(NativeHealthResolution.Apply(h, recovery.Health, authority).State);
        Assert.Null(NativeCombatRecoverySettlement.Plan(c, Health(), recovery, authority).Health);
        Assert.Null(NativeCombatHealthExecution.Plan(c, state, request, new Authority(defeat: false)).Health);
        Assert.Null(NativeCombatHealthExecution.Plan(c, state, request with
        { Recovery = recovery with { DmDefeat = new("settle") } }, authority).Health);
        authority.Claimed.UnionWith(result.Envelope.NewReceiptIds);
        Assert.Null(NativeCombatHealthExecution.Plan(c, state, request, authority).Health);
    }

    [Theory]
    [InlineData(20, "target")]
    [InlineData(1, "attacker")]
    public void VerifiedTripleCriticalDirectZeroUsesExactRecipientWithoutDamage(int die, string target)
    {
        using var f = new Fixture();
        var c = f.Catalog;
        var h = Health();
        var attack = f.Attack(die);
        var chain = Chain(attack, true, [die,die]);
        var evidence = new NativeDirectZeroEvidence(attack.EventId, "critical-receipt",
            CriticalChain: chain, Attack: attack);
        var request = new NativeCombatRecoveryRequest("encounter", target, h.OwnerId, attack.SourceId,
            c.RulesetId, c.Fingerprint, new("direct-zero", h.Revision, NativeHealthOperation.ReduceToZero),
            "new-root", DirectZero: evidence);
        var authority = new Authority { HistoricalAttack = attack };
        var plan = NativeCombatRecoverySettlement.Plan(c, h, request, authority);
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(0, plan.Health!.State!.CurrentHitPoints);
        Assert.Equal(h.TemporaryHitPoints, plan.Health.State.TemporaryHitPoints);
        Assert.False(plan.Health.DamagedAtZero);
        Assert.Null(plan.Health.ExcessDamage);
        Assert.Equal(target, plan.Condition!.TargetId);
        Assert.Null(NativeCombatRecoverySettlement.Plan(c, h, request with
            { TargetId = target == "attacker" ? "target" : "attacker" }, authority).Health);
        Assert.Null(NativeCombatRecoverySettlement.Plan(c, h, request with
            { DirectZero = evidence with { CriticalChain = Chain(attack, true, [die, 5]) } }, authority).Health);
        Assert.Null(NativeCombatRecoverySettlement.Plan(c, h, request with
            { DirectZero = evidence with { Attack = attack with { FirstDie = 19 } } }, authority).Health);
    }


    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, "massive")]
    [InlineData(NativeActionBudgetExperiment.Independent, "at-zero")]
    [InlineData(NativeActionBudgetExperiment.Independent, "fatal-failures")]
    [InlineData(NativeActionBudgetExperiment.Independent, "damage-survival")]
    [InlineData(NativeActionBudgetExperiment.Independent, "direct-survival")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "massive")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "at-zero")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "fatal-failures")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "damage-survival")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "direct-survival")]
    public void AutomaticCriticalSettlesActualHealthBeforeFortitudeAndNeverFabricatesRoll(string policy, string scenario)
    {
        using var f = new Fixture();
        var c = f.Catalog;
        var authority = new Authority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        a = NativeCombatActivityResolution.Plan(a,
            new("start", a.Revision, "encounter", "attacker", "turn", "initiative", NativeCombatActivityKind.StartTurn),
            authority).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        var begin = new NativeCombatActivityCommand("procedure", a.Revision, "encounter", "attacker",
            a.TurnId, "source", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction,
            OffensiveDeclaration: new(NativeOffensiveFullTurnKind.CoupDeGrace, ["target"]));
        var opened = NativeCombatCommitmentResolution.Plan(a, e, begin,
            new("open-action", e.Revision, "encounter", NativeCombatEventOperation.Open, begin.EventId,
                Opening: new(begin.EventId, "attacker", "source", NativeCombatEventKind.Activity, "opening")),
            authority, authority);
        Assert.Equal("resolved", opened.Status);
        a = opened.Activity!;
        e = NativeCombatEventResolution.Plan(opened.Events!,
            new("action-provisional", opened.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                begin.EventId, EvidenceId: "action-evidence"), authority).State!;
        var strike = new NativeCombatActivityCommand("attack", a.Revision, "encounter", "attacker",
            a.TurnId, "source", NativeCombatActivityKind.IndividualAttack,
            OffensiveProcedureId: begin.EventId, OffensiveTargetId: "target");
        var paid = NativeCombatCommitmentResolution.Plan(a, e, strike,
            new("open-attack", e.Revision, "encounter", NativeCombatEventOperation.Open, strike.EventId,
                Opening: new(strike.EventId, "attacker", "source", NativeCombatEventKind.Activity,
                    "strike-evidence", ParentId: begin.EventId, Timing: NativeCombatEventPhase.During)),
            authority, authority);
        Assert.Equal("resolved", paid.Status);
        a = paid.Activity!;
        var grant = paid.OffensiveAttack!;
        Assert.NotNull(grant);
        e = NativeCombatEventResolution.Plan(paid.Events!,
            new("critical", paid.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                strike.EventId, EvidenceId: "automatic-critical"), authority).State!;
        var h = scenario switch
        {
            "massive" => Health(0, 7),
            "at-zero" => Health(0, 40) with { StableAtZero = true },
            "fatal-failures" => Health(0, 40) with { DeathSaveFailures = 1 },
            "damage-survival" => Health(5, 0),
            _ => Health(12, 7)
        };
        int amount = scenario switch
        {
            "massive" => 37,
            "at-zero" or "fatal-failures" => 31,
            "damage-survival" => 7,
            _ => 9
        };
        bool fatal = scenario is "massive" or "fatal-failures";
        var m = f.Magic();
        var g = NativeGrappleResolution.Initialize("encounter");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint,
            0, h.CurrentHitPoints == 0 ? [new("target", "condition.unconscious", "existing-root")] : []);
        var state = new NativeCombatHealthExecutionState(h, m, conditions, g, e, [a,t]);
        var damage = f.Damage(amount) with
        {
            Origin = NativeDamageOriginKind.AutomaticCriticalAttack,
            AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
            CriticalEvidenceId = "automatic-critical",
            AutomaticCriticalGrant = grant
        };
        // The same paid constituent can be routed to an explicitly authored
        // alternative-vitality receiver, without inventing ordinary HP.
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.SourceSpecific,
                "special-owner", 7, "authored-vitality"));
        var special = new NativeCombatSpecializedDamageRequest("special-damage", "source", "target",
            new(c.RulesetId, c.Fingerprint, 10), new("special-settle", e.Revision, "encounter",
                NativeCombatEventOperation.Resolve, strike.EventId, EvidenceId: "special-settled",
                Outcome: NativeCombatEventOutcome.Completed),
            DamageGroups: [new("slashing", [10])], AttackDisposition: NativeDamageAttackDisposition.ResolvedCriticalHit,
            CriticalEvidenceId: "automatic-critical", TypedCritical: new(1, [new("slashing", [new(1,6,[[3]])],1,[])]),
            AutomaticCriticalGrant: grant);
        var handoff = NativeCombatTargetExecution.PrepareSpecializedDamage(c, mapping, 4, a, t, e, 7, special, authority);
        Assert.True(handoff.Status == "receiver-required", handoff.Status + ": " + handoff.Reason);
        Assert.Equal(10, handoff.Specialized!.Mitigation.FinalDamage);
        Assert.Null(handoff.Specialized.Attack);
        Assert.Null(handoff.Specialized.AttackResult);
        Assert.Equal(grant, handoff.Specialized.ExactEvidence!.AutomaticCriticalGrant);
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDamage(c, mapping, 4, a, t, e, 7,
            special with { AutomaticCriticalGrant = grant with { ProcedureId = "other" } }, authority).Specialized);
        var settlement = f.Settlement(damage) with
        {
            AtZero = scenario is "at-zero" or "fatal-failures"
                ? new("at-zero-failure", NativeHealthResolution.OrdinaryDeathSavePolicy, true) : null,
            Defeat = scenario switch
            {
                "massive" => new("massive-death", NativeCombatDefeatKind.MassiveDamage),
                "damage-survival" => new("survive-damage", NativeCombatDefeatKind.RelentlessEndurance, "trait-use", SurvivalUse()),
                _ => null
            }
        };
        var save = fatal ? null : new NativeVerifiedSavingThrowRequest("encounter", "fortitude", "target", "source",
            c.RulesetId, c.Fingerprint, "fortitude", 10 + amount,
            new("constitution", 2, 0, ExtendedSaveModifier: 2),
            scenario == "damage-survival" ? 18 : 5, null, false, []);
        var coup = new NativeCoupDeGraceRequest(damage,
            ZeroConsequenceEventId: scenario == "direct-survival" ? "direct-zero" : null, VerifiedSave: save,
            DirectZeroDefeat: scenario == "direct-survival"
                ? new("survive-direct", NativeCombatDefeatKind.RelentlessEndurance, "trait-use", SurvivalUse()) : null);
        var request = new NativeCombatHealthExecutionRequest(
            new("settle", e.Revision, "encounter", NativeCombatEventOperation.Resolve, strike.EventId,
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, conditions.Revision, g.Revision, Damage: settlement, CoupDeGrace: coup);
        var result = NativeCombatHealthExecution.Plan(c, state, request, authority);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(fatal, result.Health!.Dead);
        Assert.Equal(scenario.EndsWith("survival", StringComparison.Ordinal) ? 1 : 0, result.Health.CurrentHitPoints);
        Assert.Equal(fatal ? (int?)null : 10 + amount, result.CoupDeGrace!.FortitudeDc);
        Assert.Equal(!fatal, result.Envelope!.NewReceiptIds.Contains("fortitude"));
        Assert.Equal(h.CurrentHitPoints == 0, result.DamageTriggers!.DamagedAtZero);
        Assert.Null(result.Conditions);
        Assert.Null(result.CoupDeGrace.Damage!.Attack);
        if (scenario.EndsWith("survival", StringComparison.Ordinal))
        {
            Assert.Equal(0, result.SurvivalSpend!.Change.Current);
            Assert.Equal(new NativeCombatExecutionRevision("survival-resource", "resource-owner", 11, 12),
                result.Envelope.Revisions.Single(x => x.Domain == "survival-resource"));
            Assert.DoesNotContain("trait-use", result.Envelope.NewReceiptIds);
        }
        else Assert.Null(result.SurvivalSpend);
        if (scenario == "at-zero") Assert.Equal(2, result.Health.DeathSaveFailures);
        if (scenario == "fatal-failures") Assert.Equal(3, result.Health.DeathSaveFailures);
        if (scenario == "direct-survival")
        {
            Assert.Equal(2, result.DamageTriggers.OrdinaryHitPointsLost);
            Assert.False(result.CoupDeGrace.DirectZero!.ReachedZero);
            Assert.Equal(NativeCombatDefeatKind.RelentlessEndurance, result.CoupDeGrace.DirectZeroDefeat!.Kind);
        }
        Assert.False(a.PrimaryActionAvailable);
        Assert.Empty(a.AttackSequences);
        authority.AllowCommit = false;
        Assert.Null(NativeCombatHealthExecution.Plan(c, state, request, authority).Health);
        authority.AllowCommit = true;
        authority.Claimed.UnionWith(result.Envelope.NewReceiptIds);
        Assert.Null(NativeCombatHealthExecution.Plan(c, state, request, authority).Health);
        Assert.Equal(h, state.Health);
        if (fatal)
        {
            var fabricated = new NativeVerifiedSavingThrowRequest("encounter", "fortitude", "target", "source",
                c.RulesetId, c.Fingerprint, "fortitude", 10 + amount,
                new("constitution", 2, 0, ExtendedSaveModifier: 2), 5, null, false, []);
            Assert.Null(NativeCombatHealthExecution.Plan(c, state, request with
                { CoupDeGrace = coup with { VerifiedSave = fabricated } }, new Authority()).Health);
        }
        if (scenario == "at-zero")
            Assert.Null(NativeCombatHealthExecution.Plan(c, state, request with
                { Damage = settlement with { AtZero = settlement.AtZero! with { Critical = false } } }, new Authority()).Health);
    }


    [Theory]
    [InlineData(20)]
    [InlineData(1)]
    public void CriticalContactReturnsActualConsequenceWithoutWeaponDamage(int die)
    {
        using var f = new Fixture();
        var attack = f.Attack(die, NativeCombatAttackSourceKind.Unarmed) with
        {
            ContextualProfile = f.Unarmed() with { Kind = NativeContextualAttackKind.AnatomicalContact, DamageDice = [] }
        };
        var authority = new Authority { HistoricalAttack = attack };
        var chain = Chain(attack);
        var r = new NativeVerifiedCriticalAttackRequest(attack, chain, "critical-receipt");
        var result = NativeVerifiedCriticalAttack.Resolve(f.Catalog, r, authority);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(die == 20, result.Attack!.Attack!.Hit);
        Assert.Equal(NativeCriticalOutcome.OrdinaryCritical, result.Consequence!.Outcome);
        Assert.Equal(die == 20 ? NativeCriticalDirection.Success : NativeCriticalDirection.Failure,
            result.Consequence.Direction);
        Assert.Null(NativeVerifiedCriticalAttack.Resolve(f.Catalog,
            r with { CriticalEvidenceId = "unrelated" }, authority).Consequence);
        Assert.Null(NativeVerifiedCriticalAttack.Resolve(f.Catalog,
            r with { Chain = chain with { InitialNaturalFace = 19 } }, authority).Consequence);
        var triple = NativeVerifiedCriticalAttack.Resolve(f.Catalog,
            r with { Chain = Chain(attack, true, [die, die]) }, authority);
        Assert.Equal(die == 20 ? "target" : "attacker", triple.Consequence!.ZeroHpOwnerId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpecializedDirectZeroRetainsExactNonDamageEvidenceAndOwnerRevision(bool component)
    {
        using var f = new Fixture();
        var c = f.Catalog;
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", NativeActionBudgetExperiment.Independent).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var targetId = component ? "component" : "target";
        var attack = f.Attack(20) with { DefenderId = targetId };
        var authority = new Authority { HistoricalAttack = attack };
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("attack", "attacker", "source", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.complex", "size.medium"),
            new(targetId, "target", component ? NativeCombatTargetKind.Component : NativeCombatTargetKind.Creature,
                NativeCombatDamageReceiverKind.SourceSpecific, "special-owner", 7, "authored-procedure"));
        var request = new NativeCombatSpecializedZeroRequest("zero", "source", targetId,
            new("settle", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            new("attack", "critical-receipt", CriticalChain: Chain(attack, true, [20,20]), Attack: attack));
        var result = NativeCombatTargetExecution.PrepareSpecializedDirectZero(c, mapping, 4, a, t, e, 7, request, authority);
        Assert.Equal("receiver-required", result.Status);
        Assert.Null(result.Ordinary);
        Assert.Null(result.Specialized);
        Assert.Equal(request, result.SpecializedZero!.ExactEvidence);
        Assert.Equal(targetId, result.SpecializedZero.Critical!.Consequence!.ZeroHpOwnerId);
        Assert.All(result.SpecializedZero.ReadDependencies, x => Assert.Equal(x.ExpectedRevision, x.CandidateRevision));
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDirectZero(c, mapping, 4, a, t, e, 8, request, authority).SpecializedZero);
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDirectZero(c, mapping, 4, a, t, e, 7,
            request with { Evidence = request.Evidence with { CriticalChain = Chain(attack, true, [20,5]) } }, authority).SpecializedZero);
        Assert.Null(NativeCombatTargetExecution.PrepareSpecializedDirectZero(c, mapping, 4, a, t, e, 7,
            request, new Authority(direct: false)).SpecializedZero);
    }


    [Fact]
    public void AutomaticCriticalAcceptsOnlyExactScopedSettledDefense()
    {
        using var f = new Fixture();
        var grant = new NativeOffensiveAttackGrant("procedure", "encounter", "attack", "attacker",
            "target", "source", NativeOffensiveFullTurnKind.CoupDeGrace);
        var defense = new NativeDefensiveEffectGrant("encounter", "response", "ally", "attacker",
            "target", "attack", "shield-source", "shield-grant", NativeDefensiveEffectKind.FlatDamageReduction,
            2, "rolled", "damage", "shield");
        var request = f.Damage(10) with
        {
            Origin = NativeDamageOriginKind.AutomaticCriticalAttack,
            AttackDisposition = NativeDamageAttackDisposition.ResolvedCriticalHit,
            AutomaticCriticalGrant = grant, CriticalEvidenceId = "critical-receipt",
            DamageGroups = [new("slashing", [10], [50])],
            TypedCritical = new(1, [new("slashing", [new(1,6,[[3]])],1,[])]),
            DefensiveDamageGrant = defense, DefensiveGroupId = "slashing"
        };
        var plan = NativeVerifiedCombatDamage.Plan(f.Catalog, Health(), request, new Authority());
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(3, plan.Mitigation!.FinalDamage);
        Assert.True(plan.Triggers!.SuccessfulHit);
        Assert.Null(plan.Attack);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            request with { DefensiveDamageGrant = defense with { AttackEventId = "another" } }, new Authority()).Health);
        Assert.Null(NativeVerifiedCombatDamage.Plan(f.Catalog, Health(),
            request with { DefensiveDamageGrant = defense with { DamageEventId = "other-damage" } }, new Authority()).Health);
    }


    private static NativeCatalogSnapshot NativeCatalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Theory]
    [InlineData("ancestry.dragonborn.red", "line", "fire", 1, 2, 1)]
    [InlineData("ancestry.dragonborn.bronze", "cone", "lightning", 5, 3, 2)]
    [InlineData("ancestry.dragonborn.white", "line", "cold", 11, 4, 3)]
    [InlineData("ancestry.dragonborn.gold", "cone", "fire", 17, 6, 4)]
    public void CanonicalBreathPaysOneAttackAndUseThenCompletesTwoTargetSaveDamage(
        string ancestry, string shape, string type, int level, int proficiency, int diceCount)
    {
        var c = NativeCatalog();
        var origin = new NativeOriginConstructionEngine(c).Evaluate(new(
            new NativeOriginProposal("breath-origin", NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"), [], [], [], SelectedAncestryId: ancestry),
            AutoManifestDirectDefaults: true));
        AssertPaidBreath(c, origin, shape, type, level, proficiency, diceCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthenticatedComposedBreathRetainsItsExactBindingThroughPaymentAndDelivery(bool descendant)
    {
        var lineage = NativeOriginAuthenticatedDescendantTests.ConfiguredBreathLineage();
        // Only the committed character's baseline authority is present at
        // activation, not the authority that originally verified its parent.
        AssertPaidBreath(NativeCatalog(), descendant ? lineage.Child : lineage.Parent,
            "cone", "fire", 5, 3, 2);
    }

    private static void AssertPaidBreath(NativeCatalogSnapshot c, NativeOriginConstructionResult origin,
        string shape, string type, int level, int proficiency, int diceCount)
    {
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var grant = Assert.Single(origin.Profile!.Underlying.InherentGrants,
            x => x.Identity.MechanicalDefinitionId == "trait.breath-weapon");
        var character = Guid.NewGuid();
        var characterId = character.ToString("D");
        var projection = new NativeCharacterProjection(1, c.RulesetId, c.Fingerprint,
            "partial", new Dictionary<string, NativeNumeric>
            {
                ["advancement.total-level"] = new("resolved", level),
                ["proficiency.bonus"] = new("resolved", proficiency),
                ["ability.constitution.modifier"] = new("resolved", 2)
            }, [], [], [], []);
        var resource = new NativeResource("owned-breath-use", proficiency, proficiency, "long-rest");
        var basis = new NativeBreathWeaponBasis(character, 7, origin, projection, "resources", 8,
            resource, [new("character", characterId, 7, 7)]);
        var authority = new Authority { BreathBasis = basis, VerifiedOrigin = origin.Profile };
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, "encounter", "attacker",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var t2 = NativeCombatActivityResolution.Initialize("encounter", "target-2", NativeActionBudgetExperiment.Independent).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        var begin = new NativeCombatActivityCommand("attack-action", a.Revision, "encounter", "attacker",
            a.TurnId, "ordinary-attack", NativeCombatActivityKind.BeginAttackAction,
            NativeCombatPayment.PrimaryAction, AttackCapacityGrants: [new("extra", 2)]);
        var begun = NativeCombatCommitmentResolution.Plan(a, e, begin,
            new("open-attack", e.Revision, "encounter", NativeCombatEventOperation.Open, begin.EventId,
                Opening: new(begin.EventId, "attacker", begin.SourceId, NativeCombatEventKind.Activity, "attack-opening")),
            authority, authority);
        Assert.Equal("resolved", begun.Status);
        a = begun.Activity!;
        e = NativeCombatEventResolution.Plan(begun.Events!,
            new("attack-provisional", begun.Events!.Revision, "encounter", NativeCombatEventOperation.Provisional,
                begin.EventId, EvidenceId: "attack-provisional-evidence"), authority).State!;
        e = NativeCombatEventResolution.Plan(e, new("open-breath", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "breath", Opening: new("breath", "attacker", grant.Id,
                NativeCombatEventKind.Activity, "breath-opening", ParentId: begin.EventId,
                Timing: NativeCombatEventPhase.During)), authority).State!;
        var request = new NativeBreathWeaponActivationRequest(
            new("breath", a.Revision, "encounter", "attacker", a.TurnId, grant.Id,
                NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot,
                AttackSequenceId: begin.EventId, AttackOpportunityIds: ["ordinary-opportunity-1"]),
            new("pay-breath", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "breath", EvidenceId: "breath-payment-evidence"));
        NativeBreathWeaponActivationPlan Activate() => NativeBreathWeaponExecution.PlanActivation(c, a, e, request, authority);
        // Neither a forged profile nor a forged saved offer may change the
        // configured damage type or shape. Supplying both together cannot
        // substitute for the existing committed baseline.
        var wrongArea = System.Text.Json.JsonSerializer.SerializeToElement(
            shape == "cone" ? new Dictionary<string, object> { ["shape"] = "line", ["lengthFeet"] = 30, ["widthFeet"] = 5 }
                            : new Dictionary<string, object> { ["shape"] = "cone", ["lengthFeet"] = 15 });
        var alteredParameters = grant.Parameters!.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        alteredParameters["area"] = wrongArea;
        var alteredConfig = origin.Profile.Current with
        {
            InherentGrants = origin.Profile.Current.InherentGrants.Select(g => g.Id == grant.Id
                ? g with { Parameters = alteredParameters } : g).ToArray()
        };
        var alteredProposal = origin.EvaluatedProposal with
        {
            Candidates = origin.EvaluatedProposal.Candidates.Select(c => grant.SourceCandidateIds.Contains(c.Id)
                ? c with { OfferedParameters = alteredParameters } : c).ToArray()
        };
        authority.BreathBasis = basis with { Origin = origin with { EvaluatedProposal = alteredProposal } };
        Assert.Null(Activate().Commitment);
        authority.BreathBasis = basis with { Origin = origin with
        {
            Profile = origin.Profile with { Current = alteredConfig, Underlying = alteredConfig },
            EvaluatedProposal = alteredProposal
        }};
        Assert.Null(Activate().Commitment);
        authority.BreathBasis = basis;
        authority.VerifiedOrigin = null;
        Assert.Null(Activate().Commitment);
        authority.VerifiedOrigin = origin.Profile;
        authority.BreathBasis = basis with { ReadRevisions = [] };
        Assert.Null(Activate().Commitment);
        authority.BreathBasis = basis with { Resource = resource with { Current = 0 } };
        Assert.Equal("insufficient-resource", Activate().Status);
        authority.BreathBasis = basis;
        authority.AllowCommit = false;
        Assert.Null(Activate().Activity);
        authority.AllowCommit = true;
        var paid = Activate();
        Assert.True(paid.Status == "ready-for-owner-commit", paid.Status + ": " + paid.Reason);
        var committed = paid.Commitment!;
        Assert.Equal(shape, committed.Profile.Area.Shape);
        Assert.Equal(type, committed.Profile.Damage.DamageTypeId);
        Assert.Equal(10 + proficiency, committed.Profile.Damage.Dc);
        Assert.Equal(diceCount, committed.Profile.Damage.DiceCount);
        Assert.Equal(proficiency - 1, paid.Resource!.Current);
        Assert.Equal(1, Assert.Single(paid.Activity!.AttackSequences).Remaining);
        Assert.Equal(2, Assert.Single(a.AttackSequences).Remaining);
        Assert.Equal(proficiency - 1, NativeResourceResolution.Recover(resource,
            paid.Resource.Current!.Value, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(proficiency, NativeResourceResolution.Recover(resource,
            paid.Resource.Current.Value, NativeRecoveryEvent.LongRest).Current);
        authority.PaidBreath = committed;
        authority.Claimed.UnionWith(committed.Envelope.NewReceiptIds);
        Assert.Null(Activate().Commitment);

        e = NativeCombatEventResolution.Plan(paid.Events!, new("open-delivery", paid.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "delivery", Opening: new("delivery", "attacker", grant.Id,
                NativeCombatEventKind.Activity, "delivery-opening", ParentId: "breath",
                Timing: NativeCombatEventPhase.During)), authority).State!;
        e = NativeCombatEventResolution.Plan(e, new("delivery-provisional", e.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "delivery", EvidenceId: "delivery-roll-evidence"), authority).State!;
        var hp = new NativeHealthState("hp-owner", 5, 50, 50, new("temp", 2), false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var state = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, e, [paid.Activity!, t, t2]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                hp.OwnerId, hp.Revision));
        var save = new NativeVerifiedSavingThrowRequest("encounter", "breath-save", "target", grant.Id,
            c.RulesetId, c.Fingerprint, "dexterity", committed.Profile.Damage.Dc,
            new("dexterity", 0, 0, false, NativeProficiencyPlaytest.PolicyId, [new("earned", 4)]),
            20, null, false, []);
        int amount = 9 * diceCount / 2;
        var damage = new NativeVerifiedDamageRequest("encounter", "delivery", grant.Id, "target", hp.OwnerId,
            hp.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Other, amount,
            DamageGroups: [new(type, [amount])]);
        var health = new NativeCombatHealthExecutionRequest(
            new("settle-delivery", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "delivery",
                EvidenceId: "settled-delivery", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, grapples.Revision,
            Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var delivery = new NativeBreathWeaponDelivery(committed,
            [new("target", "delivery", "breath-save"), new("target-2", "delivery-2", "breath-save-2")]);
        authority.VerifiedDelivery = delivery;
        var sourceRead = new NativeCombatExecutionRevision("character", "target-state", 9, 9);
        authority.BreathReads = [new("target-mapping", "roster", 4, 4), sourceRead];
        var target = new NativeBreathWeaponTargetRequest(delivery, mapping, 4, save,
            Enumerable.Repeat(9, diceCount).ToArray(), health);
        NativeCombatTargetExecutionPlan Receive(NativeBreathWeaponTargetRequest r) =>
            NativeBreathWeaponExecution.PlanTarget(c, state, r, authority);
        Assert.Null(Receive(target with { Save = save with { Dc = save.Dc + 1 } }).Ordinary);
        Assert.Null(Receive(target with { DamageRolls = [11] }).Ordinary);
        Assert.Null(Receive(target with { Save = save with { FirstDie = 2 } }).Ordinary);
        authority.BreathReads = null;
        Assert.Null(Receive(target).Ordinary);
        authority.BreathReads = [new("target-mapping", "roster", 3, 3), sourceRead];
        Assert.Equal("stale-revision", Receive(target).Status);
        authority.BreathReads = [new("target-mapping", "roster", 4, 4), sourceRead];
        authority.AllowCommit = false;
        Assert.Null(Receive(target).Ordinary);
        authority.AllowCommit = true;
        var result = Receive(target);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(50 - Math.Max(0, amount - 2), result.Ordinary!.Health!.CurrentHitPoints);
        Assert.Equal(amount, result.Ordinary.GroupedMitigation!.FinalDamage);
        Assert.False(result.Ordinary.DamageTriggers!.SuccessfulHit);
        Assert.Contains("breath-save", result.Ordinary.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("breath", result.Ordinary.Envelope.NewReceiptIds);
        Assert.Contains(sourceRead, result.Ordinary.Envelope.Revisions);
        Assert.Single(result.Ordinary.Envelope.Revisions, r => r.Domain == "target-mapping");
        Assert.Equal(magic.Revision, result.Ordinary.Magic!.Revision);
        authority.Claimed.UnionWith(result.Ordinary.Envelope.NewReceiptIds);
        Assert.Null(Receive(target).Ordinary);

        NativeCombatConstituentHistory CloseTarget(NativeCombatTargetExecutionPlan resolved, string childId, string suffix)
        {
            var after = resolved.Ordinary!.Events!;
            var close = new NativeCombatEventCommand("close-delivery-" + suffix, after.Revision, "encounter",
                NativeCombatEventOperation.Close, childId, EvidenceId: "closure-" + suffix);
            var closed = NativeCombatEventResolution.Plan(after, close, authority);
            Assert.Equal("resolved", closed.Status);
            var actual = closed.ClosedEvent!;
            authority.Claimed.Add(close.CommandId);
            e = NativeCombatEventResolution.Plan(closed.State!,
                new("reevaluate-breath-" + suffix, closed.State!.Revision, "encounter",
                    NativeCombatEventOperation.Reevaluate, "breath", EvidenceId: "reevaluation-" + suffix,
                    Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
            return new([childId], NativeCombatConstituentDisposition.Completed,
                actual.ResolutionEvidenceId!, childId, actual, close.CommandId);
        }

        var first = CloseTarget(result, "delivery", "one");
        NativeBreathWeaponCompletionRequest CompleteRequest(IReadOnlyList<NativeCombatConstituentHistory> histories) =>
            new(delivery, new("attacker", grant.Id, ["delivery", "delivery-2"], histories,
                new("resolve-breath", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "breath",
                    EvidenceId: "resolved-breath", Outcome: NativeCombatEventOutcome.Completed)));
        Assert.Null(NativeBreathWeaponExecution.PlanCompletion(c, e, CompleteRequest([first]), authority).Events);

        // A second target is a consequence of the same paid area. Its failed
        // save receives full incoming damage before its own resistance. No
        // extra attack, resource spend, spellcast or first-target receipt.
        e = NativeCombatEventResolution.Plan(e, new("open-delivery-2", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "delivery-2", Opening: new("delivery-2", "attacker", grant.Id,
                NativeCombatEventKind.Activity, "delivery-opening-2", ParentId: "breath",
                Timing: NativeCombatEventPhase.During)), authority).State!;
        e = NativeCombatEventResolution.Plan(e, new("provisional-delivery-2", e.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "delivery-2", EvidenceId: "delivery-roll-2"), authority).State!;
        var hp2 = hp with { OwnerId = "hp-owner-2" };
        var map2 = mapping with
        {
            TargetCombatant = mapping.TargetCombatant with { CombatantId = "target-2" },
            Target = mapping.Target with { TargetId = "target-2", CombatantId = "target-2", ReceiverOwnerId = hp2.OwnerId }
        };
        var save2 = save with { EventId = "breath-save-2", ActorId = "target-2", FirstDie = 2 };
        var damage2 = damage with
        {
            EventId = "delivery-2", TargetId = "target-2", HealthOwnerId = hp2.OwnerId,
            IncomingDamage = 9 * diceCount, DamageGroups = [new(type, [9 * diceCount], [50])]
        };
        var health2 = health with
        {
            Checkpoint = new("settle-delivery-2", e.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "delivery-2", EvidenceId: "settled-delivery-2", Outcome: NativeCombatEventOutcome.Completed),
            Damage = health.Damage! with { Damage = damage2 }
        };
        state = state with { Health = hp2, Events = e };
        authority.BreathReads = [new("target-mapping", "roster", 4, 4), new("character", "target-state-2", 10, 10)];
        var secondTarget = target with { Mapping = map2, Save = save2, Health = health2 };
        var secondResult = Receive(secondTarget);
        Assert.True(secondResult.Status == "ready-for-owner-commit", secondResult.Status + ": " + secondResult.Reason);
        Assert.Equal(9 * diceCount, secondResult.Ordinary!.GroupedMitigation!.IncomingDamage);
        Assert.Equal(amount, secondResult.Ordinary.GroupedMitigation.FinalDamage);
        Assert.Equal(50 - Math.Max(0, amount - 2), secondResult.Ordinary.Health!.CurrentHitPoints);
        Assert.DoesNotContain("breath-save", secondResult.Ordinary.Envelope!.NewReceiptIds);
        authority.Claimed.UnionWith(secondResult.Ordinary.Envelope.NewReceiptIds);
        var second = CloseTarget(secondResult, "delivery-2", "two");
        var completion = CompleteRequest([first, second]);
        Assert.Null(NativeBreathWeaponExecution.PlanCompletion(c, e,
            completion with { Completion = completion.Completion with { Constituents = [first, first] } }, authority).Events);
        authority.Claimed.Remove("breath-save-2");
        Assert.Null(NativeBreathWeaponExecution.PlanCompletion(c, e, completion, authority).Events);
        authority.Claimed.Add("breath-save-2");
        authority.AllowCommit = false;
        Assert.Null(NativeBreathWeaponExecution.PlanCompletion(c, e, completion, authority).Events);
        authority.AllowCommit = true;
        var completed = NativeBreathWeaponExecution.PlanCompletion(c, e, completion, authority);
        Assert.True(completed.Status == "ready-for-owner-commit", completed.Status + ": " + completed.Reason);
        Assert.Equal(NativeCombatEventPhase.After, completed.Events!.Stack[^1].Phase);
        Assert.DoesNotContain("breath", completed.ReceiptIds!);
        Assert.DoesNotContain("breath-save-2", completed.ReceiptIds!);
        authority.Claimed.UnionWith(completed.ReceiptIds!);
        Assert.Null(NativeBreathWeaponExecution.PlanCompletion(c, e, completion, authority).Events);
        var closeBreath = completion with { Completion = completion.Completion with
        {
            Checkpoint = new("close-breath", completed.Events.Revision, "encounter",
                NativeCombatEventOperation.Close, "breath", EvidenceId: "breath-closed")
        }};
        var closedBreath = NativeBreathWeaponExecution.PlanCompletion(c, completed.Events, closeBreath, authority);
        Assert.True(closedBreath.Status == "ready-for-owner-commit", closedBreath.Status + ": " + closedBreath.Reason);
        Assert.Equal("breath", closedBreath.ClosedEvent!.Opening.ActivityId);
        Assert.Equal(begin.EventId, closedBreath.Events!.Stack[^1].Opening.ActivityId);
        Assert.True(closedBreath.Events.Stack[^1].NeedsReevaluation);
        Assert.Equal(1, Assert.Single(paid.Activity!.AttackSequences).Remaining);
        Assert.Equal(proficiency - 1, paid.Resource!.Current);
    }


    [Fact]
    public void IndependentCreatureBreathUsesOwnActionAndSameOrdinaryAreaReceiving()
    {
        using var f = new NativeCreatureBreathFixture();
        var c = f.Catalog;
        var basis = f.Basis();
        var owner = new Authority { CreatureBreath = basis };
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, "encounter", a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), owner).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        e = NativeCombatEventResolution.Plan(e, new("open-dragon-breath", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "dragon-breath", Opening: new("dragon-breath", a.ActorId,
                basis.TraitId, NativeCombatEventKind.Activity, "breath-opening")), owner).State!;
        var r = new NativeBreathWeaponActivationRequest(
            new("dragon-breath", a.Revision, "encounter", a.ActorId, a.TurnId, basis.TraitId,
                NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction),
            new("pay-dragon-breath", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "dragon-breath", EvidenceId: "breath-payment"));
        NativeBreathWeaponActivationPlan Activate() => NativeCreatureBreathExecution.PlanActivation(c, a, e, r, owner);
        owner.CreatureBreath = basis with { Resource = basis.Resource with { Current = 0 } };
        Assert.Equal("insufficient-resource", Activate().Status);
        owner.CreatureBreath = basis with { TraitId = "trait.not-granted" };
        Assert.Null(Activate().Commitment);
        owner.CreatureBreath = basis with { Resource = basis.Resource with { Recovery = "long-rest" } };
        Assert.Null(Activate().Commitment);
        owner.CreatureBreath = basis with { ReadRevisions = [] };
        Assert.Null(Activate().Commitment);
        owner.CreatureBreath = basis with { Effective = null };
        Assert.Null(Activate().Commitment);
        var closedGate = f.Effective(1);
        var openedGate = f.Effective(2);
        var withheld = Assert.Single(closedGate.CapabilityFacts!.States,
            x => x.Kind == NativeCreatureCapabilityKind.ActivatedTrait && x.TargetId == basis.TraitId);
        Assert.Equal(NativeCreatureCapabilityPossession.Possessed, withheld.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unavailable, withheld.Availability);
        Assert.Empty(closedGate.ActivatedTraits!);
        Assert.Equal(closedGate.Resources, openedGate.Resources);
        Assert.Contains(basis.Resource with { Current = null }, closedGate.Resources);
        var missing = Assert.Single(openedGate.CapabilityFacts!.States, x => x.TargetId == "trait.fixture-not-granted");
        Assert.Equal(NativeCreatureCapabilityPossession.Unresolved, missing.Possession);
        Assert.Equal(NativeCreatureCapabilityAvailability.Unresolved, missing.Availability);
        Assert.Single(openedGate.ActivatedTraits!);
        owner.CreatureBreath = basis with { Effective = closedGate };
        Assert.Null(Activate().Commitment);
        owner.CreatureBreath = basis with { Effective = openedGate, Resource = basis.Resource with { Current = 0 } };
        Assert.Equal("insufficient-resource", Activate().Status);
        owner.CreatureBreath = basis with { Effective = openedGate };
        owner.AllowCommit = false;
        Assert.Null(Activate().Activity);
        owner.AllowCommit = true;
        var paid = Activate();
        Assert.True(paid.Status == "ready-for-owner-commit", paid.Status + ": " + paid.Reason);
        Assert.False(paid.Activity!.PrimaryActionAvailable);
        Assert.Empty(paid.Activity.AttackSequences);
        Assert.True(a.PrimaryActionAvailable);
        Assert.Equal(0, paid.Resource!.Current);
        Assert.Equal(1, NativeResourceResolution.Recover(basis.Resource, 0, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(1, NativeResourceResolution.Recover(basis.Resource, 0, NativeRecoveryEvent.LongRest).Current);
        var commitment = paid.Commitment!;
        Assert.Equal(basis.DefinitionId, commitment.CreatureDefinitionId);
        Assert.Equal(new NativeBreathArea("cone", 60, null), commitment.Profile.Area);
        Assert.Equal(new NativeSaveDamageProfile("dexterity", 21, "fire", 17, 6), commitment.Profile.Damage);
        owner.PaidBreath = commitment;
        owner.Claimed.UnionWith(commitment.Envelope.NewReceiptIds);
        Assert.Null(Activate().Commitment);
        e = NativeCombatEventResolution.Plan(paid.Events!, new("open-target", paid.Events!.Revision, "encounter",
            NativeCombatEventOperation.Open, "delivery", Opening: new("delivery", a.ActorId, basis.TraitId,
                NativeCombatEventKind.Activity, "delivery-opening", ParentId: "dragon-breath",
                Timing: NativeCombatEventPhase.During)), owner).State!;
        e = NativeCombatEventResolution.Plan(e, new("target-roll", e.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "delivery", EvidenceId: "target-roll-evidence"), owner).State!;
        var hp = new NativeHealthState("hp-owner", 5, 100, 100, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var state = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, e, [paid.Activity!, t]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.complex", "size.medium"),
            new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                hp.OwnerId, hp.Revision));
        var save = new NativeVerifiedSavingThrowRequest("encounter", "dragon-save", "target", basis.TraitId,
            c.RulesetId, c.Fingerprint, "dexterity", 21,
            new("dexterity", 0, 0, false, NativeProficiencyPlaytest.PolicyId, [new("earned", 4)]),
            20, null, false, []);
        var damage = new NativeVerifiedDamageRequest("encounter", "delivery", basis.TraitId, "target", hp.OwnerId,
            hp.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Other, 51,
            DamageGroups: [new("fire", [51])]);
        var health = new NativeCombatHealthExecutionRequest(
            new("settle-delivery", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "delivery",
                EvidenceId: "settled-delivery", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, grapples.Revision,
            Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var delivery = new NativeBreathWeaponDelivery(commitment, [new("target", "delivery", "dragon-save")]);
        owner.VerifiedDelivery = delivery;
        owner.BreathReads = [new("target-mapping", "roster", 4, 4), new("creature-state", "individual-dragon", 7, 7)];
        var request = new NativeBreathWeaponTargetRequest(delivery, mapping, 4, save,
            Enumerable.Repeat(3, 17).ToArray(), health);
        var result = NativeBreathWeaponExecution.PlanTarget(c, state, request, owner);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(51, result.Ordinary!.GroupedMitigation!.FinalDamage);
        Assert.Equal(49, result.Ordinary.Health!.CurrentHitPoints);
        Assert.False(result.Ordinary.DamageTriggers!.SuccessfulHit);
        Assert.Contains("dragon-save", result.Ordinary.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("dragon-breath", result.Ordinary.Envelope.NewReceiptIds);
        owner.Claimed.UnionWith(result.Ordinary.Envelope.NewReceiptIds);
        Assert.Null(NativeBreathWeaponExecution.PlanTarget(c, state, request, owner).Ordinary);
        var close = new NativeCombatEventCommand("close-target", result.Ordinary.Events!.Revision, "encounter",
            NativeCombatEventOperation.Close, "delivery", EvidenceId: "target-closed");
        var closed = NativeCombatEventResolution.Plan(result.Ordinary.Events, close, owner);
        Assert.Equal("resolved", closed.Status);
        owner.Claimed.Add(close.CommandId);
        e = NativeCombatEventResolution.Plan(closed.State!, new("resume-breath", closed.State!.Revision,
            "encounter", NativeCombatEventOperation.Reevaluate, "dragon-breath",
            EvidenceId: "breath-reevaluation", Reevaluation: NativeCombatReevaluation.Continue), owner).State!;
        var history = new NativeCombatConstituentHistory(["delivery"], NativeCombatConstituentDisposition.Completed,
            "settled-delivery", "delivery", closed.ClosedEvent!, close.CommandId);
        var completion = new NativeBreathWeaponCompletionRequest(delivery, new(a.ActorId, basis.TraitId,
            ["delivery"], [history], new("resolve-breath", e.Revision, "encounter",
                NativeCombatEventOperation.Resolve, "dragon-breath", EvidenceId: "breath-resolved",
                Outcome: NativeCombatEventOutcome.Completed)));
        var complete = NativeBreathWeaponExecution.PlanCompletion(c, e, completion, owner);
        Assert.True(complete.Status == "ready-for-owner-commit", complete.Status + ": " + complete.Reason);
        Assert.Equal(NativeCombatEventPhase.After, complete.Events!.Stack[^1].Phase);
    }


    [Theory]
    [InlineData(8, 0, 0, 3, "ready-for-owner-commit")]
    [InlineData(4, 50, 0, 2, "ready-for-owner-commit")]
    [InlineData(8, 100, 0, 0, "ineligible")]
    [InlineData(8, 0, 1, 3, "adjudication-required")]
    public void ActualOffTurnChthonicSiphonConsumesOneUseAndExistingRecovery(
        int necrotic, int resistance, int general, int healing, string expectedStatus)
    {
        var c = NativeCatalog();
        var origin = NativeOriginAbyssalPoisonPricingTests.Direct(c, "chthonic");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var grant = Assert.Single(origin.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.chthonic-life-siphon");
        var character = Guid.NewGuid();
        var projection = new NativeCharacterProjection(1, c.RulesetId, c.Fingerprint, "partial",
            new Dictionary<string, NativeNumeric> { ["proficiency.bonus"] = new("resolved", 3) }, [], [], [], []);
        var owner = new Authority { VerifiedOrigin = origin.Profile };
        var a = NativeCombatActivityResolution.Initialize("encounter", "attacker", NativeActionBudgetExperiment.Independent).State!;
        var t = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        t = NativeCombatActivityResolution.Plan(t, new("target-turn-start", t.Revision, "encounter", "target",
            "actual-target-turn", "initiative", NativeCombatActivityKind.StartTurn), owner).State!;
        Assert.False(a.Budget.OnTurn);
        Assert.True(t.Budget.OnTurn);
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        e = NativeCombatEventResolution.Plan(e, new("open-damage", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "damage", Opening: new("damage", a.ActorId,
                "actual-necrotic-source", NativeCombatEventKind.Activity, "damage-opening")), owner).State!;
        var targetHp = new NativeHealthState("target-health", 5, 30, 30, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var targetState = new NativeCombatHealthExecutionState(targetHp, magic, conditions, grapples, e, [a, t]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.complex", "size.medium"),
            new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                targetHp.OwnerId, targetHp.Revision));
        var damage = new NativeVerifiedDamageRequest("encounter", "damage", "actual-necrotic-source", "target",
            targetHp.OwnerId, targetHp.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Other,
            necrotic + 2, ApplicableDamageReduction: [general],
            DamageGroups: [new("necrotic", [necrotic], Resistances: [resistance], Immune: resistance == 100),
                new("fire", [2])]);
        var damageRequest = new NativeCombatHealthExecutionRequest(
            new("resolve-damage", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "damage",
                EvidenceId: "actual-damage-resolution", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, grapples.Revision,
            Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var settled = NativeCombatTargetExecution.PlanOrdinary(c, mapping, 4, targetState, damageRequest, owner);
        Assert.True(settled.Status == "ready-for-owner-commit", settled.Status + ": " + settled.Reason);
        var history = new NativeTriggeredDamageHistory(mapping, settled.Ordinary!);
        // Trigger opens in the actual completed damage's After window.
        e = NativeCombatEventResolution.Plan(settled.Ordinary!.Events!,
            new("open-siphon", settled.Ordinary.Events!.Revision, "encounter", NativeCombatEventOperation.Open,
                "siphon", Opening: new("siphon", a.ActorId, grant.Id, NativeCombatEventKind.TriggeredEffect,
                    "siphon-opening", NativeCombatTriggerKind.Event, "damage", NativeCombatEventPhase.After,
                    "damage")), owner).State!;
        var sourceHp = new NativeHealthState(character.ToString("D"), 7, 20, 19,
            new("existing-temp", 2), false, false, []);
        var sourceState = targetState with { Health = sourceHp, Events = e, Magic = settled.Ordinary.Magic! };
        var recovery = new NativeCombatHealthExecutionRequest(
            new("resolve-siphon", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "siphon",
                EvidenceId: "siphon-recovery-evidence", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, sourceState.Magic.Revision, conditions.Revision, grapples.Revision,
            Recovery: new("encounter", a.ActorId, sourceHp.OwnerId, grant.Id, c.RulesetId, c.Fingerprint,
                new("siphon", sourceHp.Revision, NativeHealthOperation.Heal, healing)));
        var resource = new NativeResource("owned-siphon-use", 3, 3, "long-rest");
        var characterRead = new NativeCombatExecutionRevision("character", character.ToString("D"), 8, 8);
        var scheduleRead = new NativeCombatExecutionRevision("schedule", "initiative", 10, 10);
        var basis = new NativeLifeSiphonBasis(character, 8, origin, projection, history, t.TurnId,
            "initiative", 10, null, "siphon-resources", 9, resource,
            [characterRead, scheduleRead, new("target-mapping", "roster", 4, 4)]);
        owner.SiphonBasis = basis;
        var request = new NativeLifeSiphonRequest("damage", t.TurnId, recovery);
        NativeLifeSiphonPlan Receive(NativeLifeSiphonRequest? r = null) =>
            NativeLifeSiphonExecution.Plan(c, sourceState, r ?? request, owner);
        Assert.Null(Receive().Recovery); // Candidate damage is not a historical receipt.
        owner.CommittedTrigger = history;
        owner.Claimed.UnionWith(settled.Ordinary.Envelope!.NewReceiptIds);
        var result = Receive();
        Assert.True(result.Status == expectedStatus, result.Status + ": " + result.Reason);
        if (expectedStatus != "ready-for-owner-commit")
        {
            Assert.Null(result.Recovery);
            Assert.Null(result.Resource);
            return;
        }

        Assert.Equal(20, result.Recovery!.Health!.CurrentHitPoints); // ordinary maximum applies
        Assert.Equal(sourceHp.TemporaryHitPoints, result.Recovery.Health.TemporaryHitPoints);
        Assert.Equal(2, result.Resource!.Current);
        Assert.Equal(2, NativeResourceResolution.Recover(resource, 2, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(3, NativeResourceResolution.Recover(resource, 2, NativeRecoveryEvent.LongRest).Current);
        Assert.Equal(t.TurnId, result.TurnOccurrenceId);
        Assert.Equal(grant.Id, result.GrantId);
        Assert.Contains(scheduleRead, result.Recovery.Envelope!.Revisions);
        Assert.Contains(characterRead, result.Recovery.Envelope.Revisions);
        Assert.Contains(new NativeCombatExecutionRevision("resource", "siphon-resources", 9, 10),
            result.Recovery.Envelope.Revisions);
        Assert.All(result.Recovery.Envelope.Revisions.Where(r => r.Domain == "activity"),
            r => Assert.Equal(r.ExpectedRevision, r.CandidateRevision));
        Assert.Equal(NativeCombatEventPhase.After, result.Recovery.Events!.Stack[^1].Phase);
        Assert.Equal(19, sourceHp.CurrentHitPoints);
        Assert.Equal(3, resource.Current);
        Assert.Null(Receive(request with { TurnOccurrenceId = "different-turn" }).Recovery);
        Assert.Null(Receive(request with { Recovery = recovery with { Recovery = recovery.Recovery! with
            { Health = recovery.Recovery.Health with { Amount = healing + 1 } } } }).Recovery);
        owner.SiphonBasis = basis with { PriorTurnUseEventId = "previous-siphon-on-this-turn" };
        Assert.Equal("turn-use-unavailable", Receive().Status);
        owner.SiphonBasis = basis with { Resource = resource with { Current = 0 } };
        Assert.Equal("insufficient-resource", Receive().Status);
        owner.SiphonBasis = basis with { ReadRevisions = [characterRead] };
        Assert.Null(Receive().Recovery);
        owner.SiphonBasis = basis;
        owner.ReceiveSiphon = false;
        Assert.Equal("owner-transaction-unavailable", Receive().Status);
        Assert.Null(Receive().Resource);
        owner.ReceiveSiphon = true;
        owner.Claimed.UnionWith(result.Recovery.Envelope.NewReceiptIds);
        Assert.Null(Receive().Recovery);
    }


    [Theory]
    [InlineData(false, 0, 2)]
    [InlineData(true, 50, 1)]
    [InlineData(true, 100, 0)]
    public void ActiveFlamesRetaliateOnSuccessfulMeleeHitEvenWithoutIncomingDamage(
        bool incomingImmune, int resistance, int expected)
    {
        var c = NativeCatalog();
        var origin = NativeOriginAbyssalPoisonPricingTests.Direct(c, "infernal");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var grant = Assert.Single(origin.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.flames-of-phlegethos");
        var character = Guid.NewGuid();
        var owner = new Authority { VerifiedOrigin = origin.Profile };
        var attacker = NativeCombatActivityResolution.Initialize("encounter", "attacker", NativeActionBudgetExperiment.Independent).State!;
        var defender = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        events = NativeCombatEventResolution.Plan(events, new("open-hit", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "attack", Opening: new("attack", "attacker",
                "weapon", NativeCombatEventKind.Activity, "attack-opening")), owner).State!;
        var hp = new NativeHealthState("defender-health", 5, 30, 30, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var state = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, events, [attacker, defender]);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("attacker", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                hp.OwnerId, hp.Revision));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "attacker", "target", "weapon",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [new("earned", 4)], NativeCombatAttackSourceKind.Weapon,
                2, 0, NativeCombatWeaponQualification.Proficient),
            15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var damage = new NativeVerifiedDamageRequest("encounter", "hit-damage", "weapon", "target", hp.OwnerId, hp.Revision,
            c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Attack, 6, Attack: attack,
            AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DamageGroups: [new("slashing", [6], Immune: incomingImmune)]);
        var hitRequest = new NativeCombatHealthExecutionRequest(
            new("resolve-hit", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "hit-resolved", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, grapples.Revision,
            Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var hit = NativeCombatTargetExecution.PlanOrdinary(c, mapping, 4, state, hitRequest, owner);
        Assert.True(hit.Status == "ready-for-owner-commit", hit.Status + ": " + hit.Reason);
        Assert.True(hit.Ordinary!.DamageTriggers!.SuccessfulHit);
        Assert.Equal(!incomingImmune, hit.Ordinary.DamageTriggers.DamageTaken);
        var history = new NativeTriggeredDamageHistory(mapping, hit.Ordinary);
        events = NativeCombatEventResolution.Plan(hit.Ordinary.Events!,
            new("open-retaliation", hit.Ordinary.Events!.Revision, "encounter", NativeCombatEventOperation.Open,
                "retaliation", Opening: new("retaliation", "target", grant.Id, NativeCombatEventKind.TriggeredEffect,
                    "retaliation-opening", NativeCombatTriggerKind.Event, "attack", NativeCombatEventPhase.After,
                    "hit-damage")), owner).State!;
        var attackerHp = new NativeHealthState("attacker-health", 7, 20, 20, null, false, false, []);
        var after = state with { Health = attackerHp, Magic = hit.Ordinary.Magic!, Events = events };
        var reverse = mapping with { Actor = mapping.TargetCombatant, TargetCombatant = mapping.Actor,
            Target = new("attacker", "attacker", NativeCombatTargetKind.Creature,
                NativeCombatDamageReceiverKind.OrdinaryHealth, attackerHp.OwnerId, attackerHp.Revision) };
        var retaliation = new NativeVerifiedDamageRequest("encounter", "retaliation", grant.Id, "attacker",
            attackerHp.OwnerId, attackerHp.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Other, 2,
            DamageGroups: [new("fire", [2], Resistances: [resistance], Immune: resistance == 100)]);
        var health = new NativeCombatHealthExecutionRequest(
            new("resolve-retaliation", events.Revision, "encounter", NativeCombatEventOperation.Resolve, "retaliation",
                EvidenceId: "retaliation-resolved", Outcome: NativeCombatEventOutcome.Completed),
            after.Magic.ScopeId, after.Magic.Revision, conditions.Revision, grapples.Revision,
            Damage: new(retaliation, after.Magic.ScopeId, after.Magic.Revision, []));
        var deadline = new NativeEffectBoundary("target", "next-turn", NativeEffectBoundaryPhase.End);
        var timing = new NativeEffectTimingOccurrence("flames", "encounter", NativeProtectiveFlames.TraitId,
            grant.Id, "target", "activation", 10,
            [new(NativeProtectiveFlames.Deadline, NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]);
        var occurrence = new NativeProtectiveFlamesOccurrence(character, grant.Id, "cast", timing);
        var characterRead = new NativeCombatExecutionRevision("character", character.ToString("D"), 8, 8);
        var effectRead = new NativeCombatExecutionRevision("timed-effects", "effects", 9, 9);
        var positionRead = new NativeCombatExecutionRevision("position", "scene", 10, 10);
        var observation = new NativeEffectTimingObservation("encounter", "hit-damage", 20,
            [new(NativeProtectiveFlames.Deadline, NativeEffectCriterionState.Unsatisfied, "before-deadline", deadline)]);
        var flameRead = new NativeProtectiveFlamesRead(occurrence, origin, 8, "effects", 9, observation,
            [characterRead, effectRead]);
        var basis = new NativeFlamesRetaliationBasis(history, attack, flameRead, 5, "scene", 10,
            [characterRead, positionRead]);
        owner.FlamesRetaliation = basis;
        var request = new NativeFlamesRetaliationRequest("hit-damage", "flames", "actual-d4", 2, reverse, 4, health);
        NativeCombatTargetExecutionPlan Receive(NativeFlamesRetaliationRequest? r = null) =>
            NativeFlamesRetaliation.Plan(c, after, r ?? request, owner);
        Assert.Null(Receive().Ordinary);
        owner.CommittedTrigger = history;
        owner.Claimed.UnionWith(hit.Ordinary.Envelope!.NewReceiptIds);
        owner.RetainedFlames = occurrence;
        var result = Receive();
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(20 - expected, result.Ordinary!.Health!.CurrentHitPoints);
        Assert.False(result.Ordinary.DamageTriggers!.SuccessfulHit);
        Assert.Contains("actual-d4", result.Ordinary.Envelope!.NewReceiptIds);
        Assert.Contains(effectRead, result.Ordinary.Envelope.Revisions);
        Assert.Contains(positionRead, result.Ordinary.Envelope.Revisions);
        Assert.All(result.Ordinary.Envelope.Revisions.Where(x => x.Domain == "activity"),
            x => Assert.Equal(x.ExpectedRevision, x.CandidateRevision));
        Assert.DoesNotContain(result.Ordinary.Envelope.Revisions, x => x.Domain == "resource");
        owner.FlamesRetaliation = basis with { DistanceAtHitFeet = 5.1m };
        Assert.Null(Receive().Ordinary);
        owner.FlamesRetaliation = basis with { Attack = attack with { AttackKind = "ranged" } };
        Assert.Null(Receive().Ordinary);
        owner.FlamesRetaliation = basis with { Flames = flameRead with { Observation = observation with
        { Facts = [new(NativeProtectiveFlames.Deadline, NativeEffectCriterionState.Satisfied, "expired", deadline)] } } };
        Assert.Equal("flames-inactive", Receive().Status);
        owner.FlamesRetaliation = basis with { ReadRevisions = [characterRead] };
        Assert.Null(Receive().Ordinary);
        owner.FlamesRetaliation = basis;
        Assert.Null(Receive(request with { FireDie = 5 }).Ordinary);
        Assert.Null(Receive(request with { FireDie = 3 }).Ordinary);
        owner.ReceiveRetaliation = false;
        Assert.Null(Receive().Ordinary);
        owner.ReceiveRetaliation = true;
        owner.RetaliatedHits.Add(("flames", "hit-damage"));
        Assert.Null(Receive(request with { RollReceiptId = "different-d4" }).Ordinary);
    }

}

// Deliberately synthetic native source matching the retained SRD52 reference
// terms. This is not a production creature or authorization to convert one.
internal sealed class NativeCreatureBreathFixture : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "creature-breath-" + Guid.NewGuid().ToString("N"));
    internal const string Trait = "trait.fixture-fire-breath";
    internal const string Definition = "monster.fixture-dragon";
    internal NativeCatalogSnapshot Catalog { get; }
    internal NativeCreatureBreathFixture()
    {
        var pkg = Path.Combine(root, "first-party-001");
        Directory.CreateDirectory(Path.Combine(pkg, "native"));
        File.WriteAllText(Path.Combine(pkg, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(pkg, "native", "trait.json"),
            """
            {"id":"trait.fixture-fire-breath","name":"Fixture Fire Breath","kind":"trait",
             "trait":{"id":"fixture-fire-breath","areaDamage":{"activation":"action",
             "area":{"shape":"cone","lengthFeet":60},"damage":{"saveId":"dexterity","dc":21,
             "damageTypeId":"fire","diceCount":17,"dieFaces":6},"resourceId":"fire-breath-use","rechargeMinimum":5}}}
            """);
        File.WriteAllText(Path.Combine(pkg, "native", "monster.json"),
            """
            {"id":"monster.fixture-dragon","name":"Fixture Dragon","kind":"monster",
             "traitGrants":[{"traitId":"trait.fixture-fire-breath"}],
             "definition":{"resources":[{"id":"fire-breath-use","maximum":1,"recovery":"short-or-long-rest"}]}}
            """);
        File.WriteAllText(Path.Combine(pkg, "native", "advancement.json"),
            """
            {"id":"creature-advancement.fixture-breath","name":"Fixture Breath Progression","kind":"creature-advancement",
             "definition":{"authority":"independentCreature","authoritySourceId":"creature-advancement.fixture-breath",
              "progression":[
               {"milestone":1,"capabilityRules":[{"kind":"activatedTrait","targetId":"trait.fixture-fire-breath","available":false}]},
               {"milestone":2,"capabilityRules":[{"kind":"activatedTrait","targetId":"trait.fixture-fire-breath","available":true},
                 {"kind":"activatedTrait","targetId":"trait.fixture-not-granted","available":true}]}]}}
            """);
        Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    }
    private sealed class AdvancementOwner(NativeCreatureAdvancementEvidence evidence) : INativeCreatureAdvancementReadAuthority
    {
        public NativeCreatureAdvancementEvidence? Load(NativeCreatureFoundationScope scope) =>
            scope == evidence.Scope ? evidence : null;
    }

    internal NativeEffectiveCreatureProjection Effective(int? milestone = null)
    {
        var input = new NativeEffectiveCreatureRequest(Catalog.RulesetId, Catalog.Fingerprint, Definition,
            "individual-dragon", []);
        var projector = new NativeCreatureProjector(Catalog);
        if (milestone is null) return projector.ProjectEffective(input);
        const string id = "creature-advancement.fixture-breath";
        var scope = new NativeCreatureFoundationScope(Guid.NewGuid(), Catalog.RulesetId, Catalog.Fingerprint,
            Definition, input.OccurrenceId, 7);
        var evidence = new NativeCreatureAdvancementEvidence(scope, NativeCreatureFoundationEstablishment.Ordinary,
            input, [new(id, "development", Milestone: new(id, input.OccurrenceId, 7, milestone.Value))], []);
        var read = projector.ProjectOwnerLoadedAdvancement(scope, new AdvancementOwner(evidence));
        Assert.True(read.Status == "partial", read.Status + ": " + read.Reason);
        return read.Creature!;
    }

    internal NativeCreatureBreathBasis Basis(int current = 1) =>
        new("individual-dragon", Definition, 7, Trait, "dragon-resources", 8,
            new("fire-breath-use", 1, current, "short-or-long-rest"),
            [new("creature-state", "individual-dragon", 7, 7)], Effective());
    public void Dispose() => Directory.Delete(root, true);
}
