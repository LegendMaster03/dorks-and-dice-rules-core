using RulesCore.Content;

namespace RulesCore.Mechanics;

internal enum NativeContactReplacementKind { Grapple, Trip }

// Declaration of an actual replacement, before the contact roll. No
// fabricated contact result or opposed contest is required to pay it.
internal sealed record NativeContactReplacementRequest(NativeContactReplacementKind Kind,
    NativeCombatTargetContext Target, NativeCombatActivityCommand Payment, NativeCombatEventCommand Checkpoint,
    long ExpectedGrappleRevision, string? HoldId = null, string? LimbId = null,
    string? TripGrantId = null, bool VerifiedSizeException = false);
internal sealed record NativeContactReplacementCommitment(NativeContactReplacementRequest Declaration,
    NativeCombatEventOpening Opening, NativeCombatExecutionEnvelope Envelope, long PaidActivityRevision,
    long PaidEventRevision)
{
    internal bool Matches(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, string activity, string source)
    {
        var d = Declaration;
        var p = d.Payment;
        return Envelope.RulesetId == catalog.RulesetId && Envelope.Fingerprint == catalog.Fingerprint &&
            Envelope.EncounterId == events.EncounterId && Envelope.ActorId == actor.ActorId &&
            Envelope.TargetId == target.ActorId && Envelope.SourceId == source &&
            Envelope.ActivityId == activity && Envelope.OperationId == activity &&
            Envelope.CheckpointId == d.Checkpoint.CommandId &&
            Envelope.NewReceiptIds is { Count: 3 } &&
            Envelope.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(
                new[] { activity, d.Checkpoint.CommandId, d.Checkpoint.EvidenceId! }) &&
            p.EventId == activity && p.SourceId == source && p.ActorId == actor.ActorId &&
            p.EncounterId == actor.EncounterId && p.TurnId == actor.TurnId &&
            p.Kind == NativeCombatActivityKind.ReplaceAttack && p.Payment == NativeCombatPayment.AttackSlot &&
            PaidActivityRevision == p.ExpectedRevision + 1 && PaidActivityRevision <= actor.Revision &&
            PaidEventRevision == d.Checkpoint.ExpectedRevision + 1 && PaidEventRevision <= events.Revision &&
            events.Stack?.LastOrDefault()?.Opening == Opening && Opening.ActivityId == activity &&
            Opening.Kind == NativeCombatEventKind.Activity &&
            d.Target.Actor.CombatantId == actor.ActorId && d.Target.Target.TargetId == target.ActorId &&
            actor.AttackSequences.Any(s => s.Id == p.AttackSequenceId && s.Attempted && !s.Resolved);
    }
    internal bool MatchesTrip(NativePhysicalManeuverRequest r) =>
        Declaration.Kind == NativeContactReplacementKind.Trip && r.Kind == NativePhysicalManeuverKind.Trip &&
        r.AttackSequenceId == Declaration.Payment.AttackSequenceId &&
        r.TripAttackReplacementGrantId == Declaration.TripGrantId &&
        r.ActorSizeId == Declaration.Target.Actor.SizeId && r.TargetSizeId == Declaration.Target.TargetCombatant.SizeId &&
        r.VerifiedSizeException == Declaration.VerifiedSizeException;
    internal bool MatchesGrapple(NativeGrappleCommand r) =>
        Declaration.Kind == NativeContactReplacementKind.Grapple && r.Operation == NativeGrappleOperation.Initiate &&
        r.AttackSequenceId == Declaration.Payment.AttackSequenceId && r.HoldId == Declaration.HoldId &&
        r.LimbId == Declaration.LimbId && r.VerifiedSizeException == Declaration.VerifiedSizeException;
}
internal sealed record NativeContactReplacementPlan(string Status, NativeCombatActivityState? Activity = null,
    NativeCombatEventState? Events = null, NativeContactReplacementCommitment? Commitment = null, string? Reason = null);
internal interface INativeContactReplacementAuthority : INativeCombatActivityAuthority, INativeCombatEventAuthority,
    INativeCombatTargetMappingAuthority
{
    // Verify actual acquired Trip capability or ordinary Grapple entitlement,
    // anatomy, reach, source, conditions, unspent slot, original target and
    // all other declaration prerequisites. No roll or hold is created here.
    bool AuthorizesContactReplacement(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples, NativeCombatEventState events,
        NativeContactReplacementRequest request);
    bool CanReceiveContactReplacementAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples, NativeCombatEventState events,
        NativeContactReplacementRequest request, NativeContactReplacementPlan candidate);
    // Load/verify actual retained commitment, original entitlement, scope,
    // non-replay and current continuation eligibility. Never infer from
    // a candidate or the mere fact that an attack slot has been spent.
    bool AuthorizesHistoricalContactReplacement(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeContactReplacementCommitment commitment);
}

