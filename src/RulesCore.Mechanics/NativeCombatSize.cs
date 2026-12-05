using System.Globalization;

namespace RulesCore.Mechanics;

/// <summary>Canonical signed Size index. Existing named IDs are aliases for
/// -4 through +4; other values may cross legacy string boundaries using the
/// invariant size.index.N encoding. Size is not Weight, reach or exact anatomy.</summary>
public static class NativeCombatSize
{
    private static readonly string[] Labels =
    [
        "size.fine", "size.diminutive", "size.tiny", "size.small", "size.medium",
        "size.large", "size.huge", "size.gargantuan", "size.colossal"
    ];
    private const string Prefix = "size.index.";

    public static int? Index(string? sizeId)
    {
        int ordinal = Array.IndexOf(Labels, sizeId);
        if (ordinal >= 0) return ordinal - 4;
        if (sizeId is null || !sizeId.StartsWith(Prefix, StringComparison.Ordinal) ||
            !int.TryParse(sizeId.AsSpan(Prefix.Length), NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out int index) ||
            sizeId != Prefix + index.ToString(CultureInfo.InvariantCulture)) return null;
        return index;
    }

    public static string Id(int index) => index is >= -4 and <= 4
        ? Labels[index + 4] : Prefix + index.ToString(CultureInfo.InvariantCulture);

    // Historical zero-based ordinal for the nine named entries only.
    // Never use it to impose a limit on the canonical size index.
    public static int? Ordinal(string? sizeId) =>
        Index(sizeId) is int index && index is >= -4 and <= 4 ? index + 4 : null;

    public static int? Difference(int first, int second)
    {
        long difference = (long)first - second;
        return difference is >= int.MinValue and <= int.MaxValue ? (int)difference : null;
    }

    public static int? Difference(string? firstSizeId, string? secondSizeId) =>
        Index(firstSizeId) is int first && Index(secondSizeId) is int second
            ? Difference(first, second) : null;

    // Quadratic reference scale, calibrated at Medium (1) and Colossal (6).
    // Cast before Abs/squaring so even int.MinValue is representable.
    private static decimal MagnitudeFactor(int index)
    {
        decimal n = Math.Abs((decimal)index);
        return 1m + n + n * n / 16m;
    }

    public static decimal ScaleFactor(int index)
    {
        decimal factor = MagnitudeFactor(index);
        return index < 0 ? 1m / factor : factor;
    }

    public static decimal ReferenceDimensionFeet(int index) =>
        5m * ScaleFactor(index);

    // Extend the named tactical table without changing any existing values.
    // Preserve the anchor on each side, including its non-reciprocal geometry.
    internal static decimal ExtendNamedTable(int index, decimal[] named)
    {
        if (index is >= -4 and <= 4) return named[index + 4];
        return index > 4
            ? named[8] * MagnitudeFactor(index) / MagnitudeFactor(4)
            : named[0] * MagnitudeFactor(4) / MagnitudeFactor(index);
    }
}
