using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeBatteryStrikeHit(NativeVerifiedDamageRequest Damage,
    NativeEquipmentTechniqueAttackPlan Settlement);
internal sealed record NativeBatteryStrikeRequest(NativeEquipmentTechniqueCommitmentPlan Commitment,
    NativeBatteryStrikeHit First, NativeBatteryStrikeHit Second,
    NativeEquipmentTechniqueOutcomeContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    NativeCombatEventCommand Resolution, NativePhysicalContestRequest Contest,
    bool VerifiedSizeException = false, NativeForcedDisplacementRequest? Displacement = null);
internal interface INativeBatteryStrikeAuthority : INativeForcedDisplacementAuthority
{
    // Verify the actual paid declaration and both distinct consumed child
    // receipts, exact historical source and target, current eligibility,
    // contest, outward path, complete dependent effects and mastery history.
    // Commit use even on failed contest, with event and position/relationship
    // candidates. No repeated attack, damage or activation payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeBatteryStrikeRequest request);
}
internal sealed record NativeBatteryStrikePlan(string Status, NativeEquipmentMasteryUse? Use = null,
    NativeCombatEventState? Events = null, NativePhysicalContestResult? Contest = null,
    NativeForcedDisplacementPlan? Displacement = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeBatteryStrikePlan PlanBatteryStrike(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeBatteryStrikeRequest request, INativeBatteryStrikeAuthority authority)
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
        static NativeBatteryStrikePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.battery-strike";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeGrappleResolution.Valid(grapples) ||
            actor.EncounterId != events.EncounterId || actor.EncounterId != grapples.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Roots is null ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != actor.EncounterId || x.ActorId == actor.ActorId && x != actor) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            r.Commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                Source: { } declared, Steps: { Count: 2 } steps, RequiredActivity: "replace-attack",
                RequiresBonusAction: true }, Children: { Count: 2 } children } ||
            activation.TraitId != trait || activation.ActorId != actor.ActorId ||
            activation.HoldingId != item.HoldingId || activation.HoldingRevision != item.Revision ||
            !ValidId(r.Commitment.BonusPaymentEventId) ||
            children.Any(x => x is null || x.Step is null || x.ParentOperationId != activation.OperationId ||
                x.DeclarationEventId != activation.EventId || x.ActorId != actor.ActorId || x.TraitId != trait ||
                x.HoldingId != item.HoldingId || x.HoldingRevision != item.Revision ||
                x.Step.Kind != NativeEquipmentTechniqueStepKind.Attack || x.Step.ProfileId != declared.ProfileId) ||
            children[0].StepIndex != 0 || children[1].StepIndex != 1 ||
            children[0].Step != steps[0] || children[1].Step != steps[1] ||
            children[0].ChildEventId == children[1].ChildEventId || steps[0].TargetId != steps[1].TargetId ||
            r.Context is not { Hit: true, FirstBatteryHitVerified: true, StepIndex: 1 } context ||
            context.ActorId != actor.ActorId || context.AttackEventId != children[1].ChildEventId ||
            context.TargetId != steps[1].TargetId || !ValidId(context.EventId) ||
            !ValidHit(r.First, children[0]) || !ValidHit(r.Second, children[1]) ||
            r.Source is null || r.Source.DistanceFeet is null or < 0 ||
            (r.Source with { DistanceFeet = null }) != declared ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != context.EventId ||
            !ValidId(checkpoint.CommandId) ||
            r.Contest is not { Kind: NativePhysicalContestKind.Shove } contest ||
            contest.EncounterId != actor.EncounterId || contest.SourceId != trait ||
            contest.Initiator?.ActorId != actor.ActorId || contest.Opponent?.ActorId != context.TargetId ||
            !ValidId(contest.EventId))
            return Fail("invalid-input", "Exact paid Battery Strike and both committed hits required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current condition catalog required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            grapples.Revision != r.ExpectedGrappleRevision || conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Current combat state changed.");
        if (events.Stack is not { Count: >= 3 } ||
            events.Stack[^3] is not { Phase: NativeCombatEventPhase.During } declaration ||
            declaration.Opening.ActivityId != activation.EventId || declaration.Opening.ActorId != actor.ActorId ||
            declaration.Opening.SourceId != trait ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != children[1].ChildEventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != trait || parent.Opening.ParentId != activation.EventId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != children[1].ChildEventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != r.Second.Damage.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Follow-up must occur after the second completed child.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted follow-up first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { activation.EventId, children[0].ChildEventId, children[1].ChildEventId,
                r.First.Damage.EventId, r.Second.Damage.EventId, r.Commitment.BonusPaymentEventId!,
                context.EventId, checkpoint.CommandId, contest.EventId }.Any(x => !ValidId(x) || !receipts.Add(x)))
            return Fail("invalid-input", "Distinct declaration, attacks, damage, outcome and contest receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, conditions, activities, r))
            return Fail("unauthorized", "Actual both-hit trigger and complete consequence evidence not verified.");
        var staged = StageTechniqueOutcome(r.Commitment.Technique!, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Battery Strike follow-up rejected.");
        if (staged.Effect != NativeEquipmentTechniqueOutcomeEffect.PushContest || staged.Magnitude != 5)
            return Fail("invalid-input", "Exact authored Push outcome required.");
        var live = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
        if (live.Status != "resolved" || live.Profile is not { } profile)
            return Fail(live.Status, "Current weapon profile unavailable.");
        if (profile.Delivery != "melee" || profile.ProfileId != steps[1].ProfileId ||
            profile.Training?.Traits.Traits.Any(x => x.TraitId == trait && x.Status == "available") != true)
            return Fail("ineligible", "Exact eligible melee source required.");
        var size = NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Shove,
            contest.Initiator.SizeId, contest.Opponent.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail(size.Status == "resolved" ? "ineligible" : size.Status, size.Reason ?? "Push size eligibility failed.");
        var rolled = NativePhysicalContests.Resolve(contest, authority);
        if (rolled.Status != "resolved" || rolled.Succeeded is not bool success)
            return Fail(rolled.Status, rolled.Reason ?? "Push contest unresolved.");
        if (success != (r.Displacement is not null))
            return Fail("invalid-input", "Receive displacement only on successful contest.");
        if (r.Displacement is { } d)
        {
            if (d.EncounterId != actor.EncounterId || d.EventId != context.EventId ||
                d.SourceActorId != actor.ActorId || d.SourceId != trait || d.TargetId != context.TargetId ||
                d.Resolution != checkpoint || d.ExpectedGrappleRevision != grapples.Revision ||
                d.ExpectedConditionRevision != conditions.Revision || d.RequestedDistance <= 0 ||
                d.RequestedDistance > 5 || d.ConditionEventId is not null && !receipts.Add(d.ConditionEventId) ||
                d.HoldReach is null || d.HoldReach.Any(x => x is null ||
                    x.BreakEventId is not null && !receipts.Add(x.BreakEventId)))
                return Fail("invalid-input", "Exact outward path within five-foot maximum required.");
            var current = activities.Where(x => x.ActorId != actor.ActorId).Append(actor).ToArray();
            var moved = NativeForcedDisplacementSettlement.Plan(catalog, grapples, conditions, events, current, d, authority);
            if (moved.Status != "resolved" || moved.Events is null || moved.Position is null || moved.Grapples is null)
                return Fail(moved.Status, moved.Reason ?? "Push receiving rejected.");
            return new("resolved", use, moved.Events, rolled, moved);
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Outcome completion rejected.");
        return new("resolved", use, advanced.State, rolled);

        bool ValidHit(NativeBatteryStrikeHit? evidence, NativeEquipmentTechniqueChild child) =>
            evidence is { Damage: { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage,
                Settlement: { Status: "resolved", ConsumedChild: { } consumed, Attack: { Attack: { Hit: true } },
                    Damage: { Status: "resolved", Damage: { Status: "resolved", Attack: { Attack: { Hit: true } },
                        Health: { State: { } }, Mitigation: { FinalDamage: int } } } } } &&
            consumed == child && damage.AttackDisposition is
                (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) &&
            attack.EventId == child.ChildEventId && attack.EncounterId == actor.EncounterId &&
            damage.EncounterId == actor.EncounterId && attack.AttackerId == actor.ActorId &&
            attack.DefenderId == child.Step.TargetId && damage.TargetId == child.Step.TargetId &&
            attack.SourceId == trait && damage.SourceId == trait && attack.AttackKind == "melee" &&
            attack.Training?.Kind == NativeCombatAttackSourceKind.Weapon &&
            attack.RulesetId == catalog.RulesetId && attack.Fingerprint == catalog.Fingerprint &&
            damage.RulesetId == catalog.RulesetId && damage.Fingerprint == catalog.Fingerprint;
    }
}
