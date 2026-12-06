using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeEquipmentQuickDrawRequest(NativeStandardEquipmentAttackRequest Source,
    NativeEquipmentOperationalContext Context, NativeHandlingRequest Handling,
    NativeCombatEventCommand Resolution, NativeGrappleEquipmentUse Occupation);
internal sealed record NativeEquipmentQuickDrawPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeHandlingHandoff? Handoff = null, NativeEquipmentMasteryUse? Use = null, string? Reason = null);
internal interface INativeEquipmentQuickDrawAuthority : INativeHandlingAuthority,
    INativeCombatEventAuthority, INativeGrappleEquipmentAuthority
{
    // Verify actual accessible stowed occurrence, current custody, free
    // gripping anatomy, destination, ordinary draw timing, actual logical
    // refresh and actor-wide committed history, exact event and all receipts.
    // Atomically commit actual draw, free-activity state, event and use.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentQuickDrawRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentQuickDrawPlan PlanQuickDraw(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentQuickDrawRequest request, INativeEquipmentQuickDrawAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentQuickDrawPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.quick-draw";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || r.Source is null ||
            r.Context is not { Window: NativeEquipmentOperationalWindow.Draw,
                AccessibleDrawAndOrdinaryTimingVerified: true, AttackEventId: null, TargetId: null } context ||
            context.ActorId != actor.ActorId ||
            r.Handling is not { Operation: NativeHandlingOperation.Draw, Accessible: true,
                RecipientId: null, GrantedActionId: null, IncorporatedActivityEventId: null,
                VerifiedOverridePayment: null, SpecificProcedureId: null } handling ||
            handling.EncounterId != actor.EncounterId || handling.ActorId != actor.ActorId ||
            handling.EventId != context.EventId || handling.SourceId != trait ||
            handling.ItemOccurrenceId != item.HoldingId || handling.ExpectedItemRevision != item.Revision ||
            !ValidId(handling.DestinationId) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != context.EventId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId) ||
            checkpoint.CommandId == context.EventId || checkpoint.EvidenceId == context.EventId ||
            checkpoint.CommandId == checkpoint.EvidenceId ||
            r.Occupation is not { } occupation || occupation.EncounterId != actor.EncounterId ||
            occupation.ActorId != actor.ActorId || occupation.EventId != context.EventId ||
            occupation.HoldingIds is not { Count: 1 } || occupation.HoldingIds[0] != item.HoldingId ||
            occupation.LimbIds is null || occupation.LimbIds.Count != r.Source.HandsUsed)
            return Fail("invalid-input", "Exact accessible draw, actual holding and free gripping anatomy required.");
        if (handling.ExpectedActivityRevision != actor.Revision || checkpoint.ExpectedRevision != events.Revision ||
            occupation.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current activity, event or relationship state changed.");
        if (!actor.Budget.OnTurn)
            return Fail("invalid-timing", "Quick Draw does not authorize an off-turn draw.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != context.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != trait || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Exact unresolved draw activity required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted draw first.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r))
            return Fail("unauthorized", "Actual accessible weapon, timing and complete history not verified.");
        var staged = StageOperationalMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { OncePerRefresh: true } use)
            return Fail(staged.Status, "Quick Draw entitlement unavailable.");
        if (staged.Effect != NativeEquipmentOperationalEffect.FreeDraw || staged.RequiredActivity != "free-activity" ||
            staged.HoldingId != item.HoldingId || staged.HoldingRevision != item.Revision)
            return Fail("invalid-input", "Exact authored free draw required.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        var paid = NativeHandlingResolution.Plan(actor, handling with {
            SpecificProcedureId = trait, VerifiedOverridePayment = NativeCombatPayment.None }, authority);
        if (paid.Status != "resolved" || paid.ActivityState is null || paid.Handoff is null)
            return Fail(paid.Status, paid.Reason ?? "Free draw settlement rejected.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Draw completion rejected.");
        return new("resolved", paid.ActivityState, advanced.State, paid.Handoff, use);
    }
}
