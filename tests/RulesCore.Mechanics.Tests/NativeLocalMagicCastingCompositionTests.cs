using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeLocalMagicCastingCompositionTests
{
    // Isolated synthetic class and spell reference fixture. Does not approve
    // any production class, source list, candidate effect, or authority.
    [Fact]
    public void AcquiredSpellStagesPaymentAndEffectTogetherAndFailsClosed()
    {
        var root = Path.Combine(Path.GetTempPath(), "native-magic-composition-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"), """
                {"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,
                 "nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}
                """);
            File.WriteAllText(Path.Combine(native, "fixture.json"), """
                [
                  {"id":"class.fixture","name":"Fixture","kind":"class",
                   "definition":{"standardCastingContribution":"full",
                     "spellcasting":{"ability":"charisma","knowledge":"known","repertoire":"explicit",
                       "methods":["component"],"spellIds":["spell.false-life"]},
                     "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[],
                       "spellSlotsBySpellLevel":[2],"maximumSpellAccessLevel":1,
                       "ordinaryCantripsKnown":0,"ordinarySpellsKnown":1,
                       "spellAcquisition":{"acquireSpells":1}}]}},
                  {"id":"spell.false-life","name":"Fixture False Life","kind":"spell","level":1,
                   "source":{"release":"srd-5.2.1","pages":[129]},
                   "components":{"v":true},"time":[{"number":1,"unit":"action"}]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var character = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string, int> {
                    ["strength"] = 10, ["dexterity"] = 10, ["constitution"] = 10,
                    ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 16
                }, [new("class.fixture", 1, "occurrence")],
                CurrentResources: new Dictionary<string, int> { ["resource.spell-points"] = 4 });
            var a = new FixtureAuthority();
            var before = new NativeSpellAcquisitionContext("owner", 7, character,
                new([], [], []), "caster");
            var opportunity = Assert.Single(NativeSpellAcquisition.ResolveAccess(catalog, before, a).Opportunities);
            var acquisition = NativeSpellAcquisition.Resolve(catalog, before,
                new("learn", 7, opportunity.Id, "occurrence", NativeSpellAcquisitionOperation.Acquire,
                    "spell.false-life"), a);
            Assert.Equal("resolved", acquisition.Status);
            var current = before with { Revision = 8, State = acquisition.Next!,
                Character = character with { LearnedSpellSelections = acquisition.NextDecisions } };
            var grant = Assert.Single(NativeSpellAcquisition.ResolveAccess(catalog, current, a).Entitlements).Grant!;
            var identity = new NativeCastingIdentity("caster", "cast", catalog.RulesetId,
                catalog.Fingerprint, grant.GrantId, "occurrence", "spell.false-life", "base",
                NativeCastingMethod.Component, 1, 0, "caster", null, NativeCastingPaymentRoute.Ordinary);
            var initiate = new NativeCastingRequest(identity, 8, NativeCastingPhase.Initiate);
            var ordinary = NativeCharacterOrdinaryCasting.Project(catalog, current.Character,
                NativeOrdinaryCastingProfile.SpellPoints, 0).Ordinary!;
            NativeCastingEvidence Evidence(NativeCastingRequest request, NativeCastingEvent? prior = null) =>
                new(request, request.ExpectedRevision, grant,
                    new(Action: NativeCastingGate.Allowed, ConditionsAndOtherRequirements: NativeCastingGate.Allowed,
                        Target: NativeCastingGate.Allowed, TierAndPaymentRoute: NativeCastingGate.Allowed,
                        VocalCapability: NativeCastingGate.Allowed, Completion: NativeCastingGate.Allowed,
                        EffectHandoff: NativeCastingGate.Allowed),
                    prior, "action", "payment", ordinary,
                    ActionBudget: new("action", "caster", "cast", null, request.ExpectedRevision, "action", 1),
                    ConditionIds: []);
            var begun = NativeLocalMagicCastingComposition.Resolve(catalog, current, initiate,
                a, new CastingAuthority(Evidence(initiate)));
            Assert.Equal("resolved", begun.Status);
            Assert.Null(begun.Casting!.CompletionPayment);
            Assert.Null(begun.Effect);
            var preview = NativeLocalMagicCastingComposition.PreviewLocalImmediateRoll(catalog, current,
                begun.Casting.Context!, "effect.false-life.srd52.v1");
            Assert.NotNull(preview);
            Assert.Equal(2, preview.DiceCount);
            Assert.Equal(4, preview.Faces);
            Assert.True(preview.TemporaryHitPoints);
            Assert.Null(NativeLocalMagicCastingComposition.PreviewLocalImmediateRoll(catalog, current,
                begun.Casting.Context!, "effect.bless.srd52.v1"));
            Assert.Null(NativeLocalMagicCastingComposition.PreviewLocalImmediateRoll(catalog, current,
                begun.Casting.Context!, "effect.cure-wounds.srd52.v1"));
            var complete = new NativeCastingRequest(identity, 9, NativeCastingPhase.Complete);
            current = current with { Revision = 9 };
            var b = new CastingAuthority(Evidence(complete, begun.Casting.NextEvent));
            var target = new NativeMagicTarget("caster", NativeMagicTargetKind.Self,
                new("caster", 9, 20, 8, null, false, false, []),
                false, null, [], null, null, null, NativeMagicResistance.None,
                new Dictionary<string, IReadOnlyList<int>> { ["temporary-hp"] = [2, 3] });
            var effect = new NativeLocalMagicEffectEvidence("effect.false-life.srd52.v1", 5, 13, target);
            var resolved = NativeLocalMagicCastingComposition.Resolve(catalog, current, complete, a, b, effect, a, a);
            Assert.Equal("resolved", resolved.Status);
            Assert.Equal("learn", resolved.AcquisitionEventId);
            Assert.Equal(2, Assert.Single(resolved.Casting!.CompletionPayment!.Mutations).Next);
            Assert.Equal(9, Assert.Single(Assert.Single(resolved.Effect!.Targets!).Outcomes)
                .HealthResult!.State!.TemporaryHitPoints!.Remaining);
            Assert.False(resolved.Committed);
            Assert.Equal(4, character.CurrentResources!["resource.spell-points"]);
            var rejected = NativeLocalMagicCastingComposition.Resolve(catalog, current, complete,
                a, b, effect, new FixtureAuthority(false), a);
            Assert.Null(rejected.Casting);
            Assert.Null(rejected.Effect);
            var unlearned = current with { State = new([], [], []) };
            Assert.Null(NativeLocalMagicCastingComposition.Resolve(catalog, unlearned, complete,
                a, b, effect, a, a).Casting);
            Assert.Null(NativeLocalMagicCastingComposition.Resolve(catalog, current, complete,
                a, b, effect with { Target = target with { TargetId = "other" } }, a, a).Casting);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void AcquiredTemporaryTraitStagesPaidCompletionAndExistingMagicLifecycleAtomically()
    {
        var root = Path.Combine(Path.GetTempPath(), "native-magic-composition-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"), """
                {"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,
                 "nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}
                """);
            File.WriteAllText(Path.Combine(native, "fixture.json"), """
                [
                  {"id":"class.fixture","name":"Fixture","kind":"class",
                   "definition":{"standardCastingContribution":"full",
                     "spellcasting":{"ability":"charisma","knowledge":"known","repertoire":"explicit",
                       "methods":["component"],"spellIds":["spell.fixture-ward"]},
                     "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[],
                       "spellSlotsBySpellLevel":[2],"maximumSpellAccessLevel":1,
                       "ordinaryCantripsKnown":0,"ordinarySpellsKnown":1,
                       "spellAcquisition":{"acquireSpells":1}}]}},
                  {"id":"spell.fixture-ward","name":"Fixture Ward","kind":"spell","level":1,
                   "source":{"release":"native-fixture","pages":[1]},
                   "components":{"v":true},"time":[{"number":1,"unit":"action"}],
                   "range":{"type":"point","distance":{"type":"self"}},
                   "duration":[{"type":"timed","duration":{"type":"minute","amount":1},"concentration":true}],
                   "nativeTraitDelivery":{"definitionId":"effect.fixture-ward.native.v1"},
                   "traitGrants":[{"traitId":"trait.fixture-ward"}]},
                  {"id":"trait.fixture-ward","name":"Fixture Ward Defense","kind":"trait",
                   "trait":{"id":"fixture-ward","damageDefense":{"damageTypeId":"acid","kind":"resistance","amount":50}}}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var character = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                new Dictionary<string, int> {
                    ["strength"] = 10, ["dexterity"] = 10, ["constitution"] = 10,
                    ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 16
                }, [new("class.fixture", 1, "occurrence")],
                CurrentResources: new Dictionary<string, int> { ["resource.spell-points"] = 4 });
            var a = new FixtureAuthority();
            var before = new NativeSpellAcquisitionContext("owner", 7, character,
                new([], [], []), "caster");
            var opportunity = Assert.Single(NativeSpellAcquisition.ResolveAccess(catalog, before, a).Opportunities);
            var acquisition = NativeSpellAcquisition.Resolve(catalog, before,
                new("learn", 7, opportunity.Id, "occurrence", NativeSpellAcquisitionOperation.Acquire,
                    "spell.fixture-ward"), a);
            Assert.Equal("resolved", acquisition.Status);
            var current = before with { Revision = 8, State = acquisition.Next!,
                Character = character with { LearnedSpellSelections = acquisition.NextDecisions } };
            var grant = Assert.Single(NativeSpellAcquisition.ResolveAccess(catalog, current, a).Entitlements).Grant!;
            var identity = new NativeCastingIdentity("caster", "cast", catalog.RulesetId,
                catalog.Fingerprint, grant.GrantId, "occurrence", "spell.fixture-ward", "base",
                NativeCastingMethod.Component, 1, 0, "caster", null, NativeCastingPaymentRoute.Ordinary);
            var initiate = new NativeCastingRequest(identity, 8, NativeCastingPhase.Initiate);
            var ordinary = NativeCharacterOrdinaryCasting.Project(catalog, current.Character,
                NativeOrdinaryCastingProfile.SpellPoints, 0).Ordinary!;
            NativeCastingEvidence Evidence(NativeCastingRequest request, NativeCastingEvent? prior = null) =>
                new(request, request.ExpectedRevision, grant,
                    new(Action: NativeCastingGate.Allowed, ConditionsAndOtherRequirements: NativeCastingGate.Allowed,
                        Target: NativeCastingGate.Allowed, TierAndPaymentRoute: NativeCastingGate.Allowed,
                        VocalCapability: NativeCastingGate.Allowed, Completion: NativeCastingGate.Allowed,
                        EffectHandoff: NativeCastingGate.Allowed),
                    prior, "action", "payment", ordinary,
                    ActionBudget: new("action", "caster", "cast", null, request.ExpectedRevision, "action", 1),
                    ConditionIds: []);
            var begun = NativeLocalMagicCastingComposition.Resolve(catalog, current, initiate,
                a, new CastingAuthority(Evidence(initiate)));
            Assert.Equal("resolved", begun.Status);
            Assert.Null(begun.Casting!.CompletionPayment);
            Assert.Null(begun.Effect);
            Assert.Null(NativeLocalMagicCastingComposition.PreviewLocalImmediateRoll(catalog, current,
                begun.Casting.Context!, "effect.fixture-ward.native.v1"));
            var complete = new NativeCastingRequest(identity, 9, NativeCastingPhase.Complete);
            current = current with { Revision = 9 };
            var b = new CastingAuthority(Evidence(complete, begun.Casting.NextEvent));
            var target = new NativeMagicTarget("caster", NativeMagicTargetKind.Self,
                new("caster", 9, 20, 18, null, false, false, []),
                false, null, [], null, null, null, NativeMagicResistance.None,
                new Dictionary<string, IReadOnlyList<int>>());
            var effect = new NativeLocalMagicEffectEvidence("effect.fixture-ward.native.v1", 5, 13, target);
            var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "caster", 3, 10, [], [], []);
            var active = new NativeMagicEffectOccurrence("ward", "trait.fixture-ward", identity.SpellId,
                identity.OccurrenceId, "establish", "caster", ["caster"], 1, 1, NativeMagicEffectPhase.Active,
                10, 130, [new("concentration", NativeMagicMaintenanceKind.Concentration, "caster", "policy")],
                null, null, []);
            var establishment = new NativeMagicLifecycleEvent("establish", 3,
                NativeMagicLifecycleEventKind.Establish, 10, "caster", "policy", Establishment: active,
                Coexistence: NativeMagicCoexistence.Independent, EvidenceId: identity.EventId);
            var basis = new NativeLocalMagicTraitDeliveryBasis(magic, establishment, 2,
                [new("magic", "caster", 3, 3)]);
            var owner = new TraitDeliveryAuthority { Current = basis, Retained = magic };
            NativeLocalMagicCastPlan Resolve(NativeLocalMagicEffectEvidence? e = null,
                INativeMagicEffectAuthority? authority = null) =>
                NativeLocalMagicCastingComposition.Resolve(catalog, current, complete,
                    a, b, e ?? effect, authority ?? owner, a);
            void Rejected(NativeLocalMagicCastPlan result)
            {
                Assert.NotEqual("resolved", result.Status);
                Assert.Null(result.Casting);
                Assert.Null(result.Effect);
                Assert.Null(result.Magic);
            }
            Rejected(Resolve(authority: a)); // no complete effect receiving owner
            owner.Current = null;
            Rejected(Resolve());
            owner.Current = basis with { ReadRevisions = [] };
            Rejected(Resolve());
            owner.Current = basis with { Establishment = establishment with
                { Establishment = active with { ExpiresAt = 131 } } };
            Rejected(Resolve());
            owner.Current = basis with { Establishment = establishment with
                { Establishment = active with { Maintenance = [] } } };
            Rejected(Resolve());
            owner.Current = basis with { Establishment = establishment with
                { Establishment = active with { EffectId = "trait.unrelated" } } };
            Rejected(Resolve());
            owner.Current = basis with { Establishment = establishment with { EvidenceId = "other-cast" } };
            Rejected(Resolve());
            owner.Current = basis;
            Rejected(Resolve(effect with { DefinitionId = "effect.unknown" }));
            owner.AllowCommit = false;
            var denied = Resolve();
            Assert.Equal("owner-transaction-unavailable", denied.Status);
            Rejected(denied);
            owner.AllowCommit = true;
            var resolved = Resolve();
            Assert.True(resolved.Status == "resolved", resolved.Status + ": " + resolved.Reason);
            Assert.Equal("learn", resolved.AcquisitionEventId);
            Assert.Equal(2, Assert.Single(resolved.Casting!.CompletionPayment!.Mutations).Next);
            var persistent = Assert.Single(resolved.Effect!.Persistent!);
            Assert.Equal(60, persistent.DurationSeconds);
            Assert.True(persistent.Concentration);
            Assert.Equal("trait.fixture-ward", Assert.Single(persistent.Components).PropertyId);
            Assert.Empty(Assert.Single(resolved.Effect.Targets!).Outcomes);
            Assert.False(resolved.Committed);
            Assert.Equal(4, character.CurrentResources!["resource.spell-points"]);
            Assert.Equal(4, resolved.Magic!.Revision);
            Assert.Equal(active, Assert.Single(resolved.Magic.Occurrences));
            Assert.Equal(establishment.EventId, Assert.Single(resolved.Magic.Receipts).EventId);
            Assert.Equal(3, Assert.Single(resolved.ReadRevisions!).ExpectedRevision);
            // This fixture applies the exact candidate, not a second
            // payment, duplicate spell cast or permanent trait grant.
            Assert.Empty(owner.Retained!.Occurrences);
            owner.Retained = resolved.Magic;
            owner.Current = basis with { Magic = resolved.Magic, ReadRevisions = [new("magic", "caster", 4, 4)],
                Establishment = establishment with { ExpectedRevision = 4 } };
            Rejected(Resolve());
            var damage = new NativeVerifiedDamageRequest("encounter", "damage", "weapon", "caster",
                target.Health!.OwnerId, target.Health.Revision, catalog.RulesetId, catalog.Fingerprint,
                NativeDamageOriginKind.Other, 8, DamageGroups: [new("acid", [8])]);
            owner.DamageRead = new(damage, target.Health, owner.Retained!,
                [new("magic", "caster", 4, 4)]);
            var hit = NativeVerifiedCombatDamage.Plan(catalog, target.Health, damage, owner);
            Assert.True(hit.Status == "resolved", hit.Status + ": " + hit.Reason);
            Assert.Equal(4, hit.Mitigation!.FinalDamage);
            Assert.Equal(14, hit.Health!.State!.CurrentHitPoints);
            Assert.Equal(4, Assert.Single(hit.DefenseReadRevisions!).ExpectedRevision);
            var modifier = NativeOngoingMagicModifiers.Evaluate(catalog, owner.Retained!, [],
                new("attack-roll", 4, "caster", "attack-roll"), owner);
            Assert.Equal("resolved", modifier.Status);
            Assert.Equal(0, modifier.Addition);
            // The exact retained C plan is also valid; keeping the complete
            // casting payload must not make unrelated rolls unresolved.
            var binding = new NativeMagicPersistentBinding(active.Id, grant.GrantId,
                identity.SpellId, "native-fixture", 1, "base", persistent);
            foreach (var property in new[] { "attack-roll", "saving-throw", "ability-check" })
            {
                var withBinding = NativeOngoingMagicModifiers.Evaluate(catalog, owner.Retained!, [binding],
                    new("bound-roll", 4, "caster", property), owner);
                Assert.Equal("resolved", withBinding.Status);
                Assert.Equal(0, withBinding.Addition);
            }
            foreach (var invalid in new[] {
                binding with { SourcePage = 2 },
                binding with { SourceId = "spell.unrelated" },
                binding with { FormId = "other" },
                binding with { Plan = persistent with { DefinitionId = "effect.unknown" } },
                binding with { Plan = persistent with { TargetId = "other" } },
                binding with { Plan = persistent with { ActualTier = 2 } },
                binding with { Plan = persistent with { DurationSeconds = 61 } },
                binding with { Plan = persistent with { Concentration = false } },
                binding with { Plan = persistent with { Components = [] } },
                binding with { Plan = persistent with { Components = [
                    persistent.Components[0] with { PropertyId = "trait.unrelated" }] } }
            })
                Assert.Equal("unresolved", NativeOngoingMagicModifiers.Evaluate(catalog, owner.Retained!, [invalid],
                    new("bound-roll", 4, "caster", "saving-throw"), owner).Status);
            var expired = NativeMagicalPersistence.Plan(owner.Retained!, new("expire", 4,
                NativeMagicLifecycleEventKind.AdvanceTime, 130, "caster", "policy", EvidenceId: "clock"), owner);
            Assert.Equal("resolved", expired.Status);
            owner.Retained = expired.Snapshot;
            owner.DamageRead = new(damage, target.Health, owner.Retained!, [new("magic", "caster", 5, 5)]);
            Assert.Equal(8, NativeVerifiedCombatDamage.Plan(catalog, target.Health, damage, owner).Mitigation!.FinalDamage);

        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class TraitDeliveryAuthority : INativeLocalMagicTraitDeliveryAuthority,
        INativeMagicTraitDamageAuthority, INativeOngoingMagicModifierAuthority, INativeHealthAuthority
    {
        internal NativeLocalMagicTraitDeliveryBasis? Current;
        internal NativeMagicLifecycleSnapshot? Retained;
        internal NativeMagicTraitDamageRead? DamageRead;
        internal bool AllowCommit = true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicLifecycleEvent command) => snapshot == Retained;
        public NativeLocalMagicTraitDeliveryBasis? LoadLocalTraitDelivery(NativeCatalogSnapshot catalog,
            NativeSpellAcquisitionContext acquisition, NativeCastingRequest request, NativeMagicPersistentPlan effect) =>
            Current?.Magic == Retained ? Current : null;
        public bool CanReceiveLocalTraitDeliveryAtomically(NativeCatalogSnapshot catalog,
            NativeSpellAcquisitionContext acquisition, NativeCastingRequest request,
            NativeLocalMagicTraitDeliveryBasis basis, NativeLocalMagicCastPlan candidate) => AllowCommit && basis.Magic == Retained;
        public bool RequiresMagicTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => true;
        public NativeMagicTraitDamageRead? LoadMagicTraitDamage(NativeCatalogSnapshot catalog,
            NativeHealthState health, NativeVerifiedDamageRequest request) => DamageRead?.Magic == Retained ? DamageRead : null;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health, NativeVerifiedDamageRequest request) => true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => true;
        public bool Authorizes(NativeHealthState health, NativeHealthCommand command) => true;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, IReadOnlyList<NativeMagicPersistentBinding> bindings,
            NativeMagicModifierCommand command) => snapshot == Retained;
        public bool ApprovesDefinition(NativeMagicDefinition definition, string propertyId) => false;
    }


    private sealed class CastingAuthority(NativeCastingEvidence evidence) : INativeCastingAuthority
    {
        public NativeCastingEvidence? Load(NativeCastingRequest request) => request == evidence.Request ? evidence : null;
    }
    private sealed class FixtureAuthority(bool allow = true) : INativeSpellAcquisitionAuthority,
        INativeMagicEffectAuthority, INativeHealthAuthority
    {
        public bool AuthorizesState(NativeSpellAcquisitionContext context) => allow;
        public bool AuthorizesOperation(NativeSpellAcquisitionContext context,
            NativeSpellAcquisitionCommand command) => allow;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) => allow;
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) => allow;
    }
}
