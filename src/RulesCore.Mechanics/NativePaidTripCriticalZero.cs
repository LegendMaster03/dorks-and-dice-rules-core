using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact paid contact's exceptional non-damage consequence (movement Trip or attack replacement). The
// ordinary maneuver is not resolved by this operation: the existing owner
// must reevaluate the actual continuation or terminal disposition after the
// consequence. No new attack, payment, dummy damage or universal fumble.
internal sealed record NativePaidTripCriticalZeroRequest(NativeMovementTripGrant? PaidTrip,
    NativeCombatTimedRollPlan Contact, NativeVerifiedCriticalAttackRequest Critical,
    NativeCombatTargetContext Recipient, long ExpectedMappingRevision,
    NativeCombatHealthExecutionRequest? Ordinary = null,
    NativeCombatSpecializedZeroRequest? Specialized = null,
    NativeContactReplacementCommitment? Replacement = null);

internal interface INativePaidTripCriticalZeroAuthority : INativeCombatTargetExecutionAuthority,
    INativeCriticalAttackEvidenceAuthority
{
    // Verify actual committed paid Reaction or replacement, original contact receipt and
    // chain, complete current owner snapshots, target mapping, exact once-only
    // consequence, and fresh continuation/disposition requirements. No
    // automatic contest entitlement or repeat payment follows this receipt.
    bool AuthorizesPaidTripCriticalZero(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativePaidTripCriticalZeroRequest request);
}

