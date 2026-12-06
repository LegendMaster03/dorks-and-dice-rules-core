using RulesCore.Content;

namespace RulesCore.Mechanics;

// Elections are loaded from the actual owner of the existing Pin. The
// election belongs to one activation, not to a target-wide silence flag.
internal sealed record NativePinSpeechElection(string HoldId, string ActivationEventId,
    string PinnerId, string HeldId, bool ElectsSilence, string EvidenceId);
internal sealed record NativePinSpeechRequest(string EncounterId, string ActorId,
    string ActivityId, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    IReadOnlyList<NativePinSpeechElection> Elections);
internal sealed record NativePinSpeechPlan(string Status,
    IReadOnlyList<string>? SilencingHoldIds = null, string? Reason = null);

internal interface INativePinSpeechAuthority
{
    // Verify actual live roots and complete active ordinary or authored Pin
    // coverage, timing, the exact pinners' current elections (including
    // negative elections), the activity scope and all read dependencies.
    // This query is not an election grant and does not write new state.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeGrappleBoundaryState current,
        NativePinSpeechRequest request);
}

internal static class NativeGrapplePinSpeech
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativePinSpeechPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativePinSpeechPlan Resolve(NativeCatalogSnapshot catalog,
        NativeGrappleBoundaryState current, NativePinSpeechRequest request, INativePinSpeechAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Grapples: { } g, Conditions: { } c } ||
            !NativeGrappleResolution.Valid(g) || g.EncounterId != r.EncounterId ||
            c.ScopeId != r.EncounterId || c.Revision is < 0 or long.MaxValue ||
            c.Roots is null || c.Roots.Count > 10000 || c.Roots.Any(x => x is null ||
                !Id(x.TargetId) || !Id(x.ConditionId) || !Id(x.SourceOccurrenceId)) ||
            c.Roots.Distinct().Count() != c.Roots.Count ||
            !Id(r.ActorId) || !Id(r.ActivityId) || r.Elections is null || r.Elections.Count > 10000 ||
            r.Elections.Any(x => x is null || !Id(x.HoldId) || !Id(x.ActivationEventId) ||
                !Id(x.PinnerId) || !Id(x.HeldId) || !Id(x.EvidenceId)) ||
            r.Elections.Select(x => x.HoldId).Distinct(StringComparer.Ordinal).Count() != r.Elections.Count)
            return Fail("invalid-input", "Exact current Pin speech scope and distinct source elections required.");
        if (c.RulesetId != catalog.RulesetId || c.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");
        if (r.ExpectedGrappleRevision != g.Revision || r.ExpectedConditionRevision != c.Revision)
            return Fail("stale-revision", "Current relationship or condition state changed.");
        var holds = g.Holds.Where(h => h.HeldId == r.ActorId).ToArray();
        var roots = holds.SelectMany(h => h.Pinned
            ? new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id),
                new(h.HeldId, "condition.pinned", h.Id) }
            : new NativeConditionOccurrence[] { new(h.HeldId, "condition.grappled", h.Id) }).ToHashSet();
        if (!roots.SetEquals(c.Roots.Where(o => o.TargetId == r.ActorId &&
            o.ConditionId is "condition.grappled" or "condition.pinned")))
            return Fail("inconsistent-hold-evidence", "Current exact independent hold roots must agree.");
        var pins = holds.Where(h => h.Pinned).ToDictionary(h => h.Id, StringComparer.Ordinal);
        if (!pins.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.Elections.Select(e => e.HoldId)) ||
            pins.Values.Any(h => h.Pin is null))
            return Fail("evidence-required", "Every live Pin requires its original activation and current election.");
        foreach (var election in r.Elections)
        {
            var pin = pins[election.HoldId];
            if (election.PinnerId != pin.HolderId || election.HeldId != pin.HeldId ||
                election.ActivationEventId != pin.Pin!.EventId)
                return Fail("invalid-input", "Election must belong to the exact live Pin and its pinner.");
        }
        if (!authority.Authorizes(catalog, current, r))
            return Fail("unauthorized", "Current source-specific speech elections not verified.");
        return new("resolved", Array.AsReadOnly(r.Elections.Where(e => e.ElectsSilence)
            .Select(e => e.HoldId).OrderBy(id => id, StringComparer.Ordinal).ToArray()));
    }
}

// This is the Pin-specific portion of an actual casting preflight. The
// casting owner derives component needs after applicable verified waivers,
// and supplies the spell level governing the authored Pin check. It retains
// ordinary casting restrictions, payment and component handling.
internal sealed record NativePinCastingRequest(NativePinSpeechRequest Speech,
    string SpellId, int SpellLevel, bool RequiresVerbal, bool RequiresSomatic,
    bool RequiresMaterialOrFocus, bool? RequiredMaterialOrFocusAlreadyInHand,
    string? HeldComponentEvidenceId = null);

public sealed record NativePinCastingActivation(string HoldId, string ActivationEventId);
public sealed record NativePinCastingCheckHandoff(string EncounterId, string CasterId,
    string CastEventId, string SpellId, int Dc, IReadOnlyList<string> PinHoldIds,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    IReadOnlyList<NativePinCastingActivation>? Activations = null);

internal sealed record NativePinCastingPlan(string Status,
    NativePinCastingCheckHandoff? Check = null, string? Reason = null);

internal interface INativePinCastingAuthority : INativePinSpeechAuthority
{
    // Verify this is the exact actual spell and applicable spell level,
    // selected method/components, any waivers, and complete original
    // possession evidence (not accessibility or newly fetched components).
    // This never supplies a casting grant or settles a check or cost.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeGrappleBoundaryState current,
        NativePinCastingRequest request);
}

