using RulesCore.Content;

namespace RulesCore.Mechanics;

// A configuration change is incorporated into the exact ordinary attack
// commitment, not a free-standing handling action. The owner supplies a
// candidate successor of the same holding (and any loaded state) and
// atomically receives the transition and attack expenditure together.
internal sealed record NativeFlexibleWeaponryTransition(NativeEquipmentOperationalContext Context,
    NativeVerifiedEquipmentItem After, NativeHandlingRequest Handling, NativeGrappleEquipmentUse Occupation);
internal sealed record NativeFlexibleWeaponryRequest(NativeFlexibleWeaponryTransition Transition,
    NativeMeleeCommitmentRequest? Melee = null, NativeProjectileReleaseRequest? Projectile = null,
    NativeThrownReleaseRequest? Thrown = null);
internal sealed record NativeFlexibleWeaponryPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeHandlingHandoff? Handoff = null, NativeEquipmentMasteryUse? Use = null,
    NativeMeleeCommitmentReceipt? Melee = null, NativeProjectileReleaseReceipt? Release = null,
    string? Reason = null);
internal interface INativeFlexibleWeaponryAuthority : INativeHandlingAuthority,
    INativeEquipmentMeleeAuthority, INativeEquipmentProjectileAuthority, INativeEquipmentThrownAuthority
{
    // Independently verify actual before and proposed after configurations,
    // normally interaction-cost procedure, logical refresh, complete use
    // history, exact current holding and successor revision, complete
    // gripping anatomy throughout transition, and unchanged physical
    // properties and contents. The ordinary attack authority must verify
    // the attack against that proposed successor rather than claiming it
    // is already persisted. Atomically commit transition, exact attack slot,
    // any actual release/ammunition expenditure, event and use, or none.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem before, NativeGrappleState grapples,
        NativeFlexibleWeaponryRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeFlexibleWeaponryPlan PlanFlexibleWeaponry(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem before, NativeGrappleState grapples,
        NativeFlexibleWeaponryRequest request, INativeFlexibleWeaponryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeFlexibleWeaponryPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.flexible-weaponry";
        var r = request;
        if ((r.Melee is null ? 0 : 1) + (r.Projectile is null ? 0 : 1) + (r.Thrown is null ? 0 : 1) != 1 ||
            r.Projectile?.Technique is not null)
            return Fail("invalid-input", "Exactly one ordinary incorporated attack required.");
        var source = r.Melee?.Source ?? r.Projectile?.Source ?? r.Thrown?.Source;
        var payment = r.Melee?.Commitment ?? r.Projectile?.Commitment ?? r.Thrown?.Commitment;
        var checkpoint = r.Melee?.Checkpoint ?? r.Projectile?.Checkpoint ?? r.Thrown?.Checkpoint;
        var attackOccupation = r.Melee?.Occupation ?? r.Projectile?.Occupation ?? r.Thrown?.Occupation;
        var target = r.Melee?.TargetId ?? r.Projectile?.TargetId ?? r.Thrown?.TargetId;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || source is not { DistanceFeet: >= 0 } ||
            payment is not { Kind: NativeCombatActivityKind.IndividualAttack, Payment: NativeCombatPayment.AttackSlot } ||
            checkpoint is not { Operation: NativeCombatEventOperation.Provisional } ||
            attackOccupation is null ||
            r.Transition is not { Context: { Window: NativeEquipmentOperationalWindow.AttackConfigurationTransition,
                InteractionCostTransitionVerified: true, PriorConfiguration: { } prior } context,
                After: { } after, Handling: { Operation: NativeHandlingOperation.ChangeGrip,
                    Accessible: true, RecipientId: null, GrantedActionId: null,
                    VerifiedOverridePayment: null, SpecificProcedureId: null,
                    IncorporatedActivityEventId: null } handling, Occupation: { } occupation } ||
            context.ActorId != actor.ActorId || context.AttackEventId != payment.EventId ||
            context.TargetId != target || context.EventId == payment.EventId ||
            context.EventId == checkpoint.CommandId || context.EventId == checkpoint.EvidenceId ||
            prior.EquipmentTypeId != source.EquipmentTypeId || prior.SizeIndex != source.SizeIndex ||
            prior.Strength != source.Strength || before.Revision < 0 || before.Revision == long.MaxValue ||
            after.Revision != before.Revision + 1 || after.HoldingId != before.HoldingId ||
            after.Definition != before.Definition || after.Bulk != before.Bulk ||
            after.WeightPounds != before.WeightPounds ||
            after.BaseProfilesAndPolicyVerified != before.BaseProfilesAndPolicyVerified ||
            (after.CraftedItem is null) != (before.CraftedItem is null) ||
            handling.EncounterId != actor.EncounterId || handling.ActorId != actor.ActorId ||
            handling.SourceId != trait || handling.EventId != context.EventId ||
            handling.ItemOccurrenceId != before.HoldingId || handling.ExpectedItemRevision != before.Revision ||
            occupation.EncounterId != actor.EncounterId || occupation.ActorId != actor.ActorId ||
            occupation.EventId != context.EventId ||
            occupation.HoldingIds is not { Count: 1 } || occupation.HoldingIds[0] != before.HoldingId ||
            occupation.LimbIds is null || occupation.LimbIds.Count < Math.Max(prior.HandsUsed, source.HandsUsed) ||
            attackOccupation.LimbIds is null ||
            !attackOccupation.LimbIds.All(x => occupation.LimbIds.Contains(x, StringComparer.Ordinal)))
            return Fail("invalid-input", "Exact same-item normally paid configuration transition and attack required.");
        if (handling.ExpectedActivityRevision != actor.Revision || payment.ExpectedRevision != actor.Revision ||
            checkpoint.ExpectedRevision != events.Revision || occupation.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current activity, event or relationship state changed.");
        if (!actor.Budget.OnTurn || events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != payment.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != payment.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Incorporate only into the exact unresolved ordinary attack.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        if (r.Projectile is { } projectile && projectile.Ammunition?.OperationId == context.OperationId ||
            r.Thrown is { } thrown && thrown.Weapon?.OperationId == context.OperationId)
            return Fail("invalid-input", "Transition and release receipts must be distinct.");
        if (!authority.Authorizes(catalog, actor, events, projection, before, grapples, r))
            return Fail("unauthorized", "Actual configuration transition, complete source and history not verified.");
        var staged = StageOperationalMastery(projection, before, source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { OncePerRefresh: true } use)
            return Fail(staged.Status, "Flexible Weaponry entitlement unavailable.");
        if (staged.Effect != NativeEquipmentOperationalEffect.IntegratedConfigurationChange ||
            staged.BeforeConfiguration != prior || staged.AfterConfiguration != source ||
            staged.HoldingId != before.HoldingId || staged.HoldingRevision != before.Revision ||
            staged.AttackEventId != payment.EventId || staged.RequiredActivity is not null)
            return Fail("invalid-input", "Exact authored incorporated transition required.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");

        // Resolve ordinary commitment against the proposed successor.
        // These are pure candidate plans; a later rejection exposes none.
        NativeCombatActivityState? activity;
        NativeCombatEventState? nextEvents;
        NativeMeleeCommitmentReceipt? melee = null;
        NativeProjectileReleaseReceipt? release = null;
        if (r.Melee is { } m)
        {
            var planned = PlanMeleeCommitment(actor, events, projection, after, grapples, m, authority);
            if (planned.Status != "resolved" || planned.Receipt is null)
                return Fail(planned.Status, planned.Reason ?? "Melee commitment rejected.");
            activity = planned.Activity; nextEvents = planned.Events; melee = planned.Receipt;
        }
        else
        {
            var planned = r.Projectile is { } p
                ? PlanProjectileRelease(actor, events, projection, after, grapples, p, authority)
                : PlanThrownRelease(actor, events, projection, after, grapples, r.Thrown!, authority);
            if (planned.Status != "resolved" || planned.Receipt is null)
                return Fail(planned.Status, planned.Reason ?? "Release commitment rejected.");
            activity = planned.Activity; nextEvents = planned.Events; release = planned.Receipt;
        }
        if (activity is null || nextEvents is null)
            return Fail("invalid-input", "Exact ordinary commitment required.");
        var incorporated = NativeHandlingResolution.Plan(activity, handling with {
            ExpectedActivityRevision = activity.Revision, SpecificProcedureId = trait,
            IncorporatedActivityEventId = payment.EventId }, authority);
        if (incorporated.Status != "resolved" || incorporated.Handoff is null ||
            incorporated.Payment != NativeCombatPayment.None || incorporated.ActivityState != activity)
            return Fail(incorporated.Status, incorporated.Reason ?? "Incorporated handling rejected.");
        return new("resolved", activity, nextEvents, incorporated.Handoff, use, melee, release);
    }
}
