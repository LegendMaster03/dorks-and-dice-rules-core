namespace RulesCore.Mechanics;

/// <summary>
/// Standard casting resource arithmetic for the selected historical point
/// schedule. The caller must establish progression and entitlement separately.
/// No mutation, spell authorization, or automatic resource recovery.
/// </summary>
public static class NativeStandardSpellResources
{
    private static readonly int[] PointCosts = [0, 2, 3, 5, 6, 7, 9, 10, 11, 13];
    private static readonly int[] PointMaximums =
        [0, 4, 6, 14, 17, 27, 32, 38, 44, 57, 64, 73, 73, 83, 83, 94, 94, 107, 114, 123, 133];
    private static readonly int[][] SlotSchedule =
    [
        [],
        [2], [3], [4,2], [4,3], [4,3,2], [4,3,3],
        [4,3,3,1], [4,3,3,2], [4,3,3,3,1], [4,3,3,3,2],
        [4,3,3,3,2,1], [4,3,3,3,2,1], [4,3,3,3,2,1,1],
        [4,3,3,3,2,1,1], [4,3,3,3,2,1,1,1], [4,3,3,3,2,1,1,1],
        [4,3,3,3,2,1,1,1,1], [4,3,3,3,3,1,1,1,1],
        [4,3,3,3,3,2,1,1,1], [4,3,3,3,3,2,2,1,1]
    ];

    public sealed record StandardProgression(int EffectiveLevel, int PointMaximum,
        int MaximumTier, IReadOnlyList<int> SlotsByTier);
    public enum Contribution { Full, HalfDown, HalfUp, ThirdDown, None }
    public sealed record Track(string OccurrenceId, int Level, Contribution Policy);

    public static int? Cost(int tier) => tier is >= 0 and <= 9 ? PointCosts[tier] : null;

    public static StandardProgression? Progression(int effectiveLevel)
    {
        if (effectiveLevel is < 0 or > 20) return null;
        var slots = SlotSchedule[effectiveLevel];
        return new(effectiveLevel, PointMaximums[effectiveLevel], slots.Length,
            Array.AsReadOnly((int[])slots.Clone()));
    }

    /// <summary>Explicit source-defined policies, not inference from class names.
    /// Use a single track's authored schedule where it differs from multiclass
    /// progression. Unknown or duplicate tracks must be resolved upstream.</summary>
    public static StandardProgression? Combine(IReadOnlyList<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        if (tracks.Count is < 1 or > 20 ||
            tracks.Any(x => x is null || string.IsNullOrWhiteSpace(x.OccurrenceId) ||
                x.Level is < 1 or > 20 || !Enum.IsDefined(x.Policy)) ||
            tracks.Select(x => x.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != tracks.Count ||
            tracks.Sum(x => x.Level) > 20)
            return null;

        int level = tracks.Sum(x => x.Policy switch
        {
            Contribution.Full => x.Level,
            Contribution.HalfDown => x.Level / 2,
            Contribution.HalfUp => (x.Level + 1) / 2,
            Contribution.ThirdDown => x.Level / 3,
            _ => 0
        });
        return Progression(level);
    }

    /// <summary>A pure point expenditure preview, not a spellcast or a
    /// committable host transaction. Each set bit denotes an already-created
    /// high-tier expenditure since the last verified recovery (bits 0..3 = 6..9).
    /// A host must commit the balance and mask together and verify the event.</summary>
    public sealed record PointSpend(string Status, int? Remaining,
        int? HighTierMask, int? Cost, string? Reason = null);

    public static PointSpend SpendPoints(int effectiveLevel, int current,
        int highTierMask, int tier)
    {
        var progression = Progression(effectiveLevel);
        if (progression is null || current < 0 || current > progression.PointMaximum ||
            highTierMask is < 0 or > 15 ||
            (highTierMask >> Math.Max(0, progression.MaximumTier - 5)) != 0 ||
            tier is < 0 or > 9)
            return new("invalid", null, null, null, "invalid-point-state");
        if (tier > progression.MaximumTier)
            return new("ineligible", current, highTierMask, null, "unavailable-tier");
        int cost = PointCosts[tier];
        int bit = tier >= 6 ? 1 << (tier - 6) : 0;
        if ((highTierMask & bit) != 0)
            return new("ineligible", current, highTierMask, cost, "high-tier-limit");
        if (cost == 0)
            return new("resolved", current, highTierMask, 0);
        var spend = NativeResourceResolution.Spend(
            new NativeResource("resource.spell-points", progression.PointMaximum,
                current, "long-rest"), current, cost);
        return spend.Status == "resolved" && spend.Current is int remaining
            ? new("resolved", remaining, highTierMask | bit, cost)
            : new("ineligible", current, highTierMask, cost, "insufficient-points");
    }
}
