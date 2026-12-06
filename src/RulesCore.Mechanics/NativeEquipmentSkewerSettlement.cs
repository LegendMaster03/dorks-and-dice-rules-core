using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeEquipmentSkewerRequest(
    NativeEquipmentTechniqueCommitmentPlan Commitment, NativeEquipmentTechniqueChild Child,
    NativeEquipmentTechniqueAttackPlan SettledAttack, NativeVerifiedDamageRequest OriginatingDamage,
    NativeEquipmentTechniqueOutcomeContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    NativeCombatEventCommand Resolution, NativePhysicalContestRequest Contest,
    NativeGrappleWeaponBinding WeaponHold, bool VerifiedSizeException = false,
    string? ConditionEventId = null);

internal interface INativeEquipmentSkewerAuthority : INativePhysicalContestAuthority,
    INativeConditionOccurrenceAuthority, INativeCombatEventAuthority
{
    // Verify actual paid parent and consumed child, exact committed damaging
    // piercing hit and damage receipt (not a preview), source and gripping
    // hands, current geometry, sizes, contest and full mastery history.
    // Commit use even on lost contest, event, hold and condition candidates
    // together. Do not repeat the attack, damage or payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeEquipmentSkewerRequest request);
}
internal sealed record NativeEquipmentSkewerPlan(string Status,
    NativeEquipmentMasteryUse? Use = null, NativeCombatEventState? Events = null,
    NativePhysicalContestResult? Contest = null, NativeGrappleState? Grapples = null,
    NativeConditionOccurrencePlan? Conditions = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentSkewerPlan PlanSkewer(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, NativeEquipmentSkewerRequest request,
        INativeEquipmentSkewerAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentSkewerPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.skewer";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeGrappleResolution.Valid(grapples) ||
            actor.EncounterId != events.EncounterId || actor.EncounterId != grapples.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || !ValidId(x.TargetId) || !ValidId(x.ConditionId) ||
                !ValidId(x.SourceOccurrenceId)) || conditions.Roots.Distinct().Count() != conditions.Roots.Count ||
            r.Commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                Source: { } declared, Steps: { Count: 1 } steps }, Children: { Count: 1 } children } ||
            r.Child is not { } child || children[0] != child || child.Step != steps[0] ||
            child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack || child.StepIndex != 0 ||
            child.TraitId != trait || activation.TraitId != trait || child.ParentOperationId != activation.OperationId ||
            child.DeclarationEventId != activation.EventId || child.ActorId != actor.ActorId ||
            activation.ActorId != actor.ActorId || child.HoldingId != item.HoldingId ||
            activation.HoldingId != item.HoldingId || child.HoldingRevision != item.Revision ||
            activation.HoldingRevision != item.Revision || child.Step.ProfileId != activation.ProfileId ||
            child.Step.ProfileId != declared.ProfileId || declared.DamageType != "piercing" ||
            r.Context is not { Hit: true, DamagingHit: true } context ||
            context.ActorId != actor.ActorId || context.AttackEventId != child.ChildEventId ||
            context.TargetId != child.Step.TargetId || context.StepIndex != child.StepIndex ||
            r.SettledAttack is not { Status: "resolved", ConsumedChild: { } consumed,
                Attack: { Attack: { Hit: true } },
                Damage: { Status: "resolved", Damage: { Status: "resolved",
                    Attack: { Attack: { Hit: true } }, Health: { State: { } }, Mitigation: { FinalDamage: int } } } } ||
            consumed != child ||
            r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack } damage ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            attack.EventId != child.ChildEventId || attack.EncounterId != actor.EncounterId ||
            damage.EncounterId != actor.EncounterId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != context.TargetId || damage.TargetId != context.TargetId ||
            attack.SourceId != trait || damage.SourceId != trait || attack.AttackKind != "melee" ||
            attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            r.Source is null || r.Source.DistanceFeet is null or < 0 ||
            r.Source.EquipmentTypeId != declared.EquipmentTypeId || r.Source.ProfileId != declared.ProfileId ||
            r.Source.Ability != declared.Ability || r.Source.DamageType != declared.DamageType ||
            r.Source.HandsUsed != declared.HandsUsed || r.Source.OperatingMode != declared.OperatingMode ||
            !NativeGrappleResolution.ValidWeapon(r.WeaponHold) || r.WeaponHold.HoldingId != item.HoldingId ||
            r.WeaponHold.HoldingRevision != item.Revision || r.WeaponHold.TraitId != trait ||
            r.WeaponHold.ProfileId != child.Step.ProfileId || r.WeaponHold.HandIds.Count != r.Source.HandsUsed ||
            !ValidId(context.EventId) || !ValidId(damage.EventId) || !ValidId(child.ChildEventId) ||
            !ValidId(child.DeclarationEventId) ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != actor.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId) ||
            r.Contest is not { Kind: NativePhysicalContestKind.Grapple } contest ||
            contest.EncounterId != actor.EncounterId || contest.SourceId != trait ||
            contest.Initiator?.ActorId != actor.ActorId || contest.Opponent?.ActorId != context.TargetId ||
            !ValidId(contest.EventId))
            return Fail("invalid-input", "Exact paid Skewer child, committed piercing damage, weapon and contest required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint ||
            attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            grapples.Revision != r.ExpectedGrappleRevision || conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Current activity, event or relationship state changed.");
        if (events.Stack is not { Count: >= 3 } ||
            events.Stack[^3] is not { Phase: NativeCombatEventPhase.During } declaration ||
            declaration.Opening.ActivityId != child.DeclarationEventId ||
            declaration.Opening.ActorId != actor.ActorId || declaration.Opening.SourceId != trait ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != child.ChildEventId || parent.Opening.ActorId != actor.ActorId ||
            parent.Opening.SourceId != trait || parent.Opening.ParentId != child.DeclarationEventId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            frame.Opening.ParentId != child.ChildEventId || frame.Opening.Timing != NativeCombatEventPhase.After ||
            frame.Opening.TriggerEvidenceId != damage.EventId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact triggered outcome must follow the settled child within its declaration.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted Skewer outcome first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { child.DeclarationEventId, child.ChildEventId, damage.EventId, context.EventId,
                checkpoint.CommandId, contest.EventId }.Any(x => !receipts.Add(x)) ||
            r.ConditionEventId is not null && (!ValidId(r.ConditionEventId) || !receipts.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Distinct attack, damage, outcome, contest and condition receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, conditions, r))
            return Fail("unauthorized", "Actual committed hit, source, grip and consequences not verified.");
        var staged = StageTechniqueOutcome(r.Commitment.Technique!, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Skewer outcome rejected.");
        if (staged.Effect != NativeEquipmentTechniqueOutcomeEffect.WeaponGrappleContest ||
            staged.TargetId != context.TargetId)
            return Fail("invalid-input", "Exact authored weapon hold outcome required.");
        var live = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
        if (live.Status != "resolved" || live.Profile is not { } profile)
            return Fail(live.Status, "Current weapon profile unavailable.");
        if (profile.Delivery != "melee" || profile.DamageType != "piercing" ||
            profile.ProfileId != child.Step.ProfileId ||
            profile.Training?.Traits.Traits.Any(x => x.TraitId == trait && x.Status == "available") != true)
            return Fail("ineligible", "Exact selected piercing source must remain eligible.");
        var hold = new NativeGrappleHold(context.EventId, actor.ActorId, context.TargetId,
            null, Weapon: r.WeaponHold);
        if (!NativeGrappleResolution.CanOccupy(grapples, hold))
            return Fail("unavailable", "Hold identity, weapon or gripping hand already occupied.");
        var size = NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Grapple,
            contest.Initiator.SizeId, contest.Opponent.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail(size.Status == "resolved" ? "ineligible" : size.Status,
                size.Reason ?? "Target exceeds Grapple size eligibility.");
        var rolled = NativePhysicalContests.Resolve(contest, authority);
        if (rolled.Status != "resolved" || rolled.Succeeded is not bool success)
            return Fail(rolled.Status, rolled.Reason ?? "Opposed Grapple unresolved.");
        if ((r.ConditionEventId is not null) != success)
            return Fail("invalid-input", "Receive exactly the successful Grapple condition.");
        var next = grapples;
        NativeConditionOccurrencePlan? received = null;
        if (success)
        {
            var established = NativeGrappleResolution.EstablishWeaponHold(grapples, actor, hold);
            if (established.Status != "resolved" || established.State is null || established.Conditions is null)
                return Fail(established.Status, established.Reason ?? "Weapon hold rejected.");
            next = established.State;
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision,
                    established.Conditions.Select(NativeConditionOccurrenceChange.From).ToArray()), authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Grappled receiving rejected.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Outcome completion rejected.");
        return new("resolved", use, advanced.State, rolled, next, received);
    }
}
