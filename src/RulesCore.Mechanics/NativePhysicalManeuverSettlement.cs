using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One attack-replacement maneuver at its verified commitment
/// checkpoint. Optional approach/follow movements are separate activities.
/// No coupling of independently moved creatures is inferred.</summary>
public sealed record NativePhysicalManeuverSettlementRequest(NativePhysicalManeuverRequest Maneuver,
    NativeCombatEventCommand Resolution, long ExpectedConditionRevision, long ExpectedGrappleRevision,
    string? ConditionEventId = null, NativeForcedDisplacementRequest? Displacement = null);

public interface INativePhysicalManeuverSettlementAuthority : INativePhysicalManeuverAuthority,
    INativeForcedDisplacementAuthority
{
    /// <summary>Verify exact current actor and target, all state owners and
    /// contact/contest/attack-slot receipts, current eligibility after any
    /// interruption, legal path and all dependent effects. Commit the staged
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
    string? Reason = null);

/// <summary>Compose the existing attack replacement, condition and single
/// target displacement procedures. No generic coupled-motion rule, geometry
/// engine, counterattack, equipment rider, or separate persistence.</summary>
public static class NativePhysicalManeuverSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativePhysicalManeuverSettlementPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativePhysicalManeuverSettlementPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeCombatEventState events,
        IReadOnlyList<NativeCombatActivityState> activities,
        NativePhysicalManeuverSettlementRequest request, INativePhysicalManeuverSettlementAuthority authority)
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
        if (m.Kind is not (NativePhysicalManeuverKind.Trip or NativePhysicalManeuverKind.Shove or
            NativePhysicalManeuverKind.Reposition) || m.Approach is not null || m.Follow is not null)
            return Fail("adjudication-required", "Coupled movement, passage and separate movement segments need their own receiving procedure.");
        if (events.Stack?.LastOrDefault() is not { } current ||
            current.Opening.ActivityId != m.EventId || current.Opening.ActorId != m.ActorId ||
            current.Opening.SourceId != m.SourceId || current.Opening.Kind != NativeCombatEventKind.Activity ||
            current.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact unresolved maneuver event must be current.");
        if (current.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted maneuver before settlement.");

        var receipts = new HashSet<string>(StringComparer.Ordinal) { m.EventId, checkpoint.CommandId };
        if (m.Contact is { } contact && (!Id(contact.EventId) || !receipts.Add(contact.EventId)) ||
            m.Contest is { } contest && (!Id(contest.EventId) || !receipts.Add(contest.EventId)) ||
            r.ConditionEventId is not null && (!Id(r.ConditionEventId) || !receipts.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Maneuver, contact, contest and receiving receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, grapples, conditions, events, activities, r))
            return Fail("unauthorized", "Complete maneuver commitment and dependent effects not verified.");

        var planned = NativePhysicalManeuverResolution.Plan(actor, m, authority);
        if (planned.Status != "resolved" || planned.ActivityState is null || planned.Succeeded is null)
            return Fail(planned.Status, planned.Reason ?? "Maneuver unresolved.");
        if ((planned.Condition is not null) != (r.ConditionEventId is not null) ||
            (planned.Displacement is not null) != (r.Displacement is not null))
            return Fail("invalid-input", "Receive exactly the condition or displacement produced by the maneuver.");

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