internal static class NativeGrapplePinCasting
{
    internal static NativePinCastingPlan Plan(NativeCatalogSnapshot catalog,
        NativeGrappleBoundaryState current, NativePinCastingRequest request, INativePinCastingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativePinCastingPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Speech is null || string.IsNullOrWhiteSpace(r.SpellId) || r.SpellLevel is < 0 or > 9 ||
            !catalog.TryGetById(r.SpellId, out var spell) || spell?.Category != "spell" ||
            !r.RequiresMaterialOrFocus && (r.RequiredMaterialOrFocusAlreadyInHand is not null ||
                r.HeldComponentEvidenceId is not null) ||
            r.RequiredMaterialOrFocusAlreadyInHand == true && string.IsNullOrWhiteSpace(r.HeldComponentEvidenceId))
            return Fail("invalid-input", "Exact spell and actual applicable component evidence required.");
        var speech = NativeGrapplePinSpeech.Resolve(catalog, current, r.Speech, authority);
        if (speech.Status != "resolved" || speech.SilencingHoldIds is null)
            return Fail(speech.Status, speech.Reason ?? "Pin speech evidence unresolved.");
        if (!authority.Authorizes(catalog, current, r))
            return Fail("unauthorized", "Actual casting components, spell level and possession not verified.");
        var pins = current.Grapples.Holds.Where(h => h.HeldId == r.Speech.ActorId && h.Pinned)
            .Select(h => h.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        if (pins.Length == 0)
            return new("resolved");
        if (r.RequiresSomatic)
            return Fail("ineligible", "An applicable Pin prohibits somatic components.");
        if (r.RequiresVerbal && speech.SilencingHoldIds.Count != 0)
            return Fail("ineligible", "An applicable pinner has elected to prevent speech.");
        if (r.RequiresMaterialOrFocus && r.RequiredMaterialOrFocusAlreadyInHand != true)
            return Fail(r.RequiredMaterialOrFocusAlreadyInHand is null ? "evidence-required" : "ineligible",
                "Required material or focus must already be in hand.");
        // One applicable check, not one duplicate penalty/check per hold.
        // The casting owner receives this through its actual concentration
        // check procedure, binding the receipt and outcome to this cast.
        return new("check-required", new(r.Speech.EncounterId, r.Speech.ActorId,
            r.Speech.ActivityId, r.SpellId, 20 + r.SpellLevel, Array.AsReadOnly(pins),
            r.Speech.ExpectedGrappleRevision, r.Speech.ExpectedConditionRevision,
            Array.AsReadOnly(r.Speech.Elections.OrderBy(e => e.HoldId, StringComparer.Ordinal)
                .Select(e => new NativePinCastingActivation(e.HoldId, e.ActivationEventId)).ToArray())));
    }
}

// Trusted casting-owner inputs. The actual component requirements are
// independently derived from the selected casting context and cross-checked
// by NativeCastingLifecycle. A check receipt is historical, not a new roll
// or a replacement payment. Its governing procedure is the actual approved
// concentration check; this bridge does not select a statistic or die.
internal sealed record NativePinCastingCheckReceipt(NativePinCastingCheckHandoff Requirement,
    string CheckEventId, string EvidenceId, bool Succeeded);
internal sealed record NativePinCastingLifecycleEvidence(NativeGrappleBoundaryState Current,
    NativePinCastingRequest Request, NativePinCastingCheckReceipt? Check = null,
    NativePinCastingScopeReceipt? Scope = null,
    NativePinCastingChangedScopeReceipt? ChangedScope = null);

// The owner proves continuity through revision-only changes; it cannot
// substitute a new activation for the original or waive a required check.
internal sealed record NativePinCastingScopeReceipt(NativePinCastingCheckHandoff Original,
    NativePinCastingCheckHandoff Current, string EvidenceId);
// Actual scope change (expiry, escape, additional/replaced activation).
// Preserve the original check obligation and exact current live scope.
// The owner establishes which one check is applicable to this cast and
// verifies the entire intervening history; this never waives the original
// obligation or creates one extra check per hold.
internal sealed record NativePinCastingChangedScopeReceipt(NativePinCastingCheckHandoff Original,
    NativePinCastingCheckHandoff? Current, long CurrentGrappleRevision, long CurrentConditionRevision,
    NativePinCastingCheckHandoff ApplicableCheck, string EvidenceId);

internal interface INativePinCastingLifecycleAuthority : INativeCastingAuthority, INativePinCastingAuthority
{
    NativePinCastingLifecycleEvidence? LoadPinCasting(NativeCastingRequest request);
    // Verify actual paid casting occurrence, complete original and current
    // Pin activation and revision coverage, actual governing check, roll,
    // disposition and receipt non-replay. This predicate never rolls or
    // settles a failed cast and never claims another casting payment.
    bool AuthorizesPinCastingCheck(NativeCatalogSnapshot catalog, NativeCastingRequest request,
        NativeCastingEvent prior, NativePinCastingLifecycleEvidence evidence,
        NativePinCastingCheckHandoff requirement, NativePinCastingCheckReceipt receipt);

    // Verify retained original activation identities and the full intervening
    // history. Changes to the applicable Pin set remain procedure-specific.
    bool AuthorizesPinCastingContinuity(NativeCatalogSnapshot catalog, NativeCastingRequest request,
        NativeCastingEvent prior, NativePinCastingLifecycleEvidence evidence,
        NativePinCastingScopeReceipt receipt) => false;

    bool AuthorizesPinCastingChangedScope(NativeCatalogSnapshot catalog, NativeCastingRequest request,
        NativeCastingEvent prior, NativePinCastingLifecycleEvidence evidence,
        NativePinCastingChangedScopeReceipt receipt) => false;
}
