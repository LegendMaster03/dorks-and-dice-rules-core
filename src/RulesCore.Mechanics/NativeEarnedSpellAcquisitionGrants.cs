using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Catalog-defined extra acquisition opportunities from verified
/// earned features. Only trusted class binding/receipt paths supply occurrences.</summary>
internal static class NativeEarnedSpellAcquisitionGrants
{
    private static string? Text(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) &&
        item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static bool TryGrant(JsonElement definition, out JsonElement grant)
    {
        grant = default;
        return definition.TryGetProperty("definition", out var nested) && nested.ValueKind == JsonValueKind.Object &&
            nested.TryGetProperty("mechanics", out var mechanics) && mechanics.ValueKind == JsonValueKind.Object &&
            mechanics.TryGetProperty("spellAcquisition", out grant);
    }

    private static string? OccurrenceKey(JsonElement grant, string source) =>
        grant.TryGetProperty("grantOccurrenceKey", out _) ? Text(grant, "grantOccurrenceKey") : source;

    private static bool ValidDefinition(JsonElement definition, JsonElement grant, string source,
        string classId, int level, out string key, out int cantrips, out int spells)
    {
        key = ""; cantrips = 0; spells = 0;
        if (grant.ValueKind != JsonValueKind.Object ||
            Text(grant, "target") != "selected-class-repertoire" || Text(grant, "targetClassId") != classId ||
            !grant.TryGetProperty("acquisitionClassLevel", out var acquisition) ||
            acquisition.ValueKind != JsonValueKind.Number || !acquisition.TryGetInt32(out var authoredLevel) ||
            authoredLevel != level || level is < 1 or > 20 ||
            OccurrenceKey(grant, source) is not string occurrenceKey || string.IsNullOrWhiteSpace(occurrenceKey) ||
            occurrenceKey.Length > 160 || occurrenceKey.Contains(':') ||
            !grant.TryGetProperty("opportunities", out var counts) || counts.ValueKind != JsonValueKind.Object)
            return false;
        var status = Text(definition.GetProperty("definition"), "rulesStatus") ?? Text(definition, "rulesStatus");
        if (status is not null && (status.Contains("gated", StringComparison.OrdinalIgnoreCase) ||
            status.Contains("legacy", StringComparison.OrdinalIgnoreCase))) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in counts.EnumerateObject())
        {
            if (!seen.Add(item.Name) || item.Value.ValueKind != JsonValueKind.Number ||
                !item.Value.TryGetInt32(out int count) || count is < 0 or > 4096) return false;
            switch (item.Name)
            {
                case "acquireCantrips": cantrips = count; break;
                case "acquireSpells": spells = count; break;
                case "replaceCantrips": case "replaceSpells": case "removeCantrips": case "removeSpells": break;
                default: return false;
            }
        }
        key = occurrenceKey;
        return true;
    }

    // A directly listed progression feature may publish an additional
    // receipt-bound grant instead of an ordinary class opportunity.
    // Validate its exact authored scope without deriving an entitlement.
    internal static bool IsReceiptBoundProgressionGrant(JsonElement definition, JsonElement grant,
        string sourceId, string classId, int level) =>
        ValidDefinition(definition, grant, sourceId, classId, level, out _, out _, out _);

    internal static IReadOnlyList<NativeSpellAcquisitionGrantOccurrence>? Project(
        NativeCatalogSnapshot catalog, IReadOnlyList<NativeGrantedFeaturePresentation> features)
    {
        var result = new List<NativeSpellAcquisitionGrantOccurrence>();
        foreach (var feature in features)
        {
            if (!catalog.TryGetById(feature.Id, out var entity) || entity is null) return null;
            if (!TryGrant(entity.Definition, out var grant)) continue;
            if (Text(grant, "target") == "granting-class-repertoire") continue;
            if (feature.SourceId is not string classId || feature.ClassOccurrenceId is not string occurrence ||
                feature.AcquisitionLevel is not int level ||
                !ValidDefinition(entity.Definition, grant, feature.Id, classId, level, out var key, out _, out _))
                return null;
            result.Add(new(feature.Id, occurrence + ":" + key + ":" + level, classId, occurrence, level));
        }
        return result.Select(g => g.GrantOccurrenceId).Distinct(StringComparer.Ordinal).Count() == result.Count
            ? result : null;
    }

    internal static (int Cantrips, int Spells)? BonusCapacity(NativeCatalogSnapshot catalog,
        NativeAdvancement track, IReadOnlyList<NativeSpellAcquisitionGrantOccurrence> grants)
    {
        int cantrips = 0, spells = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in grants.Where(g => g.TargetOccurrenceId == track.OccurrenceId))
        {
            // Existing verified external opportunities need not enlarge a
            // repertoire. Only explicit class-bound capacity grants do so;
            // the existing acquisition resolver still checks all opportunities.
            if (!catalog.TryGetById(grant.SourceId, out var entity) || entity is null ||
                !TryGrant(entity.Definition, out var authored) || authored.ValueKind != JsonValueKind.Object)
                continue;
            if (!authored.TryGetProperty("targetClassId", out _) &&
                !authored.TryGetProperty("acquisitionClassLevel", out _) &&
                !authored.TryGetProperty("grantOccurrenceKey", out _))
                continue;
            if (grant.TargetClassId != track.ClassId || grant.GrantedAtClassLevel > track.Level ||
                !ValidDefinition(entity.Definition, authored, grant.SourceId, track.ClassId,
                    grant.GrantedAtClassLevel, out var key, out var c, out var s) ||
                grant.GrantOccurrenceId != track.OccurrenceId + ":" + key + ":" + grant.GrantedAtClassLevel ||
                !seen.Add(grant.GrantOccurrenceId) || cantrips > 4096 - c || spells > 4096 - s)
                return null;
            cantrips += c; spells += s;
        }
        return (cantrips, spells);
    }
}
