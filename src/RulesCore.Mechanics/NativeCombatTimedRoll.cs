using RulesCore.Content;

namespace RulesCore.Mechanics;

// Actual timed-effect owner revision, not a new occurrence collection or ledger.
// Observations are the complete relevant current scope, independently verified.
public sealed record NativeCombatTimedRollRequest(
    string EffectOwnerId, long ExpectedEffectRevision, string RollReceiptId,
    NativeEquipmentTimedUseRequest Effects, NativeCombatEventCommand Checkpoint,
    long ExpectedActivityRevision, NativeVerifiedCombatAttackRequest? Attack = null,
    NativeVerifiedSavingThrowRequest? Save = null, NativeMovementTripGrant? PaidTrip = null,
    NativeContactReplacementCommitment? PaidReplacement = null);

public sealed record NativeCombatTimedRollPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeEquipmentTimedUsePlan? Effects = null, NativeVerifiedCombatAttackRequest? CommittedAttack = null,
    NativeVerifiedCombatAttackResult? Attack = null, NativeVerifiedSavingThrowRequest? CommittedSave = null,
    NativeVerifiedSavingThrowResult? Save = null, string? Reason = null,
    NativeContactReplacementCommitment? PaidReplacement = null);

public interface INativeCombatTimedRollAuthority : INativeEquipmentTimedUseAuthority,
    INativeCombatAttackAuthority, INativeSavingThrowAuthority, INativeCombatEventAuthority
{
    // Verify the current actual effect-owner revision and complete occurrence
    // coverage, exact previously paid/eligible roll and source, actual dice,
    // independent non-equipment grants, the roll receipt and its non-replay.
    // The composed request is the retained exact roll evidence, including
    // independent flags even when they cancel. Later damage must use that
    // historical receipt, not recompute from effects already consumed.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, long effectRevision, NativeCombatTimedRollRequest request);

    // Require atomic receipt, checkpoint, effect consumption/expiry and
    // exact roll evidence at the actual owner. Do not mutate here; the host
    // rechecks all original revisions and commits all or none.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, long effectRevision, NativeCombatTimedRollRequest request,
        NativeCombatTimedRollPlan candidate);
}

