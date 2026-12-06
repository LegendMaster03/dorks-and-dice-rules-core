using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One ordinary maneuver at its verified commitment checkpoint.
/// Approach is already separately committed. Coupled follow movement uses
/// one simultaneous geometry observation, not separate sequential moves.</summary>
public sealed record NativePhysicalManeuverSettlementRequest(NativePhysicalManeuverRequest Maneuver,
    NativeCombatEventCommand Resolution, long ExpectedConditionRevision, long ExpectedGrappleRevision,
    string? ConditionEventId = null, NativeForcedDisplacementRequest? Displacement = null,
    NativeCoupledManeuverEvidence? Coupled = null, NativePassageManeuverEvidence? Passage = null);

public sealed record NativeCoupledManeuverEvidence(string? ActorPathEvidenceId, string TargetPathEvidenceId,
    IReadOnlyList<NativeDisplacementHoldReach> HoldReach, string? ConditionEventId = null);
public sealed record NativeCoupledManeuverPosition(string ActorId, NativeManeuverMovement? ActorMovement,
    string? ActorPathEvidenceId, NativeForcedDisplacementPosition Target,
    NativeCombatMovementCause ActorCause = NativeCombatMovementCause.OwnMovementOrAction);

/// <summary>Exact through-space path, with all affected hold reach facts.
/// The authority verifies actual clearance, cost, legal endpoint and all
/// movement responses; successful passage alone is not ending permission.</summary>
public sealed record NativeOverrunPassageScope(string MovementSequenceId, string EntryCheckpointId);

public sealed record NativePassageManeuverEvidence(string PathEvidenceId,
    IReadOnlyList<NativeDisplacementHoldReach> HoldReach, string? ConditionEventId = null,
    NativeOverrunPassageScope? OverrunScope = null);
public sealed record NativePassageManeuverPosition(string ActorId, string OccupantId,
    NativeManeuverMovement Movement, string PathEvidenceId,
    NativeCombatMovementCause Cause = NativeCombatMovementCause.OwnMovementOrAction);

public interface INativePhysicalManeuverSettlementAuthority : INativePhysicalManeuverAuthority,
    INativeForcedDisplacementAuthority
{
    /// <summary>Verify exact current actor and target, all state owners and
    /// contact/contest/attack-slot receipts, current eligibility after any
    /// interruption, legal path and all dependent effects. For scoped Overrun
    /// verify the actual same-sequence reach entry against the exact opponent;
    /// retain the returned bypass with its committed passage. Commit the staged
    /// resources, event, conditions, holds, position and receipts together.
    /// This does not refund a separately committed approach or attempt.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request);
}

public sealed record NativePhysicalManeuverSettlementPlan(string Status,
    NativePhysicalManeuverPlan? Maneuver = null, NativeCombatEventState? Events = null,
    NativeGrappleState? Grapples = null, NativeConditionOccurrencePlan? Conditions = null,
    NativeForcedDisplacementPosition? Position = null, IReadOnlyList<string>? BreakReceiptIds = null,
    string? Reason = null, NativeCoupledManeuverPosition? CoupledPosition = null,
    NativePassageManeuverPosition? PassagePosition = null,
    NativeOverrunBypassReceipt? OverrunBypass = null);

