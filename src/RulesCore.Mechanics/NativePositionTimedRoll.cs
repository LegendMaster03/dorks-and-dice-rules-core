using RulesCore.Content;

namespace RulesCore.Mechanics;

// Effective obstruction is the owner-verified protection against this
// actual incoming effect. It already accounts for expressly authored
// penetration, indirect delivery and other source exceptions.
internal sealed record NativePositionSaveGeometry(string EncounterId, string SaveEventId, string ActorId,
    string SourceId, string OriginatingEffectEventId, string PositionOwnerId, long PositionRevision,
    string EvidenceId, NativeCoverDegree EffectiveCover, bool DirectDelivery, bool CoverProtectsAgainstEffect,
    bool Squeezing);
internal sealed record NativePositionSaveRequest(NativeVerifiedSavingThrowRequest Save,
    string OriginatingEffectEventId, string PositionOwnerId, long ExpectedPositionRevision);
internal sealed record NativePositionSavePlan(string Status, NativeVerifiedSavingThrowRequest? Save = null,
    NativePositionSaveGeometry? Geometry = null, string? Reason = null);
internal interface INativePositionSaveAuthority
{
    // Load exact source-relative line of effect, source exceptions,
    // effective cover, applicable protective effect and actual squeezing.
    // Do not derive a physical defense from a creature's size or save ID.
    NativePositionSaveGeometry? LoadSaveGeometry(NativeCatalogSnapshot catalog, NativePositionSaveRequest request);
}

internal static class NativePositionSaveReceiving
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativePositionSavePlan Fail(string status, string reason) => new(status, Reason: reason);
    internal static NativePositionSavePlan Plan(NativeCatalogSnapshot catalog, NativePositionSaveRequest r,
        INativePositionSaveAuthority authority)
    {
        if (r.Save is not { } save || !Id(r.PositionOwnerId) || !Id(r.OriginatingEffectEventId) ||
            r.ExpectedPositionRevision is < 0 or long.MaxValue || !Id(save.EncounterId) ||
            !Id(save.ActorId) || !Id(save.EventId) || !Id(save.SourceId) ||
            save.SaveId is not ("reflex" or "fortitude" or "will" or "strength" or "dexterity" or
                "constitution" or "intelligence" or "wisdom" or "charisma"))
            return Fail("invalid-input", "Exact save, originating effect and position identity required.");
        if (save.RulesetId != catalog.RulesetId || save.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        var g = authority.LoadSaveGeometry(catalog, r);
        if (g is null)
            return Fail("evidence-required", "Owner-loaded source-relative protection and position evidence required.");
        if (g.PositionRevision != r.ExpectedPositionRevision)
            return Fail("stale-revision", "Position owner revision changed.");
        if (g.PositionOwnerId != r.PositionOwnerId || g.EncounterId != save.EncounterId ||
            g.SaveEventId != save.EventId || g.ActorId != save.ActorId || g.SourceId != save.SourceId ||
            g.OriginatingEffectEventId != r.OriginatingEffectEventId || !Id(g.EvidenceId) ||
            !Enum.IsDefined(g.EffectiveCover))
            return Fail("invalid-input", "Geometry must match the exact source and save recipient.");
        if (g.DirectDelivery && g.EffectiveCover == NativeCoverDegree.Total)
            return Fail("total-cover", "Direct delivery is obstructed; settle the originating effect without fabricating a save.");
        bool reflex = save.SaveId == "reflex";
        if (reflex && g.CoverProtectsAgainstEffect && g.EffectiveCover == NativeCoverDegree.Total)
            return Fail("adjudication-required", "An indirect effect requires its actual applicable protective cover degree.");
        NativeCoverDegree? cover = reflex
            ? g.CoverProtectsAgainstEffect ? g.EffectiveCover : NativeCoverDegree.None
            : null;
        // An explicit conflicting input is rejected; absent facts can be
        // projected from owner geometry. Shared save mode applies squeezing
        // only to Reflex, and only Reflex receives the partial cover bonus.
        if (save.ProtectiveReflexCover is not null && save.ProtectiveReflexCover != cover ||
            save.VerifiedSqueezing && !g.Squeezing)
            return Fail("invalid-input", "Supplied protective cover or squeezing conflicts with verified geometry.");
        return new("resolved", save with { ProtectiveReflexCover = cover, VerifiedSqueezing = g.Squeezing }, g);
    }
}