internal static class NativeContactReplacement
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    private static NativeContactReplacementPlan Fail(string status, string reason) => new(status, Reason: reason);
    internal static NativeContactReplacementPlan Plan(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeGrappleState grapples, NativeCombatEventState events,
        long mappingRevision, NativeContactReplacementRequest r, INativeContactReplacementAuthority authority)
    {
        if (r is null || r.Target?.Target is not { Kind: NativeCombatTargetKind.Creature } binding ||
            r.Payment is not { Kind: NativeCombatActivityKind.ReplaceAttack, Payment: NativeCombatPayment.AttackSlot } p ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } cp ||
            !Enum.IsDefined(r.Kind) || !NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != events.EncounterId ||
            binding.TargetId != target.ActorId || actor.ActorId == target.ActorId ||
            p.EncounterId != events.EncounterId || p.ActorId != actor.ActorId || p.TurnId != actor.TurnId ||
            !Id(p.EventId) || !Id(p.SourceId) || !Id(p.AttackSequenceId) ||
            p.AttackOpportunityIds is not null && p.AttackOpportunityIds.Count != 1 ||
            p.GrantedActionId is not null || p.GrantedReactionId is not null ||
            cp.ActivityId != p.EventId || cp.EncounterId != p.EncounterId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            new[] { p.EventId, cp.CommandId, cp.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false } frame ||
            frame.Opening.ActivityId != p.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != p.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity ||
            (r.Kind == NativeContactReplacementKind.Grapple
                ? !Id(r.HoldId) || !Id(r.LimbId) || r.TripGrantId is not null
                : !Id(r.TripGrantId) || r.HoldId is not null || r.LimbId is not null))
            return Fail("invalid-input", "Exact uncommitted Grapple or granted Trip replacement declaration required.");
        if (p.ExpectedRevision != actor.Revision || cp.ExpectedRevision != events.Revision ||
            r.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current declaration owner state changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact current target mapping required.");
        var size = NativeSpatialResolution.ManeuverSize(r.Kind == NativeContactReplacementKind.Trip ?
            NativeSpatialManeuver.Trip : NativeSpatialManeuver.Grapple,
            r.Target.Actor.SizeId, r.Target.TargetCombatant.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail("ineligible", "Actual contact target size is ineligible.");
        if (r.Kind == NativeContactReplacementKind.Grapple &&
            !NativeGrappleResolution.CanOccupy(grapples, new(r.HoldId!, actor.ActorId, target.ActorId, r.LimbId)))
            return Fail("unavailable", "Selected hold identity or limb is occupied.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, cp.CommandId, cp.EvidenceId!))
            return Fail("duplicate-event", "Distinct payment checkpoint required.");
        if (!authority.AuthorizesContactReplacement(catalog, actor, target, grapples, events, r))
            return Fail("unauthorized", "Actual replacement entitlement not verified.");
        var paid = NativeCombatActivityResolution.Plan(actor, p, authority);
        if (paid.Status != "resolved" || paid.State is null)
            return Fail(paid.Status, paid.Reason ?? "Replacement payment rejected.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Replacement payment checkpoint rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, target.ActorId, p.SourceId, p.EventId, p.EventId, cp.CommandId,
            [p.EventId, cp.CommandId, cp.EvidenceId!],
            [new("activity", actor.ActorId, actor.Revision, paid.State.Revision),
             new("activity", target.ActorId, target.Revision, target.Revision),
             new("events", events.EncounterId, events.Revision, advanced.State.Revision),
             new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision),
             new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)]);
        var commitment = new NativeContactReplacementCommitment(r, frame.Opening, envelope, paid.State.Revision,
            advanced.State.Revision);
        var result = new NativeContactReplacementPlan("ready-for-owner-commit", paid.State, advanced.State, commitment);
        return authority.CanReceiveContactReplacementAtomically(catalog, actor, target, grapples, events, r, result)
            ? result : Fail("owner-transaction-unavailable", "Payment, declaration and receipt must commit atomically.");
    }
}
