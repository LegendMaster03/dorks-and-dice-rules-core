using RulesCore.Content;

namespace RulesCore.Mechanics;

// Reuse exact authored reload cost, not ordinary draw/stow fallback.
// No invented alternative payment when the prescribed resource is spent.
internal sealed record NativeEquipmentReloadRequest(NativeStandardEquipmentAttackRequest Source,
    NativeEquipmentAmmunitionContext Ammunition, long ExpectedActivityRevision,
    NativeCombatEventCommand Resolution, NativeGrappleEquipmentUse Occupation,
    bool UseRapidReload = false, bool UseSteadyLoader = false);
internal sealed record NativeEquipmentReloadPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeEquipmentAmmunitionCandidate? Ammunition = null, string? Reason = null);

internal interface INativeEquipmentReloadAuthority : INativeGrappleEquipmentAuthority,
    INativeCombatEventAuthority
{
    // Verify current actual loaded/supply revisions, custody, hands, logical
    // refresh and history, authored source eligibility and timing, actual
    // replenishment operation and no replay. Commit exact supply debit,
    // loaded-state change, payment and terminal event together. This
    // authorizes neither a later fire nor a second reload.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentReloadRequest request, NativeEquipmentAmmunitionCandidate ammunition);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentReloadPlan PlanReload(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentReloadRequest request, INativeEquipmentReloadAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentReloadPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || r.Source is null ||
            r.Ammunition is not { } context || context.ActorId != actor.ActorId ||
            context.AttackEventId is not null ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || !ValidId(checkpoint.ActivityId) ||
            !ValidId(checkpoint.CommandId) || checkpoint.CommandId == checkpoint.ActivityId ||
            r.Occupation is not { } occupation || occupation.EncounterId != actor.EncounterId ||
            occupation.EventId != checkpoint.ActivityId || occupation.ActorId != actor.ActorId ||
            occupation.HoldingIds is null || !occupation.HoldingIds.Contains(item.HoldingId, StringComparer.Ordinal) ||
            occupation.LimbIds is null || occupation.LimbIds.Count < r.Source.HandsUsed)
            return Fail("invalid-input", "Exact ordinary reload event, holding and occupation evidence required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != checkpoint.ActivityId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved reload event required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted reload before commitment.");
        var staged = StageAmmunition(projection, item, r.Source, context,
            NativeEquipmentAmmunitionOperation.Reload, r.UseRapidReload, r.UseSteadyLoader);
        if (staged.Status != "staged" || staged.Before is null || staged.After is null ||
            staged.SupplyBefore is not { } supply || staged.SupplyConsumed <= 0 ||
            staged.ProjectilesExpended != 0 || staged.RequiresAttackCommitment ||
            staged.AttackEventId is not null || staged.MasteryUse is not null)
            return Fail(staged.Status == "staged" ? "invalid-input" : staged.Status,
                "Exact compatible replenishment unavailable.");
        if (!occupation.HoldingIds.Contains(supply.HoldingId, StringComparer.Ordinal))
            return Fail("invalid-input", "Include the actual ammunition supply in occupation evidence.");
        if (staged.ReloadCost is not ("action" or "object-interaction"))
            return Fail("adjudication-required", "Extended or special replenishment requires its authored procedure.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r, staged))
            return Fail("unauthorized", "Actual reload, source and complete expenditure not verified.");
        bool interaction = staged.ReloadCost == "object-interaction";
        var payment = interaction ? NativeCombatPayment.ObjectInteraction : NativeCombatPayment.PrimaryAction;
        var kind = interaction ? NativeCombatActivityKind.ObjectInteraction : NativeCombatActivityKind.Action;
        var committed = NativeCombatCommitmentResolution.Plan(actor, events,
            new(checkpoint.ActivityId, actor.Revision, actor.EncounterId, actor.ActorId, actor.TurnId,
                frame.Opening.SourceId, kind, payment), checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Reload payment rejected.");
        return new("resolved", committed.Activity, committed.Events, staged);
    }
}
