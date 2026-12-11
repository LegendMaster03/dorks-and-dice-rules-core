using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCastingPhase { Preflight, Initiate, Complete, Interrupt }
public enum NativeCastingEventState { Initiated, Completed, Interrupted }
public enum NativeCastingGate { Unknown, Allowed, Denied }
public enum NativeCastingPaymentRoute { Ordinary, AtWill }
public enum NativeCastingMaterialMode { Direct, Pouch, Focus, Medium }
public enum NativeCastingMaterialClass { Unknown, Replaceable, Restricted }

/// <summary>Player intent, not evidence of permission. TargetRef identifies an exact
/// selection (including self/point/area as applicable) in the owning context.</summary>
public sealed record NativeCastingIdentity(string CasterId, string EventId,
    string RulesetId, string Fingerprint, string GrantId, string OccurrenceId,
    string SpellId, string FormId, NativeCastingMethod Method, int ActualTier,
    int TimingIndex, string TargetRef, string? EncounterId, NativeCastingPaymentRoute PaymentRoute);
public sealed record NativeCastingRequest(NativeCastingIdentity Identity, long ExpectedRevision,
    NativeCastingPhase Phase);
public sealed record NativeCastingTiming(string Unit, int Count, int Index);
public sealed record NativeCastingContext(NativeCastingIdentity Identity, string SourceId,
    string CastingAbility, int MinimumAccessTier, int EffectiveTier, NativeCastingTiming Timing,
    string? ModificationId = null, NativeCastingAdjustment? Adjustment = null);
public sealed record NativeCastingEvent(NativeCastingContext Context, NativeCastingEventState State,
    long InitiatedRevision, string ActionClaimId, string? PaymentClaimId,
    bool SettlementPending = false, NativePinCastingCheckHandoff? PinCheck = null,
    string? PinCheckReceiptId = null, string? PinScopeReceiptId = null,
    NativePinCastingCheckHandoff? OriginalPinCheck = null);
public sealed record NativeCastingMaterialDebit(string InventoryOccurrenceId, int ExpectedQuantity,
    int NextQuantity);
public sealed record NativeCastingMaterialEvidence(NativeCastingMaterialMode Mode,
    NativeCastingMaterialClass Classification, NativeCastingGate Accessible,
    NativeCastingGate SatisfiesRequirement, NativeCastingGate SubstitutionAuthorized = NativeCastingGate.Unknown,
    IReadOnlyList<NativeCastingMaterialDebit>? Debits = null,
    IReadOnlyList<string>? InventoryOccurrenceIds = null);
/// <summary>Only an independently approved modification may be supplied. Its
/// costs (including explicitly cost-free modifications) are checked by the owner.</summary>
public sealed record NativeCastingAdjustment(string AuthorizationId,
    bool WaiveVerbal = false, bool WaiveSomatic = false, bool WaiveMaterial = false,
    int? EffectiveTier = null);
public sealed record NativeCastingActionBudget(string ClaimId, string CasterId, string EventId,
    string? EncounterId, long Revision, string TimingUnit, int AuthorizedUnits);
public sealed record NativeCastingPhysicalEvidence(string? GestureManipulatorId = null,
    string? InscriptionManipulatorId = null, string? InscriptionImplementRef = null,
    string? InscriptionSurfaceRef = null, string? MediumRef = null);
public sealed record NativeCastingQualification(
    NativeCastingGate Action = NativeCastingGate.Unknown,
    NativeCastingGate ConditionsAndOtherRequirements = NativeCastingGate.Unknown,
    NativeCastingGate Target = NativeCastingGate.Unknown,
    NativeCastingGate TierAndPaymentRoute = NativeCastingGate.Unknown,
    NativeCastingGate VocalCapability = NativeCastingGate.Unknown,
    NativeCastingGate GestureCapability = NativeCastingGate.Unknown,
    NativeCastingGate VocalPerformance = NativeCastingGate.Unknown,
    NativeCastingGate Inscription = NativeCastingGate.Unknown,
    NativeCastingGate MediumParticipation = NativeCastingGate.Unknown,
    NativeCastingMaterialEvidence? Material = null,
    NativeCastingGate Completion = NativeCastingGate.Unknown,
    NativeCastingGate Interruption = NativeCastingGate.Unknown,
    NativeCastingGate EffectHandoff = NativeCastingGate.Unknown,
    NativeCastingGate AdjustmentAndCosts = NativeCastingGate.Unknown);
