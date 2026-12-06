using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeBardSpecializationProgressionResult(string Status,
    IReadOnlyList<NativeGrantedFeaturePresentation> Features);

/// <summary>Automatic, class-level advancement of an already authorized
/// specialization. Catalog feature references do not authorize acquisition.
/// No extra selection, resource, or specialization level is created.</summary>
public static class NativeBardSpecializationProgression
{
    private static string? Text(JsonElement d, string key) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(key, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int? Level(JsonElement d, string key) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(key, out var v) &&
        v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    public static NativeBardSpecializationProgressionResult Project(NativeCatalogSnapshot catalog,
        string expressionId, string? specializationId, int? acquiredAt, int attainedLevel)
    {
        NativeBardSpecializationProgressionResult Invalid() => new("invalid", []);
        if (attainedLevel is < 1 or > 20) return Invalid();
        if (specializationId is null) return acquiredAt is null ? new("resolved", []) : Invalid();
        if (acquiredAt is not int first || first < 1 || first > attainedLevel ||
            !catalog.TryGetById(specializationId, out var specialization) || specialization is null ||
            specialization.Category != "artistic-specialization" ||
            Text(specialization.Definition, "parentExpression") != expressionId ||
            Level(specialization.Definition, "minimumBardLevel") != first ||
            !specialization.Definition.TryGetProperty("progression", out var progression) ||
            progression.ValueKind != JsonValueKind.Array || progression.GetArrayLength() is < 1 or > 20)
            return Invalid();
        var earned = new List<NativeGrantedFeaturePresentation>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int prior = 0;
        foreach (var row in progression.EnumerateArray())
        {
            if (Level(row, "bardLevel") is not int level || level < first || level > 20 || level <= prior)
                return Invalid();
            prior = level;
            if (!row.TryGetProperty("featureIds", out var ids)) continue;
            if (ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() > 32) return Invalid();
            foreach (var idValue in ids.EnumerateArray())
            {
                if (idValue.ValueKind != JsonValueKind.String || idValue.GetString() is not string id ||
                    !seen.Add(id) || !catalog.TryGetById(id, out var feature) || feature is null ||
                    feature.Category != "artistic-specialization-feature" ||
                    Text(feature.Definition, "parentSpecialization") != specializationId ||
                    Level(feature.Definition, "minimumBardLevel") != level)
                    return Invalid();
                if (level <= attainedLevel)
                    earned.Add(new(id, feature.Name, feature.Category, "class.bard", level,
                        Text(feature.Definition, "description"), ParentFeatureId: specializationId,
                        ExecutionDependencies: NativeFeatureExecutionPresentation.Read(feature.Definition)));
            }
        }
        return new("resolved", earned.AsReadOnly());
    }
}
