using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCompanionCommandExecutionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "companion-command-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot catalog;

    public NativeCompanionCommandExecutionTests()
    {
        var package = Path.Combine(root, "first-party-001");
        Directory.CreateDirectory(Path.Combine(package, "native"));
        File.WriteAllText(Path.Combine(package, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(package, "native", "fixture.json"),
            """[{"id":"skill.fixture","name":"Fixture","kind":"skill","defaultAbility":"strength"},{"id":"skill.perception","name":"Perception","kind":"skill","defaultAbility":"wisdom"}]""");
        File.WriteAllText(Path.Combine(package, "native", "cooperation.json"), """
            [
              {"id":"monster.fixture","name":"Fixture creature","kind":"monster","definition":{
                "abilityScores":{"strength":14,"dexterity":10,"constitution":10,"intelligence":8,"wisdom":10,"charisma":8},
                "sizeId":"size.medium","movementSpeeds":{"walk":40},"baseAttackBonus":1,"proficiencyBonus":2,"naturalAttacks":[{"id":"fixture-bite","delivery":"melee","governingAbility":"strength","functionalAnatomyId":"fixture-jaw","damageProfile":{"damageDice":[{"damageTypeId":"piercing","count":1,"faces":4}],"reachFeet":5,"governingAbilityDamageGroupIndex":0}}],"skills":{"skill.fixture":{"ability":"strength"},"skill.perception":{"ability":"wisdom"}},"resources":[]}},
              {"id":"spell.fixture-touch-ward","name":"Fixture Touch Ward","kind":"spell","level":1,
               "components":{"v":true},"time":[{"number":1,"unit":"action"}],
               "source":{"release":"native-fixture","pages":[1]},
               "range":{"type":"point","distance":{"type":"touch"}},
               "duration":[{"type":"timed","duration":{"type":"minute","amount":1}}],
               "nativeTraitDelivery":{"definitionId":"effect.fixture-touch-ward.native.v1"},
               "traitGrants":[{"traitId":"trait.fixture-touch-ward"}]},
              {"id":"trait.fixture-touch-ward","name":"Fixture Ward Defense","kind":"trait",
               "trait":{"id":"fixture-touch-ward","damageDefense":{"damageTypeId":"acid","kind":"resistance","amount":50}}},
              {"id":"creature-advancement.fixture-attack-capacity","kind":"creature-advancement","name":"Attack capacity fixture",
               "definition":{"authority":"synchronizedProgression","authoritySourceId":"creature-advancement.fixture-attack-capacity",
                 "progression":[{"milestone":1,"attackCapacity":[{"id":"attack-total","count":2}]}]}},
              {"id":"class-feature.fixture.access","name":"Access","kind":"classFeature","parentClass":"class.fixture","classLevel":1,
               "companionInvocation":{"integration":"limited","establishesAccess":true,"eligibility":{"definitionIds":["monster.fixture","monster.owl","monster.wolf"]},
                 "commandIds":["command"],"cooperativeCapabilityIds":["fixture.delegate-skill","fixture.observe","fixture.coordinate-attack","fixture.magic","fixture.protect"],"advancementGrantSelectorIds":["fixture"]}},
              {"id":"class-feature.fixture.training","name":"Training","kind":"classFeature","parentClass":"class.fixture","classLevel":2,
               "recipientGrants":[{"id":"training","recipient":"companion","effectKind":"skill-modifier","effectId":"skill.fixture",
                 "amount":3,"persistence":"entitlement","repeatable":false,"eligibilityKey":"fixture"},
                 {"id":"magic","recipient":"companion","effectKind":"spell-access","effectId":"spell.fire-bolt",
                  "castingAbility":"wisdom","castingMethod":"component","executor":"companion","resourceProvider":"companion",
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"fixture"},
                 {"id":"healing","recipient":"companion","effectKind":"spell-access","effectId":"spell.cure-wounds",
                  "castingAbility":"wisdom","castingMethod":"component","executor":"companion","resourceProvider":"companion",
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"fixture"},
                 {"id":"ward","recipient":"companion","effectKind":"spell-access","effectId":"spell.fixture-touch-ward",
                  "castingAbility":"wisdom","castingMethod":"component","executor":"companion","resourceProvider":"companion",
                  "persistence":"entitlement","repeatable":false,"eligibilityKey":"fixture"},
                 {"id":"delegation","recipient":"relationship","effectKind":"capability","effectId":"class-feature.fixture.delegation",
                  "persistence":"relationship-dependent","repeatable":false,"eligibilityKey":"fixture",
                  "executor":"companion","resourceProvider":"character"},
                 {"id":"other-provider","recipient":"relationship","effectKind":"capability","effectId":"class-feature.fixture.delegation",
                  "persistence":"relationship-dependent","repeatable":false,"eligibilityKey":"fixture",
                  "executor":"companion","resourceProvider":"companion"}]},
              {"id":"class-feature.fixture.delegation","name":"Delegation procedure","kind":"classFeature",
               "parentClass":"class.fixture","classLevel":2,"definition":{"description":"Test owner-delegated Skill procedure."}}
            ]
            """);
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        const string spellFile = "data/rulesets/first-party-001/native/spells/srd-52-101-125.json";
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, spellFile))) dir = dir.Parent;
        Assert.NotNull(dir);
        using (var spells = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!.FullName, spellFile))))
            File.WriteAllText(Path.Combine(package, "native", "fire-bolt.json"), spells.RootElement.EnumerateArray()
                .Single(e => e.GetProperty("id").GetString() == "spell.fire-bolt").GetRawText());
        using (var spells = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!.FullName,
            "data/rulesets/first-party-001/native/spells/srd-52-051-075.json"))))
            File.WriteAllText(Path.Combine(package, "native", "cure-wounds.json"), spells.RootElement.EnumerateArray()
                .Single(e => e.GetProperty("id").GetString() == "spell.cure-wounds").GetRawText());
        foreach (var file in new[] { "bestiary/owl.json", "bestiary/wolf.json", "creature-types.json", "conditions.json" })
            File.Copy(Path.Combine(dir!.FullName, "data/rulesets/first-party-001/native", file),
                Path.Combine(package, "native", Path.GetFileName(file)));
        catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    }

    // Test-only receiving simulation. The real owner must independently load
    // its snapshots and persist all revisions and claims in one transaction.
    private sealed class Authority : INativeCompanionCommandExecutionAuthority, INativeCompanionCooperativeSkillAuthority,
        INativeCompanionBoundaryAuthority, INativeCompanionCooperativeAttackAuthority, INativeCompanionCooperativeMagicAuthority,
        INativeCompanionAutonomousMovementAuthority, INativeCompanionCooperativeMagicHealthAuthority,
        INativeGroupedCombatDamageAuthority, INativeCompanionCooperativeProtectionAuthority,
        INativeCompanionObservationDeliveryAuthority, INativeCreatureAttackCapacityCommitmentAuthority,
        INativeCompanionCooperativeMagicTraitAuthority, INativeMagicTraitDamageAuthority,
        INativeOngoingMagicModifierAuthority
    {
        internal NativeCreatureAttackCapacityBasis? AttackCapacityBasis;
        internal bool AllowCapacity = true;
        public bool RequiresCreatureAttackCapacity(NativeCombatActivityState state, NativeCombatActivityCommand command) =>
            AttackCapacityBasis is not null && AttackCapacityBasis.ActorId == state.ActorId;
        public NativeCreatureAttackCapacityBasis? LoadCreatureAttackCapacity(NativeCombatActivityState state,
            NativeCombatActivityCommand command) => AttackCapacityBasis;
        public bool CanReceiveCreatureAttackCapacityAtomically(NativeCombatActivityState activity, NativeCombatEventState events,
            NativeCombatActivityCommand command, NativeCombatEventCommand checkpoint, NativeCombatCommitmentPlan candidate) => AllowCapacity;
        internal HashSet<string> Claims { get; } = new(StringComparer.Ordinal);
        internal bool AllowReceive = true;
        internal bool AllowIssue = true;
        internal bool AllowExecution = true;
        internal bool AllowBoundary = true;
        internal bool AllowBoundaryReceive = true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool AuthorizesSpeed(NativeCatalogSnapshot c, NativeCombatActivityState a, long revision,
            NativeMovementSpeedRequest r) => true;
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
            long pos, long effects, NativeMovementSpatialRequest r, NativeMovementSpatialPlan candidate) => AllowReceive;
        public bool AuthorizesAutonomousMovement(NativeCatalogSnapshot c, NativeCompanionAutonomousMovementState s,
            NativeCompanionAutonomousMovementRequest r) => AllowCooperation &&
            !Claims.Contains(r.Movement.TimedMovement.Checkpoint.CommandId) &&
            !Claims.Contains(r.Movement.TimedMovement.Checkpoint.EvidenceId!);
        public bool CanReceiveAutonomousMovementAtomically(NativeCatalogSnapshot c, NativeCompanionAutonomousMovementState s,
            NativeCompanionAutonomousMovementRequest r, NativeMovementSpatialPlan p) => AllowCooperationReceive;
        public bool Authorizes(NativeReadyState r, NativeCombatActivityState a, NativeReadyCommand c) => true;
        public bool Authorizes(NativeDelayState d, NativeCombatActivityState a, NativeDelayCommand c) => true;
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d, NativeTurnBoundaryCommand c) =>
            AllowBoundary && !Claims.Contains(c.EventId);
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r) => AllowBoundary;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r, NativeCombatBoundaryExecutionPlan p) => AllowReceive;
        public bool AuthorizesCompanionBoundary(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCombatBoundaryExecutionState actor, NativeCompanionBoundaryRequest request) =>
            AllowBoundary && !Claims.Contains(request.Boundary.Boundary.EventId);
        public bool CanReceiveCompanionBoundaryAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCombatBoundaryExecutionState actor, NativeCompanionBoundaryRequest request, NativeCompanionBoundaryPlan candidate) =>
            AllowBoundaryReceive && candidate.Envelope!.NewReceiptIds.All(id => !Claims.Contains(id));
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => false;
        public bool AuthorizesProjectedProgression(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r,
            NativeProjectedAttackProgression p) => p == new NativeProjectedAttackProgression("individual.fixture", 1, 2);
        public bool AuthorizesProfile(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r,
            NativeContextualAttackProfile p) => p.ProfileOccurrenceId == "fixture-bite";
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long rev, NativeCombatTimedRollRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long rev, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => AllowReceive;
        public bool AuthorizesCoordinatedAttack(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionCooperativeAttackRequest r, NativeCompanionAuthorization a, NativeApplicableRecipientGrant? g) =>
            AllowCooperation && Claims.Contains(a.Id) && Claims.Contains(r.CommitmentEvidenceId) &&
            Claims.Contains(r.Roll.Checkpoint.ActivityId) && !Claims.Contains(r.Roll.RollReceiptId) &&
            !Claims.Contains(r.Roll.Checkpoint.CommandId);
        public bool CanReceiveCoordinatedAttackAtomically(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionCooperativeAttackRequest r, NativeCombatTimedRollPlan p, NativeApplicableRecipientGrant? g) =>
            AllowCooperationReceive;
        internal NativeSpellGrantScope? CastingScope;
        internal NativeCastingEvent? CastingEvent;
        internal NativeOrdinaryCastingResources? OrdinaryCasting;
        public NativeCastingEvidence? Load(NativeCastingRequest r) =>
            CastingScope is { } scope && Claims.Contains(r.Identity.EventId)
            ? new(r, r.ExpectedRevision, scope,
                new(Action: NativeCastingGate.Allowed, ConditionsAndOtherRequirements: NativeCastingGate.Allowed,
                    Target: NativeCastingGate.Allowed, TierAndPaymentRoute: NativeCastingGate.Allowed,
                    VocalCapability: NativeCastingGate.Allowed, GestureCapability: NativeCastingGate.Allowed,
                    Completion: NativeCastingGate.Allowed, EffectHandoff: NativeCastingGate.Allowed),
                CastingEvent, r.Identity.EventId, OrdinaryCasting is null ? null : "slot-claim", Ordinary: OrdinaryCasting, ActionBudget: new(r.Identity.EventId,
                    r.Identity.CasterId, r.Identity.EventId, r.Identity.EncounterId, r.ExpectedRevision, "action", 1),
                Physical: new(GestureManipulatorId: "fixture-manipulator"), ConditionIds: []) : null;
        public bool Authorizes(NativeHealthState s, NativeHealthCommand c) => !Claims.Contains(c.EventId);
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) =>
            !Claims.Contains(r.EventId);
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r,
            NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => AllowReceive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r,
            NativeCombatHealthExecutionPlan p) => AllowReceive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long revision, NativeCombatSpecializedDamageRequest r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCompletedMagicCast cast, NativeMagicDefinition d,
            IReadOnlyList<NativeMagicTarget> targets) => cast.CharacterLevel == 2 && (d.DefinitionId == "effect.fire-bolt.srd52.creature.v1" ||
                d.DefinitionId == "effect.cure-wounds.srd52.v1" ||
                d.DefinitionId == "effect.fixture-touch-ward.native.v1");
        internal NativeCooperativeMagicTraitDeliveryBasis? TraitBasis;
        internal NativeMagicLifecycleSnapshot? RetainedTraitMagic;
        internal NativeMagicTraitDamageRead? TraitDamageRead;
        public NativeCooperativeMagicTraitDeliveryBasis? LoadCooperativeTraitDelivery(NativeCatalogSnapshot c,
            NativeCompanionCooperativeSkillState s, NativeCompanionCooperativeMagicRequest r, NativeMagicPersistentPlan effect) =>
            TraitBasis?.Magic == RetainedTraitMagic ? TraitBasis : null;
        public bool RequiresMagicTraitDamage(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) =>
            RetainedTraitMagic?.ScopeId == r.TargetId;
        public NativeMagicTraitDamageRead? LoadMagicTraitDamage(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) =>
            TraitDamageRead?.Magic == RetainedTraitMagic ? TraitDamageRead : null;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, IReadOnlyList<NativeMagicPersistentBinding> bindings,
            NativeMagicModifierCommand command) => s == RetainedTraitMagic;
        public bool ApprovesDefinition(NativeMagicDefinition definition, string propertyId) => false;
        public bool AuthorizesMagicalCooperation(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionCooperativeMagicRequest r, NativeCompanionAuthorization a, NativeApplicableRecipientGrant? g) =>
            AllowCooperation && Claims.Contains(a.Id) && Claims.Contains(r.CommitmentEvidenceId) &&
            Claims.Contains(r.Casting.Identity.EventId) && !Claims.Contains(r.EffectReceiptId) &&
            !Claims.Contains(r.Checkpoint.CommandId) && r.EffectCast.CharacterLevel == 2;
        public bool CanReceiveMagicalCooperationAtomically(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionCooperativeMagicRequest r, NativeCompanionCooperativeMagicPlan p, NativeApplicableRecipientGrant? g) =>
            AllowCooperationReceive;
        public bool Authorizes(NativeCombatEventState e, NativeCombatActivityState a,
            NativeDefensiveResponseRequest r) => false; // The protective Reaction must already have been paid.
        public bool Authorizes(NativeCombatEventState e, NativePendingDefensiveResponse p,
            NativeDefensiveResponseSettlement s) => Claims.Contains(p.Request.ResponseEventId) &&
            !Claims.Contains(s.CommandId) && s.Amount == 3;
        public bool AuthorizesProtection(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionCooperativeProtectionRequest r, NativeCompanionAuthorization a,
            NativeApplicableRecipientGrant? capability) => AllowCooperation && Claims.Contains(a.Id) &&
            Claims.Contains(r.CommitmentEvidenceId) && Claims.Contains(r.Response.ResponseEventId) &&
            Claims.Contains(r.Response.OpenCommandId) && !Claims.Contains(r.Settlement.EvidenceId);
        public bool CanReceiveProtectionAtomically(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionCooperativeProtectionRequest r, NativeCompanionCooperativeProtectionPlan candidate,
            NativeApplicableRecipientGrant? capability) => AllowCooperationReceive &&
            candidate.Envelope!.NewReceiptIds.All(id => !Claims.Contains(id));
        public bool AuthorizesObservationDelivery(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionObservationDeliveryRequest r, NativeCompanionAuthorization a,
            NativeApplicableRecipientGrant? capability) => AllowCooperation && Claims.Contains(a.Id) &&
            Claims.Contains(r.PaidCheck.CommitmentEvidenceId) && Claims.Contains(r.Evidence.HistoricalRollReceiptId) &&
            Claims.Contains(r.PaidCheck.Check.Checkpoint.CommandId) && Claims.Contains(r.Checkpoint.ActivityId) &&
            !Claims.Contains(r.DeliveryReceiptId) && r.Evidence.CheckTotal == 12 &&
            r.Evidence.ObservationId == "actual-observation" && r.Evidence.CommunicationEvidenceId == "actual-channel" &&
            r.Evidence.ObservedFactIds.SequenceEqual(["visible-footprints"]);
        public bool CanReceiveObservationAtomically(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCompanionObservationDeliveryRequest r, NativeCompanionObservationDeliveryPlan candidate,
            NativeApplicableRecipientGrant? capability) => AllowCooperationReceive &&
            candidate.Envelope!.NewReceiptIds.All(id => !Claims.Contains(id));
        internal bool AllowCooperationReceive = true;
        internal bool AllowCooperation = true;
        internal NativeApplicableRecipientGrant? ReceivedCapability;
        public bool Authorizes(NativeEquipmentTimedUseRequest request) => true;
        public bool Authorizes(NativeEffectTimingOccurrence occurrence, NativeEffectTimingObservation observation) => true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatActivityState? occupant, NativeCombatEventState events, long effectRevision,
            NativeCombatTimedAbilityCheckRequest request) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatActivityState? occupant, NativeCombatEventState events, long effectRevision,
            NativeCombatTimedAbilityCheckRequest request, NativeCombatTimedAbilityCheckPlan candidate) => AllowReceive;
        public bool AuthorizesCooperation(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
            NativeCompanionCooperativeSkillRequest request, NativeCompanionAuthorization authorization,
            NativeApplicableRecipientGrant? relationshipCapability) =>
            AllowCooperation &&
            (request.RelationshipCapabilityOccurrenceKey is null ? relationshipCapability is null :
                relationshipCapability is { Recipient: "relationship", EffectId: "class-feature.fixture.delegation" } grant &&
                grant.OccurrenceKey == request.RelationshipCapabilityOccurrenceKey &&
                grant.ExecutorOccurrenceId == authorization.CreatureOccurrenceId &&
                grant.ResourceProviderOccurrenceId == authorization.CharacterId &&
                grant.Provenance.Count == 1 && grant.Provenance[0].Identity.GrantId == "delegation") &&
            Claims.Contains(request.Check.Checkpoint.ActivityId) && Claims.Contains(request.CommitmentEvidenceId) &&
            Claims.Contains(authorization.Id) && !Claims.Contains(request.Check.RollReceiptId) &&
            !Claims.Contains(request.Check.Checkpoint.CommandId);
        public bool CanReceiveCooperationAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
            NativeCompanionCooperativeSkillRequest request, NativeCombatTimedAbilityCheckPlan candidate,
            NativeApplicableRecipientGrant? relationshipCapability)
        {
            if (!AllowCooperationReceive) return false;
            ReceivedCapability = relationshipCapability;
            return true;
        }
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;
        public bool Authorizes(NativeCombatEventState state, NativeCombatEventCommand command) => true;
        public bool AuthorizesUse(NativeCompanionRelationship relationship, NativeCompanionCreatureFacts facts,
            NativeCompanionEntitlement entitlement, NativeCompanionCommandDefinition definition,
            NativeCompanionAuthorization authorization, NativeCombatActivityState state, NativeCompanionActivityRequest request) => true;
        public bool AuthorizesIssue(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandIssueRequest request) => AllowIssue;
        public bool AuthorizesExecution(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandExecutionRequest request, NativeCompanionAuthorization authorization) =>
            AllowExecution && Claims.Contains(authorization.Id) &&
            (authorization.IssueCostReceiptId is null || Claims.Contains(authorization.IssueCostReceiptId));
        public bool CanClaimReceipts(NativeCompanionCommandExecutionState current, IReadOnlyList<string> receipts) =>
            receipts.All(r => !Claims.Contains(r));
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandIssueRequest request, NativeCompanionCommandExecutionPlan candidate) => AllowReceive;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandExecutionRequest request, NativeCompanionCommandExecutionPlan candidate) => AllowReceive;
    }

    private NativeCompanionCommandExecutionState WithSchedule(NativeCompanionCommandExecutionState s, string activeActor)
    {
        var active = s.InitiativeMode == NativeDelayInitiativeMode.Block
            ? new[] { s.OwnerActivity.ActorId, s.CompanionActivity.ActorId } : [activeActor];
        return s with { Schedule = new(s.Events.EncounterId, s.ScheduleOwnerId, s.ScheduleRevision, s.InitiativeMode,
            "block-" + s.ScheduleRevision, active, s.OwnerActivity.ActorId, s.CompanionActivity.ActorId,
            s.OwnerActivity.ActorId, 12, 12, s.OwnerActivity.TurnId, s.CompanionActivity.TurnId,
            "bond", s.Relationships.Maintained.Single(r => r.RelationshipId == "bond").CreatureOccurrenceId) };
    }

    private (NativeCombatBoundaryExecutionState Actor, NativeCompanionBoundaryRequest Request) BoundaryInput(
        NativeCompanionCommandExecutionState s, bool companion, string turn, bool start)
    {
        var a = companion ? s.CompanionActivity : s.OwnerActivity;
        var other = companion ? s.OwnerActivity : s.CompanionActivity;
        var ready = NativeReadyResolution.Initialize(a.EncounterId, a.ActorId).State!;
        var delay = NativeDelayResolution.Initialize(a.EncounterId, a.ActorId).State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint,
            "magic", 0, 0, [], [], []);
        var actor = new NativeCombatBoundaryExecutionState(a, ready, delay, s.Events, magic);
        var command = new NativeTurnBoundaryCommand(turn + (start ? "-start" : "-end"), a.EncounterId, "initiative",
            new(a.ActorId, turn, start ? NativeEffectBoundaryPhase.Start : NativeEffectBoundaryPhase.End),
            0, a.Revision, ready.Revision, delay.Revision, []);
        return (actor, new("bond", s.Relationships.Revision, other.Revision,
            new(catalog.RulesetId, catalog.Fingerprint, s.InitiativeMode, s.ScheduleOwnerId, s.ScheduleRevision,
                s.Events.Revision, "effects", 0, magic.Revision, command)));
    }

    private NativeCompanionCommandExecutionState Boundary(NativeCompanionCommandExecutionState s,
        bool companion, string turn, bool start, Authority authority)
    {
        var actorId = companion ? s.CompanionActivity.ActorId : s.OwnerActivity.ActorId;
        s = WithSchedule(s, actorId);
        var input = BoundaryInput(s, companion, turn, start);
        var plan = NativeCompanionInitiativeReceiving.Plan(catalog, s, input.Actor, 0, input.Request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        foreach (var id in plan.Envelope!.NewReceiptIds) Assert.True(authority.Claims.Add(id));
        var next = plan.Boundary!.Boundary!.Activity!;
        s = s with { Relationships = plan.Relationships!, Authorizations = plan.Authorizations!,
            OwnerActivity = companion ? s.OwnerActivity : next,
            CompanionActivity = companion ? next : s.CompanionActivity, ScheduleRevision = s.ScheduleRevision + 1 };
        return WithSchedule(s, actorId);
    }

    private static NativeCombatActivityState Init(string actor, string policy) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Initialize("encounter", actor, policy).State);

    private static NativeCombatEventState Open(NativeCombatEventState state, NativeCombatActivityCommand activity, Authority authority)
    {
        var kind = activity.Payment == NativeCombatPayment.Reaction ? NativeCombatEventKind.Reaction : NativeCombatEventKind.Activity;
        var opening = new NativeCombatEventOpening(activity.EventId, activity.ActorId, activity.SourceId, kind,
            activity.EventId + "-opening", kind == NativeCombatEventKind.Reaction ? NativeCombatTriggerKind.Discretionary : null,
            TriggerEvidenceId: kind == NativeCombatEventKind.Reaction ? activity.EventId + "-trigger" : null,
            ResourceAuthorizationId: kind == NativeCombatEventKind.Reaction ? activity.EventId + "-reaction" : null);
        return Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Plan(state,
            new(activity.EventId + "-open", state.Revision, state.EncounterId,
                NativeCombatEventOperation.Open, activity.EventId, opening), authority).State);
    }

    private static NativeCombatEventCommand Checkpoint(NativeCombatEventState state, NativeCombatActivityCommand activity) =>
        new(activity.EventId + "-commit", state.Revision, state.EncounterId,
            NativeCombatEventOperation.Provisional, activity.EventId, EvidenceId: activity.EventId + "-evidence");

    private static NativeCombatEventState Close(NativeCombatEventState state, Authority authority)
    {
        var id = state.Stack[^1].Opening.ActivityId;
        var after = Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Plan(state,
            new(id + "-resolve", state.Revision, state.EncounterId, NativeCombatEventOperation.Resolve, id,
                EvidenceId: id + "-resolution", Outcome: NativeCombatEventOutcome.Completed), authority).State);
        return Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Plan(after,
            new(id + "-close", after.Revision, after.EncounterId, NativeCombatEventOperation.Close, id,
                EvidenceId: id + "-closed"), authority).State);
    }

    private NativeCompanionCommandExecutionScope Scope(NativeCompanionCommandExecutionState s) =>
        new(catalog.RulesetId, catalog.Fingerprint, "bond", s.Relationships.Revision,
            s.OwnerActivity.Revision, s.CompanionActivity.Revision, s.ScheduleRevision, s.InitiativeMode);

    private sealed class EncounterOwner<T>(NativeCompanionEncounterEvidence<T> evidence)
        : INativeCompanionEncounterOwner<T> where T : class
    {
        internal NativeCompanionEncounterEvidence<T>? Evidence = evidence;
        public NativeCompanionEncounterEvidence<T>? Load(NativeCompanionEncounterScope scope) =>
            Evidence?.Scope == scope ? Evidence : null;
    }

    private (NativeCompanionEncounterScope Scope, EncounterOwner<T> Owner) Loaded<T>(
        NativeCompanionCooperativeSkillState current, T request, NativeCompanionEncounterOperation operation,
        string checkpoint, NativeCompanionCommandExecutionScope? command = null) where T : class
    {
        var scope = new NativeCompanionEncounterScope(current.Advancement?.Scope.OwnerId ?? Guid.NewGuid(), current.CharacterId,
            command ?? Scope(current.Command), current.Command.Events.EncounterId, current.Creature.OccurrenceId,
            current.CharacterRevision, current.CreatureStateRevision, current.EffectRevision,
            current.Command.Events.Revision, checkpoint, operation);
        return (scope, new(new(scope, current, request)));
    }

    private static NativeCompanionCommandDefinition Definition(NativeCompanionCommandWindow window, bool recurring) =>
        new("command", "invocation", "attack", "attack-source", NativeCombatActivityKind.Action,
            [NativeCombatPayment.PrimaryAction], window, "issue-source", recurring ? "repeat-source" : null);

    private static NativeCombatActivityCommand Pay(NativeCombatActivityState state, string id, string source,
        NativeCombatActivityKind kind = NativeCombatActivityKind.Action, NativeCombatPayment payment = NativeCombatPayment.PrimaryAction) =>
        new(id, state.Revision, state.EncounterId, state.ActorId, state.TurnId, source, kind, payment);

    private static NativeCompanionCommandExecutionState Apply(NativeCompanionCommandExecutionState s,
        NativeCompanionCommandExecutionPlan p, Authority authority)
    {
        Assert.Equal("ready-for-owner-commit", p.Status);
        foreach (var receipt in p.Envelope!.NewReceiptIds) Assert.True(authority.Claims.Add(receipt));
        return s with { Relationships = p.Relationships!, Authorizations = p.Authorizations!,
            OwnerActivity = p.OwnerActivity!, CompanionActivity = p.CompanionActivity!, Events = p.Events! };
    }

    private NativeCompanionCommandExecutionState Setup(string policy, NativeDelayInitiativeMode mode, Authority authority)
    {
        var rel = new NativeCompanionRelationship("owner", "bond", "monster.owl", "individual",
            NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, ["invocation"]);
        var entitlement = new NativeCompanionEntitlement("owner", "invocation", "feature.source",
            NativeCompanionIntegration.Specialized, new(DefinitionIds: ["monster.owl"]), true, CommandIds: ["command"]);
        var s = new NativeCompanionCommandExecutionState(new("owner", 0, [rel]), [], Init("owner-actor", policy),
            Init("companion-actor", policy), NativeCombatEventResolution.Initialize("encounter").State!,
            "schedule", 0, mode, new("monster.owl"), [entitlement], []);
        return Boundary(s, false, "owner-turn", true, authority);
    }

    private (NativeCompanionCommandExecutionState State, NativeCompanionCommandExecutionRequest Request)
        PrepareUse(NativeCompanionCommandExecutionState s, NativeCompanionCommandDefinition d, Authority authority,
            string id = "attack-1", string costId = "repeat-1")
    {
        var pay = Pay(s.CompanionActivity, id, d.ActivitySourceId);
        s = s with { Events = Open(s.Events, pay, authority) };
        var cp = Checkpoint(s.Events, pay);
        var cost = d.RecurringCostProcedureId is { } procedure
            ? Pay(s.OwnerActivity, costId, procedure, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction) : null;
        return (s, new(Scope(s), d, "auth", new(d.ActivityId, cp.EvidenceId!, pay, "target", cost?.EventId), cp, cost));
    }

    private NativeCompanionCommandExecutionState Issue(NativeCompanionCommandExecutionState s,
        NativeCompanionCommandDefinition d, Authority authority)
    {
        s = WithSchedule(s, s.OwnerActivity.ActorId);
        var payment = Pay(s.OwnerActivity, "issue", "issue-source");
        s = s with { Events = Open(s.Events, payment, authority) };
        var request = new NativeCompanionCommandIssueRequest(Scope(s), d, "auth", payment,
            Checkpoint(s.Events, payment), RestrictedTargetId: "target");
        authority.AllowReceive = false;
        var denied = NativeCompanionCommandExecution.Issue(catalog, s, request, authority);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.OwnerActivity);
        Assert.DoesNotContain("issue", authority.Claims);
        Assert.DoesNotContain("auth", authority.Claims);
        authority.AllowReceive = true;
        var plan = NativeCompanionCommandExecution.Issue(catalog, s, request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(plan.OwnerActivity!.PrimaryActionAvailable);
        Assert.Equal(s.CompanionActivity, plan.CompanionActivity);
        Assert.Equal("issue", Assert.Single(plan.Authorizations!).IssueCostReceiptId);
        Assert.Equal(s.ScheduleRevision, Assert.Single(plan.Envelope!.Revisions, r => r.Domain == "schedule").CandidateRevision);
        s = Apply(s, plan, authority);
        Assert.Equal("stale-revision", NativeCompanionCommandExecution.Issue(catalog, s, request, authority).Status);
        s = s with { Events = Close(s.Events, authority) };
        // The existing logical boundary receiver advances each actor
        // independently. Standard has singleton blocks; Block allows
        // interleaving while each actor has its own logical turn.
        if (s.InitiativeMode == NativeDelayInitiativeMode.Standard)
            s = Boundary(s, false, "owner-turn", false, authority);
        return Boundary(s, true, "companion-turn", true, authority);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Block)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Block)]
    public void IssueAndSingleUseStageIndependentCostsAndConsumePermission(string policy, NativeDelayInitiativeMode mode)
    {
        var authority = new Authority();
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, true);
        var s = Issue(Setup(policy, mode, authority), definition, authority);
        var prepared = PrepareUse(s, definition, authority);
        s = prepared.State;
        var request = prepared.Request;
        Assert.Equal("missing-cost-evidence", NativeCompanionCommandExecution.Use(catalog, s,
            request with { RecurringOwnerCost = null }, authority).Status);
        Assert.Equal("stale-revision", NativeCompanionCommandExecution.Use(catalog, s,
            request with { Scope = request.Scope with { ExpectedScheduleRevision = s.ScheduleRevision - 1 } }, authority).Status);
        Assert.Equal("unresolved-schedule", NativeCompanionCommandExecution.Use(catalog,
            s with { Schedule = s.Schedule! with { CompanionControllerId = "wrong-controller" } }, request, authority).Status);
        Assert.Equal("unresolved-schedule", NativeCompanionCommandExecution.Use(catalog,
            s with { Schedule = s.Schedule! with { CompanionEffectiveInitiative = 13 } }, request, authority).Status);
        authority.AllowReceive = false;
        var denied = NativeCompanionCommandExecution.Use(catalog, s, request, authority);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.OwnerActivity);
        Assert.Null(denied.CompanionActivity);
        Assert.Null(denied.Authorizations);
        Assert.True(s.OwnerActivity.Budget.ReactionAvailable);
        Assert.True(s.CompanionActivity.PrimaryActionAvailable);
        Assert.False(Assert.Single(s.Authorizations).Consumed);
        authority.AllowReceive = true;
        var plan = NativeCompanionCommandExecution.Use(catalog, s, request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(plan.OwnerActivity!.Budget.ReactionAvailable);
        Assert.False(plan.CompanionActivity!.PrimaryActionAvailable);
        Assert.Equal(s.CompanionActivity.Budget, plan.CompanionActivity.Budget);
        Assert.Equal(s.CompanionActivity.TurnId, plan.CompanionActivity.TurnId);
        Assert.True(Assert.Single(plan.Authorizations!).Consumed);
        Assert.Contains("repeat-1", plan.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("issue", plan.Envelope.NewReceiptIds);
        Assert.DoesNotContain("auth", plan.Envelope.NewReceiptIds);
        Assert.Equal(NativeCombatEventPhase.During, plan.Events!.Stack[^1].Phase);
        s = Apply(s, plan, authority);
        Assert.Equal("stale-revision", NativeCompanionCommandExecution.Use(catalog, s, request, authority).Status);
        s = s with { Events = Close(s.Events, authority) };
        var again = PrepareUse(s, definition, authority, "attack-2", "repeat-2");
        Assert.Equal("expired-authorization", NativeCompanionCommandExecution.Use(catalog, again.State, again.Request, authority).Status);
    }

    [Theory]
    [InlineData(NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeDelayInitiativeMode.Block)]
    public void ExistingSchedulerBoundaryRejectsDuplicateRefreshAndExpiresTurnPermission(NativeDelayInitiativeMode mode)
    {
        var authority = new Authority();
        var s = Setup(NativeActionBudgetExperiment.Independent, mode, authority);
        var duplicate = BoundaryInput(s, false, "owner-turn", true);
        Assert.Equal("unauthorized", NativeCompanionInitiativeReceiving.Plan(catalog, s,
            duplicate.Actor, 0, duplicate.Request, authority).Status);
        var invented = BoundaryInput(s, false, "invented-turn", true);
        Assert.Equal("invalid-timing", NativeCompanionInitiativeReceiving.Plan(catalog, s,
            invented.Actor, 0, invented.Request, authority).Status);
        if (mode == NativeDelayInitiativeMode.Standard)
        {
            var wrongBlock = BoundaryInput(s, true, "companion-turn", true);
            Assert.Equal("invalid-timing", NativeCompanionInitiativeReceiving.Plan(catalog, s,
                wrongBlock.Actor, 0, wrongBlock.Request, authority).Status);
            s = Boundary(s, false, "owner-turn", false, authority);
        }
        s = Boundary(s, true, "companion-turn", true, authority);
        var auth = new NativeCompanionAuthorization("turn-auth", "owner", "bond", "individual", "encounter",
            "companion-actor", "invocation", "command", "attack", NativeCompanionCommandWindow.TurnLimited,
            RequiredTurnId: "companion-turn");
        s = s with { Authorizations = [auth] };
        var end = BoundaryInput(s, true, "companion-turn", false);
        authority.AllowBoundaryReceive = false;
        var refusal = NativeCompanionInitiativeReceiving.Plan(catalog, s, end.Actor, 0, end.Request, authority);
        Assert.Equal("owner-transaction-unavailable", refusal.Status);
        Assert.Null(refusal.Authorizations);
        Assert.True(s.CompanionActivity.Budget.OnTurn);
        Assert.False(Assert.Single(s.Authorizations).Revoked);
        authority.AllowBoundaryReceive = true;
        var oldOwner = s.OwnerActivity;
        s = Boundary(s, true, "companion-turn", false, authority);
        Assert.True(Assert.Single(s.Authorizations).Revoked);
        Assert.Same(oldOwner, s.OwnerActivity);
        Assert.False(s.CompanionActivity.Budget.OnTurn);
        Assert.Equal("stale-revision", NativeCompanionInitiativeReceiving.Plan(catalog, s, end.Actor, 0, end.Request, authority).Status);
    }

    [Fact]
    public void ContinuingPermissionRequiresFreshCostAndAvailableOrdinaryBudget()
    {
        var authority = new Authority();
        var definition = Definition(NativeCompanionCommandWindow.Continuing, true);
        var s = Issue(Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority), definition, authority);
        var first = PrepareUse(s, definition, authority);
        var plan = NativeCompanionCommandExecution.Use(catalog, first.State, first.Request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(Assert.Single(plan.Authorizations!).Consumed);
        s = Apply(first.State, plan, authority);
        s = s with { Events = Close(s.Events, authority) };
        // A new scheduler cycle restores only the ordinary actor budgets.
        s = Boundary(s, true, "companion-turn", false, authority);
        s = Boundary(s, false, "owner-next", true, authority);
        s = Boundary(s, false, "owner-next", false, authority);
        s = Boundary(s, true, "companion-next", true, authority);
        var replay = PrepareUse(s, definition, authority, "attack-2", "repeat-1");
        Assert.Equal("duplicate-event", NativeCompanionCommandExecution.Use(catalog, replay.State, replay.Request, authority).Status);
        var legitimate = PrepareUse(s, definition, authority, "attack-3", "repeat-3");
        Assert.Equal("ready-for-owner-commit", NativeCompanionCommandExecution.Use(catalog, legitimate.State, legitimate.Request, authority).Status);
        authority.Claims.Remove("issue");
        Assert.Equal("unauthorized", NativeCompanionCommandExecution.Use(catalog, legitimate.State, legitimate.Request, authority).Status);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public void DelegatedSkillUsesActualCompanionProjectionAndExistingPaidActivity(bool relationshipGrant, bool perception, bool multi)
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var training = new NativeFeatureAcquisitionIdentity("class-feature.fixture.training", "class.fixture",
            "class-occurrence", 2, NativeAutomaticClassAcquisition.DecisionId, 2);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!])
        };
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 4, acquisitions)!);
        var entitlement = Assert.Single(entitlements);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = s with { Relationships = new(ownerId, 0, [
            new(ownerId, "bond", "monster.fixture", "individual.fixture", NativeCompanionPersistence.Bonded,
                NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            Facts = new("monster.fixture", Size: "size.medium"), Entitlements = entitlements };
        if (multi)
            s = s with { Relationships = s.Relationships with { Maintained = [..s.Relationships.Maintained,
                new(ownerId, "other-bond", "monster.fixture", "individual.other", NativeCompanionPersistence.Bonded,
                    NativeCompanionDeployment.Dismissed, [entitlement.OccurrenceId])] },
                CapacityGrants = [new(ownerId, "fixture-capacity", new(2, 1, 1))] };
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
        {
            InvocationOccurrenceId = entitlement.OccurrenceId, ActivityId = "delegated-skill", ActivitySourceId = "skill-source"
        };
        s = Issue(s, definition, authority);
        var use = PrepareUse(s, definition, authority, "skill-activity");
        var payment = NativeCompanionCommandExecution.Use(catalog, use.State, use.Request, authority);
        s = Apply(use.State, payment, authority);
        Assert.False(s.CompanionActivity.PrimaryActionAvailable);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", []);
        var current = new NativeCompanionCooperativeSkillState(s, owner, 4, acquisitions, creature, 3, 1);
        if (multi)
            current = current with { OtherCreatures = [new(creature with { OccurrenceId = "individual.other" }, 4)],
                Selections = acquisitions.SelectMany(a => a.Acquisitions).SelectMany(a => a.Grants)
                    .Select(g => new NativeCompanionRecipientSelection(g.Identity, "bond")).ToArray() };
        var cp = new NativeCombatEventCommand("check-checkpoint", s.Events.Revision, s.Events.EncounterId,
            NativeCombatEventOperation.Provisional, "skill-activity", EvidenceId: "check-roll");
        var check = new NativeCombatTimedAbilityCheckRequest(
            new(catalog.RulesetId, catalog.Fingerprint, "effects", 1, []),
            new(s.CompanionActivity.ActorId, perception ? "wisdom" : "strength", 12, null, []),
            "skill-source", "check-roll", s.CompanionActivity.Revision, perception ? 0 : 5, cp, perception ? "skill.perception" : "skill.fixture");
        var bound = NativeCompanionCooperativeBinding.ProjectTarget(catalog, current, "bond");
        var capability = Assert.Single(bound.Grants!.Contributions, g => g.Recipient == "relationship" &&
            g.ResourceProviderOccurrenceId == ownerId);
        var otherProvider = Assert.Single(bound.Grants.Contributions, g => g.Recipient == "relationship" &&
            g.ResourceProviderOccurrenceId == "individual.fixture");
        var request = new NativeCompanionCooperativeSkillRequest(Scope(s), definition, "auth",
            relationshipGrant ? capability.EffectId : perception ? "fixture.observe" : "fixture.delegate-skill", use.Request.Checkpoint.EvidenceId!, 4, 3, check,
            relationshipGrant ? capability.OccurrenceKey : null, perception ? NativeCompanionCooperationKind.SharedPerception : NativeCompanionCooperationKind.Skill);
        NativeCombatTimedAbilityCheckPlan Plan(NativeCompanionCooperativeSkillRequest r)
        {
            var loaded = Loaded(current, r, NativeCompanionEncounterOperation.Skill, r.Check.Checkpoint.CommandId, r.Scope);
            return NativeCompanionEncounterReceiving.Skill(catalog, loaded.Scope, loaded.Owner, authority);
        }
        var source = Loaded(current, request, NativeCompanionEncounterOperation.Skill, cp.CommandId);
        NativeCombatTimedAbilityCheckPlan Read(NativeCompanionEncounterScope selector) =>
            NativeCompanionEncounterReceiving.Skill(catalog, selector, source.Owner, authority);
        Assert.Equal("unauthorized", Read(source.Scope with { OwnerId = Guid.NewGuid() }).Status);
        Assert.Equal("invalid-input", Read(source.Scope with { Operation = NativeCompanionEncounterOperation.Attack }).Status);
        var saved = source.Owner.Evidence!;
        source.Owner.Evidence = saved with { Request = request with { Check = check with { Checkpoint = cp with { CommandId = "other" } } } };
        Assert.Equal("invalid-input", Read(source.Scope).Status);
        source.Owner.Evidence = saved with { Current = current with { CharacterRevision = 99 } };
        Assert.Equal("stale-revision", Read(source.Scope).Status);
        source.Owner.Evidence = saved with { Current = current with { Creature = creature with { OccurrenceId = "other" } } };
        Assert.Equal("unauthorized", Read(source.Scope).Status);
        source.Owner.Evidence = saved with { Current = current with { Acquisitions = [] } };
        Assert.Equal("invalid-acquisition-scope", Read(source.Scope).Status);
        source.Owner.Evidence = saved;
        if (multi)
        {
            source.Owner.Evidence = saved with { Current = current with { OtherCreatures = [] } };
            Assert.Equal("invalid-recipient", Read(source.Scope).Status);
            source.Owner.Evidence = saved;
        }
        if (multi)
            Assert.Equal("unresolved-check", NativeCompanionCooperativeSkillExecution.Plan(catalog,
                current with { OtherCreatures = [] }, request, authority).Status);
        Assert.Equal("invalid-check-evidence", Plan(request with { Check = check with { VerifiedModifier = 99 } }).Status);
        Assert.Equal("unauthorized", Plan(request with { CapabilityId = "not-earned" }).Status);
        Assert.Equal("unauthorized", Plan(request with { RelationshipCapabilityOccurrenceKey = "unearned" }).Status);
        if (relationshipGrant)
        {
            Assert.Equal("unauthorized", Plan(request with { RelationshipCapabilityOccurrenceKey = null }).Status);
            Assert.Equal("unauthorized", Plan(request with { RelationshipCapabilityOccurrenceKey = otherProvider.OccurrenceKey }).Status);
        }
        authority.AllowCooperation = false;
        Assert.Equal("unauthorized", Plan(request).Status);
        authority.AllowCooperation = true;
        Assert.Equal("stale-revision", Plan(request with { ExpectedCreatureStateRevision = 2 }).Status);
        authority.AllowCooperationReceive = false;
        var refused = Plan(request);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Check);
        Assert.Null(refused.Envelope);
        Assert.DoesNotContain("check-roll", authority.Claims);
        authority.AllowCooperationReceive = true;
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(perception ? 12 : 17, result.Total);
        if (multi)
            Assert.Contains(result.Envelope!.Revisions, r => r.Domain == "creature-state" && r.OwnerId == "individual.other" && r.ExpectedRevision == 4);
        if (relationshipGrant)
            Assert.Equal(capability.OccurrenceKey, authority.ReceivedCapability!.OccurrenceKey);
        else
            Assert.Null(authority.ReceivedCapability);
        Assert.Equal(12, result.Check!.NaturalFace);
        Assert.Equal(NativeRollMode.Normal, result.Check.Mode);
        Assert.Equal(new[] { "check-roll", "check-checkpoint" }, result.Envelope!.NewReceiptIds.ToArray());
        Assert.All(result.Envelope.Revisions.Where(r => r.Domain is "activity" or "schedule"),
            r => Assert.Equal(r.ExpectedRevision, r.CandidateRevision));
        foreach (var id in result.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(id));
        Assert.Equal("unauthorized", Plan(request).Status);
        var after = current with { Command = s with { Events = result.Events! } };
        Assert.Equal("invalid-check-evidence", NativeCompanionCooperativeSkillExecution.Plan(catalog, after,
            request with { Check = check with { Checkpoint = cp with { ExpectedRevision = result.Events!.Revision } } }, authority).Status);
        if (perception)
        {
            var evidence = new NativeCompanionObservationEvidence("actual-observation", "companion-actor",
                "target", "owner-actor", "check-roll", result.Total!.Value, ["visible-footprints"], "actual-channel");
            var delivery = new NativeCompanionObservationDeliveryRequest(request, evidence,
                new("delivery-checkpoint", result.Events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                    cp.ActivityId, EvidenceId: "delivery-receipt", Outcome: NativeCombatEventOutcome.Completed),
                "delivery-receipt");
            NativeCompanionObservationDeliveryPlan Deliver(NativeCompanionObservationDeliveryRequest r)
            {
                var loaded = Loaded(after, r, NativeCompanionEncounterOperation.Observation, r.Checkpoint.CommandId, r.PaidCheck.Scope);
                return NativeCompanionEncounterReceiving.Observation(catalog, loaded.Scope, loaded.Owner, authority);
            }
            Assert.Equal("invalid-input", Deliver(delivery with { Evidence = evidence with { ReceiverActorId = "other" } }).Status);
            Assert.Equal("unauthorized", Deliver(delivery with { Evidence = evidence with { SubjectId = "unrelated" } }).Status);
            Assert.Equal("unauthorized", Deliver(delivery with { Evidence = evidence with { ObservedFactIds = ["unseen-secret"] } }).Status);
            Assert.Equal("unauthorized", Deliver(delivery with { Evidence = evidence with { CheckTotal = 99 } }).Status);
            authority.AllowCooperationReceive = false;
            Assert.Null(Deliver(delivery).Delivery);
            authority.AllowCooperationReceive = true;
            var delivered = Deliver(delivery);
            Assert.Equal("ready-for-owner-commit", delivered.Status);
            Assert.Equal("owner-actor", delivered.Envelope!.TargetId);
            Assert.Equal("visible-footprints", Assert.Single(delivered.Delivery!.ObservedFactIds));
            Assert.Equal(12, delivered.Delivery.CheckTotal);
            Assert.Equal(NativeCombatEventPhase.After, delivered.Events!.Stack[^1].Phase);
            Assert.DoesNotContain("check-roll", delivered.Envelope.NewReceiptIds);
            Assert.All(delivered.Envelope.Revisions.Where(rev => rev.Domain == "activity"), rev =>
                Assert.Equal(rev.ExpectedRevision, rev.CandidateRevision));
            foreach (var receipt in delivered.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(receipt));
            Assert.Equal("unauthorized", Deliver(delivery).Status);
        }
    }

    private sealed class CoordinatedDamageAuthority(HashSet<string> claims, NativeVerifiedCombatAttackRequest committed)
        : NativeConditionOccurrenceResolutionTests.ExecutionAuthority, INativeCompanionCooperativeDamageAuthority,
            INativeGroupedCombatDamageAuthority
    {
        internal bool AllowReceive = true;
        internal bool AllowHistory = true;
        public bool AuthorizesProjectedProgression(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r,
            NativeProjectedAttackProgression p) => p == committed.Training.ProjectedProgression;
        public bool AuthorizesProfile(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r,
            NativeContextualAttackProfile p) => p == committed.ContextualProfile;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot c, NativeHealthState health,
            NativeVerifiedDamageRequest r, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) =>
            r.Attack == committed;
        public bool AuthorizesCoordinatedDamage(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCombatHealthExecutionState target, NativeCompanionCooperativeDamageRequest r,
            NativeCompanionAuthorization a, NativeApplicableRecipientGrant? g) =>
            AllowHistory && r.CommittedAttack == committed && claims.Contains(a.Id) &&
            claims.Contains(r.PaidAttack.CommitmentEvidenceId) && claims.Contains(r.PaidAttack.Roll.RollReceiptId) &&
            claims.Contains(r.PaidAttack.Roll.Checkpoint.CommandId) &&
            claims.Contains(r.PaidAttack.Roll.Checkpoint.ActivityId) &&
            !claims.Contains(r.Settlement.Damage!.Damage.EventId);
        public bool CanReceiveCoordinatedDamageAtomically(NativeCatalogSnapshot c, NativeCompanionCooperativeSkillState s,
            NativeCombatHealthExecutionState target, NativeCompanionCooperativeDamageRequest r,
            NativeCombatHealthExecutionPlan candidate, NativeApplicableRecipientGrant? g) =>
            AllowReceive && candidate.Envelope!.NewReceiptIds.All(id => !claims.Contains(id));
    }

    private NativeCreatureAdvancementEvidence SynchronizedCombatEvidence(Guid owner, NativeEffectiveCreatureRequest creature)
    {
        const string id = "creature-advancement.fixture-attack-capacity";
        return new(new(owner, catalog.RulesetId, catalog.Fingerprint, creature.DefinitionId, creature.OccurrenceId, 3),
            NativeCreatureFoundationEstablishment.Ordinary, creature,
            [new(id, "party-binding", Milestone: new(id, "party", 12, 1)),
             new(id, "mission-binding", Milestone: new(id, "mission", 17, 1))], []);
    }

    private void AssertCombatProgressionReads(NativeCreatureAdvancementEvidence? advancement,
        NativeCombatExecutionEnvelope envelope)
    {
        var expected = advancement is null ? [] :
            NativeCreatureSynchronization.Dependencies(catalog, [advancement])!.Select(d => d.ReadRevision).ToArray();
        Assert.Equal(advancement is null ? 0 : 2, expected.Length);
        Assert.True(expected.ToHashSet().SetEquals(envelope.Revisions.Where(r => r.Domain == "creature-progression")));
        Assert.Equal(expected.Length, envelope.Revisions.Count(r => r.Domain == "creature-progression"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CoordinatedNaturalAttackUsesPaidActivityAndOrdinaryCombatRoll(bool synchronized)
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var training = new NativeFeatureAcquisitionIdentity("class-feature.fixture.training", "class.fixture",
            "class-occurrence", 2, NativeAutomaticClassAcquisition.DecisionId, 2);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!])
        };
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 4, acquisitions)!);
        var entitlement = Assert.Single(entitlements);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = s with { Relationships = new(ownerId, 0, [
            new(ownerId, "bond", "monster.fixture", "individual.fixture", NativeCompanionPersistence.Bonded,
                NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            Facts = new("monster.fixture", Size: "size.medium"), Entitlements = entitlements };
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
        { InvocationOccurrenceId = entitlement.OccurrenceId };
        s = Issue(s, definition, authority);
        var use = PrepareUse(s, definition, authority, "attack-id");
        s = Apply(use.State, NativeCompanionCommandExecution.Use(catalog, use.State, use.Request, authority), authority);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", [], VerifiedFunctionalAnatomyIds: ["fixture-jaw"]);
        var advancement = synchronized ? SynchronizedCombatEvidence(owner, creature) : null;
        var current = new NativeCompanionCooperativeSkillState(s, owner, 4, acquisitions, creature, 3, 1,
            Advancement: advancement);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack-id", "companion-actor", "target",
            "attack-source", catalog.RulesetId, catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new("owner-projected", null, NativeCombatAttackSourceKind.Natural, 2, 0,
                ProjectedProgression: new("individual.fixture", 1, 2)), 14, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int> { ["dexterity"] = 0 },
            ContextualProfile: new("encounter", "attack-id", "companion-actor", "target", "attack-source",
                "fixture-bite", NativeContextualAttackKind.Natural, "strength", 5,
                [new("piercing", 1, 4, 2)], ReachFeet: 5, FunctionalAnatomyOccurrenceIds: ["fixture-jaw"]));
        var cp = new NativeCombatEventCommand("roll-checkpoint", s.Events.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "attack-id", EvidenceId: "roll-receipt");
        var roll = new NativeCombatTimedRollRequest("effects", 1, "roll-receipt",
            new("encounter", "roll-receipt", "companion-actor", NativeEquipmentTimedUseKind.Attack, [],
                AttackTargetId: "target"), cp, s.CompanionActivity.Revision, Attack: attack);
        var request = new NativeCompanionCooperativeAttackRequest(Scope(s), definition, "auth",
            "fixture.coordinate-attack", use.Request.Checkpoint.EvidenceId!, 4, 3, "fixture-bite", roll);
        NativeCombatTimedRollPlan Plan(NativeCompanionCooperativeAttackRequest r)
        {
            var loaded = Loaded(current, r, NativeCompanionEncounterOperation.Attack, r.Roll.Checkpoint.CommandId, r.Scope);
            return NativeCompanionEncounterReceiving.Attack(catalog, loaded.Scope, loaded.Owner, authority);
        }
        Assert.Equal("unauthorized", Plan(request with { CapabilityId = "not-earned" }).Status);
        // The owner verifies real anatomy and position, but even its
        // permissive fixture authority cannot substitute another authored
        // reach, damage die or ability modifier.
        Assert.Equal("invalid-attack-evidence", Plan(request with { Roll = roll with {
            Attack = attack with { ContextualProfile = attack.ContextualProfile! with { ReachFeet = 10 } } } }).Status);
        Assert.Equal("invalid-attack-evidence", Plan(request with { Roll = roll with {
            Attack = attack with { ContextualProfile = attack.ContextualProfile! with {
                DamageDice = [new("piercing", 1, 6, 2)] } } } }).Status);
        Assert.Equal("invalid-attack-evidence", Plan(request with { Roll = roll with {
            Attack = attack with { ContextualProfile = attack.ContextualProfile! with {
                DamageDice = [new("piercing", 1, 4, 9)] } } } }).Status);
        Assert.Equal("invalid-attack-evidence", Plan(request with { Roll = roll with
        { Attack = attack with { Training = attack.Training with { ProjectedProgression = new("individual.fixture", 99, 2) } } } }).Status);
        authority.AllowCooperationReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(request).Status);
        Assert.DoesNotContain("roll-receipt", authority.Claims);
        authority.AllowCooperationReceive = true;
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        AssertCombatProgressionReads(advancement, result.Envelope!);
        Assert.Equal(17, result.Attack!.Attack!.AttackTotal);
        Assert.True(result.Attack.Attack.Hit);
        Assert.Equal(attack, result.CommittedAttack);
        Assert.False(s.CompanionActivity.PrimaryActionAvailable);
        Assert.All(result.Envelope!.Revisions.Where(r => r.Domain == "activity"), r =>
            Assert.Equal(r.ExpectedRevision, r.CandidateRevision));
        foreach (var id in result.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(id));
        Assert.Equal("unauthorized", Plan(request).Status);

        // Receive the actual committed roll through the existing mapped
        // health, damage, mitigation and event pipeline, not another attack.
        var afterRoll = current with { Command = s with { Events = result.Events! } };
        var health = new NativeHealthState("target-health", 5, 12, 10, new("temporary", 1), false, false, []);
        var targetActor = NativeCombatActivityResolution.Initialize("encounter", "target", s.CompanionActivity.Budget.PolicyId).State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var damageState = new NativeCombatHealthExecutionState(health, magic, conditions, grapples, result.Events!,
            [s.CompanionActivity, s.OwnerActivity, targetActor]);
        var damage = new NativeVerifiedDamageRequest("encounter", "damage-receipt", attack.SourceId, "target",
            health.OwnerId, health.Revision, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, 5,
            ApplicableDamageReduction: [1], Attack: result.CommittedAttack,
            AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DamageGroups: [new("piercing", [5])], ContextualProfileRolls: [[3]]);
        var damageCheckpoint = new NativeCombatEventCommand("damage-checkpoint", result.Events!.Revision,
            "encounter", NativeCombatEventOperation.Resolve, attack.EventId, EvidenceId: "damage-resolved",
            Outcome: NativeCombatEventOutcome.Completed);
        var settlement = new NativeCombatHealthExecutionRequest(damageCheckpoint, magic.ScopeId, magic.Revision,
            conditions.Revision, grapples.Revision, Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var target = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint, "encounter",
            "mapping", 1, new("companion-actor", "combatant-model.standard", "size.medium"),
            new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                health.OwnerId, health.Revision));
        var hit = new NativeCompanionCooperativeDamageRequest(request, result.CommittedAttack!, target, 1, settlement);
        var damageAuthority = new CoordinatedDamageAuthority(authority.Claims, result.CommittedAttack!);
        NativeCombatHealthExecutionPlan Hit(NativeCompanionCooperativeDamageRequest r)
        {
            var loaded = Loaded(afterRoll, new NativeCompanionOwnerDamageInput(damageState, r),
                NativeCompanionEncounterOperation.Damage, r.Settlement.Checkpoint.CommandId, r.PaidAttack.Scope);
            return NativeCompanionEncounterReceiving.Damage(catalog, loaded.Scope, loaded.Owner, damageAuthority);
        }
        Assert.Equal("invalid-input", Hit(hit with { CommittedAttack = attack with { FirstDie = 15 } }).Status);
        Assert.Equal("stale-revision", Hit(hit with { ExpectedMappingRevision = 2 }).Status);
        damageAuthority.AllowHistory = false;
        Assert.Equal("unauthorized", Hit(hit).Status);
        damageAuthority.AllowHistory = true;
        damageAuthority.AllowReceive = false;
        var refused = Hit(hit);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Health);
        Assert.Null(refused.Envelope);
        damageAuthority.AllowReceive = true;
        var settled = Hit(hit);
        Assert.Equal("ready-for-owner-commit", settled.Status);
        AssertCombatProgressionReads(advancement, settled.Envelope!);
        Assert.Equal(4, settled.Mitigation!.FinalDamage);
        Assert.Equal(7, settled.Health!.CurrentHitPoints);
        Assert.Null(settled.Health.TemporaryHitPoints);
        Assert.Equal(10, health.CurrentHitPoints);
        Assert.DoesNotContain("roll-receipt", settled.Envelope!.NewReceiptIds);
        Assert.DoesNotContain(attack.EventId, settled.Envelope.NewReceiptIds);
        Assert.Contains("damage-receipt", settled.Envelope.NewReceiptIds);
        Assert.Contains(settled.Envelope.Revisions, rev => rev.Domain == "companion-relationship");
        Assert.All(settled.Envelope.Revisions.Where(rev => rev.Domain == "activity"), rev =>
            Assert.Equal(rev.ExpectedRevision, rev.CandidateRevision));
        foreach (var receipt in settled.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(receipt));
        Assert.Equal("unauthorized", Hit(hit).Status);
    }

    [Fact]
    public void ProtectiveCooperationSettlesAlreadyPaidReactionAndReducesActualIncomingDamage()
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        NativeVerifiedRecipientAcquisitionProjection[] acquisitions = [
            new(owner, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 1,
                [NativeRecipientFeatureGrants.Read(catalog, access)!]) ];
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 4, acquisitions)!);
        var entitlement = Assert.Single(entitlements);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = s with { Relationships = new(ownerId, 0, [
            new(ownerId, "bond", "monster.fixture", "individual.fixture", NativeCompanionPersistence.Bonded,
                NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            Facts = new("monster.fixture", Size: "size.medium"), Entitlements = entitlements };
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
        { InvocationOccurrenceId = entitlement.OccurrenceId, ActivityKind = NativeCombatActivityKind.Reaction,
            AllowedCompanionPayments = [NativeCombatPayment.Reaction] };
        s = Issue(s, definition, authority);
        var attacker = NativeCombatActivityResolution.Initialize("encounter", "attacker", s.CompanionActivity.Budget.PolicyId).State!;
        var incoming = new NativeCombatEventOpening("incoming", "attacker", "weapon", NativeCombatEventKind.Activity, "incoming-opened");
        var events = NativeCombatEventResolution.Plan(s.Events, new("incoming-open", s.Events.Revision, "encounter",
            NativeCombatEventOperation.Open, "incoming", incoming), authority).State!;
        events = NativeCombatEventResolution.Plan(events, new("hit-checkpoint", events.Revision, "encounter",
            NativeCombatEventOperation.Provisional, "incoming", EvidenceId: "hit-roll"), authority).State!;
        var pay = Pay(s.CompanionActivity, "protect", definition.ActivitySourceId,
            NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var response = new NativeDefensiveResponseRequest("encounter", pay.EventId, "protect-open", events.Revision,
            s.CompanionActivity.Revision, "companion-actor", "attacker", "target", "incoming",
            definition.ActivitySourceId, entitlement.OccurrenceId, "hit-roll",
            NativeDefensiveEffectKind.FlatDamageReduction, "incoming-damage");
        events = NativeCombatEventResolution.Plan(events, new(response.OpenCommandId, events.Revision, "encounter",
            NativeCombatEventOperation.Open, pay.EventId,
            new(pay.EventId, "companion-actor", response.SourceId, NativeCombatEventKind.Reaction, "protect-opening",
                NativeCombatTriggerKind.Event, "incoming", NativeCombatEventPhase.During, "hit-roll",
                entitlement.OccurrenceId)), authority).State!;
        Assert.True(authority.Claims.Add(response.OpenCommandId));
        s = s with { Events = events };
        var cp = Checkpoint(events, pay);
        var use = new NativeCompanionCommandExecutionRequest(Scope(s), definition, "auth",
            new(definition.ActivityId, cp.EvidenceId!, pay, "target"), cp);
        s = Apply(s, NativeCompanionCommandExecution.Use(catalog, s, use, authority), authority);
        Assert.False(s.CompanionActivity.Budget.ReactionAvailable);
        Assert.True(s.CompanionActivity.PrimaryActionAvailable);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", []);
        var current = new NativeCompanionCooperativeSkillState(s, owner, 4, acquisitions, creature, 3, 1);
        var settlement = new NativeDefensiveResponseSettlement("protect-settle", s.Events.Revision, "protect-grant", 3);
        var request = new NativeCompanionCooperativeProtectionRequest(Scope(s), definition, "auth", "fixture.protect",
            cp.EvidenceId!, 4, 3, response, settlement);
        NativeCompanionCooperativeProtectionPlan Plan(NativeCompanionCooperativeProtectionRequest r)
        {
            var loaded = Loaded(current, r, NativeCompanionEncounterOperation.Protection, r.Settlement.CommandId, r.Scope);
            return NativeCompanionEncounterReceiving.Protection(catalog, loaded.Scope, loaded.Owner, authority);
        }
        Assert.Equal("unauthorized", Plan(request with { Response = response with { ProtectedTargetId = "other" } }).Status);
        Assert.Equal("invalid-timing", Plan(request with { Response = response with { AttackEventId = "other" } }).Status);
        authority.AllowCooperationReceive = false;
        var denied = Plan(request);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Response);
        authority.AllowCooperationReceive = true;
        var accepted = Plan(request);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(3, accepted.Response!.Grant!.Amount);
        Assert.Null(accepted.Response.Activity); // no second Reaction commitment
        Assert.All(accepted.Envelope!.Revisions.Where(rev => rev.Domain == "activity"), rev =>
            Assert.Equal(rev.ExpectedRevision, rev.CandidateRevision));
        foreach (var receipt in accepted.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(receipt));
        Assert.Equal("unauthorized", Plan(request).Status);
        events = accepted.Response.Events!;
        events = NativeCombatEventResolution.Plan(events, new("protect-close", events.Revision, "encounter",
            NativeCombatEventOperation.Close, "protect", EvidenceId: "protect-closed"), authority).State!;
        events = NativeCombatEventResolution.Plan(events, new("reevaluate-hit", events.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "incoming", EvidenceId: "hit-retained",
            Reevaluation: NativeCombatReevaluation.Continue), authority).State!;
        var hp = new NativeHealthState("target", 3, 12, 10, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 0, 0, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", s.CompanionActivity.Budget.PolicyId).State!;
        var hs = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, events,
            [attacker, target, s.CompanionActivity, s.OwnerActivity]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "incoming", "attacker", "target", "weapon",
            catalog.RulesetId, catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                NativeCombatWeaponQualification.Proficient), 14, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeVerifiedDamageRequest("encounter", "incoming-damage", "weapon", "target", hp.OwnerId,
            hp.Revision, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, 8,
            Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DefensiveDamageGrant: accepted.Response.Grant, DamageGroups: [new("slashing", [8])],
            DefensiveGroupId: "slashing");
        var hr = new NativeCombatHealthExecutionRequest(new("damage-resolve", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "incoming", EvidenceId: "damage-resolved", Outcome: NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, grapples.Revision,
            Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var received = NativeCombatHealthExecution.Plan(catalog, hs, hr, authority);
        Assert.Equal("ready-for-owner-commit", received.Status);
        Assert.Equal(5, received.Mitigation!.FinalDamage);
        Assert.Equal(5, received.Health!.CurrentHitPoints);
        Assert.DoesNotContain("protect-grant", received.Envelope!.NewReceiptIds);
        Assert.Equal(10, hp.CurrentHitPoints);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PaidMagicalCooperationReceivesEffectAndIndividualSlotTogether(bool synchronized, bool ward)
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var training = new NativeFeatureAcquisitionIdentity("class-feature.fixture.training", "class.fixture",
            "class-occurrence", 2, NativeAutomaticClassAcquisition.DecisionId, 2);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!])
        };
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 4, acquisitions)!);
        var entitlement = Assert.Single(entitlements);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = s with { Relationships = new(ownerId, 0, [
            new(ownerId, "bond", "monster.fixture", "individual.fixture", NativeCompanionPersistence.Bonded,
                NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            Facts = new("monster.fixture", Size: "size.medium"), Entitlements = entitlements };
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
        { InvocationOccurrenceId = entitlement.OccurrenceId, ActivityId = "cast", ActivitySourceId = "magic-source" };
        s = Issue(s, definition, authority);
        var use = PrepareUse(s, definition, authority, "cast-id");
        s = Apply(use.State, NativeCompanionCommandExecution.Use(catalog, use.State, use.Request, authority), authority);
        var ordinary = NativeOrdinaryCastingResourceProjection.Project(1, NativeOrdinaryCastingProfile.SpellSlots,
            new Dictionary<string, int> { ["resource.spell-slot.1"] = 1 });
        Assert.Equal("resolved", ordinary.Status);
        authority.OrdinaryCasting = ordinary;
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", [], Permanent: new(Resources:
                ordinary.Resources.Select(x => x with { Current = null }).ToArray()));
        var advancement = synchronized ? SynchronizedCombatEvidence(owner, creature) : null;
        var current = new NativeCompanionCooperativeSkillState(s, owner, 4, acquisitions, creature, 3, 1,
            Advancement: advancement);
        var projected = NativeCompanionCooperativeBinding.ProjectTarget(catalog, current, "bond");
        Assert.Equal("partial", projected.Status);
        var spellId = ward ? "spell.fixture-touch-ward" : "spell.cure-wounds";
        var definitionId = ward ? "effect.fixture-touch-ward.native.v1" : "effect.cure-wounds.srd52.v1";
        var scope = Assert.Single(projected.Creature!.RecipientSpellAccess!, x => x.Access.SpellId == spellId).Scope;
        authority.CastingScope = scope;
        var identity = new NativeCastingIdentity("companion-actor", "cast-id", catalog.RulesetId, catalog.Fingerprint,
            scope.GrantId, scope.OccurrenceId, spellId, "base", NativeCastingMethod.Component,
            1, 0, "target", "encounter", NativeCastingPaymentRoute.Ordinary);
        var started = NativeCastingLifecycle.Resolve(catalog, new(identity, 2, NativeCastingPhase.Initiate), authority);
        Assert.Equal("resolved", started.Status);
        authority.CastingEvent = started.NextEvent;
        var cast = new NativeCompletedMagicCast(catalog.RulesetId, catalog.Fingerprint, "cast-id", "companion-actor",
            scope.GrantId, scope.OccurrenceId, spellId, definitionId,
            1, 1, 2, null, 0, 1, 10);
        var hp = new NativeHealthState("target", 5, 12, 4, null, false, false, []);
        var target = new NativeMagicTarget("target", NativeMagicTargetKind.Creature, hp, false,
            null, [], null, null, null, NativeMagicResistance.None,
            ward ? new Dictionary<string, IReadOnlyList<int>>() :
                new Dictionary<string, IReadOnlyList<int>> { ["heal"] = new[] { 3, 4 } });
        var effect = NativeMagicEffectResolution.Resolve(catalog, cast, [target], authority, authority);
        Assert.Equal("resolved", effect.Status);
        var command = ward ? null : Assert.Single(Assert.Single(effect.Targets!).Outcomes).HealthCommand!;
        var cp = new NativeCombatEventCommand("magic-checkpoint", s.Events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "cast-id", EvidenceId: "magic-effect-receipt",
            Outcome: NativeCombatEventOutcome.Completed);
        var targetActor = NativeCombatActivityResolution.Initialize("encounter", "target", s.CompanionActivity.Budget.PolicyId).State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, ward ? "target" : "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var hs = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, s.Events,
            [s.CompanionActivity, s.OwnerActivity, targetActor]);
        var hr = ward ? null : new NativeCombatHealthExecutionRequest(cp, magic.ScopeId, magic.Revision, conditions.Revision,
            grapples.Revision, Recovery: new("encounter", "target", hp.OwnerId, definition.ActivitySourceId, catalog.RulesetId, catalog.Fingerprint, command!));
        var mapping = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint, "encounter", "mapping", 1,
            new("companion-actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                hp.OwnerId, hp.Revision));
        var request = new NativeCompanionCooperativeMagicRequest(Scope(s), definition, "auth", "fixture.magic",
            use.Request.Checkpoint.EvidenceId!, 4, 3, new(identity, 3, NativeCastingPhase.Complete), cast,
            [target], cp, "magic-effect-receipt", TargetMapping: mapping, HealthReceiving: ward ? null : new(hs, hr!));
        NativeCompanionCooperativeMagicPlan Plan()
        {
            var loaded = Loaded(current, request, NativeCompanionEncounterOperation.Magic, request.Checkpoint.CommandId, request.Scope);
            return NativeCompanionEncounterReceiving.Magic(catalog, loaded.Scope, loaded.Owner, authority);
        }
        if (ward)
        {
            var active = new NativeMagicEffectOccurrence("active-ward", "trait.fixture-touch-ward", spellId,
                cast.SourceOccurrenceId, "establish-ward", cast.CasterId, ["target"], 1, 1,
                NativeMagicEffectPhase.Active, 1, 121, [], null, null, []);
            var establish = new NativeMagicLifecycleEvent("establish-ward", 2,
                NativeMagicLifecycleEventKind.Establish, 1, cast.CasterId, "policy",
                Establishment: active, Coexistence: NativeMagicCoexistence.Independent, EvidenceId: request.EffectReceiptId);
            authority.RetainedTraitMagic = magic;
            Assert.Equal("receiver-required", Plan().Status);
            var basis = new NativeCooperativeMagicTraitDeliveryBasis(magic, establish, 2, targetActor, 1,
                [new("magic", "target", 2, 2),
                 new("creature-state", "individual.fixture", 3, 3),
                 new("events", s.Events.EncounterId, s.Events.Revision, s.Events.Revision),
                 new("activity", targetActor.ActorId, targetActor.Revision, targetActor.Revision)]);
            authority.TraitBasis = basis with { Establishment = establish with { Establishment = active with
                { CasterId = "target" } } };
            Assert.Equal("receiver-required", Plan().Status);
            authority.TraitBasis = basis with { Establishment = establish with { Establishment = active with
                { RecipientIds = [cast.CasterId] } } };
            Assert.Equal("receiver-required", Plan().Status);
            authority.TraitBasis = basis with { Establishment = establish with { Establishment = active with
                { Maintenance = [new("concentration", NativeMagicMaintenanceKind.Concentration, cast.CasterId, "policy")] } } };
            Assert.Equal("receiver-required", Plan().Status);
            authority.TraitBasis = basis with { MappingRevision = 2 };
            Assert.Equal("stale-revision", Plan().Status);
            authority.TraitBasis = basis with { ReadRevisions = [new("magic", "target", 2, 2),
                new("character", ownerId, 3, 3)] };
            Assert.Equal("stale-revision", Plan().Status);
            authority.TraitBasis = basis with { ReadRevisions = [new("magic", "target", 2, 2),
                new("events", s.Events.EncounterId, s.Events.Revision - 1, s.Events.Revision - 1)] };
            Assert.Equal("stale-revision", Plan().Status);
            authority.TraitBasis = basis with { ReadRevisions = [new("magic", "target", 2, 2),
                new("creature-state", "individual.fixture", 2, 2)] };
            Assert.Equal("stale-revision", Plan().Status);
            authority.TraitBasis = basis;
        }
        authority.OrdinaryCasting = ordinary with { Resources = [] };
        Assert.Equal("unresolved-casting-payment", Plan().Status);
        authority.OrdinaryCasting = ordinary;
        authority.AllowCooperationReceive = false;
        var denied = Plan();
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Casting);
        Assert.Null(denied.Magic);
        Assert.Null(denied.PersistentBinding);
        authority.AllowCooperationReceive = true;
        var result = Plan();
        Assert.Equal("ready-for-owner-commit", result.Status);
        AssertCombatProgressionReads(advancement, result.Envelope!);
        Assert.Equal(new NativeCastingResourceMutation("resource.spell-slot.1", 1, 0),
            Assert.Single(result.Casting!.CompletionPayment!.Mutations));
        if (ward)
        {
            Assert.Null(result.HealthExecution);
            Assert.Equal(3, result.Magic!.Revision);
            Assert.Equal("target", result.Magic.ScopeId);
            var occurrence = Assert.Single(result.Magic.Occurrences);
            Assert.Equal("target", Assert.Single(occurrence.RecipientIds));
            Assert.Equal("companion-actor", occurrence.CasterId);
            Assert.Equal(121, occurrence.ExpiresAt);
            Assert.Contains(result.Envelope!.Revisions, x => x.Domain == "magic" &&
                x.OwnerId == "target" && x.ExpectedRevision == 2 && x.CandidateRevision == 3);
            Assert.Contains(result.Envelope.Revisions, x => x.Domain == "health" &&
                x.OwnerId == hp.OwnerId && x.ExpectedRevision == hp.Revision && x.CandidateRevision == hp.Revision);
            Assert.Contains("establish-ward", result.Envelope.NewReceiptIds);
            var creatureRevision = Assert.Single(result.Envelope.Revisions, x =>
                x.Domain == "creature-state" && x.OwnerId == "individual.fixture");
            Assert.Equal(3, creatureRevision.ExpectedRevision);
            Assert.Equal(4, creatureRevision.CandidateRevision);
            var eventRevision = Assert.Single(result.Envelope.Revisions, x =>
                x.Domain == "events" && x.OwnerId == s.Events.EncounterId);
            Assert.Equal(s.Events.Revision, eventRevision.ExpectedRevision);
            Assert.Equal(result.Events!.Revision, eventRevision.CandidateRevision);
            Assert.Equal(result.Envelope.Revisions.Count,
                result.Envelope.Revisions.Select(x => (x.Domain, x.OwnerId)).Distinct().Count());
            Assert.Empty(authority.RetainedTraitMagic!.Occurrences);
            // Apply the exact fixture candidate, not a second acquisition.
            authority.RetainedTraitMagic = result.Magic;
            var modifier = NativeOngoingMagicModifiers.Evaluate(catalog, result.Magic, [result.PersistentBinding!],
                new("roll", 3, "target", "saving-throw"), authority);
            Assert.Equal("resolved", modifier.Status);
            Assert.Equal(0, modifier.Addition);
            var hit = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "target",
                hp.OwnerId, hp.Revision, catalog.RulesetId, catalog.Fingerprint,
                NativeDamageOriginKind.Other, 4, DamageGroups: [new("acid", [4])]);
            authority.TraitDamageRead = new(hit, hp, result.Magic, [new("magic", "target", 3, 3)]);
            var mitigated = NativeVerifiedCombatDamage.Plan(catalog, hp, hit, authority);
            Assert.Equal("resolved", mitigated.Status);
            Assert.Equal(2, mitigated.Mitigation!.FinalDamage);
            var expiry = NativeMagicalPersistence.Plan(result.Magic, new("expire-ward", 3,
                NativeMagicLifecycleEventKind.AdvanceTime, 121, "target", "clock", EvidenceId: "clock"),
                authority);
            Assert.Equal("resolved", expiry.Status);
            authority.RetainedTraitMagic = expiry.Snapshot;
            authority.TraitDamageRead = new(hit, hp, expiry.Snapshot!, [new("magic", "target", 4, 4)]);
            Assert.Equal(4, NativeVerifiedCombatDamage.Plan(catalog, hp, hit, authority).Mitigation!.FinalDamage);
        }
        else Assert.Equal(11, result.HealthExecution!.Health!.CurrentHitPoints);
        Assert.Equal(4, hp.CurrentHitPoints);
        Assert.DoesNotContain("slot-claim", result.Envelope!.NewReceiptIds);
        foreach (var id in result.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(id));
        Assert.Equal("unauthorized", Plan().Status);
    }

    [Fact]
    public void MagicalCooperationUsesExistingPaidCastingAndSourcePinnedEffect()
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var training = new NativeFeatureAcquisitionIdentity("class-feature.fixture.training", "class.fixture",
            "class-occurrence", 2, NativeAutomaticClassAcquisition.DecisionId, 2);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 2,
                [NativeRecipientFeatureGrants.Read(catalog, access)!, NativeRecipientFeatureGrants.Read(catalog, training)!])
        };
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 4, acquisitions)!);
        var entitlement = Assert.Single(entitlements);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = s with { Relationships = new(ownerId, 0, [
            new(ownerId, "bond", "monster.fixture", "individual.fixture", NativeCompanionPersistence.Bonded,
                NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            Facts = new("monster.fixture", Size: "size.medium"), Entitlements = entitlements };
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
        { InvocationOccurrenceId = entitlement.OccurrenceId, ActivityId = "cast", ActivitySourceId = "magic-source" };
        s = Issue(s, definition, authority);
        var use = PrepareUse(s, definition, authority, "cast-id");
        s = Apply(use.State, NativeCompanionCommandExecution.Use(catalog, use.State, use.Request, authority), authority);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", []);
        var projected = NativeCompanionRecipientBinding.Project(catalog, owner, 4, s.Relationships, creature, acquisitions, []);
        var scope = Assert.Single(projected.Creature!.RecipientSpellAccess!, x => x.Access.SpellId == "spell.fire-bolt").Scope;
        authority.CastingScope = scope;
        var identity = new NativeCastingIdentity("companion-actor", "cast-id", catalog.RulesetId, catalog.Fingerprint,
            scope.GrantId, scope.OccurrenceId, "spell.fire-bolt", "base", NativeCastingMethod.Component,
            0, 0, "target", "encounter", NativeCastingPaymentRoute.AtWill);
        var started = NativeCastingLifecycle.Resolve(catalog, new(identity, 2, NativeCastingPhase.Initiate), authority);
        Assert.Equal("resolved", started.Status);
        authority.CastingEvent = started.NextEvent;
        var current = new NativeCompanionCooperativeSkillState(s, owner, 4, acquisitions, creature, 3, 1);
        // Explicit test-source scaling basis approved by the fixture owner;
        // the shared system never selects owner level or Hit Dice for a creature.
        var cast = new NativeCompletedMagicCast(catalog.RulesetId, catalog.Fingerprint, "cast-id", "companion-actor",
            scope.GrantId, scope.OccurrenceId, "spell.fire-bolt", "effect.fire-bolt.srd52.creature.v1",
            0, 0, 2, null, 0, 1, 10);
        var target = new NativeMagicTarget("target", NativeMagicTargetKind.Creature, null, false,
            new Dictionary<string, int> { ["dexterity"] = 0 }, [], null, new(NativeRollMode.Normal, 14), null,
            NativeMagicResistance.None, new Dictionary<string, IReadOnlyList<int>> { ["damage"] = new[] { 6 } });
        var cp = new NativeCombatEventCommand("magic-checkpoint", s.Events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "cast-id", EvidenceId: "magic-effect-receipt",
            Outcome: NativeCombatEventOutcome.Completed);
        var request = new NativeCompanionCooperativeMagicRequest(Scope(s), definition, "auth", "fixture.magic",
            use.Request.Checkpoint.EvidenceId!, 4, 3, new(identity, 3, NativeCastingPhase.Complete), cast,
            [target], cp, "magic-effect-receipt");
        NativeCompanionCooperativeMagicPlan Plan(NativeCompanionCooperativeMagicRequest r)
        {
            var loaded = Loaded(current, r, NativeCompanionEncounterOperation.Magic, r.Checkpoint.CommandId, r.Scope);
            return NativeCompanionEncounterReceiving.Magic(catalog, loaded.Scope, loaded.Owner, authority);
        }
        Assert.Equal("receiver-required", Plan(request).Status);
        var hp = new NativeHealthState("target", 5, 12, 10, new("temporary", 1), false, false, []);
        var targetActor = NativeCombatActivityResolution.Initialize("encounter", "target", s.CompanionActivity.Budget.PolicyId).State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var hs = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, s.Events,
            [s.CompanionActivity, s.OwnerActivity, targetActor]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "cast-id", "companion-actor", "target",
            definition.ActivitySourceId, catalog.RulesetId, catalog.Fingerprint, "ranged", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Spell, 1, 0),
            14, null, NativeDefenseProfile.Normal, target.ArmorContributions);
        var damage = new NativeVerifiedDamageRequest("encounter", "spell-damage", definition.ActivitySourceId,
            "target", hp.OwnerId, hp.Revision, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, 6,
            ApplicableDamageReduction: [1], Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit,
            DamageGroups: [new("fire", [6])]);
        var hr = new NativeCombatHealthExecutionRequest(cp, magic.ScopeId, magic.Revision, conditions.Revision,
            grapples.Revision, Damage: new(damage, magic.ScopeId, magic.Revision, []));
        var mapping = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint, "encounter", "mapping", 1,
            new("companion-actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.standard", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                hp.OwnerId, hp.Revision));
        request = request with { TargetMapping = mapping, HealthReceiving = new(hs, hr) };
        Assert.Equal("invalid-input", Plan(request with { HealthReceiving = new(hs, hr with { Damage = hr.Damage! with {
            Damage = damage with { DamageGroups = [new("cold", [6])] } } }) }).Status);
        Assert.Equal("invalid-input", Plan(request with { HealthReceiving = new(hs, hr with { Damage = hr.Damage! with {
            Damage = damage with { Attack = attack with { FirstDie = 15 } } } }) }).Status);

        Assert.Equal("unauthorized", Plan(request with { EffectCast = cast with { CharacterLevel = 99 } }).Status);
        authority.AllowCooperationReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(request).Status);
        authority.AllowCooperationReceive = true;
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.NotNull(result.Casting!.CompletionHandoff);
        Assert.Equal(6, Assert.Single(Assert.Single(result.Effects!.Targets!).Outcomes).Amount);
        Assert.Equal(5, result.HealthExecution!.Mitigation!.FinalDamage);
        Assert.Equal(6, result.HealthExecution.Health!.CurrentHitPoints);
        Assert.Null(result.HealthExecution.Health.TemporaryHitPoints);
        Assert.Equal(10, hp.CurrentHitPoints);
        Assert.Contains("spell-damage", result.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("cast-id", result.Envelope.NewReceiptIds);
        Assert.All(result.Envelope.Revisions.Where(rev => rev.Domain == "activity"), rev =>
            Assert.Equal(rev.ExpectedRevision, rev.CandidateRevision));
        Assert.False(result.Casting.Committed);
        Assert.False(s.CompanionActivity.PrimaryActionAvailable);
        foreach (var id in result.Envelope!.NewReceiptIds) Assert.True(authority.Claims.Add(id));
        Assert.Equal("unauthorized", Plan(request).Status);
    }


    [Theory]
    [InlineData("monster.owl", "movement.fly", 60, "size.tiny")]
    [InlineData("monster.wolf", "movement.walk", 40, "size.medium")]
    public void AutonomousMovementUsesExistingSpatialReceivingWithoutOwnerPayment(string definitionId, string mode, int baseSpeed, string size)
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var ownerId = owner.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        var acquisitions = new NativeVerifiedRecipientAcquisitionProjection[] {
            new(owner, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 1,
                [NativeRecipientFeatureGrants.Read(catalog, access)!])
        };
        var entitlements = NativeCompanionRecipientBinding.Entitlements(owner,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, 4, acquisitions)!);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            definitionId, "individual.fixture", []);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = s with { Relationships = new(ownerId, 0, [
            new(ownerId, "bond", definitionId, "individual.fixture", NativeCompanionPersistence.Bonded,
                NativeCompanionDeployment.Deployed, [Assert.Single(entitlements).OccurrenceId])]),
            Facts = new(definitionId, Size: size), Entitlements = entitlements };
        s = Boundary(s, false, "owner-turn", false, authority);
        s = Boundary(s, true, "companion-turn", true, authority);
        var move = Pay(s.CompanionActivity, "movement-id", "movement", NativeCombatActivityKind.Move,
            NativeCombatPayment.None) with { MovementCost = 10, MovementLimit = baseSpeed };
        s = s with { Events = Open(s.Events, move, authority) };
        var cp = Checkpoint(s.Events, move);
        var scope = new NativeCombatTimedActivityScope(catalog.RulesetId, catalog.Fingerprint, "effects", 1, []);
        var speed = new NativeMovementSpeedRequest("encounter", "companion-actor", cp.EvidenceId!,
            mode, s.CompanionActivity.Revision, scope, baseSpeed, [], []);
        var timed = new NativeCombatTimedMovementRequest(scope, move, cp, baseSpeed,
            new(NativeCombatMovementCause.OwnMovementOrAction, cp.EvidenceId!, []), speed);
        var movement = new NativeMovementSpatialRequest("positions", 8, 0, 0, 0, size,
            timed, [new("segment", 10, 10, true, [])], true, [], [], []);
        var state = new NativeCompanionAutonomousMovementState(
            new(s, owner, 4, acquisitions, creature, 3, 1),
            new("encounter", 0, []), new("encounter", 0, []),
            new("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []), [s.OwnerActivity, s.CompanionActivity], 8);
        var request = new NativeCompanionAutonomousMovementRequest(Scope(s), 4, 3, mode, movement);
        NativeMovementSpatialPlan Plan(NativeCompanionAutonomousMovementRequest r)
        {
            var input = new NativeCompanionOwnerMovementInput(state.Mounted, state.Grapples, state.Conditions,
                state.Activities, state.PositionRevision, r);
            var loaded = Loaded(state.Current, input, NativeCompanionEncounterOperation.Movement,
                r.Movement.TimedMovement.Checkpoint.CommandId, r.Scope);
            return NativeCompanionEncounterReceiving.Movement(catalog, loaded.Scope, loaded.Owner, authority);
        }
        Assert.Equal("invalid-movement-evidence", Plan(request with { MovementModeId = "movement.swim" }).Status);
        Assert.Equal("invalid-movement-evidence", Plan(request with { Movement = movement with {
            TimedMovement = timed with { ApplicableSpeed = 99 } } }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedCreatureStateRevision = 2 }).Status);
        authority.AllowCooperationReceive = false;
        var refused = Plan(request);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        authority.AllowCooperationReceive = true;
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(10m, result.Movement!.Activity!.MovementSpent);
        Assert.Equal(s.CompanionActivity.PrimaryActionAvailable, result.Movement.Activity.PrimaryActionAvailable);
        Assert.Equal(s.CompanionActivity.Budget, result.Movement.Activity.Budget);
        Assert.Empty(s.Authorizations);
        Assert.Equal(s.OwnerActivity.Revision, Assert.Single(result.Envelope!.Revisions,
            r => r.Domain == "activity" && r.OwnerId == "owner-actor").CandidateRevision);
        foreach (var id in result.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(id));
        Assert.Equal("unauthorized", Plan(request).Status);
    }

    [Theory]
    [InlineData(NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeDelayInitiativeMode.Block)]
    public void OwnerLoadedCommandAndBoundaryUseCanonicalRosterAndAllReadDependencies(NativeDelayInitiativeMode mode)
    {
        var authority = new Authority();
        var character = Guid.NewGuid();
        var characterId = character.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        NativeVerifiedRecipientAcquisitionProjection[] acquisitions = [
            new(character, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 1,
                [NativeRecipientFeatureGrants.Read(catalog, access)!]) ];
        var canonical = NativeCompanionRecipientBinding.Entitlements(character,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, character, 4, acquisitions)!);
        var entitlement = Assert.Single(canonical);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", []);
        var s = Setup(NativeActionBudgetExperiment.Independent, mode, authority);
        s = WithSchedule(s with {
            Relationships = new(characterId, 0, [
                new(characterId, "bond", "monster.fixture", creature.OccurrenceId, NativeCompanionPersistence.Bonded,
                    NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            // Neither an arbitrary asserted profile nor fabricated entitlement
            // is used by the owner-loaded dispatch; the binder reconstructs both.
            Facts = new("monster.fixture"), Entitlements = []
        }, s.OwnerActivity.ActorId);
        NativeCompanionCooperativeSkillState Current() => new(s, character, 4, acquisitions, creature, 3, 0);
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
            { InvocationOccurrenceId = entitlement.OccurrenceId };
        var pay = Pay(s.OwnerActivity, "issue", "issue-source");
        s = s with { Events = Open(s.Events, pay, authority) };
        var issue = new NativeCompanionCommandIssueRequest(Scope(s), definition, "auth", pay,
            Checkpoint(s.Events, pay), RestrictedTargetId: "target");
        var issuedInput = Loaded(Current(), issue, NativeCompanionEncounterOperation.Issue, issue.Checkpoint.CommandId);
        authority.AllowReceive = false;
        Assert.Null(NativeCompanionEncounterReceiving.Issue(catalog, issuedInput.Scope, issuedInput.Owner, authority).Envelope);
        authority.AllowReceive = true;
        var issued = NativeCompanionEncounterReceiving.Issue(catalog, issuedInput.Scope, issuedInput.Owner, authority);
        Assert.Equal("ready-for-owner-commit", issued.Status);
        Assert.Contains(issued.Envelope!.Revisions, rev => rev.Domain == "character" && rev.ExpectedRevision == 4);
        Assert.Contains(issued.Envelope.Revisions, rev => rev.Domain == "creature-state" &&
            rev.OwnerId == creature.OccurrenceId && rev.ExpectedRevision == 3 && rev.CandidateRevision == 3);
        s = Apply(s, issued, authority);
        s = s with { Events = Close(s.Events, authority) };

        void ReceiveBoundary(bool companion, string turn, bool start)
        {
            var id = companion ? s.CompanionActivity.ActorId : s.OwnerActivity.ActorId;
            s = WithSchedule(s, id);
            var input = BoundaryInput(s, companion, turn, start);
            var loaded = Loaded(Current(), new NativeCompanionOwnerBoundaryInput(input.Actor, input.Request),
                NativeCompanionEncounterOperation.Boundary, input.Request.Boundary.Boundary.EventId);
            authority.AllowBoundaryReceive = false;
            Assert.Null(NativeCompanionEncounterReceiving.Boundary(catalog, loaded.Scope, loaded.Owner, authority).Envelope);
            authority.AllowBoundaryReceive = true;
            var plan = NativeCompanionEncounterReceiving.Boundary(catalog, loaded.Scope, loaded.Owner, authority);
            Assert.Equal("ready-for-owner-commit", plan.Status);
            Assert.Contains(plan.Envelope!.Revisions, rev => rev.Domain == "character" && rev.ExpectedRevision == 4);
            foreach (var receipt in plan.Envelope.NewReceiptIds) Assert.True(authority.Claims.Add(receipt));
            var next = plan.Boundary!.Boundary!.Activity!;
            s = WithSchedule(s with { Relationships = plan.Relationships!, Authorizations = plan.Authorizations!,
                OwnerActivity = companion ? s.OwnerActivity : next,
                CompanionActivity = companion ? next : s.CompanionActivity,
                ScheduleRevision = s.ScheduleRevision + 1 }, id);
        }
        if (mode == NativeDelayInitiativeMode.Standard) ReceiveBoundary(false, "owner-turn", false);
        ReceiveBoundary(true, "companion-turn", true);
        var use = PrepareUse(s, definition, authority);
        s = use.State;
        var usedInput = Loaded(Current(), use.Request, NativeCompanionEncounterOperation.Use, use.Request.Checkpoint.CommandId);
        var used = NativeCompanionEncounterReceiving.Use(catalog, usedInput.Scope, usedInput.Owner, authority);
        Assert.Equal("ready-for-owner-commit", used.Status);
        Assert.True(Assert.Single(used.Authorizations!).Consumed);
        Assert.False(used.CompanionActivity!.PrimaryActionAvailable);
        Assert.Contains(used.Envelope!.Revisions, rev => rev.Domain == "creature-state" && rev.ExpectedRevision == 3);
        s = Apply(s, used, authority);
        Assert.Null(NativeCompanionEncounterReceiving.Use(catalog, usedInput.Scope, usedInput.Owner, authority).Envelope);
    }

    [Fact]
    public void OwnerLoadedCommandReceivesExactAdvancementAttackCapacityAndExternalDependencies()
    {
        var authority = new Authority();
        var owner = Guid.NewGuid();
        var character = Guid.NewGuid();
        var characterId = character.ToString("D");
        var access = new NativeFeatureAcquisitionIdentity("class-feature.fixture.access", "class.fixture",
            "class-occurrence", 1, NativeAutomaticClassAcquisition.DecisionId, 1);
        NativeVerifiedRecipientAcquisitionProjection[] acquisitions = [
            new(character, 4, catalog.RulesetId, catalog.Fingerprint, "class.fixture", "class-occurrence", 1,
                [NativeRecipientFeatureGrants.Read(catalog, access)!]) ];
        var canonical = NativeCompanionRecipientBinding.Entitlements(character,
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, character, 4, acquisitions)!);
        var entitlement = Assert.Single(canonical);
        var creature = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.fixture", "individual.fixture", []);
        var advancementScope = new NativeCreatureFoundationScope(owner, catalog.RulesetId, catalog.Fingerprint,
            creature.DefinitionId, creature.OccurrenceId, 3);
        const string id = "creature-advancement.fixture-attack-capacity";
        var advancement = new NativeCreatureAdvancementEvidence(advancementScope, NativeCreatureFoundationEstablishment.Ordinary,
            creature, [new(id, "attack-binding", Milestone: new(id, "party", 12, 1))], []);
        var s = Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority);
        s = WithSchedule(s with {
            Relationships = new(characterId, 0, [
                new(characterId, "bond", creature.DefinitionId, creature.OccurrenceId, NativeCompanionPersistence.Bonded,
                    NativeCompanionDeployment.Deployed, [entitlement.OccurrenceId])]),
            Facts = new(creature.DefinitionId), Entitlements = canonical
        }, s.OwnerActivity.ActorId);
        NativeCompanionCooperativeSkillState Current() => new(s, character, 4, acquisitions, creature, 3, 0,
            Advancement: advancement);
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, false) with
        { InvocationOccurrenceId = entitlement.OccurrenceId, ActivityKind = NativeCombatActivityKind.BeginAttackAction };
        s = Issue(s, definition, authority);
        var prepared = PrepareUse(s, definition, authority);
        s = prepared.State;
        var bound = NativeCompanionCooperativeBinding.ProjectTarget(catalog, Current(), "bond");
        Assert.Equal("partial", bound.Status);
        var effective = bound.Creature!;
        var grant = Assert.Single(effective.AdvancementAttackCapacity!);
        var external = Assert.Single(NativeCreatureSynchronization.Dependencies(catalog, [advancement])!).ReadRevision;
        var individual = new NativeCombatExecutionRevision("creature-state", creature.OccurrenceId, 3, 3);
        authority.AttackCapacityBasis = new(s.CompanionActivity.ActorId, effective, 3, [individual, external]);
        var activity = prepared.Request.Use.Activity with { Kind = NativeCombatActivityKind.BeginAttackAction };
        var command = prepared.Request with { Use = prepared.Request.Use with { Activity = activity } };
        NativeCompanionCommandExecutionPlan Plan(NativeCompanionCommandExecutionRequest request)
        {
            var loaded = Loaded(Current(), request, NativeCompanionEncounterOperation.Use, request.Checkpoint.CommandId);
            var selector = loaded.Scope with { OwnerId = owner };
            loaded.Owner.Evidence = loaded.Owner.Evidence! with { Scope = selector };
            return NativeCompanionEncounterReceiving.Use(catalog, selector, loaded.Owner, authority);
        }
        // The canonical roster rejects omission before the ordinary owner
        // is allowed to approve a capacity set for another revision.
        Assert.Equal("creature-attack-capacity-unresolved", Plan(command).Status);
        var exact = command with { Use = command.Use with { Activity = activity with { AttackCapacityGrants = [grant] } } };
        authority.AttackCapacityBasis = null;
        Assert.Equal("unauthorized", Plan(exact).Status);
        authority.AttackCapacityBasis = new(s.CompanionActivity.ActorId, effective, 3, [individual, external with
            { ExpectedRevision = 11, CandidateRevision = 11 }]);
        Assert.Equal("stale-revision", Plan(exact).Status);
        authority.AttackCapacityBasis = new(s.CompanionActivity.ActorId, effective, 3, [individual, external]);
        authority.AllowCapacity = false;
        Assert.Equal("owner-transaction-unavailable", Plan(exact).Status);
        authority.AllowCapacity = true;
        authority.AllowReceive = false;
        Assert.Equal("owner-transaction-unavailable", Plan(exact).Status);
        authority.AllowReceive = true;
        var result = Plan(exact);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        Assert.Equal(2, Assert.Single(result.CompanionActivity!.AttackSequences).Remaining);
        Assert.False(result.CompanionActivity.PrimaryActionAvailable);
        Assert.True(result.CompanionActivity.Budget.BonusActionAvailable);
        Assert.Equal(individual, Assert.Single(result.Envelope!.Revisions, r => r.Domain == "creature-state"));
        Assert.Equal(external, Assert.Single(result.Envelope.Revisions, r => r.Domain == "creature-progression"));
        Assert.True(Assert.Single(result.Authorizations!).Consumed);
        Assert.True(s.CompanionActivity.PrimaryActionAvailable);
        Assert.Empty(s.CompanionActivity.AttackSequences);
    }

    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
}
