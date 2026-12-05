using RulesCore.Content;

namespace RulesCore.Mechanics;

// A post-hit rider is a triggered effect, not a second paid attack.
// The original damage is already committed and is never replayed here.
internal sealed record NativeEquipmentRiderContestRequest(
    string TraitId, NativeEquipmentMasteryContext Context, long ExpectedActivityRevision,
    NativeStandardEquipmentAttackRequest Source, NativeVerifiedDamageRequest OriginatingDamage,
    NativeCombatHealthSettlementPlan SettledDamage, NativeCombatEventCommand Resolution,
    NativePhysicalContestRequest Contest, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    bool VerifiedSizeException = false, string? ConditionEventId = null,
    NativeForcedDisplacementRequest? Displacement = null);
internal interface INativeEquipmentRiderContestAuthority : INativeForcedDisplacementAuthority
{
    // Verify the actual committed damaging hit receipt (not a preview),
    // exact source holding and historical attack profile, current source
    // continuity/eligibility, actual target, current sizes and contest
    // modifiers, complete actor-wide refresh/use history, direction,
    // geometry and dependent effects. Commit use even on contest failure;
    // no refund or reapplication of the original attack or damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeEquipmentRiderContestRequest request);
}
internal sealed record NativeEquipmentRiderContestPlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativePhysicalContestResult? Contest = null, NativeGrappleState? Grapples = null,
    NativeConditionOccurrencePlan? Conditions = null, NativeForcedDisplacementPosition? Position = null,
    IReadOnlyList<string>? BreakReceiptIds = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentRiderContestPlan PlanRiderContest(
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities,
        NativeEquipmentRiderContestRequest request, INativeEquipmentRiderContestAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentRiderContestPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeGrappleResolution.Valid(grapples) ||
            r.Context is not { Phase: NativeEquipmentMasteryPhase.SettledDamagingHit } context ||
            r.Source is null || r.Source.DistanceFeet is null ||
            r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } original ||
            r.SettledDamage is not { Status: "resolved", Damage: { Status: "resolved",
                Attack: { Attack: { Hit: true } }, Health: { State: { } }, Mitigation: { FinalDamage: int } } } ||
            original.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or
                NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            original.EncounterId != actor.EncounterId || attack.EncounterId != actor.EncounterId ||
            attack.EventId != context.OriginatingAttackId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != context.TargetId || original.TargetId != context.TargetId ||
            original.SourceId != attack.SourceId || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.AttackKind != "melee" || context.ActorId != actor.ActorId ||
            original.RulesetId != catalog.RulesetId || original.Fingerprint != catalog.Fingerprint ||
            attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            !ValidId(context.EventId) || !ValidId(context.OriginatingAttackId) || !ValidId(original.EventId) ||
            events.EncounterId != actor.EncounterId || grapples.EncounterId != actor.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Roots is null ||
            conditions.Revision is < 0 or long.MaxValue || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || !ValidId(x.TargetId) || !ValidId(x.ConditionId) ||
                !ValidId(x.SourceOccurrenceId)) || conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != actor.EncounterId || x.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Any(x => x.ActorId == actor.ActorId && x != actor) ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != actor.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId) ||
            r.Contest is not { } contest || contest.EncounterId != actor.EncounterId ||
            contest.SourceId != r.TraitId || contest.Initiator?.ActorId != actor.ActorId ||
            contest.Opponent?.ActorId != context.TargetId || !ValidId(contest.EventId))
            return Fail("invalid-input", "Exact prior damaging hit, current rider and consequence evidence required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current condition catalog required.");
        if (r.ExpectedActivityRevision != actor.Revision || checkpoint.ExpectedRevision != events.Revision ||
            r.ExpectedGrappleRevision != grapples.Revision || r.ExpectedConditionRevision != conditions.Revision)
            return Fail("stale-revision", "Current combat or consequence state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != r.TraitId ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != attack.EventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != original.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact triggered rider must follow its completed attack.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted rider first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, original.EventId, context.EventId, checkpoint.CommandId, contest.EventId }
                .Any(x => !receipts.Add(x)) ||
            r.ConditionEventId is not null && (!ValidId(r.ConditionEventId) || !receipts.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Attack, damage, rider, contest and receiving receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, conditions, activities, r))
            return Fail("unauthorized", "Actual committed hit, selected rider and dependent effects not verified.");

        var candidate = StageMastery(projection, item, r.Source, r.TraitId, context);
        if (candidate.Status != "staged" || candidate.Use is not { } use)
            return Fail(candidate.Status, "Mastery use rejected.");
        bool trip = candidate.Effect == NativeEquipmentMasteryEffect.TripContest;
        bool displacement = candidate.Effect is NativeEquipmentMasteryEffect.PushContest or NativeEquipmentMasteryEffect.PullContest;
        if ((!trip && !displacement) || contest.Kind != (trip ? NativePhysicalContestKind.Trip : NativePhysicalContestKind.Shove))
            return Fail("invalid-input", "Use the exact authored Trip or displacement contest.");
        var size = NativeSpatialResolution.ManeuverSize(trip ? NativeSpatialManeuver.Trip : NativeSpatialManeuver.Shove,
            contest.Initiator.SizeId, contest.Opponent.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail(size.Status == "resolved" ? "ineligible" : size.Status, size.Reason ?? "Target exceeds applicable size eligibility.");
        var rolled = NativePhysicalContests.Resolve(contest, authority);
        if (rolled.Status != "resolved" || rolled.Succeeded is not bool success)
            return Fail(rolled.Status, rolled.Reason ?? "Contest unresolved.");
        if ((r.ConditionEventId is not null) != (trip && success) ||
            (r.Displacement is not null) != (displacement && success))
            return Fail("invalid-input", "Receive exactly the successful rider consequence.");
        if (r.Displacement is { } d)
        {
            if (d.EncounterId != actor.EncounterId || d.EventId != context.EventId ||
                d.SourceActorId != actor.ActorId || d.SourceId != r.TraitId || d.TargetId != context.TargetId ||
                d.Resolution != checkpoint || d.ExpectedGrappleRevision != grapples.Revision ||
                d.ExpectedConditionRevision != conditions.Revision || candidate.Magnitude is not int maximum ||
                d.RequestedDistance <= 0 || d.RequestedDistance > maximum ||
                d.ConditionEventId is not null && !receipts.Add(d.ConditionEventId) ||
                d.HoldReach is null || d.HoldReach.Any(x => x is null ||
                    x.BreakEventId is not null && !receipts.Add(x.BreakEventId)))
                return Fail("invalid-input", "Displacement must match exact rider, authored maximum and receipts.");
            var currentActivities = activities.Where(x => x.ActorId != actor.ActorId).Append(actor).ToArray();
            var moved = NativeForcedDisplacementSettlement.Plan(catalog, grapples, conditions, events,
                currentActivities, d, authority);
            if (moved.Status != "resolved" || moved.Position is null || moved.Grapples is null || moved.Events is null)
                return Fail(moved.Status, moved.Reason ?? "Displacement receiving rejected.");
            return new("resolved", use, moved.Events, rolled, moved.Grapples, moved.Conditions,
                moved.Position, moved.BreakReceiptIds);
        }
        NativeConditionOccurrencePlan? received = null;
        if (trip && success)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision,
                    [new NativeConditionOccurrenceChange(new(context.TargetId!, "condition.prone", context.EventId), true)]), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Prone receiving rejected.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Rider completion rejected.");
        return new("resolved", use, advanced.State, rolled, grapples, received, BreakReceiptIds: []);
    }
}
