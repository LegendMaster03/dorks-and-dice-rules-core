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
              {"id":"spell.fire-bolt","name":"Fire Bolt","kind":"spell","level":0,
               "components":{"v":true,"s":true},"time":[{"number":1,"unit":"action"}],
               "source":{"release":"srd-5.2.1","pages":[132]}},
              {"id":"spell.sacred-flame","name":"Sacred Flame","kind":"spell","level":0,
               "components":{"v":true,"s":true},"time":[{"number":1,"unit":"action"}],
               "source":{"release":"srd-5.2.1","pages":[159]}},
              {"id":"spell.cure-wounds","name":"Cure Wounds","kind":"spell","level":1,
               "components":{"m":{"text":"fixture consumed material","cost":1,"consume":true}},
               "time":[{"number":1,"unit":"action"}],"source":{"release":"srd-5.2.1","pages":[121]}},
              {"id":"spell.false-life","name":"False Life","kind":"spell","level":1,
               "components":{"m":{"text":"fixture consumed material","cost":1,"consume":true}},
               "time":[{"number":1,"unit":"action"}],"source":{"release":"srd-5.2.1","pages":[129]}},
              {"id":"spell.bless","name":"Bless","kind":"spell","level":1,
               "components":{"m":{"text":"fixture consumed material","cost":1,"consume":true}},
               "time":[{"number":1,"unit":"action"}],"source":{"release":"srd-5.2.1","pages":[113]}},
              {"id":"spell.fixture-ward","name":"Fixture Ward","kind":"spell","level":1,
               "components":{"m":{"text":"fixture consumed material","cost":1,"consume":true}},
               "time":[{"number":1,"unit":"action"}],"source":{"release":"native-fixture","pages":[1]},
               "range":{"type":"point","distance":{"type":"self"}},
               "duration":[{"type":"timed","duration":{"type":"minute","amount":1},"concentration":true}],
               "nativeTraitDelivery":{"definitionId":"effect.fixture-ward.native.v1"},
               "traitGrants":[{"traitId":"trait.fixture-ward"}]},
              {"id":"trait.fixture-ward","name":"Fixture Ward Defense","kind":"trait",
               "trait":{"id":"fixture-ward","damageDefense":{"damageTypeId":"acid","kind":"resistance","amount":50}}},
              {"id":"condition.fixture-deaf","name":"Deaf","kind":"condition","effects":[{"type":"sense","sense":"hearing","availability":"none"}]},
              {"id":"condition.fixture-dazed","name":"Dazed","kind":"condition","effects":[{"type":"action-restriction","cannotTake":["action","bonus-action","reaction"]}]},
              {"id":"condition.fixture-held","name":"Held","kind":"condition","effects":[{"type":"speech","availability":"none"},{"type":"action-restriction","prohibited":["physical-action"]}]},
              {"id":"condition.fixture-pinned","name":"Pinned","kind":"condition","effects":[{"type":"spellcasting-restriction","runtimeMapping":"pending"}]}
            ]
            """);
        // Use the actual authored condition definitions for zero-HP receiving,
        // rather than a second synthetic Unconscious/Prone ruleset.
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var conditions = Path.Combine(dir.FullName, "data", "rulesets", "first-party-001", "native", "conditions.json");
            if (!File.Exists(conditions)) continue;
            File.Copy(conditions, Path.Combine(native, "conditions.json"));
            break;
        }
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

    private sealed class PinAuthority(NativeCastingEvidence casting, NativePinCastingLifecycleEvidence? pin,
        bool allowCheck = true) : INativePinCastingLifecycleAuthority, INativeGrapplePinObservationAuthority
    {
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState s, NativeGrapplePinObservationRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeGrappleBoundaryState s,
            NativeGrapplePinObservationRequest r, NativeGrapplePinObservationPlan p) => allowCheck;
        public NativeCastingEvidence? Load(NativeCastingRequest request) => casting;
        public NativePinCastingLifecycleEvidence? LoadPinCasting(NativeCastingRequest request) => pin;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState state, NativePinSpeechRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState state, NativePinCastingRequest r) => true;
        public bool AuthorizesPinCastingCheck(NativeCatalogSnapshot c, NativeCastingRequest r, NativeCastingEvent prior,
            NativePinCastingLifecycleEvidence e, NativePinCastingCheckHandoff requirement, NativePinCastingCheckReceipt receipt) => allowCheck;
        public bool AuthorizesPinCastingContinuity(NativeCatalogSnapshot c, NativeCastingRequest r, NativeCastingEvent prior,
            NativePinCastingLifecycleEvidence e, NativePinCastingScopeReceipt receipt) => allowCheck;
        public bool AuthorizesPinCastingChangedScope(NativeCatalogSnapshot c, NativeCastingRequest r, NativeCastingEvent prior,
            NativePinCastingLifecycleEvidence e, NativePinCastingChangedScopeReceipt receipt) => allowCheck;
    }

    [Fact]
    public void ActualPinnedCastRetainsOneCheckRequirementAndVerifiesItsHistoricalReceipt()
    {
        var start = Request(phase: NativeCastingPhase.Initiate);
        var g = new NativeGrappleState("encounter", 2, [
            new("pin-a", "pinner-a", "caster", "hand", true, Pin: new("activation-a", "grapple", 54)),
            new("pin-b", "pinner-b", "caster", "hand", true, Pin: new("activation-b", "grapple", 55))]);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 3,
            [new("caster", "condition.grappled", "pin-a"), new("caster", "condition.pinned", "pin-a"),
             new("caster", "condition.grappled", "pin-b"), new("caster", "condition.pinned", "pin-b")]);
        var speech = new NativePinSpeechRequest("encounter", "caster", "event", 2, 3,
            [new("pin-a", "activation-a", "pinner-a", "caster", false, "election-a"),
             new("pin-b", "activation-b", "pinner-b", "caster", false, "election-b")]);
        var pins = new NativePinCastingLifecycleEvidence(new(g, conditions),
            new(speech, start.Identity.SpellId, 1, true, false, false, null));
        var casting = Evidence(start) with {
            Adjustment = new("somatic-waiver", WaiveSomatic: true),
            ConditionIds = ["condition.pinned", "condition.grappled"]
        };
        NativeCastingTransition Plan(NativeCastingRequest r, NativeCastingEvidence e,
            NativePinCastingLifecycleEvidence? p, bool allow = true) =>
            NativeCastingLifecycle.Resolve(catalog, r, new PinAuthority(e, p, allow));
        Assert.Equal("pin-casting-evidence-required", Plan(start, casting, null).Reason);
        Assert.Equal("pin-casting-context-mismatch", Plan(start, casting with { Adjustment = null }, pins).Reason);
        Assert.Equal("ineligible", Plan(start, casting with { Adjustment = null },
            pins with { Request = pins.Request with { RequiresSomatic = true } }).Status);
        Assert.Equal("ineligible", Plan(start, casting, pins with { Request = pins.Request with {
            Speech = speech with { Elections = [speech.Elections[0] with { ElectsSilence = true }, speech.Elections[1]] }
        } }).Status);
        Assert.Equal("condition-action-prohibited", Plan(start,
            casting with { ConditionIds = ["condition.pinned", "condition.fixture-dazed"] }, pins).Reason);

        var preflight = start with { Phase = NativeCastingPhase.Preflight };
        var staged = Plan(preflight, casting with { Request = preflight }, pins);
        Assert.Equal("check-required", staged.Status);
        Assert.Equal(21, staged.PinCheck!.Dc);
        Assert.Equal(new[] { "pin-a", "pin-b" }, staged.PinCheck.PinHoldIds);
        Assert.Null(staged.NextEvent);
        Assert.Null(staged.CompletionPayment);
        var begun = Plan(start, casting, pins);
        Assert.Equal("resolved", begun.Status);
        Assert.NotNull(begun.NextEvent!.PinCheck);
        Assert.NotNull(begun.PaymentPreview);
        Assert.Null(begun.CompletionPayment);

        var complete = start with { Phase = NativeCastingPhase.Complete, ExpectedRevision = 8 };
        var actual = casting with { Request = complete, CurrentRevision = 8, PriorEvent = begun.NextEvent };
        var missing = Plan(complete, actual, pins);
        Assert.Equal("check-required", missing.Status);
        Assert.Null(missing.CompletionHandoff);
        var receipt = new NativePinCastingCheckReceipt(missing.PinCheck!, "concentration-check", "actual-check", true);
        var verified = pins with { Check = receipt };
        Assert.Equal("unauthorized", Plan(complete, actual, verified, allow: false).Status);
        Assert.Equal("unauthorized", Plan(complete, actual, verified with {
            Check = receipt with { Requirement = receipt.Requirement with { Dc = 20 } } }).Status);
        Assert.Equal("unauthorized", Plan(complete, actual, verified with {
            Check = receipt with { EvidenceId = actual.ActionClaimId! } }).Status);
        var failed = Plan(complete, actual, verified with { Check = receipt with { Succeeded = false } });
        Assert.Equal("pin-casting-check-failed-requires-interruption", failed.Reason);
        Assert.Null(failed.CompletionPayment);
        Assert.Null(failed.CompletionHandoff);
        Assert.Equal("resolved", failed.Status);
        Assert.Equal(NativeCastingEventState.Interrupted, failed.NextEvent!.State);
        Assert.True(failed.NextEvent.SettlementPending);
        Assert.Equal("actual-check", failed.NextEvent.PinCheckReceiptId);
        Assert.Equal(begun.NextEvent.ActionClaimId, failed.NextEvent.ActionClaimId);
        Assert.Equal(begun.NextEvent.PaymentClaimId, failed.NextEvent.PaymentClaimId);
        Assert.Null(Plan(complete, actual with { Qualification = actual.Qualification with {
            Interruption = NativeCastingGate.Denied } }, verified with { Check = receipt with { Succeeded = false } }).NextEvent);
        var result = Plan(complete, actual, verified);
        Assert.Equal("resolved", result.Status);
        Assert.Equal("actual-check", result.NextEvent!.PinCheckReceiptId);
        Assert.NotNull(result.CompletionPayment);
        Assert.NotNull(result.CompletionHandoff);
        Assert.False(result.Committed);
        var changed = pins with { Current = pins.Current with { Grapples = g with { Revision = 3 } },
            Request = pins.Request with { Speech = speech with { ExpectedGrappleRevision = 3 } } };
        Assert.Equal("pin-casting-scope-changed", Plan(complete, actual, changed).Reason);
        var refreshed = missing.PinCheck! with { ExpectedGrappleRevision = 3 };
        var continuity = new NativePinCastingScopeReceipt(missing.PinCheck!, refreshed, "continuity");
        var reconciled = changed with { Scope = continuity, Check = receipt };
        Assert.Equal("pin-casting-scope-changed", Plan(complete, actual, reconciled, allow: false).Reason);
        var afterChange = Plan(complete, actual, reconciled);
        Assert.Equal("resolved", afterChange.Status);
        Assert.Equal("continuity", afterChange.NextEvent!.PinScopeReceiptId);
        Assert.Equal("actual-check", afterChange.NextEvent.PinCheckReceiptId);
        Assert.Equal(3, afterChange.NextEvent.PinCheck!.ExpectedGrappleRevision);
        Assert.Equal("unauthorized", Plan(complete, actual, reconciled with {
            Check = receipt with { EvidenceId = "continuity" } }).Status);
        var replacement = reconciled with {
            Current = reconciled.Current with { Grapples = g with { Revision = 3, Holds =
                [g.Holds[0] with { Pin = g.Holds[0].Pin! with { EventId = "replacement" } }, g.Holds[1]] } },
            Request = reconciled.Request with { Speech = reconciled.Request.Speech with {
                Elections = [speech.Elections[0] with { ActivationEventId = "replacement" }, speech.Elections[1]]
            } }
        };
        Assert.Equal("pin-casting-scope-changed", Plan(complete, actual, replacement).Reason);
        var replacementRequirement = refreshed with { Activations =
            [new("pin-a", "replacement"), new("pin-b", "activation-b")] };
        var replacementScope = new NativePinCastingChangedScopeReceipt(missing.PinCheck!, replacementRequirement,
            3, 3, replacementRequirement, "changed-activation");
        var replacementEvidence = replacement with { Scope = null, ChangedScope = replacementScope,
            Check = receipt with { Requirement = replacementRequirement } };
        Assert.Equal("pin-casting-scope-changed", Plan(complete, actual, replacementEvidence, allow: false).Reason);
        var completedReplacement = Plan(complete, actual, replacementEvidence);
        Assert.Equal("resolved", completedReplacement.Status);
        Assert.Equal("changed-activation", completedReplacement.NextEvent!.PinScopeReceiptId);
        Assert.Equal("actual-check", completedReplacement.NextEvent.PinCheckReceiptId);
        Assert.Same(begun.NextEvent.PinCheck, completedReplacement.NextEvent.OriginalPinCheck);
        Assert.Equal(replacementRequirement.Activations, completedReplacement.NextEvent.PinCheck!.Activations);
        Assert.Equal("unauthorized", Plan(complete, actual, replacementEvidence with { Check = receipt }).Status);
        Assert.Equal("pin-casting-scope-changed", Plan(complete, actual, replacementEvidence with {
            ChangedScope = replacementScope with { CurrentGrappleRevision = 2 } }).Reason);
        Assert.Equal("pin-casting-scope-changed", Plan(complete, actual, replacementEvidence with {
            ChangedScope = replacementScope with { ApplicableCheck = refreshed } }).Reason);
        // Receive actual clock expiry through the existing observation
        // planner rather than fabricate an updated hold/condition snapshot.
        var clockAuthority = new PinAuthority(actual, pins);
        var observation = NativeGrapplePinObservation.Plan(catalog, pins.Current,
            new("encounter", "expire-pins", "clock", 61m, 2, 3), clockAuthority);
        Assert.Equal("ready-for-owner-commit", observation.Status);
        Assert.Equal(2, observation.Pins!.ExpiredHoldIds!.Count);
        Assert.All(observation.Pins.Grapples!.Holds, h => Assert.False(h.Pinned));
        var released = pins with {
            Current = new(observation.Pins.Grapples, observation.Pins.Conditions!.Snapshot!),
            Request = pins.Request with { Speech = speech with {
                ExpectedGrappleRevision = observation.Pins.Grapples.Revision,
                ExpectedConditionRevision = observation.Pins.Conditions.Snapshot!.Revision, Elections = [] } }
        };
        var unpinned = actual with { ConditionIds = ["condition.grappled"] };
        Assert.Equal("pin-casting-scope-changed", Plan(complete, unpinned, released).Reason);
        var releasedScope = new NativePinCastingChangedScopeReceipt(missing.PinCheck!, null,
            released.Current.Grapples.Revision, released.Current.Conditions.Revision,
            missing.PinCheck!, "released-pins");
        released = released with { ChangedScope = releasedScope };
        Assert.Equal("check-required", Plan(complete, unpinned, released).Status);
        var completedRelease = Plan(complete, unpinned, released with { Check = receipt });
        Assert.Equal("resolved", completedRelease.Status);
        Assert.Equal("released-pins", completedRelease.NextEvent!.PinScopeReceiptId);
        Assert.Equal("actual-check", completedRelease.NextEvent.PinCheckReceiptId);
        Assert.Same(begun.NextEvent.PinCheck, completedRelease.NextEvent.OriginalPinCheck);
        var failedRelease = Plan(complete, unpinned, released with { Check = receipt with { Succeeded = false } });
        Assert.Equal(NativeCastingEventState.Interrupted, failedRelease.NextEvent!.State);
        Assert.True(failedRelease.NextEvent.SettlementPending);
        Assert.Equal("released-pins", failedRelease.NextEvent.PinScopeReceiptId);
        Assert.Null(failedRelease.CompletionPayment);
        Assert.Null(failedRelease.CompletionHandoff);

        // Interruption still uses the existing procedure and does not demand
        // access, components, or a second check. No failure refund policy.
        var stop = complete with { Phase = NativeCastingPhase.Interrupt };
        var interrupted = Plan(stop, actual with { Request = stop }, null);
        Assert.Equal("resolved", interrupted.Status);
        Assert.True(interrupted.NextEvent!.SettlementPending);
        Assert.Null(interrupted.CompletionHandoff);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "bless")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "bless")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellSlots, "fire-bolt")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellPoints, "fire-bolt")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "sacred-flame")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "sacred-flame")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "cure-wounds")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "cure-wounds")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellSlots, "false-life")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellPoints, "false-life")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "fire-bolt-damage")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "fire-bolt-damage")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellSlots, "sacred-flame-damage")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellPoints, "sacred-flame-damage")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "cure-wounds-zero")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "cure-wounds-zero")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "bless-self")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "bless-self")]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOrdinaryCastingProfile.SpellPoints, "fixture-ward")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOrdinaryCastingProfile.SpellSlots, "fixture-ward")]
    public void HeldReadyPreparationUsesActualCastingCompletionAndSingleAction(
        string policy, NativeOrdinaryCastingProfile profile, string spell)
    {
        // Synthetic catalog fixtures exercise canonical lifecycle costs and
        // source-pinned payload identity; the consumed material is test-only,
        // not an authored change to the referenced spells.
        bool damaging = spell.EndsWith("-damage", StringComparison.Ordinal);
        bool recovery = spell == "cure-wounds-zero";
        bool traitWard = spell == "fixture-ward";
        bool persistentSelf = spell == "bless-self" || traitWard;
        if (spell == "bless-self") spell = "bless";
        if (damaging) spell = spell[..^7];
        if (recovery) spell = "cure-wounds";
        bool atWill = spell is "fire-bolt" or "sacred-flame";
        var owner = new HeldAuthority(null);
        var activity = NativeCombatActivityResolution.Initialize("encounter", "caster", policy).State!;
        activity = NativeCombatActivityResolution.Plan(activity, new("start-turn", activity.Revision,
            "encounter", "caster", "turn", "initiative", NativeCombatActivityKind.StartTurn), owner).State!;
        var ready = NativeReadyResolution.Initialize("encounter", "caster").State!;
        var prep = new NativeReadyPreparation("prepare", "ready", "selected-activity", NativeReadyActivityKind.Spell,
            "observable-trigger", new("caster", "next-turn", NativeEffectBoundaryPhase.Start), 10m,
            new("event", "pending", "concentration"));
        var start = Request("spell." + spell, tier: atWill ? 0 : 2,
            phase: NativeCastingPhase.Initiate);
        if (traitWard) start = start with { Identity = start.Identity with { TargetRef = "caster" } };
        var evidence = Evidence(start, profile) with {
            ActionClaimId = prep.Id, ActionBudget = new(prep.Id, "caster", "event", "encounter",
                activity.Revision, "action", 1)
        };
        if (!atWill)
            evidence = evidence with { Qualification = evidence.Qualification with {
                Material = evidence.Qualification.Material! with { Debits = [new("diamond", 2, 1)] } } };
        else evidence = evidence with { Ordinary = null };
        var initiated = Resolve(start, evidence);
        Assert.Equal("resolved", initiated.Status);
        Assert.Null(initiated.CompletionPayment);
        var complete = start with { Phase = NativeCastingPhase.Complete, ExpectedRevision = 8 };
        evidence = evidence with { Request = complete, CurrentRevision = 8, PriorEvent = initiated.NextEvent };
        var events = new NativeCombatEventState("encounter", 0, []);
        events = NativeCombatEventResolution.Plan(events, new("open-receipt", events.Revision, "encounter",
            NativeCombatEventOperation.Open, prep.Id, new(prep.Id, "caster", "ready",
                NativeCombatEventKind.Activity, "open-evidence")), owner).State!;
        var checkpoint = new NativeCombatEventCommand("complete-receipt", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, prep.Id, EvidenceId: "complete-evidence",
            Outcome: NativeCombatEventOutcome.Completed);
        var preparation = new NativeReadyPreparationExecutionRequest(catalog.RulesetId, catalog.Fingerprint,
            new(prep.Id, ready.Revision, activity.Revision, NativeReadyOperation.Prepare, prep), checkpoint);
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint,
            persistentSelf ? "caster" : "magic", 0, 1, [], [], []);
        var frozen = new NativeCompletedMagicCast(catalog.RulesetId, catalog.Fingerprint, "event", "caster",
            "grant", "occurrence", start.Identity.SpellId,
            traitWard ? "effect.fixture-ward.native.v1" :
                spell == "fire-bolt" ? "effect.fire-bolt.srd52.creature.v1" : "effect." + spell + ".srd52.v1",
            start.Identity.ActualTier, start.Identity.ActualTier, 5, null, 3, 6, 14);
        var pending = new NativeMagicEffectOccurrence("pending", frozen.DefinitionId, frozen.SpellId, "occurrence",
            "event", "caster", [], atWill ? null : 2, frozen.EffectiveTier, NativeMagicEffectPhase.Pending, 1, null,
            [new("concentration", NativeMagicMaintenanceKind.Concentration, "caster", "hold")],
            null, null, [], new("observable-trigger", "caster", "payload", "reaction"), "caster");
        var establish = new NativeMagicLifecycleEvent("event", magic.Revision, NativeMagicLifecycleEventKind.Establish,
            magic.Tick, "caster", "hold-policy", Establishment: pending, Coexistence: NativeMagicCoexistence.Independent,
            EvidenceId: checkpoint.EvidenceId);
        var current = new NativeReadyExecutionState(ready, activity, events, magic);
        var request = new NativeHeldReadyCastingRequest(preparation, complete, magic.Revision, establish, frozen);
        NativeHeldReadyCastingPlan Plan(NativeHeldReadyCastingRequest r, HeldAuthority? authority = null) =>
            NativeReadyExecutionReceiving.PlanHeldPreparation(catalog, current, r, authority ?? new(evidence));
        Assert.Equal("invalid-input", Plan(request with { FrozenPayload = frozen with { ActualTier = 9 } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Establish = establish with {
            Establishment = pending with { Maintenance = [] } } }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedMagicRevision = 1 }).Status);
        Assert.Equal("invalid-input", Plan(request, new(evidence with { ActionClaimId = "another-action" })).Status);
        Assert.Equal("invalid-input", Plan(request, new(evidence with {
            ActionBudget = evidence.ActionBudget! with { Revision = activity.Revision + 1 } })).Status);
        Assert.Equal("ineligible", Plan(request, new(evidence with {
            Qualification = evidence.Qualification with { Completion = Denied } })).Status);
        Assert.Equal("unauthorized", Plan(request, new(evidence, allowMagic: false)).Status);
        var denied = Plan(request, new(evidence, receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ready);
        Assert.Null(denied.Casting);
        Assert.Null(denied.FrozenPayload);
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.False(result.Ready!.Ready!.ActivityState!.PrimaryActionAvailable);
        Assert.True(result.Ready.Ready.ActivityState.Budget.ReactionAvailable);
        Assert.Equal(prep, result.Ready.Ready.State!.Preparation);
        Assert.Equal(NativeCombatEventPhase.After, Assert.Single(result.Ready.Events!.Stack).Phase);
        Assert.Equal(NativeCastingEventState.Completed, result.Casting!.NextEvent!.State);
        Assert.False(result.Casting.Committed);
        Assert.Equal(frozen, result.FrozenPayload);
        Assert.Null(result.Ready.Payload);
        Assert.Equal(NativeMagicEffectPhase.Pending, Assert.Single(result.Ready.Magic!.Occurrences).Phase);
        Assert.Equal("event", Assert.Single(result.Ready.Magic.Receipts).EventId);
        Assert.DoesNotContain("event", result.Ready.Envelope!.NewReceiptIds);
        Assert.Contains(result.Ready.Envelope.Revisions, x => x.Domain == "casting" && x.ExpectedRevision == 8 && x.CandidateRevision == 9);
        if (atWill)
        {
            Assert.Null(result.Casting.CompletionPayment);
            Assert.Empty(result.Casting.CompletionMaterials!);
        }
        else
        {
            var mutation = Assert.Single(result.Casting.CompletionPayment!.Mutations);
            Assert.Equal(profile == NativeOrdinaryCastingProfile.SpellPoints
                ? new NativeCastingResourceMutation("resource.spell-points", 27, 24)
                : new NativeCastingResourceMutation("resource.spell-slot.2", 3, 2), mutation);
            Assert.Equal(new NativeCastingMaterialDebit("diamond", 2, 1), Assert.Single(result.Casting.CompletionMaterials!));
        }
        Assert.Equal("stale-revision", NativeReadyExecutionReceiving.PlanHeldPreparation(catalog,
            new(result.Ready.Ready.State!, result.Ready.Ready.ActivityState!, result.Ready.Events!, result.Ready.Magic!),
            request, new HeldAuthority(evidence)).Status);

        // Continue from the actual accepted preparation candidates: close
        // the preparation, end the actor's turn and open a different actor's
        // actual trigger. No second casting or resource payment on release.
        var committedReady = result.Ready.Ready.State!;
        var committedMagic = result.Ready.Magic!;
        var committedActivity = result.Ready.Ready.ActivityState!;
        var committedEvents = result.Ready.Events!;
        var closed = NativeCombatEventResolution.Plan(committedEvents, new("close-prep", committedEvents.Revision,
            "encounter", NativeCombatEventOperation.Close, prep.Id, EvidenceId: "close-prep-evidence"), owner);
        Assert.Equal("resolved", closed.Status);
        committedEvents = closed.State!;
        var ended = NativeCombatActivityResolution.Plan(committedActivity, new("end-turn", committedActivity.Revision,
            "encounter", "caster", committedActivity.TurnId, "initiative", NativeCombatActivityKind.EndTurn), owner);
        Assert.Equal("resolved", ended.Status);
        committedActivity = ended.State!;
        if (spell is "fire-bolt" or "bless" || traitWard)
        {
            // Alternate from the actual paid, completed held cast, not a
            // fabricated Ready/magic snapshot. The scheduler and receipt
            // ledger are test-owner fixtures, not live persistence.
            var spent = NativeCombatActivityResolution.Plan(committedActivity,
                new("other-reaction", committedActivity.Revision, "encounter", "caster", committedActivity.TurnId,
                    "other-source", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction), owner);
            Assert.Equal("resolved", spent.Status);
            var delayActivity = spent.State!;
            foreach (var mode in new[] { NativeDelayInitiativeMode.Standard, NativeDelayInitiativeMode.Block })
            {
                string? group = mode == NativeDelayInitiativeMode.Block ? "group" : null;
                var delay = NativeDelayResolution.Initialize("encounter", "caster").State!;
                var declaration = new NativeDelayDeclaration(mode, new("original", prep.Deadline.OccurrenceId, 2, 1, group),
                    new("destination", "delayed-turn", 2, 3, group));
                var declared = NativeDelayResolution.Plan(delay, delayActivity,
                    new("declare-delay", delay.Revision, delayActivity.Revision, NativeDelayOperation.Declare, declaration), owner);
                Assert.Equal("resolved", declared.Status);
                var boundaryState = new NativeCombatBoundaryExecutionState(delayActivity, committedReady,
                    declared.State!, committedEvents, committedMagic);
                var claims = result.Ready.Envelope!.NewReceiptIds.ToHashSet(StringComparer.Ordinal);
                long schedule = 3;
                NativeCombatBoundaryExecutionRequest Boundary(NativeEffectBoundary boundary, string id, NativeDelayOperation op) =>
                    new(catalog.RulesetId, catalog.Fingerprint, mode, "schedule", schedule, boundaryState.Events.Revision,
                        "effects", 4, boundaryState.Magic.Revision,
                        new(id, "encounter", "initiative", boundary, 60, boundaryState.Activity.Revision,
                            boundaryState.Ready.Revision, boundaryState.Delay.Revision, [], op),
                        op == NativeDelayOperation.OriginalStart ? new("held-expiry", boundaryState.Magic.Revision,
                            NativeMagicLifecycleEventKind.Expire, boundaryState.Magic.Tick, "caster", "ready-deadline",
                            TargetId: pending.Id, EvidenceId: id) : null);
                NativeCombatBoundaryExecutionPlan PlanBoundary(NativeCombatBoundaryExecutionRequest r, HeldAuthority verifier) =>
                    NativeCombatBoundaryExecution.Plan(catalog, boundaryState, schedule, 4, r, verifier);
                void ReceiveBoundary(NativeCombatBoundaryExecutionRequest r)
                {
                    var rejected = PlanBoundary(r, new HeldAuthority(null, receive: false));
                    Assert.Equal("owner-transaction-unavailable", rejected.Status);
                    Assert.Null(rejected.Envelope);
                    Assert.Null(rejected.Boundary);
                    Assert.Null(rejected.Magic);
                    var accepted = PlanBoundary(r, owner);
                    Assert.True(accepted.Status == "ready-for-owner-commit", accepted.Status + ": " + accepted.Reason);
                    Assert.All(accepted.Envelope!.NewReceiptIds, id => Assert.True(claims.Add(id)));
                    Assert.DoesNotContain("event", accepted.Envelope.NewReceiptIds);
                    Assert.DoesNotContain(accepted.Envelope.Revisions, x => x.Domain == "casting");
                    boundaryState = new(accepted.Boundary!.Activity!, accepted.Boundary.Ready!,
                        accepted.Boundary.Delay!, boundaryState.Events, accepted.Magic!);
                    schedule++;
                    Assert.Equal("stale-revision", PlanBoundary(r, owner).Status);
                }
                var original = Boundary(prep.Deadline, "original-start", NativeDelayOperation.OriginalStart);
                Assert.Equal("receiver-required", PlanBoundary(original with { EndHeldPayload = null }, owner).Status);
                Assert.Equal("invalid-input", PlanBoundary(original with { EndHeldPayload = original.EndHeldPayload! with {
                    TargetId = "unrelated" } }, owner).Status);
                ReceiveBoundary(original);
                Assert.Null(boundaryState.Ready.Preparation);
                Assert.False(boundaryState.Activity.Budget.ReactionAvailable);
                Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(boundaryState.Magic.Occurrences).Phase);
                Assert.Equal(new[] { "event", "held-expiry" }, boundaryState.Magic.Receipts.Select(x => x.EventId));
                var destination = prep.Deadline with { OccurrenceId = "delayed-turn" };
                Assert.Equal("effects-pending", PlanBoundary(Boundary(destination, "too-early",
                    NativeDelayOperation.DestinationStart), owner).Status);
                ReceiveBoundary(Boundary(prep.Deadline with { Phase = NativeEffectBoundaryPhase.End },
                    "original-end", NativeDelayOperation.OriginalEnd));
                Assert.False(boundaryState.Activity.Budget.ReactionAvailable);
                ReceiveBoundary(Boundary(destination, "destination-start", NativeDelayOperation.DestinationStart));
                Assert.True(boundaryState.Activity.PrimaryActionAvailable);
                Assert.Equal(policy == NativeActionBudgetExperiment.Independent, boundaryState.Activity.Budget.ReactionAvailable);
                ReceiveBoundary(Boundary(destination with { Phase = NativeEffectBoundaryPhase.End },
                    "destination-end", NativeDelayOperation.DestinationEnd));
                Assert.True(boundaryState.Activity.Budget.ReactionAvailable);
                Assert.Null(boundaryState.Ready.Preparation);
                Assert.Equal(new[] { "event", "held-expiry" }, boundaryState.Magic.Receipts.Select(x => x.EventId));
                Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(boundaryState.Magic.Occurrences).Phase);
                Assert.Equal(NativeCastingEventState.Completed, result.Casting.NextEvent!.State);
            }
        }
        var trigger = NativeCombatEventResolution.Plan(committedEvents, new("open-trigger", committedEvents.Revision,
            "encounter", NativeCombatEventOperation.Open, "trigger",
            new("trigger", "other", "source", NativeCombatEventKind.Activity, "trigger-opening")), owner);
        Assert.Equal("resolved", trigger.Status);
        committedEvents = trigger.State!;
        var release = new NativeReadyCommand("release", committedReady.Revision, committedActivity.Revision,
            NativeReadyOperation.Execute, Timing: new("encounter", "release", 11m, [
                new("ready-next-start", NativeEffectCriterionState.Unsatisfied, "boundary-evidence", prep.Deadline),
                new("ready-concentration", NativeEffectCriterionState.Unsatisfied, "maintained-evidence")
            ]), TriggerEventId: "trigger");
        var opening = new NativeCombatEventCommand("release-opening", committedEvents.Revision, "encounter",
            NativeCombatEventOperation.Open, release.EventId,
            new(release.EventId, "caster", "ready", NativeCombatEventKind.Reaction, "release-opening-evidence",
                NativeCombatTriggerKind.Event, "trigger", NativeCombatEventPhase.Before,
                "trigger-evidence", release.EventId));
        var releaseRequest = new NativeReadyExecutionRequest(new(catalog.RulesetId, catalog.Fingerprint, "effects", 0, []),
            release, opening, committedMagic.Revision,
            new("activation", committedMagic.Revision, NativeMagicLifecycleEventKind.Trigger, committedMagic.Tick,
                "caster", "release-policy", TargetId: pending.Id, ActionReceiptId: release.EventId,
                ActionType: "reaction", ObservableKind: prep.TriggerDefinitionId, EvidenceId: release.EventId));
        var releaseState = new NativeReadyExecutionState(committedReady, committedActivity, committedEvents, committedMagic);
        var releaseDenied = NativeReadyExecutionReceiving.Plan(catalog, releaseState, 0, releaseRequest,
            new HeldAuthority(null, receive: false));
        Assert.Equal("owner-transaction-unavailable", releaseDenied.Status);
        Assert.Null(releaseDenied.Payload);
        // Casting authority has no evidence at release: it is never called.
        var released = NativeReadyExecutionReceiving.Plan(catalog, releaseState, 0, releaseRequest, owner);
        Assert.Equal("ready-for-owner-commit", released.Status);
        Assert.Null(released.Ready!.State!.Preparation);
        Assert.False(released.Ready.ActivityState!.Budget.ReactionAvailable);
        Assert.Equal("payload", released.Payload!.PayloadId);
        Assert.Equal(frozen.ActualTier == 0 ? (int?)null : frozen.ActualTier, released.Payload.PaidTier);
        Assert.Equal(frozen.EffectiveTier, released.Payload.EffectiveMagicalLevel);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(released.Magic!.Occurrences).Phase);
        Assert.Equal(2, released.Magic.Receipts.Count);
        Assert.Equal("release", released.Magic.Receipts.Single(x => x.EventId == "activation").ConsumedActionId);
        Assert.DoesNotContain("event", released.Envelope!.NewReceiptIds);
        Assert.DoesNotContain(prep.Id, released.Envelope.NewReceiptIds);
        Assert.DoesNotContain(released.Envelope.Revisions, x => x.Domain == "casting");
        Assert.Equal(2, released.Events!.Stack.Count);

        var deliveryEvents = released.Events!;
        string? historicalRoll = null;
        if (atWill)
        {
            historicalRoll = "historical-roll";
            var rolled = NativeCombatEventResolution.Plan(deliveryEvents, new("roll-receipt", deliveryEvents.Revision,
                "encounter", NativeCombatEventOperation.Provisional, release.EventId, EvidenceId: historicalRoll), owner);
            Assert.Equal("resolved", rolled.Status);
            deliveryEvents = rolled.State!;
        }
        var deliveryState = new NativeReadyExecutionState(released.Ready.State!, released.Ready.ActivityState!,
            deliveryEvents, released.Magic!);
        bool self = spell == "false-life";
        var targetId = self || persistentSelf ? "caster" : "target";
        var targetActivity = self || persistentSelf ? deliveryState.Activity :
            NativeCombatActivityResolution.Initialize("encounter", targetId, policy).State!;
        var targetHealth = new NativeHealthState(targetId, 5, 20,
            recovery ? 0 : damaging && spell == "fire-bolt" ? 5 : 9,
            self ? new NativeTemporaryHitPoints("old-temp", 20) : null, false, false, []);
        var targetBinding = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint,
            "encounter", "mapping", 3, new("caster", "combatant-model.standard", "size.medium"),
            new(targetId, self || persistentSelf ? "combatant-model.standard" : "combatant-model.complex", "size.medium"),
            new(targetId, targetId, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                targetId, targetHealth.Revision));
        var delivery = new NativeMagicTarget(targetId, self || traitWard ? NativeMagicTargetKind.Self : NativeMagicTargetKind.Creature,
            targetHealth, false, new Dictionary<string, int> { ["armor"] = 5, ["dexterity"] = 2, ["dodge"] = 1 },
            recovery ? ["condition.unconscious", "condition.prone"] : [], null,
            atWill ? new(NativeRollMode.Normal,
                spell == "fire-bolt" ? damaging ? 15 : 5 : damaging ? 5 : 15) : null,
            new Dictionary<NativeMagicSave, int> { [NativeMagicSave.Dexterity] = 2 }, NativeMagicResistance.None,
            damaging ? new Dictionary<string, IReadOnlyList<int>> { ["damage"] = new[] { 4, 4 } } :
            spell == "cure-wounds" ? new Dictionary<string, IReadOnlyList<int>> { ["heal"] = new[] { 2, 3, 4, 5 } } :
            self ? new Dictionary<string, IReadOnlyList<int>> { ["temporary-hp"] = new[] { 2, 3 } } :
            new Dictionary<string, IReadOnlyList<int>>(), TemporaryChoice: self ? NativeTemporaryHitPointChoice.AcceptNew : null);
        var terminal = new NativeCombatEventCommand("delivery-receipt", deliveryEvents.Revision, "encounter",
            NativeCombatEventOperation.Resolve, release.EventId, EvidenceId: "delivery-evidence",
            Outcome: NativeCombatEventOutcome.Completed);
        var deliveryRequest = new NativeHeldReadyPayloadRequest(targetBinding, deliveryState.Ready.Revision,
            deliveryState.Magic.Revision, prep, released.Ready.Execution!, released.Payload!,
            releaseRequest.TriggerPayload!, frozen, delivery, terminal, historicalRoll);
        NativeHeldReadyPayloadPlan Deliver(NativeHeldReadyPayloadRequest r, HeldAuthority? authority = null,
            NativeReadyExecutionState? state = null) =>
            NativeHeldReadyPayloadExecution.Plan(catalog, state ?? deliveryState, targetActivity, 3, r, authority ?? owner);
        if (damaging || recovery)
        {
            var zero = new NativeConditionOccurrence(targetId, "condition.unconscious", "ordinary-hp");
            var independent = new NativeConditionOccurrence(targetId, "condition.prone", "independent-prone");
            var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId,
                catalog.Fingerprint, 0, recovery ? [zero, independent] : []);
            var grapples = NativeGrappleResolution.Initialize("encounter");
            var sharedState = new NativeCombatHealthExecutionState(targetHealth, deliveryState.Magic,
                conditions, grapples, deliveryEvents, [deliveryState.Activity, targetActivity]);
            NativeVerifiedSavingThrowRequest? save = null;
            NativeCombatHealthExecutionRequest sharedRequest;
            if (damaging)
            {
                bool attackSpell = spell == "fire-bolt";
                NativeVerifiedCombatAttackRequest? attack = attackSpell ? new("encounter", release.EventId,
                    "caster", targetId, "ready", catalog.RulesetId, catalog.Fingerprint, "ranged",
                    "size.medium", "size.medium", new(NativeProficiencyPlaytest.PolicyId, [],
                        NativeCombatAttackSourceKind.Spell, 6, 0), 15, null, NativeDefenseProfile.Normal,
                    delivery.ArmorContributions) : null;
                if (!attackSpell) save = new("encounter", release.EventId, targetId, "ready", catalog.RulesetId,
                    catalog.Fingerprint, "dexterity", 14, new("dexterity", 2, 0, false,
                        NativeProficiencyPlaytest.PolicyId, []), 5, null, false, []);
                var damage = new NativeCombatHealthSettlementRequest(new("encounter", "spell-damage", "ready",
                    targetId, targetHealth.OwnerId, targetHealth.Revision, catalog.RulesetId, catalog.Fingerprint,
                    attackSpell ? NativeDamageOriginKind.Attack : NativeDamageOriginKind.Other, 8,
                    ApplicableDamageReduction: [1], Attack: attack,
                    AttackDisposition: attackSpell ? NativeDamageAttackDisposition.OrdinaryHit : null),
                    deliveryState.Magic.ScopeId, deliveryState.Magic.Revision, [],
                    OrdinaryZeroPolicyId: attackSpell ? NativeHealthResolution.OrdinaryDeathSavePolicy : null,
                    ZeroConditionOccurrenceId: attackSpell ? zero.SourceOccurrenceId : null);
                var consequences = attackSpell ? new NativeConditionRelationshipRequest(
                    new(new("condition-receipt", conditions.ScopeId, conditions.Revision, [new(zero, true)]),
                        deliveryState.Magic.ScopeId, deliveryState.Magic.Revision, []), grapples.Revision, []) : null;
                sharedRequest = new(terminal, deliveryState.Magic.ScopeId, deliveryState.Magic.Revision,
                    conditions.Revision, grapples.Revision, Damage: damage, Consequences: consequences);
            }
            else
            {
                var effect = NativeMagicEffectResolution.Resolve(catalog, frozen, [delivery], owner, owner);
                Assert.Equal("resolved", effect.Status);
                var heal = Assert.Single(Assert.Single(effect.Targets!).Outcomes).HealthCommand!;
                sharedRequest = new(terminal, deliveryState.Magic.ScopeId, deliveryState.Magic.Revision,
                    conditions.Revision, grapples.Revision,
                    Recovery: new("encounter", targetId, targetHealth.OwnerId, "ready", catalog.RulesetId,
                        catalog.Fingerprint, heal, zero.SourceOccurrenceId),
                    Consequences: new(new(new("condition-receipt", conditions.ScopeId, conditions.Revision,
                        [new(zero, false)]), deliveryState.Magic.ScopeId, deliveryState.Magic.Revision, []),
                        grapples.Revision, []));
            }
            Assert.Equal("receiver-required", Deliver(deliveryRequest).Status);
            deliveryRequest = deliveryRequest with { HealthReceiving = new(sharedState, sharedRequest, save) };
            if (damaging)
            {
                var wrongDamage = sharedRequest with { Damage = sharedRequest.Damage! with {
                    Damage = sharedRequest.Damage.Damage with { IncomingDamage = 9 } } };
                Assert.Equal("invalid-input", Deliver(deliveryRequest with {
                    HealthReceiving = new(sharedState, wrongDamage, save) }).Status);
            }
            if (sharedRequest.Consequences is not null)
                Assert.Equal("adjudication-required", Deliver(deliveryRequest with {
                    HealthReceiving = new(sharedState, sharedRequest with { Consequences = null }, save) }).Status);
            // The original public health route still requires its original
            // activity correlation for non-attack damage and healing.
            if (spell != "fire-bolt")
                Assert.Equal("invalid-timing", NativeCombatHealthExecution.Plan(catalog, sharedState,
                    sharedRequest, owner).Status);
        }
        Assert.Equal("stale-revision", Deliver(deliveryRequest with { ExpectedMagicRevision = 0 }).Status);
        Assert.Equal("duplicate-event", Deliver(deliveryRequest with {
            Checkpoint = terminal with { EvidenceId = "activation" } }).Status);
        Assert.Equal("invalid-input", Deliver(deliveryRequest with {
            HistoricalTrigger = deliveryRequest.HistoricalTrigger with { PolicyId = "different" } }).Status);
        if (spell == "bless" || traitWard)
        {
            var missing = Deliver(deliveryRequest);
            Assert.Equal("receiver-required", missing.Status);
            Assert.Null(missing.Effect);
            Assert.Null(missing.Events);
            Assert.Null(missing.Magic);
            var active = new NativeMagicEffectOccurrence("active-bless",
                traitWard ? "trait.fixture-ward" : frozen.DefinitionId,
                frozen.SpellId, frozen.SourceOccurrenceId, "establish-bless", frozen.CasterId, [targetId],
                frozen.ActualTier, frozen.EffectiveTier, NativeMagicEffectPhase.Active,
                deliveryState.Magic.Tick, deliveryState.Magic.Tick + 120,
                [new("active-concentration", NativeMagicMaintenanceKind.Concentration, "caster", "ongoing-policy")],
                null, null, []);
            var establishActive = new NativeMagicLifecycleEvent("establish-bless", deliveryState.Magic.Revision,
                NativeMagicLifecycleEventKind.Establish, deliveryState.Magic.Tick, "caster", "ongoing-policy",
                Establishment: active, Coexistence: NativeMagicCoexistence.Independent,
                EvidenceId: terminal.EvidenceId);
            deliveryRequest = deliveryRequest with { PersistentReceiving = new(establishActive, 2) };
            if (!persistentSelf)
            {
                Assert.Equal("receiver-required", Deliver(deliveryRequest).Status);
                return;
            }
            Assert.Equal("invalid-input", Deliver(deliveryRequest with {
                PersistentReceiving = new(establishActive with {
                    Establishment = active with { ExpiresAt = active.ExpiresAt + 1 } }, 2) }).Status);
            Assert.Equal("invalid-input", Deliver(deliveryRequest with {
                PersistentReceiving = new(establishActive with {
                    Establishment = active with { Maintenance = [] } }, 2) }).Status);
            Assert.Equal("invalid-input", Deliver(deliveryRequest with {
                PersistentReceiving = new(establishActive with {
                    Establishment = active with { RecipientIds = ["other"] } }, 2) }).Status);
            Assert.Equal("duplicate-event", Deliver(deliveryRequest with {
                PersistentReceiving = new(establishActive with { EventId = "event",
                    Establishment = active with { CreationEventId = "event" } }, 2) }).Status);
            if (traitWard)
                Assert.Equal("invalid-input", Deliver(deliveryRequest with {
                    PersistentReceiving = new(establishActive with {
                        Establishment = active with { EffectId = frozen.DefinitionId } }, 2) }).Status);
            Assert.Equal("unauthorized", Deliver(deliveryRequest, new HeldAuthority(null, allowMagic: false)).Status);
            var deniedPersistent = Deliver(deliveryRequest, new HeldAuthority(null, receive: false));
            Assert.Equal("owner-transaction-unavailable", deniedPersistent.Status);
            Assert.Null(deniedPersistent.Magic);
            Assert.Null(deniedPersistent.PersistentBinding);
            Assert.Null(deniedPersistent.Events);
            var persisted = Deliver(deliveryRequest);
            Assert.Equal("ready-for-owner-commit", persisted.Status);
            Assert.Equal(targetHealth, persisted.Health);
            Assert.Equal(NativeCombatEventPhase.After, persisted.Events!.Stack[^1].Phase);
            Assert.Equal(NativeMagicEffectPhase.Terminated, persisted.Magic!.Occurrences.Single(x => x.Id == pending.Id).Phase);
            Assert.Equal(NativeMagicEffectPhase.Active, persisted.Magic.Occurrences.Single(x => x.Id == active.Id).Phase);
            Assert.Equal(active.Id, persisted.PersistentBinding!.OccurrenceId);
            Assert.Equal(60, persisted.PersistentBinding.Plan.DurationSeconds);
            Assert.Equal(traitWard ? 1 : 2, persisted.PersistentBinding.Plan.Components.Count);
            Assert.DoesNotContain(persisted.Envelope!.Revisions, x => x.Domain == "casting");
            if (traitWard)
            {
                var term = NativeMagicTraitDamageReceiving.ReadActiveDefense(catalog, persisted.Magic,
                    persisted.Magic.Occurrences.Single(x => x.Id == active.Id), targetId);
                Assert.NotNull(term);
                Assert.Equal("acid", term.DamageTypeId);
            }
            Assert.Contains(establishActive.EventId, persisted.Envelope!.NewReceiptIds);
            Assert.DoesNotContain("event", persisted.Envelope.NewReceiptIds);
            Assert.DoesNotContain("activation", persisted.Envelope.NewReceiptIds);
            Assert.Contains(persisted.Envelope.Revisions, x => x.Domain == "magic" &&
                x.CandidateRevision == x.ExpectedRevision + 1);
            var roll = new NativeMagicModifierCommand("later-roll", persisted.Magic.Revision, "caster", "attack-roll",
                traitWard ? [] : [3]);
            var modifier = NativeOngoingMagicModifiers.Evaluate(catalog, persisted.Magic,
                [persisted.PersistentBinding], roll, owner);
            Assert.Equal("resolved", modifier.Status);
            Assert.Equal(traitWard ? 0 : 3, modifier.Addition);
            var saveModifier = NativeOngoingMagicModifiers.Evaluate(catalog, persisted.Magic,
                [persisted.PersistentBinding], roll with { PropertyId = "saving-throw", Rolls = traitWard ? [] : [2] }, owner);
            Assert.Equal("resolved", saveModifier.Status);
            Assert.Equal(traitWard ? 0 : 2, saveModifier.Addition);
            var endedMagic = NativeMagicalPersistence.Plan(persisted.Magic, new("expiry", persisted.Magic.Revision,
                NativeMagicLifecycleEventKind.AdvanceTime, active.ExpiresAt!.Value, "caster", "clock",
                EvidenceId: "clock-evidence"), owner);
            Assert.Equal("resolved", endedMagic.Status);
            Assert.Equal(NativeMagicEffectPhase.Terminated, endedMagic.Snapshot!.Occurrences.Single(x => x.Id == active.Id).Phase);
            var expired = NativeOngoingMagicModifiers.Evaluate(catalog, endedMagic.Snapshot,
                [persisted.PersistentBinding], roll with { ScopeRevision = endedMagic.Snapshot.Revision, Rolls = [] }, owner);
            Assert.Equal("resolved", expired.Status);
            Assert.Equal(0, expired.Addition);
            Assert.Equal("invalid-timing", Deliver(deliveryRequest with {
                ExpectedMagicRevision = persisted.Magic.Revision,
                Checkpoint = terminal with { ExpectedRevision = persisted.Events.Revision } },
                state: deliveryState with { Magic = persisted.Magic, Events = persisted.Events }).Status);
            return;
        }
        var refused = Deliver(deliveryRequest, new HeldAuthority(null, receive: false));
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Health);
        Assert.Null(refused.Effect);
        Assert.Null(refused.Events);
        Assert.Null(refused.Envelope);
        var delivered = Deliver(deliveryRequest);
        Assert.Equal("ready-for-owner-commit", delivered.Status);
        Assert.Equal(NativeCombatEventPhase.After, delivered.Events!.Stack[^1].Phase);
        Assert.Equal(NativeCombatEventOutcome.Completed, delivered.Events.Stack[^1].Outcome);
        Assert.DoesNotContain("activation", delivered.Envelope!.NewReceiptIds);
        Assert.DoesNotContain(release.EventId, delivered.Envelope.NewReceiptIds);
        Assert.DoesNotContain(delivered.Envelope.Revisions, x => x.Domain == "casting" ||
            x.Domain == "activity" && x.ExpectedRevision != x.CandidateRevision);
        if (damaging)
        {
            Assert.Equal("full", Assert.Single(delivered.Effect!.Targets!).DeliveryOutcome);
            Assert.Equal(7, delivered.HealthExecution!.Mitigation!.FinalDamage);
            Assert.Equal(spell == "fire-bolt" ? 0 : 2, delivered.Health!.CurrentHitPoints);
            if (spell == "fire-bolt")
                Assert.Contains(new NativeConditionOccurrence(targetId, "condition.unconscious", "ordinary-hp"),
                    delivered.HealthExecution.Conditions!.Snapshot!.Roots);
            Assert.DoesNotContain(historicalRoll!, delivered.Envelope.NewReceiptIds);
            Assert.Contains("spell-damage", delivered.Envelope.NewReceiptIds);
        }
        else if (recovery)
        {
            Assert.Equal(17, delivered.Health!.CurrentHitPoints);
            var roots = delivered.HealthExecution!.Conditions!.Snapshot!.Roots;
            Assert.DoesNotContain(new NativeConditionOccurrence(targetId, "condition.unconscious", "ordinary-hp"), roots);
            Assert.Contains(new NativeConditionOccurrence(targetId, "condition.prone", "ordinary-hp"), roots);
            Assert.Contains(new NativeConditionOccurrence(targetId, "condition.prone", "independent-prone"), roots);
        }
        else if (atWill)
        {
            Assert.Equal("negated", Assert.Single(delivered.Effect!.Targets!).DeliveryOutcome);
            Assert.Empty(Assert.Single(delivered.Effect.Targets!).Outcomes);
            Assert.Equal(targetHealth, delivered.Health);
            Assert.DoesNotContain(historicalRoll!, delivered.Envelope.NewReceiptIds);
            Assert.Equal("receiver-required", Deliver(deliveryRequest with {
                HistoricalRollReceiptId = "different-roll" }).Status);
        }
        else if (self)
        {
            Assert.Equal(14, delivered.Health!.TemporaryHitPoints!.Remaining);
            Assert.Equal(9, delivered.Health.CurrentHitPoints);
        }
        else Assert.Equal(20, delivered.Health!.CurrentHitPoints);
        Assert.Equal("invalid-timing", Deliver(deliveryRequest with {
            Checkpoint = terminal with { ExpectedRevision = delivered.Events.Revision } },
            state: deliveryState with { Events = delivered.Events }).Status);
    }

    private sealed class HeldAuthority(NativeCastingEvidence? evidence, bool receive = true, bool allowMagic = true) :
        INativeHeldReadyCastingAuthority, INativeReadyExecutionAuthority, INativeHeldReadyPayloadHealthAuthority,
        INativeOngoingMagicModifierAuthority, INativeCombatBoundaryExecutionAuthority
    {
        public bool Authorizes(NativeDelayState d, NativeCombatActivityState a, NativeDelayCommand r) => true;
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d, NativeTurnBoundaryCommand command) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r, NativeCombatBoundaryExecutionPlan p) => receive;
        public NativeCastingEvidence? Load(NativeCastingRequest request) => evidence;
        public bool Authorizes(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c) => true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => allowMagic;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyState s, NativeCombatActivityState a,
            NativeCombatEventState e, NativeReadyPreparationExecutionRequest r) => true;
        // Held preparation must use the full combined receiver, never this
        // narrower ordinary preparation gate.
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyState s, NativeCombatActivityState a,
            NativeCombatEventState e, NativeReadyPreparationExecutionRequest r, NativeReadyExecutionPlan p) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyExecutionState s, NativeHeldReadyCastingRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyExecutionState s,
            NativeHeldReadyCastingRequest r, NativeHeldReadyCastingPlan p) => receive;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyExecutionState s, long revision,
            NativeReadyExecutionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyExecutionState s, long revision,
            NativeReadyExecutionRequest r, NativeReadyExecutionPlan p) => receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context, NativeCombatActivityState a,
            NativeCombatActivityState t, long revision, NativeCombatEventState events) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) => true;
        public bool Authorizes(NativeHealthState s, NativeHealthCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyExecutionState s, NativeCombatActivityState target,
            long mappingRevision, NativeHeldReadyPayloadRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyExecutionState s,
            NativeCombatActivityState target, long mappingRevision, NativeHeldReadyPayloadRequest r,
            NativeHeldReadyPayloadPlan p) => receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, IReadOnlyList<NativeMagicPersistentBinding> bindings,
            NativeMagicModifierCommand c) => true;
        public bool ApprovesDefinition(NativeMagicDefinition definition, string propertyId) => true;
    }

}
