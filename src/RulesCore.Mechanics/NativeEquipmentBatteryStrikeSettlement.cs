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
internal sealed record NativeShieldSlamRequest(NativeEquipmentTechniqueCommitmentPlan Commitment,
    NativeBatteryStrikeHit Hit, NativeEquipmentTechniqueOutcomeContext Context,
    NativeStandardEquipmentAttackRequest Source, long ExpectedActivityRevision,
    long ExpectedGrappleRevision, long ExpectedConditionRevision, NativeCombatEventCommand Resolution,
    NativePhysicalContestRequest Contest, bool VerifiedSizeException = false,
    NativeForcedDisplacementRequest? Displacement = null, string? ProneEventId = null);
internal interface INativeShieldSlamAuthority : INativeForcedDisplacementAuthority
{
    // Verify actual committed trained shield bash, damaging hit, current
    // source, geometry and condition applicability; commit use, movement,
    // event and both condition candidates atomically or none.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeShieldSlamRequest request);
}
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
    NativeForcedDisplacementPlan? Displacement = null, string? Reason = null,
    NativeConditionOccurrencePlan? Prone = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeBatteryStrikePlan PlanBatteryStrike(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeBatteryStrikeRequest request, INativeBatteryStrikeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        return PlanTechniquePush(actor, events, projection, item, grapples, conditions, activities,
            request, false, null, authority, () => authority.Authorizes(catalog, actor, events, projection,
                item, grapples, conditions, activities, request));
    }

    internal NativeBatteryStrikePlan PlanShieldSlam(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeShieldSlamRequest request, INativeShieldSlamAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        // Internal shared envelope: only the single final hit is used for Slam.
        var common = new NativeBatteryStrikeRequest(request.Commitment, request.Hit, request.Hit,
            request.Context, request.Source, request.ExpectedActivityRevision, request.ExpectedGrappleRevision,
            request.ExpectedConditionRevision, request.Resolution, request.Contest,
            request.VerifiedSizeException, request.Displacement);
        return PlanTechniquePush(actor, events, projection, item, grapples, conditions, activities,
            common, true, request.ProneEventId, authority, () => authority.Authorizes(catalog, actor, events,
                projection, item, grapples, conditions, activities, request));
    }

    private NativeBatteryStrikePlan PlanTechniquePush(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeBatteryStrikeRequest request, bool shield, string? proneEventId,
        INativeForcedDisplacementAuthority authority, Func<bool> authorize)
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
        string trait = shield ? "trait.equipment.shield-slam" : "trait.equipment.battery-strike";
        int count = shield ? 1 : 2, last = count - 1;
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeGrappleResolution.Valid(grapples) ||
            actor.EncounterId != events.EncounterId || actor.EncounterId != grapples.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Roots is null ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != actor.EncounterId || x.ActorId == actor.ActorId && x != actor) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            r.Commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                Source: { } declared, Steps: { } steps, RequiredActivity: "replace-attack" }, Children: { } children } ||
            steps.Count != count || children.Count != count || r.Commitment.Technique.RequiresBonusAction == shield ||
            activation.TraitId != trait || activation.ActorId != actor.ActorId ||
            activation.HoldingId != item.HoldingId || activation.HoldingRevision != item.Revision ||
            (shield ? r.Commitment.BonusPaymentEventId is not null : !ValidId(r.Commitment.BonusPaymentEventId)) ||
            children.Any(x => x is null || x.Step is null || x.ParentOperationId != activation.OperationId ||
                x.DeclarationEventId != activation.EventId || x.ActorId != actor.ActorId || x.TraitId != trait ||
                x.HoldingId != item.HoldingId || x.HoldingRevision != item.Revision ||
                x.Step.Kind != NativeEquipmentTechniqueStepKind.Attack || x.Step.ProfileId != declared.ProfileId) ||
            children.Where((x, i) => x.StepIndex != i || x.Step != steps[i] ||
                x.Step.TargetId != steps[last].TargetId).Any() ||
            children.Select(x => x.ChildEventId).Distinct(StringComparer.Ordinal).Count() != count ||
            r.Context is not { Hit: true } context || context.StepIndex != last ||
            (shield ? !context.DamagingHit || context.FirstBatteryHitVerified : !context.FirstBatteryHitVerified) ||
            context.ActorId != actor.ActorId || context.AttackEventId != children[last].ChildEventId ||
            context.TargetId != steps[last].TargetId || !ValidId(context.EventId) ||
            !ValidHit(r.Second, children[last]) || !shield && !ValidHit(r.First, children[0]) ||
            r.Source is null || r.Source.DistanceFeet is null or < 0 ||
            (r.Source with { DistanceFeet = null }) != declared ||
            (shield ? CategoryOf(r.Source.EquipmentTypeId) != "shield" : CategoryOf(r.Source.EquipmentTypeId) != "weapon") ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != context.EventId ||
            !ValidId(checkpoint.CommandId) ||
            r.Contest is not { Kind: NativePhysicalContestKind.Shove } contest ||
            contest.EncounterId != actor.EncounterId || contest.SourceId != trait ||
            contest.Initiator?.ActorId != actor.ActorId || contest.Opponent?.ActorId != context.TargetId ||
            !ValidId(contest.EventId))
            return Fail("invalid-input", "Exact paid technique and committed eligible hit evidence required.");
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
            parent.Opening.ActivityId != children[last].ChildEventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != trait || parent.Opening.ParentId != activation.EventId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != children[last].ChildEventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != r.Second.Damage.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Follow-up must occur after the final completed child.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted follow-up first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { activation.EventId, children[last].ChildEventId, r.Second.Damage.EventId,
                context.EventId, checkpoint.CommandId, contest.EventId }.Any(x => !ValidId(x) || !receipts.Add(x)) ||
            !shield && new[] { children[0].ChildEventId, r.First.Damage.EventId, r.Commitment.BonusPaymentEventId! }
                .Any(x => !ValidId(x) || !receipts.Add(x)) ||
            proneEventId is not null && (!shield || !ValidId(proneEventId) || !receipts.Add(proneEventId)))
            return Fail("invalid-input", "Distinct declaration, attacks, damage, outcome and contest receipts required.");
        if (!authorize())
            return Fail("unauthorized", "Actual hit trigger and complete consequence evidence not verified.");
        var staged = StageTechniqueOutcome(r.Commitment.Technique!, context, catalog);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Technique follow-up rejected.");
        // StageTechniqueOutcome has just decoded the authored distance.
        // Keep the exact follow-up source and effect checks, not a second decode.
        if (use.TraitId != trait || staged.Effect != (shield ? NativeEquipmentTechniqueOutcomeEffect.PushAndProneContest :
                NativeEquipmentTechniqueOutcomeEffect.PushContest) || staged.Magnitude is not int maximum || maximum <= 0)
            return Fail("invalid-input", "Exact authored Push outcome required.");
        var live = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
        if (live.Status != "resolved" || live.Profile is not { } profile)
            return Fail(live.Status, "Current weapon profile unavailable.");
        if (profile.Delivery != "melee" || profile.ProfileId != steps[last].ProfileId ||
            shield && (profile.ProfileId != "bash" || profile.GoverningAbility != "strength" ||
                profile.Defense != "normal" || profile.DamageType != "bludgeoning" ||
                profile.Training?.Coverage.TrainingLevel is not >= 1) ||
            profile.Training?.Traits.Traits.Any(x => x.TraitId == trait && x.Status == "available") != true)
            return Fail("ineligible", "Exact eligible melee source required.");
        var size = NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Shove,
            contest.Initiator.SizeId, contest.Opponent.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail(size.Status == "resolved" ? "ineligible" : size.Status, size.Reason ?? "Push size eligibility failed.");
        var rolled = NativePhysicalContests.Resolve(contest, authority);
        if (rolled.Status != "resolved" || rolled.Succeeded is not bool success)
            return Fail(rolled.Status, rolled.Reason ?? "Push contest unresolved.");
        if (success != (r.Displacement is not null) || (shield && success) != (proneEventId is not null))
            return Fail("invalid-input", "Receive displacement only on successful contest.");
        if (r.Displacement is { } d)
        {
            if (d.EncounterId != actor.EncounterId || d.EventId != context.EventId ||
                d.SourceActorId != actor.ActorId || d.SourceId != trait || d.TargetId != context.TargetId ||
                d.Resolution != checkpoint || d.ExpectedGrappleRevision != grapples.Revision ||
                d.ExpectedConditionRevision != conditions.Revision || d.RequestedDistance <= 0 ||
                d.RequestedDistance > maximum || d.ConditionEventId is not null && !receipts.Add(d.ConditionEventId) ||
                d.HoldReach is null || d.HoldReach.Any(x => x is null ||
                    x.BreakEventId is not null && !receipts.Add(x.BreakEventId)))
                return Fail("invalid-input", "Exact outward path within five-foot maximum required.");
            var current = activities.Where(x => x.ActorId != actor.ActorId).Append(actor).ToArray();
            var moved = NativeForcedDisplacementSettlement.Plan(catalog, grapples, conditions, events, current, d, authority);
            if (moved.Status != "resolved" || moved.Events is null || moved.Position is null || moved.Grapples is null)
                return Fail(moved.Status, moved.Reason ?? "Push receiving rejected.");
            NativeConditionOccurrencePlan? prone = null;
            if (shield)
            {
                // Use the movement candidate's condition revision if it
                // breaks holds. Commit both candidates together, never here.
                var afterMovement = moved.Conditions?.Snapshot ?? conditions;
                prone = NativeConditionOccurrenceResolution.Plan(catalog, afterMovement,
                    new(proneEventId!, afterMovement.ScopeId, afterMovement.Revision,
                        [new(new(context.TargetId, "condition.prone", context.EventId), true)]), authority);
                if (prone.Status != "resolved" || prone.Snapshot is null)
                    return Fail(prone.Status, prone.Reason ?? "Prone receiving rejected.");
            }
            return new("resolved", use, moved.Events, rolled, moved, Prone: prone);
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
            (!shield || attack.Training.WeaponQualification == NativeCombatWeaponQualification.Proficient) &&
            attack.RulesetId == catalog.RulesetId && attack.Fingerprint == catalog.Fingerprint &&
            damage.RulesetId == catalog.RulesetId && damage.Fingerprint == catalog.Fingerprint;
    }
}