/// <summary>Trusted, freshly loaded evidence for the exact command. Ordinary
/// resources are the existing source-derived projection, not caller-supplied
/// caster level. Claim identifiers denote authoritative reservations or claims;
/// at completion they must be the claims persisted at initiation.</summary>
public sealed record NativeCastingEvidence(NativeCastingRequest Request, long CurrentRevision,
    NativeSpellGrantScope? Grant, NativeCastingQualification Qualification,
    NativeCastingEvent? PriorEvent, string? ActionClaimId, string? PaymentClaimId,
    NativeOrdinaryCastingResources? Ordinary = null, NativeCastingAdjustment? Adjustment = null,
    NativeCastingActionBudget? ActionBudget = null, NativeCastingPhysicalEvidence? Physical = null,
    IReadOnlyList<string>? ConditionIds = null,
    IReadOnlyList<NativeInventoryOccurrenceInput>? Inventory = null,
    NativeCreatureCastingBasis? CreatureSpellBasis = null);

/// <summary>In-process owner boundary. Authenticate actor/encounter; independently
/// load event and revisions; verify grant, context, timing/trigger, components,
/// actual tier/route, action and other costs, effect availability and claims.
/// No public request deserialization of evidence or permissive default.</summary>
public interface INativeCastingAuthority
{
    NativeCastingEvidence? Load(NativeCastingRequest request);
}

/// <summary>Staged delivery input only. Resolve applicable effects and
/// maintenance before the enclosing atomic commit. The owner must independently
/// verify the completed procedure; this detached handoff asserts neither a
/// committed event nor an attack/save outcome. No post-payment delivery default.</summary>
public sealed record NativeCompletedCast(NativeCastingContext Context, long ExpectedRevision);
public sealed record NativeCastingTransition(string Status, string? Reason = null,
    NativeCastingContext? Context = null, NativeCastingEvent? NextEvent = null,
    NativeOrdinaryCastingResourcePlan? PaymentPreview = null,
    NativeOrdinaryCastingResourcePlan? CompletionPayment = null,
    IReadOnlyList<NativeCastingMaterialDebit>? CompletionMaterials = null,
    NativeCompletedCast? CompletionHandoff = null, bool Committed = false,
    NativePinCastingCheckHandoff? PinCheck = null);

