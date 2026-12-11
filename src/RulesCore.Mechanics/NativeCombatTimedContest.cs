using RulesCore.Content;

namespace RulesCore.Mechanics;

// One actual ability check roll, with the ordinary modifier already
// independently verified by the check owner. No new skill-training formula.
public sealed record NativeCombatTimedCheck(string ActorId, string Ability, int FirstDie,
    int? SecondDie, IReadOnlyList<string> ConditionIds, NativeEffectContext? Facts = null,
    bool AdvantageGranted = false, bool DisadvantageGranted = false, bool Emphasis = false);

public sealed record NativeCombatTimedCheckResult(NativeCombatTimedCheck Check,
    NativeRollMode Mode, int NaturalFace, NativeEquipmentTimedUsePlan Effects);

internal sealed record NativeCombatTimedContestRequest(NativePhysicalContestRequest Contest,
    NativeCombatTimedActivityScope InitiatorScope, NativeCombatTimedActivityScope OpponentScope,
    NativeCombatTimedCheck InitiatorCheck, NativeCombatTimedCheck OpponentCheck,
    long ExpectedInitiatorRevision, long ExpectedOpponentRevision, string RollReceiptId,
    NativeCombatEventCommand Checkpoint);

internal sealed record NativeCombatTimedContestPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativePhysicalContestRequest? CommittedContest = null, NativePhysicalContestResult? Contest = null,
    NativeCombatTimedCheckResult? Initiator = null, NativeCombatTimedCheckResult? Opponent = null,
    string? Reason = null);

internal interface INativeCombatTimedContestAuthority : INativeEquipmentTimedUseAuthority,
    INativePhysicalContestAuthority, INativeCombatEventAuthority
{
    // Verify actual eligible opposed checks, exact selected governing ability,
    // current modifiers and conditions, complete effect scopes/revisions,
    // actual dice and independent grants, receipt identity and non-replay.
    // The retained selected faces become historical evidence for later
    // maneuver receiving. No separate attempt cost or entitlement inferred.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState initiator,
        NativeCombatActivityState opponent, NativeCombatEventState events,
        long initiatorEffectRevision, long opponentEffectRevision, NativeCombatTimedContestRequest request);

    // Both rolls, the checkpoint and all consumed/expired occurrences must
    // be received together by their actual owners, including when a later
    // contest consequence requires adjudication. No persistence here.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState initiator,
        NativeCombatActivityState opponent, NativeCombatEventState events,
        long initiatorEffectRevision, long opponentEffectRevision, NativeCombatTimedContestRequest request,
        NativeCombatTimedContestPlan candidate);
}

