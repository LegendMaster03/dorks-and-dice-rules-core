using RulesCore.Content;

namespace RulesCore.Mechanics;

// Before and After describe an exact owner-proposed grip/custody transition
// for one occurrence, not a new inventory snapshot or a committed mutation.
internal sealed record NativeEquipmentHandlingExecutionRequest(
    NativeHandlingRequest Handling, NativeGrappleEquipmentUse Occupation,
    NativeGrappleEquipmentGrip Before, NativeGrappleEquipmentGrip After,
    NativeCombatEventCommand Resolution);
internal sealed record NativeEquipmentHandlingExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatActivityState? Activity = null,
    NativeCombatEventState? Events = null, NativeHandlingHandoff? Handoff = null,
    NativeCombatPayment? Payment = null, NativeGrappleEquipmentGrip? Before = null,
    NativeGrappleEquipmentGrip? After = null, string? Reason = null);
internal interface INativeEquipmentHandlingExecutionAuthority : INativeHandlingAuthority,
    INativeGrappleEquipmentAuthority, INativeCombatEventAuthority
{
    // Verify exact actual custody, all required functional limbs (including
    // recipient), physical accessibility, equipment/quantity, applicable
    // grip, Bulk, operating requirements and source-specific costs. The
    // proposed transition is not evidence that the item has moved.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeGrappleState grapples, NativeEquipmentHandlingExecutionRequest request);
    // Commit exact inventory transition (including any owner-side destination
    // or stack changes), payment and event receipts together. No independent
    // store; voluntary reuse of an occupied source remains unavailable.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeGrappleState grapples, NativeEquipmentHandlingExecutionRequest request,
        NativeEquipmentHandlingExecutionPlan candidate);
}

internal static class NativeEquipmentHandlingExecution
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
    private static bool Grip(NativeGrappleEquipmentGrip? grip) => grip is not null &&
        Id(grip.HoldingId) && grip.Revision >= 0 && (grip.HolderId is null || Id(grip.HolderId)) &&
        grip.HandIds is { Count: <= 100 } hands && hands.All(Id) &&
        hands.Distinct(StringComparer.Ordinal).Count() == hands.Count &&
        (grip.HolderId is not null || hands.Count == 0);

    internal static NativeEquipmentHandlingExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeGrappleState grapples,
        NativeEquipmentHandlingExecutionRequest request, INativeEquipmentHandlingExecutionAuthority authority)
    {
        static NativeEquipmentHandlingExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || r.Handling is not { } handling ||
            handling.Operation is NativeHandlingOperation.Reload or NativeHandlingOperation.DrawAmmunition or NativeHandlingOperation.ActivateItem ||
            !Enum.IsDefined(handling.Operation) || !Grip(r.Before) || !Grip(r.After) ||
            r.Before.HoldingId != handling.ItemOccurrenceId || r.After.HoldingId != r.Before.HoldingId ||
            r.Before.Revision != handling.ExpectedItemRevision || r.Before.Revision == long.MaxValue ||
            r.After.Revision != r.Before.Revision + 1 ||
            handling.ActorId != actor.ActorId || handling.EncounterId != actor.EncounterId ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp ||
            cp.EncounterId != actor.EncounterId || cp.ActivityId != handling.EventId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            new[] { handling.EventId, cp.CommandId, cp.EvidenceId, handling.ItemOccurrenceId }.Distinct(StringComparer.Ordinal).Count() != 4 ||
            r.Occupation is not { } occupation || occupation.EncounterId != actor.EncounterId ||
            occupation.ActorId != actor.ActorId || occupation.EventId != handling.EventId ||
            occupation.HoldingIds?.Contains(handling.ItemOccurrenceId, StringComparer.Ordinal) != true ||
            occupation.LimbIds is null ||
            (r.Before.HolderId == actor.ActorId && !r.Before.HandIds.All(x => occupation.LimbIds.Contains(x, StringComparer.Ordinal))) ||
            (r.After.HolderId == actor.ActorId && !r.After.HandIds.All(x => occupation.LimbIds.Contains(x, StringComparer.Ordinal))))
            return Fail("invalid-input", "Exact ordinary handling, holding transition, event and occupied limbs required.");
        bool validTransition = handling.Operation switch
        {
            NativeHandlingOperation.Draw or NativeHandlingOperation.Retrieve or NativeHandlingOperation.PickUp or
                NativeHandlingOperation.DonShield => r.After.HolderId == actor.ActorId && r.After.HandIds.Count > 0 &&
                    (r.Before.HolderId is null || r.Before.HolderId == actor.ActorId),
            NativeHandlingOperation.Stow => r.Before.HolderId == actor.ActorId && r.After.HandIds.Count == 0 &&
                    (r.After.HolderId is null || r.After.HolderId == actor.ActorId),
            NativeHandlingOperation.Drop => r.Before.HolderId == actor.ActorId && r.After.HolderId is null,
            NativeHandlingOperation.Transfer => r.Before.HolderId == actor.ActorId && Id(handling.RecipientId) &&
                    r.After.HolderId == handling.RecipientId,
            NativeHandlingOperation.DoffShield => r.Before.HolderId == actor.ActorId &&
                    (r.After.HolderId is null || r.After.HolderId == actor.ActorId),
            NativeHandlingOperation.ChangeGrip => r.Before.HolderId == actor.ActorId && r.After.HolderId == actor.ActorId &&
                    r.After.HandIds.Count > 0 && !r.Before.HandIds.ToHashSet(StringComparer.Ordinal).SetEquals(r.After.HandIds),
            _ => false
        };
        if (!validTransition) return Fail("invalid-input", "Grip/custody transition does not match this handling operation.");
        if (handling.ExpectedActivityRevision != actor.Revision || cp.ExpectedRevision != events.Revision ||
            occupation.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Activity, event or relationship state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != handling.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != handling.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Exact unresolved handling event required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted handling first.");
        if (cp.CommandId == frame.Opening.EvidenceId || cp.EvidenceId == frame.Opening.EvidenceId ||
            cp.CommandId == frame.ReevaluationEvidenceId || cp.EvidenceId == frame.ReevaluationEvidenceId)
            return Fail("duplicate-event", "Handling requires fresh completion receipts.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved") return Fail(available.Status, available.Reason ?? "Handling source unavailable.");
        if (!authority.Authorizes(catalog, actor, events, grapples, r))
            return Fail("unauthorized", "Actual handling transition and complete source evidence not verified.");
        var paid = NativeHandlingResolution.Plan(actor, handling, authority);
        if (paid.Status != "resolved" || paid.ActivityState is not { } next || paid.Handoff is not { } handoff)
            return Fail(paid.Status, paid.Reason ?? "Handling payment rejected.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } updated)
            return Fail(advanced.Status, advanced.Reason ?? "Handling checkpoint rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, handling.RecipientId ?? actor.ActorId, handling.SourceId,
            handling.EventId, handling.EventId, cp.CommandId,
            Array.AsReadOnly(new[] { handling.EventId, cp.CommandId, cp.EvidenceId! }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, next.Revision),
                new("events", events.EncounterId, events.Revision, updated.Revision),
                new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision),
                new("equipment-holding", r.Before.HoldingId, r.Before.Revision, r.After.Revision)
            }));
        var candidate = new NativeEquipmentHandlingExecutionPlan("ready-for-owner-commit", envelope,
            next, updated, handoff, paid.Payment, r.Before, r.After);
        return authority.CanReceiveAtomically(catalog, actor, events, grapples, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Handling and actual inventory change require atomic receiving.");
    }
}
