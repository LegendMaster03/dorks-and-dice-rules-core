namespace RulesCore.Mechanics;

public enum NativeChainActivityKind { Command, ComboAttack }

public sealed record NativeChainActivityRequest(string RelationshipId, string SharedTurnId, int WarlockLevel,
    NativeChainActivityKind Kind, NativeCombatActivityCommand WarlockPayment,
    NativeCombatActivityCommand FamiliarPayment, string? TargetId = null);

public interface INativeChainActivityAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify the exact active Pact, bonded encounter participants,
    /// authoritative class level, same actual Warlock turn, permitted directed
    /// activity or two ordinary attacks against the same legal target, and fresh
    /// event receipts. Both activity candidates are received together or neither.</summary>
    bool AuthorizesChainActivity(NativeCombatActivityState warlock, NativeCombatActivityState familiar,
        NativeChainActivityRequest request);
}

public sealed record NativeChainReactionRequest(string RelationshipId, string ActingParticipantId,
    long ExpectedFamiliarActivityRevision, NativeCombatActivityCommand WarlockPoolPayment);

public interface INativeChainReactionAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify the actual reacting participant, its interaction with the
    /// trigger, active Pact, mapped bond, and that the owner can commit the one
    /// shared payment together with the selected participant's reaction effect.</summary>
    bool AuthorizesChainReaction(NativeCombatActivityState warlock, NativeCombatActivityState familiar,
        NativeChainReactionRequest request);
}

public sealed record NativeChainActivityPlan(string Status, NativeCombatActivityState? Warlock = null,
    NativeCombatActivityState? Familiar = null, string? Reason = null);

/// <summary>Stages ordinary payments for one same-turn command or Combo Attack.
/// Does not grant attacks, settle rolls, advance the scheduler or own a ledger.</summary>
public static class NativeChainActivity
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    public static NativeChainActivityPlan Plan(NativeCombatActivityState warlock, NativeCombatActivityState familiar,
        NativeChainActivityRequest request, INativeChainActivityAuthority authority)
    {
        if (!NativeCombatActivityResolution.Valid(warlock) || !NativeCombatActivityResolution.Valid(familiar) ||
            !Id(request.RelationshipId) || !Id(request.SharedTurnId) || request.SharedTurnId != warlock.TurnId ||
            request.WarlockLevel is < 1 or > 1000 || warlock.ActorId == familiar.ActorId ||
            warlock.EncounterId != familiar.EncounterId || warlock.Budget.PolicyId != NativeActionBudgetExperiment.Independent ||
            warlock.Budget.PolicyId != familiar.Budget.PolicyId ||
            !warlock.Budget.OnTurn || !familiar.Budget.OnTurn ||
            request.WarlockPayment.EventId == request.FamiliarPayment.EventId)
            return new("invalid-input", Reason: "Distinct bonded participants and the same active Warlock turn are required.");

        var ownerCost = request.WarlockPayment;
        var companionCost = request.FamiliarPayment;
        if (companionCost is not { Kind: NativeCombatActivityKind.Action, Payment: NativeCombatPayment.PrimaryAction } ||
            !(request.Kind switch
            {
                NativeChainActivityKind.Command => ownerCost is
                    { Kind: NativeCombatActivityKind.BonusActivity, Payment: NativeCombatPayment.BonusAction },
                NativeChainActivityKind.ComboAttack => request.WarlockLevel >= 5 && Id(request.TargetId) &&
                    ownerCost is { Kind: NativeCombatActivityKind.Action, Payment: NativeCombatPayment.PrimaryAction },
                _ => false
            }))
            return new("invalid-payment", Reason: "A command spends the Warlock’s Bonus Action; Combo Attack spends one Action each.");

        if (!authority.AuthorizesChainActivity(warlock, familiar, request))
            return new("unauthorized", Reason: "The owner did not verify the bond, shared turn or proposed activity.");
        var player = NativeCombatActivityResolution.Plan(warlock, ownerCost, authority);
        if (player.Status != "resolved" || player.State is null) return new(player.Status, Reason: player.Reason);
        var companion = NativeCombatActivityResolution.Plan(familiar, companionCost, authority);
        if (companion.Status != "resolved" || companion.State is null)
            return new(companion.Status, Reason: companion.Reason);
        return new("resolved", player.State, companion.State);
    }

    // Only the Warlock's ordinary Reaction is charged. With the supported
    // independent budget it refreshes at the start of the Warlock's own turn;
    // never spend or refresh the familiar's separate ordinary budget here.
    public static NativeCombatActivityPlan PlanReaction(NativeCombatActivityState warlock,
        NativeCombatActivityState familiar, NativeChainReactionRequest request, INativeChainReactionAuthority authority)
    {
        if (!NativeCombatActivityResolution.Valid(warlock) || !NativeCombatActivityResolution.Valid(familiar) ||
            !Id(request.RelationshipId) || warlock.ActorId == familiar.ActorId || warlock.EncounterId != familiar.EncounterId ||
            warlock.Budget.PolicyId != NativeActionBudgetExperiment.Independent ||
            familiar.Budget.PolicyId != warlock.Budget.PolicyId ||
            (request.ActingParticipantId != warlock.ActorId && request.ActingParticipantId != familiar.ActorId) ||
            request.WarlockPoolPayment is not { Kind: NativeCombatActivityKind.Reaction, Payment: NativeCombatPayment.Reaction })
            return new("invalid-input");
        if (request.ExpectedFamiliarActivityRevision != familiar.Revision)
            return new("stale-revision");
        if (!authority.AuthorizesChainReaction(warlock, familiar, request))
            return new("unauthorized");
        return NativeCombatActivityResolution.Plan(warlock, request.WarlockPoolPayment, authority);
    }
}