internal static class NativeCombatTimedContest
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTimedContestPlan Fail(string status, string reason) => new(status, Reason: reason);

    // Match the already authored arithmetic, including Trip's defender
    // using the greater of Strength and Dexterity. Equal modifiers permit
    // either verified governing ability; both are physical checks.
    private static bool MatchesAbility(NativePhysicalContestKind kind,
        NativePhysicalContestParticipant participant, bool initiator, string ability) =>
        initiator && kind == NativePhysicalContestKind.EscapeArtist ? ability == "dexterity" :
        !initiator && kind == NativePhysicalContestKind.Trip
            ? ability == "strength" && participant.StrengthModifier >= participant.DexterityModifier ||
                ability == "dexterity" && participant.DexterityModifier >= participant.StrengthModifier
            : ability == "strength";

    private static bool ValidScope(NativeCombatTimedActivityScope? scope, long revision) =>
        scope is not null && Id(scope.EffectOwnerId) && revision is >= 0 and < long.MaxValue &&
        scope.Effects is not null && scope.Effects.Count <= 4096;

    internal static (string Status, NativeCombatTimedCheckResult? Result, string? Reason) ResolveCheck(
        NativeCatalogSnapshot catalog, string encounter, string receipt,
        NativeCombatTimedActivityScope scope, NativeCombatTimedCheck check,
        INativeEquipmentTimedUseAuthority authority)
    {
        var timed = NativeActiveTraitRollReceiving.Plan(catalog, scope.EffectOwnerId,
            scope.ExpectedEffectRevision, new(encounter, receipt, check.ActorId,
                NativeEquipmentTimedUseKind.AbilityCheck, scope.Effects, Ability: check.Ability), authority);
        if (timed.Status != "resolved" || timed.ConsumedOccurrenceIds is null || timed.ExpiredOccurrenceIds is null)
            return (timed.Status, null, timed.Reason);
        var mode = NativeConditionEffects.RollModeWithVerifiedGrants(catalog, check.ConditionIds,
            new("ability-check", "affected-creature", check.Ability), check.Facts,
            check.AdvantageGranted || timed.Advantage, check.DisadvantageGranted || timed.Disadvantage,
            out bool advantage, out bool disadvantage);
        if (mode.Status != "resolved" || mode.Mode is not { } effective)
            return (mode.Status, null, "Applicable condition roll mode unresolved.");
        effective = NativeRolls.Compose(advantage, disadvantage, check.Emphasis);
        var roll = NativeRolls.Resolve(effective, check.FirstDie, check.SecondDie);
        if (roll.Status != "resolved" || roll.Selected is not int face)
            return (roll.Status, null, "Actual check dice required.");
        return ("resolved", new(check, effective, face, timed), null);
    }

    internal static NativeCombatTimedContestPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState initiator, NativeCombatActivityState opponent,
        NativeCombatEventState events, long initiatorEffectRevision, long opponentEffectRevision,
        NativeCombatTimedContestRequest request, INativeCombatTimedContestAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(initiator);
        ArgumentNullException.ThrowIfNull(opponent);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(initiator) || !NativeCombatActivityResolution.Valid(opponent) ||
            initiator.ActorId == opponent.ActorId || initiator.EncounterId != events.EncounterId ||
            opponent.EncounterId != events.EncounterId || initiator.Budget.PolicyId != opponent.Budget.PolicyId ||
            !ValidScope(r.InitiatorScope, initiatorEffectRevision) || !ValidScope(r.OpponentScope, opponentEffectRevision) ||
            r.Contest is not { Initiator: { } a, Opponent: { } b } contest ||
            !Enum.IsDefined(contest.Kind) || contest.EncounterId != events.EncounterId ||
            a.ActorId != initiator.ActorId || b.ActorId != opponent.ActorId ||
            !Id(contest.EventId) || !Id(contest.SourceId) || !Id(r.RollReceiptId) ||
            r.InitiatorCheck is not { ConditionIds: { Count: <= 100 } } ac ||
            r.OpponentCheck is not { ConditionIds: { Count: <= 100 } } bc ||
            ac.ActorId != a.ActorId || bc.ActorId != b.ActorId ||
            !MatchesAbility(contest.Kind, a, true, ac.Ability) ||
            !MatchesAbility(contest.Kind, b, false, bc.Ability) ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != events.EncounterId || checkpoint.EvidenceId != r.RollReceiptId ||
            !Id(checkpoint.ActivityId) || !Id(checkpoint.CommandId) ||
            new[] { checkpoint.ActivityId, checkpoint.CommandId, contest.EventId, r.RollReceiptId }
                .Distinct(StringComparer.Ordinal).Count() != 4)
            return Fail("invalid-input", "Exact distinct opposed checks, participants and provisional receipt required.");
        if (r.InitiatorScope.RulesetId != catalog.RulesetId || r.OpponentScope.RulesetId != catalog.RulesetId ||
            r.InitiatorScope.Fingerprint != catalog.Fingerprint || r.OpponentScope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedInitiatorRevision != initiator.Revision || r.ExpectedOpponentRevision != opponent.Revision ||
            r.InitiatorScope.ExpectedEffectRevision != initiatorEffectRevision ||
            r.OpponentScope.ExpectedEffectRevision != opponentEffectRevision ||
            checkpoint.ExpectedRevision != events.Revision ||
            r.InitiatorScope.EffectOwnerId == r.OpponentScope.EffectOwnerId &&
                initiatorEffectRevision != opponentEffectRevision)
            return Fail("stale-revision", "Current participant, event or effect-owner revision changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != checkpoint.ActivityId || frame.Opening.ActorId != initiator.ActorId ||
            frame.Opening.SourceId != contest.SourceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved contest activity required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted contest eligibility first.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, contest.EventId, r.RollReceiptId, checkpoint.CommandId))
            return Fail("duplicate-event", "New checkpoint receipts must not alias active event history.");
        if (!authority.Authorizes(catalog, initiator, opponent, events, initiatorEffectRevision, opponentEffectRevision, r))
            return Fail("unauthorized", "Actual contest, applicable checks and complete effect coverage not verified.");

        var ar = ResolveCheck(catalog, events.EncounterId, r.RollReceiptId, r.InitiatorScope, ac, authority);
        if (ar.Result is not { } aRoll) return Fail(ar.Status, ar.Reason ?? "Initiator roll unresolved.");
        var br = ResolveCheck(catalog, events.EncounterId, r.RollReceiptId, r.OpponentScope, bc, authority);
        if (br.Result is not { } bRoll) return Fail(br.Status, br.Reason ?? "Opponent roll unresolved.");
        if (a.NaturalFace != aRoll.NaturalFace || b.NaturalFace != bRoll.NaturalFace)
            return Fail("invalid-input", "Contest evidence must retain the exact selected natural faces.");

        var result = NativePhysicalContests.Resolve(contest, authority);
        // A genuine completed tied Trip roll still consumes next-check
        // effects. Preserve its unresolved consequence for adjudication.
        if (result.Status != "resolved" &&
            !(result.Status == "adjudication-required" && contest.Kind == NativePhysicalContestKind.Trip &&
                result.Margin == 0 && result.InitiatorTotal is not null && result.OpponentTotal is not null))
            return Fail(result.Status, result.Reason ?? "Physical contest unresolved.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Contest checkpoint rejected.");

        var revisions = new List<NativeCombatExecutionRevision> {
            new("activity", initiator.ActorId, initiator.Revision, initiator.Revision),
            new("activity", opponent.ActorId, opponent.Revision, opponent.Revision),
            new("events", events.EncounterId, events.Revision, advanced.State.Revision)
        };
        bool Changed(NativeCombatTimedCheckResult roll) =>
            roll.Effects.ConsumedOccurrenceIds!.Count != 0 || roll.Effects.ExpiredOccurrenceIds!.Count != 0;
        if (r.InitiatorScope.EffectOwnerId == r.OpponentScope.EffectOwnerId)
        {
            // Shared owner means one revision change, not two independent
            // candidates that could overwrite one another.
            if (NativeActiveTraitRollReceiving.ObservedIds(r.InitiatorScope, aRoll.Effects)
                .Intersect(NativeActiveTraitRollReceiving.ObservedIds(r.OpponentScope, bRoll.Effects),
                    StringComparer.Ordinal).Any())
                return Fail("invalid-input", "Distinct recipient occurrences required within the shared effect owner.");
            revisions.Add(new("timed-effects", r.InitiatorScope.EffectOwnerId, initiatorEffectRevision,
                Changed(aRoll) || Changed(bRoll) ? initiatorEffectRevision + 1 : initiatorEffectRevision));
        }
        else
        {
            revisions.Add(new("timed-effects", r.InitiatorScope.EffectOwnerId, initiatorEffectRevision,
                Changed(aRoll) ? initiatorEffectRevision + 1 : initiatorEffectRevision));
            revisions.Add(new("timed-effects", r.OpponentScope.EffectOwnerId, opponentEffectRevision,
                Changed(bRoll) ? opponentEffectRevision + 1 : opponentEffectRevision));
        }
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, initiator.ActorId, opponent.ActorId, contest.SourceId,
            checkpoint.ActivityId, r.RollReceiptId, checkpoint.CommandId,
            Array.AsReadOnly(new[] { contest.EventId, r.RollReceiptId, checkpoint.CommandId }),
            Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeCombatTimedContestPlan("ready-for-owner-commit", envelope,
            advanced.State, contest, result, aRoll, bRoll);
        return authority.CanReceiveAtomically(catalog, initiator, opponent, events, initiatorEffectRevision,
            opponentEffectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Both check rolls and all effect changes require atomic receiving.");
    }
}
