using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeBardSpecializationOption(string Id, string Name, string Status);
public sealed record NativeBardSpecializationChoiceResult(string Status,
    IReadOnlyList<NativeBardSpecializationOption> Options);

/// <summary>Separate Expression-scoped, one-time specialization acquisition.
/// The trusted artistic advancement owner supplies the occurrence and training.
/// A pending design is not an executable entitlement.</summary>
public static class NativeBardSpecializationChoices
{
    private static string? Text(JsonElement d, string key) =>
        d.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static NativeBardSpecializationChoiceResult Evaluate(NativeCatalogSnapshot catalog,
        string expressionId, int level, int? competency, bool? proficient, string? selection)
    {
        if (!NativeBardArtisticAdvancement.TryTraining(catalog, expressionId, out _, out var trainingId) ||
            !catalog.TryGetById(expressionId, out var expression) || expression is null)
            return new("specialization-unavailable", []);
        var d = expression.Definition;
        if (!d.TryGetProperty("specializationSelectionLevel", out var milestone))
            return new(selection is null ? "resolved" : "invalid-specialization", []);
        if (!milestone.TryGetInt32(out var at) || at is < 1 or > 20 ||
            !d.TryGetProperty("specializationIds", out var ids) || ids.ValueKind != JsonValueKind.Array)
            return new("specialization-unavailable", []);
        if (level != at) return new(selection is null ? "resolved" : "invalid-specialization", []);
        var options = new List<NativeBardSpecializationOption>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in ids.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not string id ||
                !seen.Add(id) || !catalog.TryGetById(id, out var entry) || entry is null ||
                entry.Category != "artistic-specialization" ||
                Text(entry.Definition, "parentExpression") != expressionId ||
                !entry.Definition.TryGetProperty("minimumBardLevel", out var min) ||
                !min.TryGetInt32(out var required) || required != at ||
                !entry.Definition.TryGetProperty("prerequisite", out var p) || p.ValueKind != JsonValueKind.Object ||
                Text(p, "id") != trainingId)
                return new("specialization-unavailable", []);
            var status = "training-required";
            if (Text(p, "kind") == "competency-level" &&
                p.TryGetProperty("minimumLevel", out var threshold) && threshold.TryGetInt32(out var needed)
                && needed is >= 0 and <= 6)
                status = competency is null ? "unresolved" : competency >= needed ? "eligible" : "training-required";
            else if (Text(p, "kind") == "skill-proficiency")
                status = proficient is null ? "unresolved" : proficient == true ? "eligible" : "training-required";
            else return new("specialization-unavailable", []);
            if (entry.Definition.TryGetProperty("selectable", out var enabled) && enabled.ValueKind == JsonValueKind.False)
                status = "unavailable";
            options.Add(new(id, entry.Name, status));
        }
        if (selection is null)
            return new(options.Any(o => o.Status == "eligible") ? "choice-required" : "specialization-unavailable", options);
        return new(options.Any(o => o.Id == selection && o.Status == "eligible") ? "resolved" : "invalid-specialization", options);
    }
}
