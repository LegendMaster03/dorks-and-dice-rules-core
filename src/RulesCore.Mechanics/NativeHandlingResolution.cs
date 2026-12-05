namespace RulesCore.Mechanics;

public enum NativeHandlingOperation
{
    Draw, Stow, Drop, Retrieve, PickUp, Transfer, DonShield, DoffShield,
    ChangeGrip, Reload, DrawAmmunition, ActivateItem
}

/// <summary>Exactly one equipment occurrence. The owning equipment service
/// verifies the revision, quantity/stack identity, anatomy, accessibility,
/// custody, available hands, destination and applicable source procedure.</summary>
public sealed record NativeHandlingRequest(string EncounterId, string EventId, string ActorId,
    string SourceId, long ExpectedActivityRevision, string ItemOccurrenceId, long ExpectedItemRevision,
    NativeHandlingOperation Operation, bool Accessible, string? RecipientId = null,
    string? DestinationId = null, string? GrantedActionId = null,
    string? SpecificProcedureId = null, NativeCombatPayment? VerifiedOverridePayment = null,
    string? IncorporatedActivityEventId = null);

public interface INativeHandlingAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify exact held/accessed occurrence, receiver revision,
    /// actual accessibility, custody, free anatomy, timing, conditions,
    /// specific source/DM overrides and procedure-incorporated activity
    /// receipt, non-replay, and any additional source costs. The equipment
    /// owner commits item, quantity and resource changes atomically.</summary>
    bool Authorizes(NativeCombatActivityState activity, NativeHandlingRequest request);
}

public sealed record NativeHandlingHandoff(string EncounterId, string EventId, string SourceId,
    string ActorId, string ItemOccurrenceId, long ExpectedItemRevision,
    NativeHandlingOperation Operation, string? RecipientId, string? DestinationId,
    string? SpecificProcedureId, string? IncorporatedActivityEventId);
public sealed record NativeHandlingPlan(string Status, NativeCombatActivityState? ActivityState = null,
    NativeCombatPayment? Payment = null, NativeHandlingHandoff? Handoff = null, string? Reason = null);

public static class NativeHandlingResolution
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
    private static NativeHandlingPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeHandlingPlan Plan(NativeCombatActivityState activity,
        NativeHandlingRequest r, INativeHandlingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(authority);
        bool transfer = r.Operation == NativeHandlingOperation.Transfer;
        bool specific = r.Operation is NativeHandlingOperation.ChangeGrip or NativeHandlingOperation.Reload
            or NativeHandlingOperation.DrawAmmunition or NativeHandlingOperation.ActivateItem;
        if (!Id(r.EncounterId) || !Id(r.EventId) || !Id(r.ActorId) || !Id(r.SourceId) ||
            !Id(r.ItemOccurrenceId) || r.ExpectedItemRevision < 0 || !Enum.IsDefined(r.Operation) ||
            r.EncounterId != activity.EncounterId || r.ActorId != activity.ActorId ||
            (transfer ? !Id(r.RecipientId) || r.RecipientId == r.ActorId : r.RecipientId is not null) ||
            (r.DestinationId is not null && !Id(r.DestinationId)) ||
            (r.SpecificProcedureId is not null && !Id(r.SpecificProcedureId)) ||
            (r.VerifiedOverridePayment is not null && (!Id(r.SpecificProcedureId) ||
                r.VerifiedOverridePayment is not (NativeCombatPayment.None or NativeCombatPayment.ObjectInteraction or
                    NativeCombatPayment.PrimaryAction or NativeCombatPayment.GrantedAction or
                    NativeCombatPayment.BonusAction or NativeCombatPayment.Reaction))) ||
            (r.GrantedActionId is not null && !Id(r.GrantedActionId)) ||
            (r.IncorporatedActivityEventId is not null && (!Id(r.IncorporatedActivityEventId) ||
                r.IncorporatedActivityEventId == r.EventId || !Id(r.SpecificProcedureId) ||
                r.VerifiedOverridePayment is not null || r.GrantedActionId is not null)))
            return Fail("invalid-input", "Exact handling and associated procedure evidence required.");
        if (r.ExpectedActivityRevision != activity.Revision)
            return Fail("stale-revision", "Actor activity state changed.");
        if (!authority.Authorizes(activity, r))
            return Fail("unauthorized", "Exact current item, handling and costs not verified.");
        var handoff = new NativeHandlingHandoff(r.EncounterId, r.EventId, r.SourceId,
            r.ActorId, r.ItemOccurrenceId, r.ExpectedItemRevision, r.Operation, r.RecipientId,
            r.DestinationId, r.SpecificProcedureId, r.IncorporatedActivityEventId);
        if (r.IncorporatedActivityEventId is not null)
            return new("resolved", activity, NativeCombatPayment.None, handoff);
        if (specific && r.VerifiedOverridePayment is null)
            return Fail("procedure-required", "Use the applicable source-defined handling procedure.");
        if (!r.Accessible && r.Operation is not NativeHandlingOperation.Retrieve &&
            r.VerifiedOverridePayment is null)
            return Fail("adjudication-required", "Inaccessible item needs its applicable access procedure.");
        var payment = r.VerifiedOverridePayment ?? (r.Operation switch
        {
            NativeHandlingOperation.Drop => NativeCombatPayment.None,
            NativeHandlingOperation.DonShield or NativeHandlingOperation.DoffShield => NativeCombatPayment.PrimaryAction,
            NativeHandlingOperation.Retrieve when !r.Accessible => NativeCombatPayment.PrimaryAction,
            _ => activity.ObjectInteractionAvailable ? NativeCombatPayment.ObjectInteraction : NativeCombatPayment.PrimaryAction
        });
        if (r.GrantedActionId is not null && payment == NativeCombatPayment.PrimaryAction)
            payment = NativeCombatPayment.GrantedAction;
        if ((payment == NativeCombatPayment.GrantedAction) != (r.GrantedActionId is not null))
            return Fail("invalid-payment", "Exact applicable granted Action identity required.");
        var kind = payment switch
        {
            NativeCombatPayment.None => NativeCombatActivityKind.FreeActivity,
            NativeCombatPayment.ObjectInteraction => NativeCombatActivityKind.ObjectInteraction,
            NativeCombatPayment.BonusAction => NativeCombatActivityKind.BonusActivity,
            NativeCombatPayment.Reaction => NativeCombatActivityKind.Reaction,
            _ => NativeCombatActivityKind.Action
        };
        var paid = NativeCombatActivityResolution.Plan(activity,
            new(r.EventId, activity.Revision, r.EncounterId, r.ActorId, activity.TurnId,
                r.SourceId, kind, payment, GrantedActionId: r.GrantedActionId), authority);
        if (paid.Status != "resolved" || paid.State is not { } next)
            return Fail(paid.Status, paid.Reason ?? "Handling payment rejected.");
        return new("resolved", next, payment, handoff);
    }
}
