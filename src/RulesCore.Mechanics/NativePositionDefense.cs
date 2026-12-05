namespace RulesCore.Mechanics;

/// <summary>Current geometry-owner evidence for this attack only.
/// No assumption that every rider is detected or that any particular
/// combatant size/classification establishes cover. External obstruction
/// is resolved independently; unresolved cover composition fails closed.</summary>
public sealed record NativeAttackPositionFacts(
    bool AttackerSqueezing = false, bool DefenderSqueezing = false,
    NativeMountedRelationship? DefenderMountedRelationship = null,
    bool? MountAttackCanReachRider = null,
    bool AdditionalCoverApplies = false);

public sealed record NativePositionDefenseResult(string Status, int CoverBonus = 0,
    bool AttackerDisadvantage = false, bool SuppressDefenderDexterityAndDodge = false,
    string? Reason = null);

public static class NativePositionDefense
{
    public static NativePositionDefenseResult Resolve(NativeVerifiedCombatAttackRequest request)
    {
        var f = request.PositionFacts;
        if (f is null) return new("resolved");
        var relation = f.DefenderMountedRelationship;
        bool ownMount = relation is not null && relation.MountId == request.AttackerId;
        if (relation is not null && (string.IsNullOrWhiteSpace(relation.Id) ||
            string.IsNullOrWhiteSpace(relation.MountId) || relation.RiderId != request.DefenderId ||
            relation.RiderId == relation.MountId || !Enum.IsDefined(relation.Type)) ||
            !ownMount && f.MountAttackCanReachRider is not null)
            return new("invalid-input", Reason: "Invalid attack-relative mounted relationship evidence.");
        if (ownMount && f.MountAttackCanReachRider is null)
            return new("evidence-required", Reason: "Verify whether this mount attack can access the rider's location.");
        if (ownMount && f.MountAttackCanReachRider == false)
            return new("total-cover", Reason: "The rider is inaccessible to this particular mount attack.");
        int cover = ownMount && relation!.Type == NativeMountType.Unwilling &&
            request.AttackKind == "melee" && request.Training.Kind == NativeCombatAttackSourceKind.Weapon ? 2 : 0;
        if (f.AdditionalCoverApplies)
            return new("adjudication-required", Reason: "Other physical cover and its composition require the applicable cover ruling.");
        return new("resolved", cover, f.AttackerSqueezing, f.DefenderSqueezing);
    }
}
