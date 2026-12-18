namespace RulesCore.Mechanics;

/// <summary>Checks the native Swallow prerequisite against an active hold
/// and effective sizes already verified by the encounter owner. This does not
/// create a bite hold, spend an action, or replace that hold with containment.</summary>
public static class NativeSwallowEligibility
{
    public static bool CanSwallow(NativeGrappleHold? activeHold, string holderId, string targetId,
        string? holderSize, string? targetSize, bool mouthOccupiedBySwallowedCreature,
        int maximumTargetSizeDifference = 0)
    {
        return maximumTargetSizeDifference <= 0 && !mouthOccupiedBySwallowedCreature && !string.IsNullOrWhiteSpace(holderId) &&
            !string.IsNullOrWhiteSpace(targetId) && holderId != targetId &&
            activeHold is { LimbId: "jaw", Weapon: null } && !string.IsNullOrWhiteSpace(activeHold.Id) &&
            activeHold.HolderId == holderId && activeHold.HeldId == targetId &&
            NativeCombatSize.Index(holderSize) is int maximum && NativeCombatSize.Index(targetSize) is int actual &&
            (long)actual - maximum <= maximumTargetSizeDifference;
    }
}