internal static class NativeCombatTimedRoll
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTimedRollPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeCombatTimedRollPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, long effectRevision,
        NativeCombatTimedRollRequest request, INativeCombatTimedRollAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            effectRevision is < 0 or long.MaxValue || !Id(r.EffectOwnerId) || !Id(r.RollReceiptId) ||
            (r.Attack is null) == (r.Save is null) ||
            r.Effects is not { } effects || effects.EncounterId != actor.EncounterId || effects.ActorId != actor.ActorId ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.EvidenceId != r.RollReceiptId ||
            !Id(checkpoint.CommandId) || !Id(checkpoint.ActivityId) ||
            new[] { checkpoint.CommandId, checkpoint.ActivityId, r.RollReceiptId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            effects.EventId != r.RollReceiptId)
            return Fail("invalid-input", "Exact eligible roll, effect owner and separate provisional roll checkpoint required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            effectRevision != r.ExpectedEffectRevision)
            return Fail("stale-revision", "Actor, event or effect-owner revision changed.");
        string source = r.Attack?.SourceId ?? r.Save!.SourceId;
        string target = r.Attack?.DefenderId ?? actor.ActorId;
        string activity = r.Attack?.EventId ?? r.Save!.EventId;
        if (activity != checkpoint.ActivityId || !Id(source) || !Id(target) ||
            events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != activity ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != source ||
            frame.Phase == NativeCombatEventPhase.After ||
            (r.PaidTrip is null ? frame.Opening.Kind != NativeCombatEventKind.Activity :
                frame.Opening.Kind != NativeCombatEventKind.Reaction || r.Attack is not { AttackKind: "melee",
                    DefenseProfile: NativeDefenseProfile.Touch or NativeDefenseProfile.TouchFlatFooted } ||
                !r.PaidTrip.Matches(actor, events, activity, target, source)))
            return Fail("invalid-timing", "Only the exact unresolved attack or save activity may commit its roll.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted roll eligibility first.");
        if (r.PaidReplacement is { } replacement)
        {
            if (r.PaidTrip is not null || r.Attack is not { AttackKind: "melee",
                DefenseProfile: NativeDefenseProfile.Touch or NativeDefenseProfile.TouchFlatFooted } ||
                replacement.Opening != frame.Opening || replacement.PaidActivityRevision > actor.Revision ||
                replacement.PaidEventRevision > events.Revision ||
                replacement.Envelope.RulesetId != catalog.RulesetId ||
                replacement.Envelope.Fingerprint != catalog.Fingerprint ||
                replacement.Envelope.EncounterId != actor.EncounterId ||
                replacement.Envelope.ActorId != actor.ActorId || replacement.Envelope.TargetId != target ||
                replacement.Envelope.SourceId != source || replacement.Envelope.ActivityId != activity ||
                replacement.Declaration.Payment.TurnId != actor.TurnId ||
                !actor.AttackSequences.Any(s => s.Id == replacement.Declaration.Payment.AttackSequenceId &&
                    s.Attempted && !s.Resolved) ||
                replacement.Envelope.NewReceiptIds.Any(id => id == r.RollReceiptId || id == checkpoint.CommandId))
                return Fail("invalid-input", "Exact previously committed contact replacement and distinct roll required.");
            // The existing timed-roll owner verifies the retained payment
            // and complete current target/eligibility in Authorizes below.
        }
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, r.RollReceiptId, checkpoint.CommandId))
            return Fail("duplicate-event", "New checkpoint receipts must not alias active event history.");
        if (r.Attack is { } attack &&
            (attack.EncounterId != actor.EncounterId || attack.AttackerId != actor.ActorId ||
             effects.Kind != NativeEquipmentTimedUseKind.Attack || effects.AttackTargetId != attack.DefenderId) ||
            r.Save is { } save &&
            (save.EncounterId != actor.EncounterId || save.ActorId != actor.ActorId ||
             effects.Kind != NativeEquipmentTimedUseKind.SavingThrow || effects.Ability != save.Training?.GoverningAbility ||
             save.FirstDie is null))
            return Fail("invalid-input", "Match the exact attack target or actual saving throw dice and governing ability.");
        if (r.Attack is { } a && (a.RulesetId != catalog.RulesetId || a.Fingerprint != catalog.Fingerprint) ||
            r.Save is { } s && (s.RulesetId != catalog.RulesetId || s.Fingerprint != catalog.Fingerprint))
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!authority.Authorizes(catalog, actor, events, effectRevision, r))
            return Fail("unauthorized", "Actual eligible roll and complete effect coverage not verified.");

        var timed = NativeActiveTraitRollReceiving.Plan(catalog, r.EffectOwnerId,
            effectRevision, effects, authority);
        if (timed.Status != "resolved" || timed.ConsumedOccurrenceIds is null || timed.ExpiredOccurrenceIds is null)
            return Fail(timed.Status, timed.Reason ?? "Timed effect use unresolved.");
        NativeVerifiedCombatAttackRequest? committedAttack = null;
        NativeVerifiedCombatAttackResult? resolvedAttack = null;
        NativeVerifiedSavingThrowRequest? committedSave = null;
        NativeVerifiedSavingThrowResult? resolvedSave = null;
        if (r.Attack is { } incoming)
        {
            // Keep the two flags distinct through condition and positional
            // composition. Cancelling them here would lose information.
            committedAttack = incoming with {
                AdvantageGranted = incoming.AdvantageGranted || timed.Advantage,
                DisadvantageGranted = incoming.DisadvantageGranted || timed.Disadvantage };
            resolvedAttack = NativeVerifiedCombatAttack.Resolve(catalog, committedAttack, authority);
            if (resolvedAttack.Status is not ("resolved" or "critical-resolution-required") ||
                resolvedAttack.Attack?.NaturalDie is null)
                return Fail(resolvedAttack.Status, resolvedAttack.Reason ?? "Attack roll unresolved.");
        }
        else
        {
            var incomingSave = r.Save!;
            committedSave = incomingSave with {
                AdvantageGranted = incomingSave.AdvantageGranted || timed.Advantage,
                DisadvantageGranted = incomingSave.DisadvantageGranted || timed.Disadvantage };
            resolvedSave = NativeVerifiedSavingThrow.Resolve(catalog, committedSave, authority);
            if (resolvedSave.Status is not ("resolved" or "critical-resolution-required") ||
                resolvedSave.NaturalFace is null || resolvedSave.AutomaticFailure)
                return Fail(resolvedSave.Status == "resolved" ? "invalid-input" : resolvedSave.Status,
                    resolvedSave.Reason ?? "An actual natural save roll is required.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Roll checkpoint rejected.");
        // The actual owner maps this operation to its persisted revision.
        // No mutation of the actor budget: attack/reaction payment is earlier.
        bool changes = timed.ConsumedOccurrenceIds.Count != 0 || timed.ExpiredOccurrenceIds.Count != 0;
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, target, source, activity, r.RollReceiptId, checkpoint.CommandId,
            Array.AsReadOnly(new[] { r.RollReceiptId, checkpoint.CommandId }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("events", events.EncounterId, events.Revision, advanced.State.Revision),
                new("timed-effects", r.EffectOwnerId, effectRevision, changes ? effectRevision + 1 : effectRevision)
            }));
        var candidate = new NativeCombatTimedRollPlan("ready-for-owner-commit", envelope, advanced.State, timed,
            committedAttack, resolvedAttack, committedSave, resolvedSave, PaidReplacement: r.PaidReplacement);
        return authority.CanReceiveAtomically(catalog, actor, events, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Roll evidence and all timed effect changes require atomic receiving.");
    }
}
