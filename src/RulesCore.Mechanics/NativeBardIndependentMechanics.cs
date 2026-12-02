namespace RulesCore.Mechanics;

/// <summary>
/// Deterministic calculations for the approved Bard independent playtest baseline.
/// These methods consume already-authorized inputs. They do not authorize class
/// levels, expression or technique choices, resource spends, manifestation
/// lifecycle changes, or persistent training advancement.
/// </summary>
public static class NativeBardIndependentMechanics
{
    private static void ValidateLevel(int bardLevel)
    {
        if (bardLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(bardLevel));
    }

    public static int InspirationDieFaces(int bardLevel)
    {
        ValidateLevel(bardLevel);
        return bardLevel >= 15 ? 12 : bardLevel >= 10 ? 10 : bardLevel >= 5 ? 8 : 6;
    }

    public static int InspirationMaximum(int charismaModifier) => Math.Max(1, charismaModifier);

    public static bool InspirationRecoversOnShortRest(int bardLevel)
    {
        ValidateLevel(bardLevel);
        return bardLevel >= 5;
    }

    public static int RestorativeExpressionDieFaces(int bardLevel)
    {
        ValidateLevel(bardLevel);
        return bardLevel >= 17 ? 12 : bardLevel >= 13 ? 10 : bardLevel >= 9 ? 8 : bardLevel >= 2 ? 6 : 0;
    }

    public static int RefreshmentBatchMaximum(int charismaModifier) => Math.Max(1, charismaModifier);

    public static int SingingInitiationMaximum(int bardLevel)
    {
        ValidateLevel(bardLevel);
        return bardLevel;
    }

    public static int TechniqueSelections(int bardLevel)
    {
        ValidateLevel(bardLevel);
        return new[] { 3, 6, 10, 14, 18 }.Count(level => level <= bardLevel);
    }

    /// <summary>
    /// Evaluate only this class advancement occurrence. A zero result is a
    /// skipped grant, not a banked entitlement. The caller must record the
    /// evaluated occurrence once, in advancement order, using the actual
    /// persistent level before that occurrence; do not rerun on sheet reads.
    /// </summary>
    public static int ArtisticCompetencyIncrement(int bardLevel, int currentCompetencyLevel)
    {
        ValidateLevel(bardLevel);
        if (currentCompetencyLevel is < 0 or > 6)
            throw new ArgumentOutOfRangeException(nameof(currentCompetencyLevel));

        var cap = bardLevel switch
        {
            1 => 1, 4 => 2, 8 => 3, 12 => 4, 16 => 5, 20 => 6,
            _ => 0
        };
        return currentCompetencyLevel < cap ? 1 : 0;
    }

    public static int PaintingCapacity(int bardLevel, bool authorizedMuralism = false)
    {
        ValidateLevel(bardLevel);
        return (authorizedMuralism ? 15 : 10) * bardLevel;
    }

    public static int PaintingMaximumDimension(int bardLevel)
    {
        ValidateLevel(bardLevel);
        return 5 + bardLevel;
    }

    /// <summary>
    /// Compute the reservation for a single eligible subject. This checks only
    /// geometry and simultaneous capacity; knowledge, training, material,
    /// placement, preparation and all existing reservation identities must be
    /// validated by the caller. Existing reservations are not released here.
    /// </summary>
    public static NativePaintingCapacityResult EvaluatePaintingCapacity(
        int bardLevel, decimal widthFeet, decimal heightFeet, decimal depthFeet,
        int reservedSquareFeet, bool authorizedMuralism = false)
    {
        var total = PaintingCapacity(bardLevel, authorizedMuralism);
        if (widthFeet <= 0 || heightFeet <= 0 || depthFeet <= 0)
            throw new ArgumentOutOfRangeException(nameof(widthFeet), "Every dimension must be positive.");
        if (reservedSquareFeet < 0)
            throw new ArgumentOutOfRangeException(nameof(reservedSquareFeet));

        var available = Math.Max(0, total - reservedSquareFeet);
        var dimensionLimit = PaintingMaximumDimension(bardLevel);
        if (Math.Max(widthFeet, Math.Max(heightFeet, depthFeet)) > dimensionLimit)
            return new("dimension-limit", total, available, null);

        // Bounding face and volume are independent lower bounds. Checking the
        // dimension limit first also bounds the decimal arithmetic.
        var required = Math.Max(1, (int)Math.Ceiling(Math.Max(
            Math.Max(widthFeet * heightFeet, widthFeet * depthFeet),
            Math.Max(heightFeet * depthFeet, widthFeet * heightFeet * depthFeet / 10m))));
        return new(required <= available ? "capacity-eligible" : "insufficient-capacity",
            total, available, required);
    }
}

public sealed record NativePaintingCapacityResult(
    string Status, int TotalSquareFeet, int AvailableSquareFeet, int? RequiredSquareFeet);
