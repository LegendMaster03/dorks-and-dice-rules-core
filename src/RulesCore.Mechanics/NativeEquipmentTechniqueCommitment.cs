namespace RulesCore.Mechanics;

// Trusted in-process receiving contract. The owner must retain the paid
// declaration and exact child authorizations; no public client can mint them.
internal sealed record NativeEquipmentTechniqueCommitmentRequest(
    string TraitId, NativeEquipmentTechniqueContext Context, long ExpectedActivityRevision,
    NativeCombatEventCommand Checkpoint, IReadOnlyList<string> ChildEventIds,
    string? AttackSequenceId = null, string? GrantedActionId = null,
    string? BonusPaymentEventId = null);
internal sealed record NativeEquipmentTechniqueChild(Guid ParentOperationId, string DeclarationEventId,
    string ChildEventId, string ActorId, string TraitId, string HoldingId, long HoldingRevision,
    int StepIndex, NativeEquipmentTechniqueStep Step);
internal interface INativeEquipmentTechniqueCommitmentAuthority :
    INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    // Verify live item/projection, source and trigger, exact actor-wide logical
    // refresh (including Delay), complete committed-use history, target
    // declarations, entitlement, additional costs, child identities and
    // current event. Exact ordinary opportunity IDs must belong to the same
    // current Attack Action, be unspent and eligible (not conditional, bonus,
    // reaction, constituent or replacement attacks). Retain consumption of
    // those IDs with the activity revision, never as a separate capacity pool.
    // Atomically retain the returned payment, event, use and
    // child plan. Later steps require their own current eligibility and
    // one-time consumption; cancellation never refunds committed costs.
    bool Authorizes(NativeCombatActivityState activity, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, NativeEquipmentTechniqueCommitmentRequest request);
}
internal sealed record NativeEquipmentTechniqueCommitmentPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeEquipmentTechniqueCandidate? Technique = null,
    IReadOnlyList<NativeEquipmentTechniqueChild>? Children = null,
    string? BonusPaymentEventId = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Commit all authored activation costs before any constituent
    /// step. Uses ordinary shared resource and event planners, not another
    /// attack capacity or Bonus Action pool. No attack/contest is resolved.</summary>
    internal NativeEquipmentTechniqueCommitmentPlan PlanTechniqueCommitment(
        NativeCombatActivityState activity, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, NativeEquipmentTechniqueCommitmentRequest request,
        INativeEquipmentTechniqueCommitmentAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        NativeEquipmentTechniqueCommitmentPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(activity) || r.Context is not { } context ||
            r.Checkpoint is not { } checkpoint || activity.EncounterId != events.EncounterId ||
            context.ActorId != activity.ActorId || checkpoint.EncounterId != events.EncounterId ||
            checkpoint.ActivityId != context.EventId || !ValidId(checkpoint.CommandId) ||
            checkpoint.CommandId == context.EventId || checkpoint.Operation != NativeCombatEventOperation.Provisional ||
            r.ChildEventIds is not { Count: >= 1 and <= 3 } || r.ChildEventIds.Any(x => !ValidId(x)) ||
            r.ChildEventIds.Distinct(StringComparer.Ordinal).Count() != r.ChildEventIds.Count)
            return Fail("invalid-input", "Exact declaration, current event and distinct constituent identities required.");
        if (r.ExpectedActivityRevision != activity.Revision || checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != activity.ActorId || frame.Opening.SourceId != r.TraitId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.Before)
            return Fail("invalid-timing", "An unresolved technique declaration must be the current activity.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the technique declaration before commitment.");
        if (!authority.Authorizes(activity, events, projection, item, source, r))
            return Fail("unauthorized", "Exact source, history, activation and constituent evidence not verified.");

        var staged = StageAdvancedMastery(projection, item, source, r.TraitId, context);
        if (staged.Status != "staged" || staged.Use is not { } use || staged.Steps is not { } steps)
            return Fail(staged.Status, "Technique activation rejected.");
        bool replaceAttack = staged.RequiredActivity is "replace-attack" or "replace-two-ordinary-attacks";
        var ordinary = staged.OrdinaryAttackCommitment;
        if (steps.Count != r.ChildEventIds.Count ||
            (replaceAttack ? !ValidId(r.AttackSequenceId) : r.AttackSequenceId is not null) ||
            (context.OrdinaryAttackCommitment is null) != (ordinary is null) ||
            (staged.RequiredActivity == "replace-two-ordinary-attacks" && ordinary is null) ||
            // Staging validated the exact authored number and distinct
            // opportunity IDs. Here bind that payment to this Attack Action.
            (ordinary is not null && (!replaceAttack || ordinary.AttackActionId != r.AttackSequenceId)) ||
            (r.GrantedActionId is not null && (staged.RequiredActivity != "action" || !ValidId(r.GrantedActionId))) ||
            (staged.RequiresBonusAction ? !ValidId(r.BonusPaymentEventId) : r.BonusPaymentEventId is not null))
            return Fail("invalid-input", "Supply exactly the authored activation costs and constituent count.");
        var receipts = new HashSet<string>(StringComparer.Ordinal) { context.EventId, checkpoint.CommandId };
        if (context.OriginatingAttackId is { } original && !receipts.Add(original) ||
            r.BonusPaymentEventId is { } bonus && !receipts.Add(bonus) ||
            r.ChildEventIds.Any(x => !receipts.Add(x)) ||
            ordinary is not null && (!receipts.Add(ordinary.AttackActionId) ||
                ordinary.OpportunityIds.Any(x => !receipts.Add(x))))
            return Fail("invalid-input", "Declaration, originating attack, payment and child identities must be distinct.");

        var next = activity;
        NativeCombatEventState? advanced;
        if (staged.RequiredActivity is { } required)
        {
            if (required is not ("action" or "replace-attack" or "replace-two-ordinary-attacks"))
                return Fail("unsupported-payment", "Unknown technique activation payment.");
            var payment = replaceAttack ? NativeCombatPayment.AttackSlot :
                r.GrantedActionId is null ? NativeCombatPayment.PrimaryAction : NativeCombatPayment.GrantedAction;
            var command = new NativeCombatActivityCommand(context.EventId, activity.Revision,
                activity.EncounterId, activity.ActorId, activity.TurnId, r.TraitId,
                replaceAttack ? NativeCombatActivityKind.ReplaceAttack : NativeCombatActivityKind.Action,
                payment, AttackSequenceId: r.AttackSequenceId, GrantedActionId: r.GrantedActionId,
                AttackOpportunityIds: ordinary?.OpportunityIds);
            var committed = NativeCombatCommitmentResolution.Plan(activity, events, command, checkpoint, authority, authority);
            if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
                return Fail(committed.Status, committed.Reason ?? "Technique commitment rejected.");
            next = committed.Activity;
            advanced = committed.Events;
        }
        else
        {
            // A verified hit-triggered Cleave is not another Action or
            // attack-slot expenditure. The existing event still advances.
            var committed = NativeCombatEventResolution.Plan(events, checkpoint, authority);
            if (committed.Status != "resolved" || committed.State is null)
                return Fail(committed.Status, committed.Reason ?? "Technique event rejected.");
            advanced = committed.State;
        }
        if (staged.RequiresBonusAction)
        {
            var paid = NativeCombatActivityResolution.Plan(next,
                new(r.BonusPaymentEventId!, next.Revision, next.EncounterId, next.ActorId,
                    next.TurnId, r.TraitId, NativeCombatActivityKind.BonusActivity, NativeCombatPayment.BonusAction),
                authority);
            if (paid.Status != "resolved" || paid.State is null)
                return Fail(paid.Status, paid.Reason ?? "Required Bonus Action unavailable.");
            next = paid.State;
        }

        var children = steps.Select((step, index) => new NativeEquipmentTechniqueChild(use.OperationId,
            context.EventId, r.ChildEventIds[index], use.ActorId, use.TraitId, use.HoldingId,
            use.HoldingRevision, index, step)).ToArray();
        return new("resolved", next, advanced, staged, Array.AsReadOnly(children), r.BonusPaymentEventId);
    }
}