/// <summary>Pure transition planner. All event, action, payment, inventory and
/// delivery changes must be committed atomically by the owning authority.</summary>
public static class NativeCastingLifecycle
{
    public static NativeCastingTransition Resolve(NativeCatalogSnapshot catalog,
        NativeCastingRequest request, INativeCastingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var id = request.Identity;
        if (id is null || !ValidIdentity(id) || request.ExpectedRevision is < 0 or long.MaxValue ||
            !Enum.IsDefined(request.Phase))
            return Fail("invalid-input", "casting-request-invalid");
        if (id.RulesetId != catalog.RulesetId || id.Fingerprint != catalog.Fingerprint)
            return Fail("unresolved", "ruleset-version-mismatch");
        var evidence = authority.Load(request);
        if (evidence is null || evidence.Request != request)
            return Fail("unauthorized", "casting-authority-unavailable");
        if (evidence.CurrentRevision != request.ExpectedRevision)
            return Fail("stale-revision", "character-revision-changed");
        var prior = evidence.PriorEvent;
        if (prior is not null && prior.Context.Identity != id)
            return Fail("conflict", "casting-event-identity-conflict");
        if (prior is not null && prior.State != NativeCastingEventState.Initiated)
            return Fail("conflict", "casting-event-terminal");
        if (request.Phase is NativeCastingPhase.Preflight or NativeCastingPhase.Initiate)
        {
            if (prior is not null) return Fail("conflict", "casting-event-already-initiated");
        }
        else if (prior is null)
            return Fail("conflict", "casting-event-not-initiated");
        if (prior is not null && (prior.InitiatedRevision < 0 ||
            prior.InitiatedRevision >= request.ExpectedRevision))
            return Fail("conflict", "casting-event-revision-invalid");

        var q = evidence.Qualification;
        if (q is null) return Fail("unresolved", "casting-evidence-incomplete");
        // Interruption can occur precisely because the caster is no longer
        // qualified. Do not require fresh access, components or payment.
        if (request.Phase == NativeCastingPhase.Interrupt)
        {
            if (Gate(q.Interruption, "interruption") is { } denied) return denied;
            return new("resolved", Context: prior!.Context,
                NextEvent: prior with { State = NativeCastingEventState.Interrupted, SettlementPending = true });
        }
        if (id.FormId != "base" || id.Method == NativeCastingMethod.Ritual)
            return Fail("unresolved", "casting-procedure-not-supported");
        if (evidence.Grant is not { } grant || grant.GrantId != id.GrantId ||
            grant.OccurrenceId != id.OccurrenceId)
            return Fail("unauthorized", "exact-entitlement-unavailable");
        if (catalog.TryGetById(grant.SourceId, out var source) && source?.Category == "monster" &&
            !NativeCreatureInnateSpells.MatchesCastingBasis(catalog, request, grant, evidence.CreatureSpellBasis))
            return Fail("unauthorized", "current-innate-spell-entitlement-unavailable");
        var access = NativeSpellAccess.Evaluate(catalog, grant, id.SpellId);
        if (access.Status != "eligible" || access.Facts is not { } facts)
            return Fail(access.Status == "ineligible" ? "ineligible" : "unresolved",
                access.Reason ?? "spell-access-unresolved");
        if (!access.CompatibleMethods.Contains(id.Method))
            return Fail("ineligible", "intrinsic-method-incompatible");

        if (id.ActualTier < facts.Level || (facts.Level == 0 && id.ActualTier != 0))
            return Fail("ineligible", "actual-casting-tier-ineligible");
        if ((id.ActualTier == 0) != (id.PaymentRoute == NativeCastingPaymentRoute.AtWill))
            return Fail("ineligible", "payment-route-tier-mismatch");
        if (Gate(q.TierAndPaymentRoute, "tier-payment-route") is { } route) return route;
        if (!catalog.TryGetById(id.SpellId, out var spell) || spell is null)
            return Fail("unresolved", "spell-reference-unavailable");
        var definition = spell.Definition;
        var times = definition.GetProperty("time");
        if (id.TimingIndex >= times.GetArrayLength())
            return Fail("ineligible", "casting-time-selection-invalid");
        var time = times[id.TimingIndex];
        var timing = new NativeCastingTiming(time.GetProperty("unit").GetString()!,
            time.GetProperty("number").GetInt32(), id.TimingIndex);
        if (id.Method == NativeCastingMethod.Inscribed && timing.Unit is "bonus" or "reaction")
            return Fail("ineligible", "inscription-time-incompatible");
        // No implied authority to execute extended casts until D supplies the
        // sustaining/timing contract. A multi-action declaration is not one action.
        if (timing.Count != 1 || timing.Unit is not ("action" or "bonus" or "reaction"))
            return Fail("unresolved", "extended-casting-not-supported");

        var adj = evidence.Adjustment;
        if (adj is not null)
        {
            if (!Id(adj.AuthorizationId) || adj.EffectiveTier is < 0 or > 9)
                return Fail("invalid-input", "casting-adjustment-invalid");
            if (Gate(q.AdjustmentAndCosts, "casting-adjustment") is { } adjustment) return adjustment;
        }
        var effectiveTier = adj?.EffectiveTier ?? id.ActualTier;
        var context = new NativeCastingContext(id, grant.SourceId, grant.CastingAbility,
            facts.Level, effectiveTier, timing, adj?.AuthorizationId, adj);
        if (prior is not null && prior.Context != context)
            return Fail("conflict", "casting-context-changed");
        if (prior is not null && (prior.ActionClaimId != evidence.ActionClaimId ||
            prior.PaymentClaimId != evidence.PaymentClaimId))
            return Fail("conflict", "casting-claim-changed");

        foreach (var (gate, name) in new[] {
            (q.ConditionsAndOtherRequirements, "conditions-other-requirements"),
            (q.Target, "target"), (q.Action, "action"),
            (q.EffectHandoff, "effect-handoff") })
            if (Gate(gate, name) is { } error) return error;
        if (!Id(evidence.ActionClaimId) ||
            (id.PaymentRoute == NativeCastingPaymentRoute.Ordinary && !Id(evidence.PaymentClaimId)) ||
            (id.PaymentRoute == NativeCastingPaymentRoute.AtWill && evidence.PaymentClaimId is not null))
            return Fail("unresolved", "casting-claims-unavailable");

        if (evidence.ActionBudget is not { } budget || budget.ClaimId != evidence.ActionClaimId ||
            budget.CasterId != id.CasterId || budget.EventId != id.EventId ||
            budget.EncounterId != id.EncounterId || budget.Revision < 0 ||
            budget.TimingUnit != timing.Unit || budget.AuthorizedUnits < timing.Count)
            return Fail("unresolved", "action-budget-evidence-unavailable");

        bool verbal = (facts.Verbal && adj?.WaiveVerbal != true) || id.Method == NativeCastingMethod.Vocal;
        bool gesture = facts.Somatic && adj?.WaiveSomatic != true && id.Method != NativeCastingMethod.Inscribed;
        if (evidence.ConditionIds is null) return Fail("unresolved", "condition-state-unavailable");
        bool materialRequired = id.Method == NativeCastingMethod.Material || (facts.Material && adj?.WaiveMaterial != true);
        NativePinCastingCheckHandoff? pinCheck = null;
        string? pinCheckReceipt = null;
        string? pinScopeReceipt = null;
        NativePinCastingLifecycleEvidence? loadedPinEvidence = null;
        INativePinCastingLifecycleAuthority? loadedPinAuthority = null;
        bool pinned = evidence.ConditionIds.Contains("condition.pinned", StringComparer.Ordinal);
        if (pinned || prior?.PinCheck is not null)
        {
            if (authority is not INativePinCastingLifecycleAuthority pinAuthority ||
                pinAuthority.LoadPinCasting(request) is not { } pinEvidence ||
                pinEvidence.Request is not { Speech: { } speech } pinRequest)
                return Fail("unresolved", "pin-casting-evidence-required");
            if (speech.EncounterId != id.EncounterId || speech.ActorId != id.CasterId ||
                speech.ActivityId != id.EventId || pinRequest.SpellId != id.SpellId ||
                pinRequest.RequiresVerbal != verbal || pinRequest.RequiresSomatic != gesture ||
                pinRequest.RequiresMaterialOrFocus != materialRequired)
                return Fail("invalid-input", "pin-casting-context-mismatch");
            var pin = NativeGrapplePinCasting.Plan(catalog, pinEvidence.Current, pinRequest, pinAuthority);
            if (pin.Status is not ("resolved" or "check-required"))
                return Fail(pin.Status, pin.Reason ?? "pin-casting-unresolved");
            pinCheck = pin.Check;
            if (pinned != (pinCheck is not null))
                return Fail("unresolved", "pin-condition-scope-mismatch");
            // Retain the original activation scope. Revision-only changes
            // may be received with an exact owner-verified continuity receipt;
            // a newly applicable or removed activation is not silently waived.
            if (prior?.PinCheck is { } original)
            {
                if (pinCheck is null || !SamePinActivations(original, pinCheck))
                {
                    if (request.Phase != NativeCastingPhase.Complete || pinEvidence.Scope is not null ||
                        pinEvidence.ChangedScope is not { } change ||
                        !SamePinRequirement(original, change.Original) ||
                        (pinCheck is null ? change.Current is not null :
                            change.Current is null || !SamePinRequirement(pinCheck, change.Current)) ||
                        change.CurrentGrappleRevision != speech.ExpectedGrappleRevision ||
                        change.CurrentConditionRevision != speech.ExpectedConditionRevision ||
                        change.CurrentGrappleRevision < original.ExpectedGrappleRevision ||
                        change.CurrentConditionRevision < original.ExpectedConditionRevision ||
                        !SamePinRequirement(original, change.ApplicableCheck) &&
                            (pinCheck is null || !SamePinRequirement(pinCheck, change.ApplicableCheck)) ||
                        !Id(change.EvidenceId) || change.EvidenceId == id.EventId ||
                        change.EvidenceId == evidence.ActionClaimId || change.EvidenceId == evidence.PaymentClaimId ||
                        !pinAuthority.AuthorizesPinCastingChangedScope(catalog, request, prior, pinEvidence, change))
                        return Fail("unresolved", "pin-casting-scope-changed");
                    // The original obligation is not erased merely because
                    // no Pin remains. Receive one verified applicable check.
                    pinCheck = change.ApplicableCheck;
                    pinScopeReceipt = change.EvidenceId;
                }
                else if (pinEvidence.ChangedScope is not null)
                    return Fail("invalid-input", "pin-casting-unrelated-continuity");
                else if (!SamePinRequirement(original, pinCheck))
                {
                    if (pinEvidence.Scope is not { } continuity ||
                        !SamePinRequirement(original, continuity.Original) ||
                        !SamePinRequirement(pinCheck, continuity.Current) ||
                        !Id(continuity.EvidenceId) || continuity.EvidenceId == id.EventId ||
                        continuity.EvidenceId == evidence.ActionClaimId ||
                        continuity.EvidenceId == evidence.PaymentClaimId ||
                        !pinAuthority.AuthorizesPinCastingContinuity(catalog, request, prior, pinEvidence, continuity))
                        return Fail("unresolved", "pin-casting-scope-changed");
                    pinScopeReceipt = continuity.EvidenceId;
                }
                else if (pinEvidence.Scope is not null)
                    return Fail("invalid-input", "pin-casting-unrelated-continuity");
            }
            else if (pinEvidence.Scope is not null || pinEvidence.ChangedScope is not null)
                return Fail("invalid-input", "pin-casting-unrelated-continuity");
            loadedPinEvidence = pinEvidence;
            loadedPinAuthority = pinAuthority;
            if (request.Phase != NativeCastingPhase.Complete && pinEvidence.Check is not null)
                return Fail("invalid-input", "pin-casting-check-not-yet-applicable");
        }
        var restriction = NativeConditionEffects.CastingRestrictions(catalog, evidence.ConditionIds,
            timing.Unit, verbal, gesture || id.Method == NativeCastingMethod.Inscribed || materialRequired,
            verifiedPinRestrictions: pinned && pinCheck is not null);
        if (restriction is not null) return restriction;
        if (verbal)
            if (Gate(q.VocalCapability, "vocal-capability") is { } error) return error;
        if (id.Method == NativeCastingMethod.Vocal)
            if (Gate(q.VocalPerformance, "vocal-performance") is { } error) return error;
        if (id.Method == NativeCastingMethod.Inscribed)
        {
            // Inscription evidence verifies appropriate manipulator, implement
            // and surface together; no ordinary somatic gesture is additionally required.
            if (Gate(q.Inscription, "inscription") is { } error) return error;
            if (evidence.Physical is not { } inscription || !Id(inscription.InscriptionManipulatorId) ||
                !Id(inscription.InscriptionImplementRef) || !Id(inscription.InscriptionSurfaceRef))
                return Fail("unresolved", "inscription-evidence-unavailable");
        }
        else if (gesture)
        {
            if (Gate(q.GestureCapability, "gesture-capability") is { } error) return error;
            if (!Id(evidence.Physical?.GestureManipulatorId))
                return Fail("unresolved", "gesture-manipulator-unavailable");
        }
        if (id.Method == NativeCastingMethod.Material)
        {
            if (Gate(q.MediumParticipation, "material-medium") is { } error) return error;
            if (!Id(evidence.Physical?.MediumRef)) return Fail("unresolved", "material-medium-evidence-unavailable");
        }

        IReadOnlyList<NativeCastingMaterialDebit> debits = [];
        if (facts.Material)
        {
            var material = definition.GetProperty("components").GetProperty("m");
            var priced = false;
            var consumed = false;
            if (material.ValueKind == JsonValueKind.Object)
            {
                if (material.TryGetProperty("cost", out var cost))
                {
                    if (cost.ValueKind != JsonValueKind.Number || !cost.TryGetInt64(out var amount) || amount < 0)
                        return Fail("unresolved", "material-cost-unresolved");
                    priced = amount > 0;
                }
                if (material.TryGetProperty("consume", out var consume))
                {
                    if (consume.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        return Fail("unresolved", "material-consumption-unresolved");
                    consumed = consume.GetBoolean();
                }
            }
            var m = q.Material;
            if (m is null || m.Classification is not (NativeCastingMaterialClass.Replaceable or NativeCastingMaterialClass.Restricted))
                return Fail("unresolved", "material-classification-unresolved");
            var restricted = priced || consumed || m.Classification == NativeCastingMaterialClass.Restricted;
            if (adj?.WaiveMaterial == true && !restricted)
            {
                // Method-defining medium participation remains independently required.
                if (m.Debits?.Count > 0) return Fail("invalid-input", "unexpected-material-debit");
            }
            else
            {
                if (adj?.WaiveMaterial == true && restricted)
                    return Fail("unresolved", "restricted-material-waiver-not-supported");
                if (!Enum.IsDefined(m.Mode))
                    return Fail("invalid-input", "material-mode-invalid");
                if (Gate(m.Accessible, "material-accessibility") is { } error) return error;
                if (Gate(m.SatisfiesRequirement, "material-requirement") is { } match) return match;
                if (m.Mode != NativeCastingMaterialMode.Direct)
                {
                    if (restricted) return Fail("ineligible", "restricted-material-substitution");
                    if (m.Mode == NativeCastingMaterialMode.Medium && id.Method != NativeCastingMethod.Material)
                        return Fail("ineligible", "material-medium-method-required");
                    if (Gate(m.SubstitutionAuthorized, "material-substitution") is { } substitute) return substitute;
                }
                if (evidence.Inventory is null || m.InventoryOccurrenceIds is not { Count: > 0 and <= 64 } selected ||
                    selected.Any(x => !Id(x)) || selected.Distinct(StringComparer.Ordinal).Count() != selected.Count)
                    return Fail("unresolved", "material-inventory-evidence-unavailable");
                var inventory = NativeInventoryResolver.Project(catalog, evidence.Inventory);
                if (inventory.Status == "invalid") return Fail("unresolved", "material-inventory-invalid");
                var occurrences = evidence.Inventory.ToDictionary(i => i.OccurrenceId, StringComparer.Ordinal);
                if (selected.Any(x => !occurrences.ContainsKey(x)))
                    return Fail("ineligible", "material-occurrence-unavailable");
                debits = m.Debits?.ToArray() ?? [];
                if (consumed != (debits.Count > 0) ||
                    debits.Any(d => d is null || !Id(d.InventoryOccurrenceId) ||
                        d.NextQuantity < 0 || d.ExpectedQuantity <= d.NextQuantity ||
                        !selected.Contains(d.InventoryOccurrenceId, StringComparer.Ordinal) ||
                        !occurrences.TryGetValue(d.InventoryOccurrenceId, out var item) ||
                        item.Quantity != d.ExpectedQuantity) ||
                    debits.Select(d => d.InventoryOccurrenceId).Distinct(StringComparer.Ordinal).Count() != debits.Count)
                    return Fail("unresolved", "material-consumption-plan-invalid");
            }
        }

        NativeOrdinaryCastingResourcePlan? spend = null;
        if (id.PaymentRoute == NativeCastingPaymentRoute.Ordinary)
        {
            if (evidence.Ordinary is not { Status: "resolved" } ordinary ||
                ordinary.Resources.Any(r => r.Current is null) ||
                ordinary.Resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != ordinary.Resources.Count)
                return Fail("unresolved", "ordinary-payment-state-unresolved");
            var balances = ordinary.Resources.ToDictionary(r => r.Id, r => r.Current!.Value, StringComparer.Ordinal);
            spend = NativeOrdinaryCastingResourceProjection.Spend(ordinary.EffectiveLevel,
                ordinary.Profile, balances, ordinary.HighTierMask, id.ActualTier);
            if (spend.Status != "resolved") return Fail(spend.Status, spend.Reason ?? "ordinary-payment-failed");
        }
        if (request.Phase == NativeCastingPhase.Preflight)
            return pinCheck is null ? new("resolved", Context: context) :
                new("check-required", "pin-casting-check-required", Context: context, PinCheck: pinCheck);
        if (request.Phase == NativeCastingPhase.Initiate)
            return new("resolved", Context: context, NextEvent: new(context,
                NativeCastingEventState.Initiated, request.ExpectedRevision, evidence.ActionClaimId!,
                evidence.PaymentClaimId, PinCheck: pinCheck), PaymentPreview: spend, PinCheck: pinCheck);
        if (Gate(q.Completion, "casting-completion") is { } incomplete) return incomplete;
        if (pinCheck is not null)
        {
            var receipt = loadedPinEvidence!.Check;
            if (receipt is null)
                return new("check-required", "pin-casting-check-required", Context: context, PinCheck: pinCheck);
            if (!(SamePinRequirement(pinCheck, receipt.Requirement) ||
                    pinScopeReceipt is not null && loadedPinEvidence.Scope is not null && prior!.PinCheck is { } original &&
                    SamePinRequirement(original, receipt.Requirement)) ||
                !Id(receipt.CheckEventId) || !Id(receipt.EvidenceId) ||
                receipt.CheckEventId == pinScopeReceipt || receipt.EvidenceId == pinScopeReceipt ||
                new[] { id.EventId, receipt.CheckEventId, receipt.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
                receipt.CheckEventId == evidence.ActionClaimId || receipt.CheckEventId == evidence.PaymentClaimId ||
                receipt.EvidenceId == evidence.ActionClaimId || receipt.EvidenceId == evidence.PaymentClaimId ||
                !loadedPinAuthority!.AuthorizesPinCastingCheck(catalog, request, prior!, loadedPinEvidence, pinCheck, receipt))
                return Fail("unauthorized", "pin-casting-check-unverified");
            if (!receipt.Succeeded)
            {
                // Use the existing interruption gate and pending settlement.
                // No completion debit, delivery or refund is invented here.
                if (Gate(q.Interruption, "interruption") is { } denied) return denied;
                return new("resolved", "pin-casting-check-failed-requires-interruption",
                    Context: prior!.Context, NextEvent: prior with {
                        State = NativeCastingEventState.Interrupted, SettlementPending = true,
                        PinCheck = pinCheck, PinCheckReceiptId = receipt.EvidenceId,
                        PinScopeReceiptId = pinScopeReceipt, OriginalPinCheck = prior.OriginalPinCheck ?? prior.PinCheck }, PinCheck: pinCheck);
            }
            pinCheckReceipt = receipt.EvidenceId;
        }
        return new("resolved", Context: context,
            NextEvent: prior! with { State = NativeCastingEventState.Completed,
                PinCheck = pinCheck, PinCheckReceiptId = pinCheckReceipt, PinScopeReceiptId = pinScopeReceipt,
                OriginalPinCheck = prior.OriginalPinCheck ?? prior.PinCheck },
            CompletionPayment: spend, CompletionMaterials: debits,
            CompletionHandoff: new(context, request.ExpectedRevision), PinCheck: pinCheck);
    }

    private static bool SamePinActivations(NativePinCastingCheckHandoff a, NativePinCastingCheckHandoff b) =>
        a is not null && b is not null && a.EncounterId == b.EncounterId && a.CasterId == b.CasterId &&
        a.CastEventId == b.CastEventId && a.SpellId == b.SpellId && a.Dc == b.Dc &&
        a.PinHoldIds is not null && b.PinHoldIds is not null && a.PinHoldIds.SequenceEqual(b.PinHoldIds, StringComparer.Ordinal) &&
        a.Activations is not null && b.Activations is not null && a.Activations.SequenceEqual(b.Activations);
    private static bool SamePinRequirement(NativePinCastingCheckHandoff a, NativePinCastingCheckHandoff b) =>
        SamePinActivations(a, b) && a.ExpectedGrappleRevision == b.ExpectedGrappleRevision &&
        a.ExpectedConditionRevision == b.ExpectedConditionRevision;

    private static NativeCastingTransition? Gate(NativeCastingGate gate, string name) =>
        gate switch {
            NativeCastingGate.Allowed => null,
            NativeCastingGate.Denied => Fail("ineligible", name + "-denied"),
            _ => Fail("unresolved", name + "-unresolved")
        };

    private static NativeCastingTransition Fail(string status, string reason) => new(status, reason);
    private static bool Id(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);
    private static bool ValidIdentity(NativeCastingIdentity id) =>
        Id(id.CasterId) && Id(id.EventId) && Id(id.RulesetId) && Id(id.Fingerprint) &&
        Id(id.GrantId) && Id(id.OccurrenceId) && Id(id.SpellId) && Id(id.FormId) &&
        Id(id.TargetRef) && (id.EncounterId is null || Id(id.EncounterId)) &&
        Enum.IsDefined(id.Method) && Enum.IsDefined(id.PaymentRoute) &&
        id.ActualTier is >= 0 and <= 9 && id.TimingIndex >= 0;
}
