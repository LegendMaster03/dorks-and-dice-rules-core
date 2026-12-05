namespace RulesCore.Mechanics;

public enum NativeSpatialOccupant { Willing, Unwilling, Incapacitated }
public enum NativeSpatialManeuver { Grapple, Pin, Trip, Shove, BullRush, Drag, Reposition, Overrun }
public enum NativeSpatialLoadActivity { Carry, PushOrDrag, Lift }

public sealed record NativeSpatialFootprint(decimal WidthFeet, decimal LengthFeet);
public sealed record NativeSpatialEligibility(string Status, bool? Eligible = null, string? Reason = null);
public sealed record NativeSpatialSqueezeResult(string Status, decimal? MovementCost = null,
    bool AttackDisadvantage = false, bool ReflexDisadvantage = false,
    bool SuppressPositiveDexterityAndDodge = false, string? Reason = null);
public sealed record NativeSpatialPassageResult(string Status, bool? Eligible = null,
    bool DifficultTerrain = false, string? Reason = null);
public sealed record NativeSpatialDisplacementResult(string Status, decimal? Distance = null,
    bool StoppedByObstruction = false, string? Reason = null);
public sealed record NativeSpatialLoadResult(string Status, decimal? CarryCapacity = null,
    decimal? PushDragLiftMaximum = null, decimal? SpeedCeiling = null, string? Reason = null);

/// <summary>Shared deterministic spatial calculations on verified physical
/// facts. No coordinate system, universal reach, or combatant-model selector.
/// A geometry/encounter owner must verify actual footprints, clearance, source
/// exceptions, measurements and path facts before executing any movement.</summary>
public static class NativeSpatialResolution
{
    private static readonly decimal[] Spaces = [0.5m, 1m, 2.5m, 5m, 5m, 10m, 15m, 20m, 30m];
    private static readonly decimal[] CarryMultipliers = [0.125m, 0.25m, 0.5m, 1m, 1m, 2m, 4m, 8m, 16m];
    private const decimal Bound = 1_000_000m;
    private static bool Dimension(decimal value) => value is > 0 and <= Bound;
    private static bool Distance(decimal value) => value is >= 0 and <= Bound;

    public static NativeSpatialFootprint? Footprint(string sizeId, NativeSpatialFootprint? authored = null) =>
        NativeCombatSize.Index(sizeId) is int index ? Footprint(index, authored) : null;

    public static NativeSpatialFootprint? Footprint(int sizeIndex, NativeSpatialFootprint? authored = null)
    {
        if (authored is not null)
            return authored.WidthFeet > 0 && authored.LengthFeet > 0 ? authored : null;
        decimal space = NativeCombatSize.ExtendNamedTable(sizeIndex, Spaces);
        return new(space, space);
    }

    /// <summary>Explicit reach is required. Size and footprint do not supply it.
    /// The measured distance uses the actual occupied spaces, not their centers.</summary>
    public static NativeSpatialEligibility WithinReach(decimal measuredDistance, decimal applicableReach) =>
        measuredDistance >= 0 && applicableReach >= 0
            ? new("resolved", measuredDistance <= applicableReach)
            : new("invalid-input", Reason: "Valid measured distance and applicable reach required.");

    public static NativeSpatialEligibility ManeuverSize(NativeSpatialManeuver maneuver,
        string actorSize, string targetSize, bool verifiedSizeException = false)
    {
        if (!Enum.IsDefined(maneuver) || NativeCombatSize.Difference(targetSize, actorSize) is not int difference)
            return new("invalid-input", Reason: "Valid native sizes and procedure required.");
        if (verifiedSizeException || maneuver == NativeSpatialManeuver.Overrun || difference <= 1)
            return new("resolved", true);
        if (maneuver == NativeSpatialManeuver.Reposition)
            return new("adjudication-required", Reason: "The proposed Reposition size limit is not finalized.");
        return new("resolved", false);
    }

