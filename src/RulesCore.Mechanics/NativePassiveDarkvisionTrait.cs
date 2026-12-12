using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Exact level-gated innate range term, not a detection or
/// visibility result, and not permission to see magical darkness.</summary>
public sealed record NativeAcquiredDarkvisionTerm(int StandaloneRangeFeet,
    int AddedRangeFeet, int RequiredCharacterLevel);

internal static class NativePassiveDarkvisionTrait
{
    internal const string TraitId = "trait.cavernous-sight";

    internal static bool TryRead(JsonElement value, [NotNullWhen(true)] out NativeAcquiredDarkvisionTerm? term)
    {
        term = null;
        if (value.ValueKind != JsonValueKind.Object ||
            value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                value.EnumerateObject().Count() ||
            !value.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or
                "sense" or "rangeFeet" or "addToExistingDarkvisionFeet" or "requiredCharacterLevel" or "stacking") ||
            !value.TryGetProperty("sense", out var sense) || sense.ValueKind != JsonValueKind.String ||
            sense.GetString() != "darkvision" ||
            !value.TryGetProperty("stacking", out var stacking) || stacking.ValueKind != JsonValueKind.String ||
            stacking.GetString() != "once-per-feature")
            return false;
        static int? Positive(JsonElement payload, string field) =>
            payload.TryGetProperty(field, out var p) && p.ValueKind == JsonValueKind.Number &&
            p.TryGetInt32(out var n) && n is > 0 and <= 1_000_000 ? n : null;
        if (Positive(value, "rangeFeet") is not int range ||
            Positive(value, "addToExistingDarkvisionFeet") is not int added ||
            Positive(value, "requiredCharacterLevel") is not int level)
            return false;
        term = new(range, added, level);
        return true;
    }

    internal static int? Compose(int baseRange, NativeAcquiredDarkvisionTerm? active)
    {
        if (baseRange is < 0 or > 1_000_000) return null;
        long total = baseRange == 0 ? active?.StandaloneRangeFeet ?? 0 :
            (long)baseRange + (active?.AddedRangeFeet ?? 0);
        return total is >= 0 and <= 1_000_000 ? (int)total : null;
    }
}
