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
