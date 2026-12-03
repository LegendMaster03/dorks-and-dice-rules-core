using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeBardTechniqueOccurrence(int BardLevel, string TechniqueId);

public sealed record NativeBardTechniqueOption(string Id, string Name, string Status);

public sealed record NativeBardArtisticChoiceResult(string Status,
    IReadOnlyList<NativeBardTechniqueOption> Options, string? Reason = null);

/// <summary>
/// Catalog-backed selection at an actual advancement occurrence. This is a
/// pure eligibility calculation, NOT an authorization or persistence API.
/// The caller must establish ownership of the class and Expression, the
/// actual advancement event, prior accepted choices, and training at that
/// event. Never reconstruct an earlier choice from current training.
/// </summary>
public static class NativeBardArtisticChoices
{
    public const string RuleId = "rule.bard-artistic-expressions";

    private static string? Text(JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Number(JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;

    public static NativeBardArtisticChoiceResult Evaluate(
        NativeCatalogSnapshot catalog, int advancementBardLevel, string expressionId,
        IReadOnlyList<NativeBardTechniqueOccurrence> priorChoices,
        int? competencyLevelAtOccurrence, bool? skillProficientAtOccurrence)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(priorChoices);
        NativeBardArtisticChoiceResult Invalid(string reason) => new("invalid", [], reason);
        NativeBardArtisticChoiceResult Unresolved(string reason) => new("unresolved", [], reason);

        if (advancementBardLevel is < 1 or > 20 || string.IsNullOrWhiteSpace(expressionId) ||
            priorChoices.Count > 3 || competencyLevelAtOccurrence is < 0 or > 6)
            return Invalid("Invalid advancement, Expression or training input.");
        if (!catalog.TryGetById(RuleId, out var rule) || rule?.Category != "rule" ||
            !rule.Definition.TryGetProperty("expressionIds", out var expressionIds) ||
            expressionIds.ValueKind != JsonValueKind.Array)
            return Unresolved("The native Artistic Expression rule is unavailable.");
        if (!expressionIds.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.String &&
            e.GetString() == expressionId) ||
            !catalog.TryGetById(expressionId, out var expression) ||
            expression?.Category != "artistic-expression" ||
            Text(expression.Definition, "parentClass") != "class.bard")
            return Invalid("The Expression is not an authorized catalog option.");

        if (NativeBardIndependentMechanics.TechniqueSelections(advancementBardLevel) ==
            (advancementBardLevel == 1 ? 0 :
                NativeBardIndependentMechanics.TechniqueSelections(advancementBardLevel - 1)))
            return new("not-a-selection-milestone", []);

        var priorIds = new HashSet<string>(StringComparer.Ordinal);
        var priorLevels = new HashSet<int>();
        foreach (var occurrence in priorChoices)
        {
            if (occurrence is null || string.IsNullOrWhiteSpace(occurrence.TechniqueId) ||
                occurrence.BardLevel < 2 || occurrence.BardLevel >= advancementBardLevel ||
                !priorLevels.Add(occurrence.BardLevel) || !priorIds.Add(occurrence.TechniqueId) ||
                NativeBardIndependentMechanics.TechniqueSelections(occurrence.BardLevel) ==
                    NativeBardIndependentMechanics.TechniqueSelections(occurrence.BardLevel - 1) ||
                !catalog.TryGetById(occurrence.TechniqueId, out var held) ||
                held?.Category != "artistic-technique" ||
                Text(held.Definition, "parentExpression") != expressionId ||
                Number(held.Definition, "minimumBardLevel") is not int minimum ||
                minimum > occurrence.BardLevel)
                return Invalid("Prior technique occurrences are duplicated, mistimed or outside the owned Expression.");
        }

        // The finite playtest repertoire may be exhausted before level 20.
        // Replay validates each original occurrence separately.
        var priorAvailable = 0;
        var options = new List<NativeBardTechniqueOption>();
        for (var offset = 0; ; offset += 100)
        {
            var page = catalog.Search(category: "artistic-technique", offset: offset, limit: 100);
            foreach (var entry in page.Items)
            {
                var d = entry.Definition;
                if (Text(d, "parentExpression") != expressionId) continue;
                if (Number(d, "minimumBardLevel") is not int minimum || minimum < 1 ||
                    !d.TryGetProperty("prerequisite", out var requirement))
                    return Unresolved("A technique definition has incomplete prerequisites.");
                if (minimum < advancementBardLevel) priorAvailable++;
                if (minimum > advancementBardLevel || priorIds.Contains(entry.Id)) continue;
                var targetId = Text(requirement, "id");
                if (targetId is null || !catalog.TryGetById(targetId, out var training) ||
                    training is null || !expression.Definition.TryGetProperty("training", out var source) ||
                    Text(source, "id") != targetId)
                    return Unresolved("A technique has an unresolved training reference.");
                string status;
                if (Text(requirement, "kind") == "competency-level" &&
                    training.Category == "competency" &&
                    Number(requirement, "minimumLevel") is int threshold && threshold is >= 0 and <= 6)
                    status = competencyLevelAtOccurrence is null ? "unresolved" :
                        competencyLevelAtOccurrence >= threshold ? "eligible" : "training-required";
                else if (Text(requirement, "kind") == "skill-proficiency" && training.Category == "skill")
                    status = skillProficientAtOccurrence is null ? "unresolved" :
                        skillProficientAtOccurrence == true ? "eligible" : "training-required";
                else return Unresolved("A technique has an unsupported training requirement.");
                options.Add(new(entry.Id, entry.Name, status));
            }
            if (offset + page.Items.Length >= page.Total) break;
        }
        var expectedPrior = Math.Min(priorAvailable,
            NativeBardIndependentMechanics.TechniqueSelections(advancementBardLevel - 1));
        if (priorChoices.Count != expectedPrior)
            return Unresolved("Earlier technique selection occurrences are incomplete.");
        if (options.Count == 0 && priorChoices.Count > 0 &&
            Text(rule.Definition, "exhaustedTechniquePolicy") == "record-no-new-grant")
            return new("repertoire-exhausted", [], "No new authored Technique is available at this milestone.");
        return new(options.Any(o => o.Status == "eligible") ? "choices-available" :
            options.Any(o => o.Status == "unresolved") ? "unresolved" : "no-eligible-choice", options,
            Text(rule.Definition, "exhaustedTechniquePolicy") == "record-no-new-grant" ? "Technique repertoire is not complete." : null);
    }
}