internal sealed record NativePositionTimedRollRequest(NativeCombatTimedRollRequest Roll,
    NativePositionAttackRequest? Attack = null, NativePositionSaveRequest? Save = null);
internal sealed record NativePositionTimedRollPlan(string Status, NativeCombatTimedRollPlan? Roll = null,
    NativeCombatExecutionEnvelope? Envelope = null, string? GeometryEvidenceId = null, string? Reason = null);
internal interface INativePositionTimedRollAuthority : INativePositionAttackAuthority, INativePositionSaveAuthority,
    INativeCombatTimedRollAuthority
{
    // Verify exact current geometry read dependency and actual receipt
    // identities, existing paid roll entitlement, all effects and source
    // exclusions. Receive the composed roll and dependencies atomically
    // with the existing owner. No extra action or second roll.
    bool CanReceivePositionRollAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, long effectRevision, NativePositionTimedRollRequest request,
        NativePositionTimedRollPlan candidate);
}

internal static class NativePositionTimedRoll
{
    private static NativePositionTimedRollPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativePositionTimedRollPlan Plan(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, long effectRevision, NativePositionTimedRollRequest request,
        INativePositionTimedRollAuthority authority)
    {
        var roll = request.Roll;
        if (roll is null || (request.Attack is null) == (request.Save is null) ||
            (request.Attack is { } a ? roll.Attack is null || roll.Save is not null || roll.Attack != a.Attack
                : request.Save is not { } s || roll.Save is null || roll.Attack is not null || roll.Save != s.Save))
            return Fail("invalid-input", "Exact matching position and shared timed roll required.");
        string owner, evidence;
        long revision;
        NativeCombatTimedRollRequest composed;
        if (request.Attack is { } attack)
        {
            var plan = NativePositionAttackReceiving.Plan(catalog, attack, authority);
            if (plan.Status != "resolved" || plan.PositionFacts is not { } facts || plan.Geometry is not { } geometry)
                return Fail(plan.Status, plan.Reason ?? "Attack position or direct delivery unresolved.");
            owner = geometry.PositionOwnerId; evidence = geometry.EvidenceId; revision = geometry.PositionRevision;
            composed = roll with { Attack = attack.Attack with { PositionFacts = facts } };
        }
        else
        {
            var plan = NativePositionSaveReceiving.Plan(catalog, request.Save!, authority);
            if (plan.Status != "resolved" || plan.Save is not { } save || plan.Geometry is not { } geometry)
                return Fail(plan.Status, plan.Reason ?? "Save position or direct delivery unresolved.");
            owner = geometry.PositionOwnerId; evidence = geometry.EvidenceId; revision = geometry.PositionRevision;
            composed = roll with { Save = save };
        }
        var timed = NativeCombatTimedRoll.Plan(catalog, actor, events, effectRevision, composed, authority);
        if (timed.Status != "ready-for-owner-commit" || timed.Envelope is not { } envelope)
            return Fail(timed.Status, timed.Reason ?? "Actual timed roll receiving rejected.");
        if (envelope.NewReceiptIds.Contains(evidence, StringComparer.Ordinal))
            return Fail("duplicate-event", "Geometry evidence is a read dependency, not a new roll receipt.");
        var revisions = envelope.Revisions.Append(new NativeCombatExecutionRevision("position", owner, revision, revision));
        var candidate = new NativePositionTimedRollPlan("ready-for-owner-commit", timed,
            envelope with { Revisions = Array.AsReadOnly(revisions.ToArray()) }, evidence);
        return authority.CanReceivePositionRollAtomically(catalog, actor, events, effectRevision, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Actual roll, position and all effect dependencies require atomic receiving.");
    }
}