/// <summary>Compose attack replacements, coupled maneuvers, passage,
/// conditions and verified movement procedures. No geometry engine, counterattack,
/// equipment rider or separate persistence.</summary>
public static class NativePhysicalManeuverSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativePhysicalManeuverSettlementPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativePhysicalManeuverSettlementPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request, INativePhysicalManeuverSettlementAuthority authority) =>
        PlanCore(catalog, actor, grapples, conditions, events, activities, request, authority, null, null);

    internal static NativePhysicalManeuverSettlementPlan PlanPaidTrip(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request, INativePhysicalManeuverSettlementAuthority authority,
        NativeMovementTripGrant paidTrip) =>
        PlanCore(catalog, actor, grapples, conditions, events, activities, request, authority, paidTrip, null);

    internal static NativePhysicalManeuverSettlementPlan PlanPaidOverrun(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request, INativePhysicalManeuverSettlementAuthority authority,
        NativeOverrunCommitment paidOverrun) =>
        PlanCore(catalog, actor, grapples, conditions, events, activities, request, authority, null, paidOverrun);

    internal static NativePhysicalManeuverSettlementPlan PlanPaidReplacementTrip(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request, INativePhysicalManeuverSettlementAuthority authority,
        NativeContactReplacementCommitment paidReplacement) =>
        PlanCore(catalog, actor, grapples, conditions, events, activities, request, authority, null, null, paidReplacement);

    private static NativePhysicalManeuverSettlementPlan PlanCore(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        NativeCombatEventState events, IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request, INativePhysicalManeuverSettlementAuthority authority,
        NativeMovementTripGrant? paidTrip, NativeOverrunCommitment? paidOverrun,
        NativeContactReplacementCommitment? paidReplacement = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.Maneuver is not { } m || r.Resolution is not { } checkpoint ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeGrappleResolution.Valid(grapples) ||
            m.EncounterId != actor.EncounterId || m.EncounterId != conditions.ScopeId ||
            m.EncounterId != grapples.EncounterId || m.EncounterId != events.EncounterId ||
            m.ActorId != actor.ActorId || checkpoint.EncounterId != m.EncounterId ||
            checkpoint.ActivityId != m.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed ||
            !Id(checkpoint.CommandId) || checkpoint.CommandId == m.EventId ||
            !Id(checkpoint.EvidenceId) ||
            conditions.Revision is < 0 or long.MaxValue || conditions.Roots is null ||
            conditions.Roots.Count > 10000 || conditions.Roots.Any(x => x is null || !Id(x.TargetId) ||
                !Id(x.ConditionId) || !Id(x.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            activities.Count > 10000 || activities.Any(a => a is null ||
                !NativeCombatActivityResolution.Valid(a) || a.EncounterId != m.EncounterId ||
                a.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(a => a.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Any(a => a.ActorId == actor.ActorId && a != actor))
            return Fail("invalid-input", "Exact maneuver, current owner snapshots and completion checkpoint required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (m.ExpectedActivityRevision != actor.Revision || r.ExpectedGrappleRevision != grapples.Revision ||
            r.ExpectedConditionRevision != conditions.Revision || checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Maneuver receiving state changed.");
        bool coupled = m.Kind is NativePhysicalManeuverKind.BullRush or NativePhysicalManeuverKind.Drag;
        bool passage = m.Kind is NativePhysicalManeuverKind.Overrun or NativePhysicalManeuverKind.Tumble;
        if ((!coupled && !passage && m.Kind is not (NativePhysicalManeuverKind.Trip or NativePhysicalManeuverKind.Shove or
            NativePhysicalManeuverKind.Reposition)) || m.Approach is not null ||
            !coupled && !passage && m.Follow is not null)
            return Fail("adjudication-required", "Separate approach/follow segments must be committed independently.");
        if (coupled && (r.Displacement is not null || r.Passage is not null) ||
            passage && (r.Displacement is not null || r.Coupled is not null) ||
            !coupled && !passage && (r.Coupled is not null || r.Passage is not null))
            return Fail("invalid-input", "Use the receiver matching the exact maneuver.");
        if (events.Stack?.LastOrDefault() is not { } current ||
            current.Opening.ActivityId != m.EventId || current.Opening.ActorId != m.ActorId ||
            current.Opening.SourceId != m.SourceId || current.Opening.Kind !=
                (paidTrip is null ? NativeCombatEventKind.Activity : NativeCombatEventKind.Reaction) ||
            current.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact unresolved maneuver event must be current.");
        if (current.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted maneuver before settlement.");

        var receipts = new HashSet<string>(StringComparer.Ordinal) { m.EventId, checkpoint.CommandId };
        if (m.Contact is { } contact && (!Id(contact.EventId) || !receipts.Add(contact.EventId)) ||
            m.Contest is { } contest && (!Id(contest.EventId) || !receipts.Add(contest.EventId)) ||
            m.Tumble is { } tumble && (!Id(tumble.EventId) || !receipts.Add(tumble.EventId)) ||
            m.Follow is { } follow && (!Id(follow.EventId) || !receipts.Add(follow.EventId)) ||
            r.ConditionEventId is not null && (!Id(r.ConditionEventId) || !receipts.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Maneuver, contact, contest and receiving receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, grapples, conditions, events, activities, r))
            return Fail("unauthorized", "Complete maneuver commitment and dependent effects not verified.");

        if (paidTrip is not null && !paidTrip.Matches(actor, events, m.EventId, m.TargetId, m.SourceId))
            return Fail("invalid-input", "Exact historical paid Trip Reaction required.");
        if (paidOverrun is not null && !paidOverrun.Matches(actor, events, m, r.Passage, paidOverrun.HistoricalRollReceiptId))
            return Fail("invalid-input", "Exact committed Overrun contest and movement child required.");
        if (paidReplacement is not null && !paidReplacement.MatchesTrip(m))
            return Fail("invalid-input", "Exact retained Trip replacement commitment required.");
        var planned = paidReplacement is not null ? NativePhysicalManeuverResolution.PlanPaidReplacementTrip(actor, m, authority) :
            paidTrip is not null ? NativePhysicalManeuverResolution.PlanPaidTrip(actor, m, authority) :
            paidOverrun is not null ? NativePhysicalManeuverResolution.PlanPaidOverrun(actor, m, authority) :
            NativePhysicalManeuverResolution.Plan(actor, m, authority);
        if (planned.Status != "resolved" || planned.ActivityState is null || planned.Succeeded is null)
            return Fail(planned.Status, planned.Reason ?? "Maneuver unresolved.");
        if ((planned.Condition is not null) != (r.ConditionEventId is not null) ||
            (planned.Displacement is not null) != (r.Displacement is not null || r.Coupled is not null) ||
            planned.PassageAuthorized != (r.Passage is not null))
            return Fail("invalid-input", "Receive exactly the condition or displacement produced by the maneuver.");

        if (r.Passage is { } through)
        {
            if (m.Follow is not { } movement || !Id(through.PathEvidenceId) ||
                through.PathEvidenceId != checkpoint.EvidenceId)
                return Fail("invalid-input", "Exact successful through-space movement and path required.");
            if (through.OverrunScope is { } scope &&
                (m.Kind != NativePhysicalManeuverKind.Overrun || !Id(scope.MovementSequenceId) ||
                    !Id(scope.EntryCheckpointId) || scope.EntryCheckpointId == checkpoint.CommandId ||
                    scope.EntryCheckpointId == movement.EventId || scope.EntryCheckpointId == m.EventId))
                return Fail("invalid-input", "Only actual Overrun may receive an exact passage scope.");
            var stagedActivities = activities.Where(x => x.ActorId != actor.ActorId)
                .Append(planned.ActivityState).ToArray();
            var reach = NativeForcedDisplacementSettlement.PlanReachBreaks(catalog, grapples, conditions,
                stagedActivities, new HashSet<string>(StringComparer.Ordinal) { m.ActorId },
                true, m.SourceId, through.HoldReach, through.ConditionEventId, receipts, authority, authority);
            if (reach.Status != "resolved" || reach.Grapples is null)
                return Fail(reach.Status, reach.Reason ?? "Passage reach settlement rejected.");
            var settled = NativeCombatEventResolution.Plan(events, checkpoint, authority);
            if (settled.Status != "resolved" || settled.State is null)
                return Fail(settled.Status, settled.Reason ?? "Passage event completion rejected.");
            var bypass = through.OverrunScope is { } scoped
                ? new NativeOverrunBypassReceipt(checkpoint.CommandId, m.EncounterId, m.ActorId, m.TargetId,
                    actor.TurnId, scoped.MovementSequenceId, scoped.EntryCheckpointId,
                    paidOverrun?.Bypass.OverrunEventId ?? m.EventId,
                    movement.EventId, through.PathEvidenceId, planned.ActivityState.Revision)
                : null;
            return new("resolved", planned, settled.State, reach.Grapples, reach.Conditions,
                BreakReceiptIds: reach.Receipts,
                PassagePosition: new(m.ActorId, m.TargetId, movement, through.PathEvidenceId), OverrunBypass: bypass);
        }

        if (r.Coupled is { } joint)
        {
            if (planned.Displacement?.Distance is not decimal moved ||
                !Id(joint.TargetPathEvidenceId) || joint.TargetPathEvidenceId != checkpoint.EvidenceId ||
                (moved > 0 ? !Id(joint.ActorPathEvidenceId) || m.Follow?.Distance != moved :
                    joint.ActorPathEvidenceId is not null || m.Follow is not null))
                return Fail("invalid-input", "Exact jointly verified actor and target paths required.");
            var stagedActivities = activities.Where(x => x.ActorId != actor.ActorId)
                .Append(planned.ActivityState).ToArray();
            var reach = NativeForcedDisplacementSettlement.PlanReachBreaks(catalog, grapples, conditions,
                stagedActivities, new HashSet<string>(StringComparer.Ordinal) { m.ActorId, m.TargetId },
                moved > 0, m.SourceId, joint.HoldReach, joint.ConditionEventId, receipts, authority, authority);
            if (reach.Status != "resolved" || reach.Grapples is null)
                return Fail(reach.Status, reach.Reason ?? "Joint reach settlement rejected.");
            var settled = NativeCombatEventResolution.Plan(events, checkpoint, authority);
            if (settled.Status != "resolved" || settled.State is null)
                return Fail(settled.Status, settled.Reason ?? "Coupled event completion rejected.");
            var target = new NativeForcedDisplacementPosition(m.TargetId, m.EventId,
                joint.TargetPathEvidenceId, moved, NativeCombatMovementCause.ForcedDisplacement);
            return new("resolved", planned, settled.State, reach.Grapples, reach.Conditions,
                target, reach.Receipts, CoupledPosition: new(m.ActorId, m.Follow,
                    joint.ActorPathEvidenceId, target));
        }

        if (r.Displacement is { } d)
        {
            if (m.Displacement is not { } proposed || d.EncounterId != m.EncounterId ||
                d.EventId != m.EventId || d.SourceActorId != m.ActorId ||
                d.TargetId != m.TargetId || d.SourceId != m.SourceId || d.Resolution != checkpoint ||
                d.ExpectedGrappleRevision != r.ExpectedGrappleRevision ||
                d.ExpectedConditionRevision != r.ExpectedConditionRevision ||
                d.RequestedDistance != proposed.RequestedDistance || d.ClearDistance != proposed.ClearDistance ||
                d.BlockedBySolidObstruction != proposed.BlockedBySolidObstruction ||
                d.ConditionEventId is not null && !receipts.Add(d.ConditionEventId) ||
                d.HoldReach is null || d.HoldReach.Any(x => x is null ||
                    x.BreakEventId is not null && !receipts.Add(x.BreakEventId)))
                return Fail("invalid-input", "Displacement must match the exact authorized maneuver and distinct consequence receipts.");
            // The actor's payment is staged, not yet persisted. A break of
            // the actor's own hold must use that candidate activity revision.
            var stagedActivities = activities.Where(x => x.ActorId != actor.ActorId)
                .Append(planned.ActivityState).ToArray();
            var displacement = NativeForcedDisplacementSettlement.Plan(catalog, grapples, conditions,
                events, stagedActivities, d, authority);
            if (displacement.Status != "resolved" || displacement.Position is null ||
                displacement.Grapples is null || displacement.Events is null)
                return Fail(displacement.Status, displacement.Reason ?? "Displacement receiving rejected.");
            return new("resolved", planned, displacement.Events, displacement.Grapples,
                displacement.Conditions, displacement.Position, displacement.BreakReceiptIds);
        }

        NativeConditionOccurrencePlan? received = null;
        if (planned.Condition is { } change)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision,
                    [NativeConditionOccurrenceChange.From(change)]), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Condition receiving rejected.");
        }
        var completed = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (completed.Status != "resolved" || completed.State is null)
            return Fail(completed.Status, completed.Reason ?? "Maneuver completion rejected.");
        return new("resolved", planned, completed.State, grapples, received, BreakReceiptIds: []);
    }
}