internal static class NativePaidTripCriticalZero
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeCombatTargetExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatActivityState contacted,
        NativeCombatEventState events, long mappingRevision, NativePaidTripCriticalZeroRequest request,
        INativePaidTripCriticalZeroAuthority authority, NativeCombatHealthExecutionState? health = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if ((r.Ordinary is null) == (r.Specialized is null) ||
            r.Critical is not { Attack: { } attack, Chain: { } chain } ||
            r.Contact is not { Status: "ready-for-owner-commit", CommittedAttack: { } committed,
                Envelope: { } roll, Events: { } historical, Attack: { Status: "critical-resolution-required" } } ||
            committed != attack || r.Contact.PaidReplacement != r.Replacement ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != contacted.ActorId ||
            attack.EncounterId != events.EncounterId || attack.AttackKind != "melee" ||
            attack.DefenseProfile is not (NativeDefenseProfile.Touch or NativeDefenseProfile.TouchFlatFooted) ||
            (r.PaidTrip is null) == (r.Replacement is null) ||
            (r.PaidTrip is { } trip ? !trip.Matches(actor, events, attack.EventId, contacted.ActorId, attack.SourceId) :
                !r.Replacement!.Matches(catalog, actor, contacted, events, attack.EventId, attack.SourceId)) ||
            events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During, NeedsReevaluation: false } frame ||
            historical.Stack?.LastOrDefault() != frame || historical.EncounterId != events.EncounterId ||
            historical.Revision > events.Revision || roll.RulesetId != catalog.RulesetId ||
            roll.Fingerprint != catalog.Fingerprint || roll.EncounterId != events.EncounterId ||
            roll.ActorId != actor.ActorId || roll.TargetId != contacted.ActorId ||
            roll.SourceId != attack.SourceId || roll.ActivityId != attack.EventId ||
            roll.OperationId != frame.ProvisionalEvidenceId || !Id(roll.OperationId) || !Id(roll.CheckpointId) ||
            roll.NewReceiptIds is not { Count: 2 } ||
            !roll.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { roll.OperationId, roll.CheckpointId }) ||
            roll.OperationId == roll.CheckpointId ||
            !Id(r.Critical.CriticalEvidenceId) || roll.NewReceiptIds.Contains(r.Critical.CriticalEvidenceId, StringComparer.Ordinal))
            return Fail("invalid-input", "Exact current paid contact and distinct historical critical evidence required.");
        if (r.ExpectedMappingRevision != mappingRevision)
            return Fail("stale-revision", "Current recipient mapping changed.");
        var critical = NativeVerifiedCriticalAttack.Resolve(catalog, r.Critical, authority);
        if (critical.Status != "resolved")
            return Fail(critical.Status, critical.Reason ?? "Actual critical chain unresolved.");
        if (critical.Consequence is not { Tier: 3, ZeroHpOwnerId: { } recipient } ||
            critical.Consequence.Outcome is not (NativeCriticalOutcome.ReduceActorToZero or NativeCriticalOutcome.ReduceTargetToZero))
            return Fail("ineligible", "This receiver handles only a verified triple direct-zero consequence.");
        if (r.Recipient?.Target is not { Kind: NativeCombatTargetKind.Creature } target ||
            target.TargetId != recipient || r.Recipient.Actor.CombatantId != actor.ActorId)
            return Fail("invalid-input", "The receiving target must be the exact critical consequence recipient.");
        var targetActivity = recipient == actor.ActorId ? actor : contacted;
        var cp = r.Ordinary?.Checkpoint ?? r.Specialized!.Checkpoint;
        var evidence = r.Ordinary?.Recovery?.DirectZero ?? r.Specialized?.Evidence;
        var operation = r.Ordinary?.Recovery?.Health.EventId ?? r.Specialized?.EventId;
        if (cp is not { Operation: NativeCombatEventOperation.Provisional } ||
            cp.ActivityId != attack.EventId || cp.ExpectedRevision != events.Revision ||
            evidence is null || evidence.SourceActivityId != attack.EventId || evidence.Attack != attack ||
            evidence.CriticalChain != chain || evidence.EvidenceId != r.Critical.CriticalEvidenceId ||
            !Id(operation) || !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            new[] { operation, cp.CommandId, cp.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            new[] { operation, cp.CommandId, cp.EvidenceId }.Any(id =>
                id == evidence.EvidenceId || roll.NewReceiptIds.Contains(id!, StringComparer.Ordinal)) ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(events, operation!, cp.CommandId, cp.EvidenceId!))
            return Fail("invalid-input", "Receive the exact direct-zero consequence at a distinct provisional checkpoint.");
        if (r.Replacement is { } replacement &&
            (authority is not INativeContactReplacementAuthority replacementAuthority ||
             !replacementAuthority.AuthorizesHistoricalContactReplacement(catalog, actor, contacted, events, replacement) ||
             replacement.Envelope.NewReceiptIds.Any(id => roll.NewReceiptIds.Contains(id, StringComparer.Ordinal) ||
                 id == r.Critical.CriticalEvidenceId || id == operation || id == cp.CommandId || id == cp.EvidenceId)))
            return Fail("unauthorized", "Actual retained paid replacement and distinct consequence receipt required.");
        if (!authority.AuthorizesPaidTripCriticalZero(catalog, actor, events, r))
            return Fail("unauthorized", "Actual paid contact consequence not verified.");
        if (r.Ordinary is { } ordinary)
        {
            if (health is null || health.Events != events || ordinary.Damage is not null ||
                ordinary.Recovery is not { Health.Operation: NativeHealthOperation.ReduceToZero } recovery ||
                recovery.TargetId != recipient || recovery.SourceId != attack.SourceId ||
                !health.Activities.Contains(actor) || !health.Activities.Contains(contacted))
                return Fail("invalid-input", "Exact ordinary direct-zero owner and current participants required.");
            return NativeCombatTargetExecution.PlanOrdinary(catalog, r.Recipient, mappingRevision, health, ordinary, authority);
        }
        if (health is not null || r.Specialized is not { } specialized ||
            specialized.TargetId != recipient || specialized.SourceId != attack.SourceId ||
            authority is not INativeSpecializedZeroAuthority specializedAuthority)
            return Fail("receiver-required", "Exact specialized non-damage receiver required.");
        return NativeCombatTargetExecution.PrepareSpecializedDirectZero(catalog, r.Recipient,
            mappingRevision, actor, targetActivity, events, target.ExpectedReceiverRevision, specialized, specializedAuthority);
    }
}
