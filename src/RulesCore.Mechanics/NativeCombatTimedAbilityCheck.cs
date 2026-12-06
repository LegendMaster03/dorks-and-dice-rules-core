using RulesCore.Content;

namespace RulesCore.Mechanics;

// The actual check owner verifies the ordinary governing ability and complete
// non-die modifier (including training, scoped contributions and adjustments).
// No inference of a skill formula or permission to make the check.
internal sealed record NativeCombatTimedAbilityCheckRequest(
    NativeCombatTimedActivityScope Scope, NativeCombatTimedCheck Check,
    string SourceId, string RollReceiptId, long ExpectedActivityRevision,
    int VerifiedModifier, NativeCombatEventCommand Checkpoint, string? SkillId = null,
    NativeCombatTimedTumbleTarget? Tumble = null);
internal sealed record NativeCombatTimedTumbleTarget(string ActorId,
    long ExpectedActivityRevision, int ReflexModifier);

internal sealed record NativeCombatTimedAbilityCheckPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeCombatTimedCheckResult? Check = null, int? Total = null,
    NativeManeuverTumbleCheck? Tumble = null, NativePhysicalContestResult? PassageCheck = null,
    string? Reason = null);

internal interface INativeCombatTimedAbilityCheckAuthority : INativeEquipmentTimedUseAuthority,
    INativeCombatEventAuthority
{
    // Verify actual eligible check, governing ability and total modifier,
    // skill/source, conditions, independent grants and dice, complete effect
    // scope/revision, actual paid/eligible procedure and non-replay. For
    // Tumble verify the exact occupant and its current Reflex modifier.
    // Historical check receipt is consumed by the subsequent procedure;
    // do not recalculate using an effect that was already consumed.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState? occupant, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedAbilityCheckRequest request);

    // Atomically retain actual selected dice, check total, exact effect
    // consumption/expiry and checkpoint. No activity or position mutation
    // here; subsequent procedure retains its existing payment and authority.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState? occupant, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedAbilityCheckRequest request, NativeCombatTimedAbilityCheckPlan candidate);
}

internal static class NativeCombatTimedAbilityCheck
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTimedAbilityCheckPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeCombatTimedAbilityCheckPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedAbilityCheckRequest request, INativeCombatTimedAbilityCheckAuthority authority,
        NativeCombatActivityState? occupant = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.Scope is not { Effects: { Count: <= 4096 } } scope || !Id(scope.EffectOwnerId) ||
            effectRevision is < 0 or long.MaxValue ||
            r.Check is not { ConditionIds: { Count: <= 100 } } check || check.ActorId != actor.ActorId ||
            check.Ability is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma") ||
            !Id(r.SourceId) || !Id(r.RollReceiptId) ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != events.EncounterId || checkpoint.EvidenceId != r.RollReceiptId ||
            !Id(checkpoint.ActivityId) || !Id(checkpoint.CommandId) ||
            new[] { checkpoint.ActivityId, checkpoint.CommandId, r.RollReceiptId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            (r.SkillId is not null && (!Id(r.SkillId) ||
                !catalog.TryGetById(r.SkillId, out var skill) || skill?.Category != "skill")) ||
            (r.Tumble is null) != (occupant is null))
            return Fail("invalid-input", "Exact actual ability check, skill if applicable, and distinct receipt/checkpoint required.");
        if (scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.Tumble is { } tumble &&
            (r.SkillId != "skill.tumble" || check.Ability != "dexterity" || occupant is null ||
                !NativeCombatActivityResolution.Valid(occupant) || occupant.EncounterId != actor.EncounterId ||
                occupant.ActorId != tumble.ActorId || occupant.ActorId == actor.ActorId ||
                occupant.Budget.PolicyId != actor.Budget.PolicyId))
            return Fail("invalid-input", "Tumble requires the actual Dexterity-based skill check and exact occupant.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            effectRevision != scope.ExpectedEffectRevision ||
            r.Tumble is { } target && occupant!.Revision != target.ExpectedActivityRevision)
            return Fail("stale-revision", "Current actor, occupant, event or effect-owner revision changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != checkpoint.ActivityId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != r.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved check activity required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted check eligibility first.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, r.RollReceiptId, checkpoint.CommandId))
            return Fail("duplicate-event", "New checkpoint receipts must not alias active event history.");
        if (!authority.Authorizes(catalog, actor, occupant, events, effectRevision, r))
            return Fail("unauthorized", "Actual eligible check, modifier and complete effect coverage not verified.");

        var selected = NativeCombatTimedContest.ResolveCheck(catalog, events.EncounterId, r.RollReceiptId,
            scope, check, authority);
        if (selected.Result is not { } roll)
            return Fail(selected.Status, selected.Reason ?? "Ability check unresolved.");
        long total = (long)roll.NaturalFace + r.VerifiedModifier;
        if (total is < int.MinValue or > int.MaxValue)
            return Fail("invalid-input", "Check total exceeds supported numeric range.");

        NativeManeuverTumbleCheck? evidence = null;
        NativePhysicalContestResult? passage = null;
        if (r.Tumble is { } t)
        {
            evidence = new(r.RollReceiptId, (int)total, t.ReflexModifier);
            passage = NativePhysicalContests.Tumble(evidence.SkillTotal, evidence.DefenderReflexModifier);
            if (passage.Status != "resolved")
                return Fail(passage.Status, passage.Reason ?? "Tumble check unresolved.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Check checkpoint rejected.");
        bool changed = roll.Effects.ConsumedOccurrenceIds!.Count != 0 || roll.Effects.ExpiredOccurrenceIds!.Count != 0;
        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("events", events.EncounterId, events.Revision, advanced.State.Revision),
            new("timed-effects", scope.EffectOwnerId, effectRevision, changed ? effectRevision + 1 : effectRevision)
        };
        if (occupant is not null)
            revisions.Add(new("activity", occupant.ActorId, occupant.Revision, occupant.Revision));
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, occupant?.ActorId ?? actor.ActorId,
            r.SourceId, checkpoint.ActivityId, r.RollReceiptId, checkpoint.CommandId,
            Array.AsReadOnly(new[] { r.RollReceiptId, checkpoint.CommandId }), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeCombatTimedAbilityCheckPlan("ready-for-owner-commit", envelope, advanced.State,
            roll, (int)total, evidence, passage);
        return authority.CanReceiveAtomically(catalog, actor, occupant, events, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Actual check evidence and effect changes require atomic receiving.");
    }
}
