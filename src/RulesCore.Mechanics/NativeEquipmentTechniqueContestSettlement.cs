using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeEquipmentTechniqueContestRequest(
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    IReadOnlyList<string> SettledChildEventIds, IReadOnlyList<NativeEquipmentMasteryUse> CommittedUses,
    long ExpectedActivityRevision, NativeStandardEquipmentAttackRequest Source,
    NativeCombatEventCommand Resolution, string ActorSizeId, string TargetSizeId,
    NativeGrappleContact Contact, NativePhysicalContestRequest? Contest,
    long ExpectedGrappleRevision, long ExpectedConditionRevision,
    bool VerifiedSizeException = false, string? ConditionEventId = null,
    NativeForcedDisplacementRequest? Displacement = null);

internal interface INativeEquipmentTechniqueContestAuthority : INativeForcedDisplacementAuthority
{
    // Verify actual paid declaration, child history, current source/contact,
    // all contest modifiers, size exceptions, outward direction, eligibility,
    // complete dependent effects and distinct receipts. Commit consumption
    // and all candidates together. No additional attack payment or damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeEquipmentTechniqueContestRequest request);
}
internal sealed record NativeEquipmentTechniqueContestPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeEquipmentTechniqueChild? ConsumedChild = null, bool? Succeeded = null,
    NativePhysicalContestResult? Contest = null, NativeGrappleState? Grapples = null,
    NativeConditionOccurrencePlan? Conditions = null, NativeForcedDisplacementPosition? Position = null,
    IReadOnlyList<string>? BreakReceiptIds = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentTechniqueContestPlan PlanTechniqueContest(
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeGrappleState grapples, NativeConditionOccurrenceSnapshot conditions,
        IReadOnlyList<NativeCombatActivityState> activities,
        NativeEquipmentTechniqueContestRequest request, INativeEquipmentTechniqueContestAuthority authority)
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
        static NativeEquipmentTechniqueContestPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        var validation = ValidateTechniqueChild(actor, events, projection, item, r.Commitment,
            r.Child, r.SettledChildEventIds, r.CommittedUses, r.ExpectedActivityRevision, r.Source, r.Resolution);
        if (validation.Status != "resolved" || validation.Profile is not { } profile)
            return Fail(validation.Status, validation.Reason ?? "Constituent validation rejected.");
        var child = r.Child;
        var checkpoint = r.Resolution;
        bool trip = child.TraitId == "trait.equipment.sweeping-trip" &&
            child.Step.Kind == NativeEquipmentTechniqueStepKind.TripContest;
        bool push = child.TraitId == "trait.equipment.shockwave" &&
            child.Step.Kind == NativeEquipmentTechniqueStepKind.DisplacementContest &&
            child.Step.MaximumDisplacementFeet == 10;
        if ((!trip && !push) || profile.Delivery != "melee" || profile.Ammunition is not null)
            return Fail("adjudication-required", "Use the specialized weapon hold or attack receiver.");
        if (!NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != actor.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || !ValidId(x.TargetId) || !ValidId(x.ConditionId) ||
                !ValidId(x.SourceOccurrenceId)) || conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != actor.EncounterId || x.Budget.PolicyId != actor.Budget.PolicyId) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.Any(x => x.ActorId == actor.ActorId && x != actor) ||
            r.Contact is not { } contact || !ValidId(contact.EventId) || contact.Hit != (r.Contest is not null))
            return Fail("invalid-input", "Exact current condition, hold and contact evidence required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedGrappleRevision != grapples.Revision || r.ExpectedConditionRevision != conditions.Revision)
            return Fail("stale-revision", "Current consequence state changed.");
        var receipts = new HashSet<string>(r.Commitment.Children!.Select(x => x.ChildEventId), StringComparer.Ordinal)
            { child.DeclarationEventId, checkpoint.CommandId };
        if (!receipts.Add(contact.EventId) ||
            r.Contest is { } contest && (!ValidId(contest.EventId) || !receipts.Add(contest.EventId) ||
                contest.EncounterId != actor.EncounterId || contest.SourceId != child.TraitId ||
                contest.Kind != (trip ? NativePhysicalContestKind.Trip : NativePhysicalContestKind.Shove) ||
                contest.Initiator?.ActorId != actor.ActorId || contest.Opponent?.ActorId != child.Step.TargetId ||
                contest.Initiator.SizeId != r.ActorSizeId || contest.Opponent.SizeId != r.TargetSizeId) ||
            r.ConditionEventId is not null && (!ValidId(r.ConditionEventId) || !receipts.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Exact contest participants, source and distinct receipts required.");
        var eligible = NativeSpatialResolution.ManeuverSize(trip ? NativeSpatialManeuver.Trip : NativeSpatialManeuver.Shove,
            r.ActorSizeId, r.TargetSizeId, r.VerifiedSizeException);
        if (eligible.Status != "resolved" || eligible.Eligible != true)
            return Fail(eligible.Status == "resolved" ? "ineligible" : eligible.Status,
                eligible.Reason ?? "Target exceeds applicable size eligibility.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, conditions, activities, r))
            return Fail("unauthorized", "Exact paid constituent and consequence evidence not verified.");
        NativePhysicalContestResult? rolled = null;
        if (r.Contest is { } check)
        {
            rolled = NativePhysicalContests.Resolve(check, authority);
            if (rolled.Status != "resolved" || rolled.Succeeded is null)
                return Fail(rolled.Status, rolled.Reason ?? "Contest unresolved.");
        }
        bool success = contact.Hit && rolled?.Succeeded == true;
        if ((r.ConditionEventId is not null) != (success && trip) ||
            (r.Displacement is not null) != (success && push))
            return Fail("invalid-input", "Receive exactly the successful contest consequence.");
        var paid = NativeCombatActivityResolution.Plan(actor,
            new(child.ChildEventId, actor.Revision, actor.EncounterId, actor.ActorId,
                actor.TurnId, child.TraitId, NativeCombatActivityKind.IndividualAttack), authority);
        if (paid.Status != "resolved" || paid.State is not { } next)
            return Fail(paid.Status, paid.Reason ?? "Constituent attempt rejected.");
        if (r.Displacement is { } d)
        {
            if (d.EncounterId != actor.EncounterId || d.EventId != child.ChildEventId ||
                d.SourceActorId != actor.ActorId || d.SourceId != child.TraitId ||
                d.TargetId != child.Step.TargetId || d.Resolution != checkpoint ||
                d.ExpectedGrappleRevision != grapples.Revision || d.ExpectedConditionRevision != conditions.Revision ||
                d.RequestedDistance <= 0 || d.RequestedDistance > child.Step.MaximumDisplacementFeet!.Value ||
                d.ConditionEventId is not null && !receipts.Add(d.ConditionEventId) ||
                d.HoldReach is null || d.HoldReach.Any(x => x is null ||
                    x.BreakEventId is not null && !receipts.Add(x.BreakEventId)))
                return Fail("invalid-input", "Displacement must match the exact contest, authored maximum and receipts.");
            var staged = activities.Where(x => x.ActorId != actor.ActorId).Append(next).ToArray();
            var moved = NativeForcedDisplacementSettlement.Plan(catalog, grapples, conditions, events, staged, d, authority);
            if (moved.Status != "resolved" || moved.Position is null || moved.Grapples is null || moved.Events is null)
                return Fail(moved.Status, moved.Reason ?? "Displacement receiving rejected.");
            return new("resolved", next, moved.Events, child, success, rolled, moved.Grapples,
                moved.Conditions, moved.Position, moved.BreakReceiptIds);
        }
        NativeConditionOccurrencePlan? received = null;
        if (success && trip)
        {
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision,
                    [new NativeConditionOccurrenceChange(new(child.Step.TargetId, "condition.prone", child.ChildEventId), true)]), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Prone receiving rejected.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Constituent completion rejected.");
        return new("resolved", next, advanced.State, child, success, rolled, grapples, received, BreakReceiptIds: []);
    }
}
