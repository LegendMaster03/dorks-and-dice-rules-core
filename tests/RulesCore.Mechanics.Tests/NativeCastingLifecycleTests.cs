using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;
using static RulesCore.Mechanics.NativeCastingGate;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCastingLifecycleTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "native-casting-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot catalog;

    public NativeCastingLifecycleTests()
    {
        var package = Path.Combine(root, "first-party-001");
        var native = Path.Combine(package, "native");
        Directory.CreateDirectory(native);
        File.WriteAllText(Path.Combine(package, "manifest.json"), """
            {"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,
             "nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}
            """);
        File.WriteAllText(Path.Combine(native, "casting-fixtures.json"), """
            [
              {"id":"class.fixture","name":"Fixture","kind":"class","definition":{}},
              {"id":"spell.gesture","name":"Gesture","kind":"spell","level":1,
               "components":{"v":true,"s":true},"time":[{"number":1,"unit":"action"}]},
              {"id":"spell.material","name":"Material","kind":"spell","level":1,
               "components":{"v":true,"s":true,"m":"chalk"},"time":[{"number":1,"unit":"action"}]},
              {"id":"spell.costly","name":"Costly","kind":"spell","level":1,
               "components":{"m":{"text":"diamond","cost":30000,"consume":true}},"time":[{"number":1,"unit":"action"}]},
              {"id":"spell.reaction","name":"Reaction","kind":"spell","level":1,
               "components":{"s":true},"time":[{"number":1,"unit":"reaction"},{"number":1,"unit":"action"}]},
              {"id":"spell.long","name":"Long","kind":"spell","level":1,
               "components":{"v":true},"time":[{"number":1,"unit":"minute"}]},
              {"id":"spell.cantrip","name":"Cantrip","kind":"spell","level":0,
               "components":{"s":true},"time":[{"number":1,"unit":"action"}]},
              {"id":"condition.fixture-deaf","name":"Deaf","kind":"condition","effects":[{"type":"sense","sense":"hearing","availability":"none"}]},
              {"id":"condition.fixture-dazed","name":"Dazed","kind":"condition","effects":[{"type":"action-restriction","cannotTake":["action","bonus-action","reaction"]}]},
              {"id":"condition.fixture-held","name":"Held","kind":"condition","effects":[{"type":"speech","availability":"none"},{"type":"action-restriction","prohibited":["physical-action"]}]},
              {"id":"condition.fixture-pinned","name":"Pinned","kind":"condition","effects":[{"type":"spellcasting-restriction","runtimeMapping":"pending"}]}
            ]
            """);
        catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private NativeCastingRequest Request(string spell = "spell.gesture",
        NativeCastingMethod method = NativeCastingMethod.Component, int tier = 1,
        NativeCastingPhase phase = NativeCastingPhase.Preflight) =>
        new(new("caster", "event", catalog.RulesetId, catalog.Fingerprint, "grant", "occurrence",
            spell, "base", method, tier, 0, "target", "encounter",
            tier == 0 ? NativeCastingPaymentRoute.AtWill : NativeCastingPaymentRoute.Ordinary), 7, phase);

    private NativeCastingEvidence Evidence(NativeCastingRequest request,
        NativeOrdinaryCastingProfile profile = NativeOrdinaryCastingProfile.SpellPoints, bool empty = false)
    {
        // Synthetic authority fixture; no production class or entitlement is promoted.
        var saved = profile == NativeOrdinaryCastingProfile.SpellPoints
            ? new Dictionary<string, int> { ["resource.spell-points"] = empty ? 0 : 27 }
            : new Dictionary<string, int> { ["resource.spell-slot.1"] = empty ? 0 : 4,
                ["resource.spell-slot.2"] = empty ? 0 : 3, ["resource.spell-slot.3"] = empty ? 0 : 2 };
        var ordinary = NativeOrdinaryCastingResourceProjection.Project(5, profile, saved,
            profile == NativeOrdinaryCastingProfile.SpellPoints ? 0 : null);
        var grant = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
            "grant", "class.fixture", "occurrence", 1, "charisma",
            [request.Identity.SpellId], [NativeCastingMethod.Component, NativeCastingMethod.Vocal,
                NativeCastingMethod.Inscribed, NativeCastingMethod.Material]);
        return new(request, request.ExpectedRevision, grant,
            new(Action: Allowed, ConditionsAndOtherRequirements: Allowed, Target: Allowed,
                TierAndPaymentRoute: Allowed, VocalCapability: Allowed, GestureCapability: Allowed,
                VocalPerformance: Allowed, Inscription: Allowed, MediumParticipation: Allowed,
                Material: new(NativeCastingMaterialMode.Direct, NativeCastingMaterialClass.Replaceable,
                    Allowed, Allowed, InventoryOccurrenceIds: ["diamond"]), Completion: Allowed, Interruption: Allowed,
                EffectHandoff: Allowed, AdjustmentAndCosts: Allowed),
            null, "action-claim", request.Identity.ActualTier == 0 ? null : "payment-claim", ordinary,
            ActionBudget: new("action-claim", "caster", "event", "encounter", 1,
                request.Identity.SpellId == "spell.reaction" && request.Identity.TimingIndex == 0 ? "reaction" : "action", 1),
            Physical: new("hand", "hand", "pen", "surface", "medium"),
            ConditionIds: [], Inventory: [new("diamond", null, 2, true, false, false)]);
    }

    private NativeCastingTransition Resolve(NativeCastingRequest request, NativeCastingEvidence? evidence)
        => NativeCastingLifecycle.Resolve(catalog, request, new Authority(evidence));

    [Theory]
    [InlineData(NativeCastingMethod.Component, "spell.gesture")]
    [InlineData(NativeCastingMethod.Vocal, "spell.gesture")]
    [InlineData(NativeCastingMethod.Inscribed, "spell.gesture")]
    [InlineData(NativeCastingMethod.Material, "spell.material")]
    public void DirectMethodsAreIndependentlyQualified(NativeCastingMethod method, string spell)
    {
        var request = Request(spell, method);
        var result = Resolve(request, Evidence(request));
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.NextEvent);
        Assert.Null(result.CompletionPayment);
        Assert.Null(result.CompletionHandoff);
        Assert.False(result.Committed);
    }

    [Fact]
    public void IntrinsicGatePrecedesAuthorizedChangesAndSelectedTimingMatters()
    {
        var request = Request("spell.material", NativeCastingMethod.Vocal);
        var e = Evidence(request);
        Assert.Equal("intrinsic-method-incompatible", Resolve(request,
            e with { Adjustment = new("subtle", WaiveMaterial: true) }).Reason);
        request = Request("spell.gesture", NativeCastingMethod.Material);
        Assert.Equal("intrinsic-method-incompatible", Resolve(request, Evidence(request)).Reason);
        request = Request("spell.reaction", NativeCastingMethod.Inscribed);
        Assert.Equal("inscription-time-incompatible", Resolve(request, Evidence(request)).Reason);
        request = request with { Identity = request.Identity with { TimingIndex = 1 } };
        Assert.Equal("resolved", Resolve(request, Evidence(request)).Status);
        request = Request("spell.long");
        Assert.Equal("extended-casting-not-supported", Resolve(request, Evidence(request)).Reason);
    }

    [Fact]
    public void MissingCapabilitiesAndAuthorizationFailClosed()
    {
        var request = Request();
        var e = Evidence(request);
        var cases = new (NativeCastingQualification Qualification, string Reason)[]
        {
            (e.Qualification with { Action = Denied }, "action-denied"),
            (e.Qualification with { Target = Denied }, "target-denied"),
            (e.Qualification with { VocalCapability = Denied }, "vocal-capability-denied"),
            (e.Qualification with { GestureCapability = Unknown }, "gesture-capability-unresolved"),
            (e.Qualification with { ConditionsAndOtherRequirements = Denied }, "conditions-other-requirements-denied"),
            (e.Qualification with { EffectHandoff = Unknown }, "effect-handoff-unresolved"),
            (e.Qualification with { TierAndPaymentRoute = Denied }, "tier-payment-route-denied")
        };
        foreach (var (qualification, reason) in cases)
        {
            var result = Resolve(request, e with { Qualification = qualification });
            Assert.Equal(reason, result.Reason);
            Assert.Null(result.CompletionPayment);
            Assert.Null(result.NextEvent);
        }
        Assert.Equal("unauthorized", Resolve(request, null).Status);
        Assert.Equal("stale-revision", Resolve(request, e with { CurrentRevision = 8 }).Status);
        Assert.Equal("ruleset-version-mismatch", Resolve(request,
            e with { Grant = e.Grant! with { Fingerprint = "stale" } }).Reason);
        Assert.Equal("exact-entitlement-unavailable", Resolve(request,
            e with { Grant = e.Grant! with { GrantId = "other" } }).Reason);

        request = Request(method: NativeCastingMethod.Vocal);
        e = Evidence(request);
        Assert.Equal("vocal-performance-denied", Resolve(request,
            e with { Qualification = e.Qualification with { VocalPerformance = Denied } }).Reason);
        request = Request(method: NativeCastingMethod.Inscribed);
        e = Evidence(request);
        Assert.Equal("inscription-unresolved", Resolve(request,
            e with { Qualification = e.Qualification with { Inscription = Unknown } }).Reason);
        request = Request("spell.material", NativeCastingMethod.Material);
        e = Evidence(request);
        Assert.Equal("material-medium-denied", Resolve(request,
            e with { Qualification = e.Qualification with { MediumParticipation = Denied } }).Reason);
    }

    [Fact]
    public void ConcreteConditionActionAndInventoryEvidenceIsRequired()
    {
        var request = Request();
        var e = Evidence(request);
        Assert.Equal("resolved", Resolve(request, e with { ConditionIds = ["condition.fixture-deaf"] }).Status);
        Assert.Equal("condition-action-prohibited", Resolve(request, e with { ConditionIds = ["condition.fixture-dazed"] }).Reason);
        Assert.Equal("condition-casting-restriction-unresolved", Resolve(request, e with { ConditionIds = ["condition.fixture-pinned"] }).Reason);
        Assert.Equal("action-budget-evidence-unavailable", Resolve(request, e with { ActionBudget = e.ActionBudget! with { AuthorizedUnits = 0 } }).Reason);
        Assert.Equal("gesture-manipulator-unavailable", Resolve(request, e with { Physical = null }).Reason);
        request = Request("spell.costly");
        e = Evidence(request);
        var material = e.Qualification.Material! with { Debits = [new("diamond", 3, 2)] };
        Assert.Equal("material-consumption-plan-invalid", Resolve(request, e with { Qualification = e.Qualification with { Material = material } }).Reason);
        Assert.Equal("material-occurrence-unavailable", Resolve(request, e with { Inventory = [] }).Reason);
    }

    [Fact]
    public void MaterialSubstitutionRequiresIndependentPermissionAndSpecificMaterialsPersist()
    {
        var request = Request("spell.material");
        var e = Evidence(request);
        var m = e.Qualification.Material!;
        NativeCastingTransition Evaluate(NativeCastingMaterialEvidence? material) =>
            Resolve(request, e with { Qualification = e.Qualification with { Material = material } });
        Assert.Equal("material-classification-unresolved", Evaluate(null).Reason);
        Assert.Equal("material-accessibility-denied", Evaluate(m with { Accessible = Denied }).Reason);
        Assert.Equal("material-substitution-unresolved", Evaluate(m with { Mode = NativeCastingMaterialMode.Focus }).Reason);
        Assert.Equal("resolved", Evaluate(m with { Mode = NativeCastingMaterialMode.Focus,
            SubstitutionAuthorized = Allowed }).Status);
        Assert.Equal("restricted-material-substitution", Evaluate(m with {
            Mode = NativeCastingMaterialMode.Pouch, Classification = NativeCastingMaterialClass.Restricted,
            SubstitutionAuthorized = Allowed }).Reason);
        request = Request("spell.costly");
        e = Evidence(request);
        Assert.Equal("restricted-material-substitution", Evaluate(m with {
            Mode = NativeCastingMaterialMode.Focus, SubstitutionAuthorized = Allowed }).Reason);
        Assert.Equal("material-consumption-plan-invalid", Evaluate(m).Reason);
        Assert.Equal("resolved", Evaluate(m with { Debits = [new("diamond", 2, 1)] }).Status);
    }

    [Theory]
    [InlineData(NativeOrdinaryCastingProfile.SpellPoints, "resource.spell-points", 27, 24)]
    [InlineData(NativeOrdinaryCastingProfile.SpellSlots, "resource.spell-slot.2", 3, 2)]
    public void CompletionUsesActualTierAndExactlyOneResourcePlan(
        NativeOrdinaryCastingProfile profile, string resource, int before, int after)
    {
        var start = Request(tier: 2, phase: NativeCastingPhase.Initiate);
        var evidence = Evidence(start, profile) with { Adjustment = new("authorized-tier-change", EffectiveTier: 4) };
        var initiation = Resolve(start, evidence);
        Assert.Equal("resolved", initiation.Status);
        Assert.NotNull(initiation.PaymentPreview);
        Assert.Null(initiation.CompletionPayment);
        Assert.Null(initiation.CompletionHandoff);
        var prior = Assert.IsType<NativeCastingEvent>(initiation.NextEvent);
        Assert.Equal(1, prior.Context.MinimumAccessTier);
        Assert.Equal(2, prior.Context.Identity.ActualTier);
        Assert.Equal(4, prior.Context.EffectiveTier);
        Assert.Equal("casting-event-already-initiated", Resolve(start, evidence with { PriorEvent = prior }).Reason);

        var complete = start with { Phase = NativeCastingPhase.Complete, ExpectedRevision = 8 };
        var actual = evidence with { Request = complete, CurrentRevision = 8, PriorEvent = prior };
        Assert.Equal("casting-completion-denied", Resolve(complete,
            actual with { Qualification = actual.Qualification with { Completion = Denied } }).Reason);
        var result = Resolve(complete, actual);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(new NativeCastingResourceMutation(resource, before, after),
            Assert.Single(result.CompletionPayment!.Mutations));
        Assert.Equal(NativeCastingEventState.Completed, result.NextEvent!.State);
        Assert.Equal(prior.Context, result.CompletionHandoff!.Context);
        Assert.False(result.Committed);
        Assert.Equal(before, evidence.Ordinary!.Resources.Single(r => r.Id == resource).Current);
        Assert.Equal("casting-event-terminal", Resolve(complete,
            actual with { PriorEvent = result.NextEvent }).Reason);
        var bad = Evidence(start, profile, empty: true);
        Assert.Null(Resolve(start, bad).NextEvent);
        Assert.Null(Resolve(start, bad).CompletionPayment);
    }

    [Fact]
    public void InterruptionsRequireAuthorityButNotContinuingQualification()
    {
        var start = Request(phase: NativeCastingPhase.Initiate);
        var e = Evidence(start);
        var prior = Assert.IsType<NativeCastingEvent>(Resolve(start, e).NextEvent);
        var stop = start with { Phase = NativeCastingPhase.Interrupt, ExpectedRevision = 8 };
        var interrupted = e with { Request = stop, CurrentRevision = 8, PriorEvent = prior,
            Grant = null, Qualification = new(Interruption: Allowed) };
        var result = Resolve(stop, interrupted);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(NativeCastingEventState.Interrupted, result.NextEvent!.State);
        Assert.True(result.NextEvent.SettlementPending);
        Assert.Null(result.CompletionPayment);
        Assert.Null(result.CompletionHandoff);
        Assert.Equal("casting-event-terminal", Resolve(stop,
            interrupted with { PriorEvent = result.NextEvent }).Reason);
        Assert.Equal("interruption-unresolved", Resolve(stop,
            interrupted with { Qualification = new() }).Reason);
    }

    [Fact]
    public void AtWillCantripHasNoOrdinaryCostAndNoCompletionWithoutInitiation()
    {
        var start = Request("spell.cantrip", tier: 0, phase: NativeCastingPhase.Initiate);
        var e = Evidence(start) with { Ordinary = null };
        var initiation = Resolve(start, e);
        Assert.Equal("resolved", initiation.Status);
        Assert.Null(initiation.PaymentPreview);
        var complete = start with { Phase = NativeCastingPhase.Complete, ExpectedRevision = 8 };
        var actual = e with { Request = complete, CurrentRevision = 8 };
        Assert.Equal("casting-event-not-initiated", Resolve(complete, actual).Reason);
        var result = Resolve(complete, actual with { PriorEvent = initiation.NextEvent });
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.CompletionPayment);
        Assert.NotNull(result.CompletionHandoff);
    }

    private sealed class Authority(NativeCastingEvidence? evidence) : INativeCastingAuthority
    {
        public NativeCastingEvidence? Load(NativeCastingRequest request) => evidence;
    }
}