    /// <summary>Only for an actual squeezing segment. Normal clearance must
    /// be evaluated separately. One smaller category does not prove physical
    /// clearance, particularly Small and Medium's equal default footprints.</summary>
    public static NativeSpatialSqueezeResult Squeeze(string creatureSize, string accommodatedSize,
        bool physicallyPossible, decimal ordinaryMovementCost, bool verifiedNarrowerException = false,
        bool otherTerrainCostApplies = false)
    {
        if (NativeCombatSize.Difference(creatureSize, accommodatedSize) is not int difference ||
            !Dimension(ordinaryMovementCost))
            return new("invalid-input", Reason: "Valid sizes and movement cost required.");
        if (!physicallyPossible || difference > 1 && !verifiedNarrowerException)
            return new("ineligible", Reason: "The creature cannot squeeze through this space.");
        if (otherTerrainCostApplies)
            return new("adjudication-required", Reason: "Composition with other terrain costs is unresolved.");
        return new("resolved", ordinaryMovementCost * 2, true, true, true);
    }

    public static NativeSpatialPassageResult Passage(string moverSize, string occupantSize,
        NativeSpatialOccupant occupant, bool physicallyPossible, bool verifiedPassageCapability = false)
    {
        if (!Enum.IsDefined(occupant) || NativeCombatSize.Difference(moverSize, occupantSize) is not int difference)
            return new("invalid-input", Reason: "Valid sizes and occupant state required.");
        bool eligible = physicallyPossible && (occupant != NativeSpatialOccupant.Unwilling ||
            Math.Abs((long)difference) >= 2 || verifiedPassageCapability);
        return new("resolved", eligible, eligible);
    }

    public static NativeSpatialEligibility EndInOccupiedSpace(string moverSize, string occupantSize,
        bool physicallyPossible, bool verifiedMountedOrOtherException = false)
    {
        if (NativeCombatSize.Difference(moverSize, occupantSize) is not int difference)
            return new("invalid-input", Reason: "Valid native sizes required.");
        return new("resolved", physicallyPossible && (Math.Abs((long)difference) >= 2 || verifiedMountedOrOtherException));
    }

    /// <summary>Verified clear distance along the actual displacement path.
    /// No automatic damage or Prone; no displaced-creature movement debit.
    /// The host sends the resulting movement cause ForcedDisplacement to the
    /// shared reaction evaluator and processes any actual hazards.</summary>
    public static NativeSpatialDisplacementResult ForcedDisplacement(decimal requestedDistance,
        decimal clearDistance, bool blockedBySolidObstruction)
    {
        if (!Distance(requestedDistance) || !Distance(clearDistance) || clearDistance > requestedDistance ||
            (clearDistance < requestedDistance && !blockedBySolidObstruction))
            return new("invalid-input", Reason: "The exact requested and unobstructed displacement are required.");
        return new("resolved", clearDistance, clearDistance < requestedDistance);
    }

    /// <summary>Applicable capacity size may differ only by an explicitly
    /// verified scoped feature. This does not change actual combat size.</summary>
    public static NativeSpatialLoadResult Load(int strengthScore, string capacitySize,
        decimal weightPounds, NativeSpatialLoadActivity activity) =>
        NativeCombatSize.Index(capacitySize) is int index
            ? Load(strengthScore, index, weightPounds, activity)
            : new("invalid-input", Reason: "Valid capacity Size required.");

    public static NativeSpatialLoadResult Load(int strengthScore, int capacitySize,
        decimal weightPounds, NativeSpatialLoadActivity activity)
    {
        if (strengthScore < 0 || weightPounds < 0 || !Enum.IsDefined(activity))
            return new("invalid-input", Reason: "Valid Strength, capacity size, weight and activity required.");
        decimal carry;
        try { carry = checked(15m * strengthScore * NativeCombatSize.ExtendNamedTable(capacitySize, CarryMultipliers)); }
        catch (OverflowException) { return new("invalid-input", Reason: "Load capacity exceeds supported range."); }
        if (carry > decimal.MaxValue / 2)
            return new("invalid-input", Reason: "Load capacity exceeds supported range.");
        decimal maximum = 2 * carry;
        if (weightPounds > maximum || activity == NativeSpatialLoadActivity.Carry && weightPounds > carry)
            return new("assistance-required", carry, maximum);
        return new("resolved", carry, maximum,
            activity == NativeSpatialLoadActivity.PushOrDrag && weightPounds > carry ? 5m : null);
    }
}
