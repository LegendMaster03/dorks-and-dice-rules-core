namespace RulesCore.Mechanics;

/// <summary>Current geometry-owner evidence for this attack only.
/// No assumption that every rider is detected or that any particular
/// combatant size/classification establishes cover. External obstruction
/// is resolved independently; unclassified additional cover fails closed.</summary>
public sealed record NativeAttackPositionFacts(
    bool AttackerSqueezing = false, bool DefenderSqueezing = false,
    NativeMountedRelationship? DefenderMountedRelationship = null,
    bool? MountAttackCanReachRider = null,
    bool AdditionalCoverApplies = false,
    NativeRangedAttackPenaltyFacts? RangedPenalties = null,
    NativeCoverDegree? EffectiveCover = null,
    NativeAttackPerceptionFacts? Perception = null,
    bool QualifyingFlank = false);

public enum NativeCoverDegree { None, Half, ThreeQuarters, Total }

/// <summary>Effective attack-relative perception, including relevant senses
/// and authored exceptions, independently verified by the authority.</summary>
public sealed record NativeAttackPerceptionFacts(bool AttackerPerceivesTarget = true,
    bool DefenderPerceivesAttacker = true);

/// <summary>Exact attack-relative facts verified by the owning authority.
/// Threat includes hostile applicable melee reach, perception and ability to
/// meaningfully threaten. Suppression is a verified source exception for this
/// attack, including eligible Close-Quarters Combat; not a free entitlement.</summary>
public sealed record NativeRangedAttackPenaltyFacts(bool LongRange = false,
    bool HostileMeleeThreat = false, bool SuppressCloseRangePenalty = false);

public sealed record NativePositionDefenseResult(string Status, int CoverBonus = 0,
    bool AttackerDisadvantage = false, bool SuppressDefenderDexterityAndDodge = false,
    string? Reason = null, bool AttackerAdvantage = false, int FlankBonus = 0);

public static class NativePositionDefense
{
    public static NativePositionDefenseResult Resolve(NativeVerifiedCombatAttackRequest request)
    {
        var f = request.PositionFacts;
        if (f is null) return new("resolved");
        if (f.EffectiveCover is { } degree && !Enum.IsDefined(degree) ||
            f.QualifyingFlank && request.AttackKind != "melee")
            return new("invalid-input", Reason: "Invalid cover degree or melee flank evidence.");
        var ranged = f.RangedPenalties;
        if (ranged is not null && request.AttackKind != "ranged")
            return new("invalid-input", Reason: "Ranged penalty evidence requires a ranged attack.");
        bool rangedDisadvantage = ranged is not null &&
            (ranged.LongRange || ranged.HostileMeleeThreat && !ranged.SuppressCloseRangePenalty);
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
        if (f.AdditionalCoverApplies && f.EffectiveCover is null)
            return new("adjudication-required", Reason: "Classify the actual additional cover before settlement.");
        if (f.EffectiveCover == NativeCoverDegree.Total)
            return new("total-cover", Reason: "Direct attack delivery is obstructed.");
        cover = Math.Max(cover, f.EffectiveCover switch
        {
            NativeCoverDegree.Half => 2,
            NativeCoverDegree.ThreeQuarters => 5,
            _ => 0
        });
        return new("resolved", cover,
            f.AttackerSqueezing || rangedDisadvantage || f.Perception?.AttackerPerceivesTarget == false,
            f.DefenderSqueezing, AttackerAdvantage: f.Perception?.DefenderPerceivesAttacker == false,
            FlankBonus: f.QualifyingFlank ? 2 : 0);
    }
}
