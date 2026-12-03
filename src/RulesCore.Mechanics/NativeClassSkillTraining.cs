using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Resolves authored starting and entering Class proficiency slots. This is an opt-in
/// primary input path, not a new advancement policy or rank allocation system.
/// </summary>
internal static class NativeClassSkillTraining
{
    internal sealed record Result(IReadOnlyDictionary<string, NativeSkillTraining> Skills,
        IReadOnlyList<NativeClassSkillChoice> Choices, IReadOnlyList<NativeIssue> Issues);

    public static Result Resolve(NativeCatalogSnapshot catalog, NativeCharacterRequest request)
    {
        var skills = new Dictionary<string, NativeSkillTraining>(
            request.Skills ?? new Dictionary<string, NativeSkillTraining>(), StringComparer.Ordinal);
        var choices = new List<NativeClassSkillChoice>();
        var issues = new List<NativeIssue>();
        var selections = request.ClassSkillSelections!;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var occupied = skills.Where(pair => pair.Value.Proficient)
            .Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        var suppressed = (request.SuppressedSkillProficiencies ?? []).ToHashSet(StringComparer.Ordinal);
        // Ordered occurrences identify the starting class. Each subsequent
        // class uses only its explicitly authored entry grants, once.
        for (var index = 0; index < request.Advancements.Count; index++)
        {
            var advancement = request.Advancements[index];
            if (!catalog.TryGetById(advancement.ClassId, out var entity) || entity is null ||
                !entity.Definition.TryGetProperty("definition", out var definition))
                continue;
            var field = index == 0 ? "skillChoices" : "multiclassSkillChoices";
            if (!definition.TryGetProperty(field, out var spec))
            {
                if (index > 0)
                    issues.Add(new("class-skill-definition-unavailable", advancement.ClassId,
                        "No authored multiclass Skill entry grant or explicit zero-grant policy."));
                continue;
            }
            if (spec.ValueKind != JsonValueKind.Object ||
                !(spec.TryGetProperty("count", out var countValue) ||
                  spec.TryGetProperty("choose", out countValue)) ||
                !countValue.TryGetInt32(out var count) || count is < 0 or > 32)
            {
                issues.Add(new("class-skill-definition-unavailable", advancement.ClassId,
                    "The native Class Skill choice definition is unsupported."));
                continue;
            }
            if (count == 0) continue;
            if (!spec.TryGetProperty("from", out var from))
            {
                issues.Add(new("class-skill-definition-unavailable", advancement.ClassId,
                    "The native Class Skill choice domain is unavailable."));
                continue;
            }
            var options = new List<NativeClassSkillOption>();
            bool Add(string id)
            {
                if (!id.StartsWith("skill.", StringComparison.Ordinal)) id = "skill." + id;
                if (!catalog.TryGetById(id, out var skill) || skill is null || skill.Category != "skill" ||
                    skill.Definition.TryGetProperty("selectable", out var selectable) &&
                        selectable.ValueKind == JsonValueKind.False)
                    return false;
                if (!options.Any(option => option.Value == id))
                    options.Add(new(id, skill.Name));
                return true;
            }
            if (from.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in from.EnumerateArray())
                    if (item.ValueKind != JsonValueKind.String || !Add(item.GetString()!))
                        issues.Add(new("class-skill-option-unavailable", advancement.ClassId,
                            "A listed native Class Skill identity is unavailable."));
            }
            else if (from.ValueKind == JsonValueKind.String && from.GetString() == "any eligible native skill")
            {
                for (var offset = 0; ; offset += 100)
                {
                    var page = catalog.Search(category: "skill", offset: offset, limit: 100);
                    foreach (var item in page.Items) Add(item.Id);
                    if (offset + page.Items.Length >= page.Total) break;
                }
            }
            else issues.Add(new("class-skill-definition-unavailable", advancement.ClassId,
                "The native Class Skill option domain is unsupported."));
            for (var slot = 1; slot <= count; slot++)
            {
                var key = advancement.OccurrenceId + ":" + slot;
                keys.Add(key);
                selections.TryGetValue(key, out var selected);
                var available = options.Where(option => !occupied.Contains(option.Value)).ToArray();
                var status = options.Count == 0 ? "source-unavailable" : selected is null ? "incomplete" :
                    available.Any(option => option.Value == selected) ? "resolved" : "invalid";
                if (status == "resolved")
                {
                    occupied.Add(selected!);
                    if (!suppressed.Contains(selected!))
                        skills[selected!] = (skills.GetValueOrDefault(selected!) ?? new()) with { Proficient = true };
                }
                choices.Add(new(key, advancement.ClassId, advancement.OccurrenceId, status, available, selected));
                if (status == "invalid")
                    issues.Add(new("class-skill-selection-invalid", key,
                        "Choose a distinct eligible Skill not already proficient from another source."));
            }
        }
        // A later selected slot may occupy an option offered to an earlier
        // slot; report only genuinely available alternatives for every slot.
        choices = choices.Select(choice => choice with
        {
            Options = choice.Options.Where(option => !occupied.Contains(option.Value) ||
                choice.Status == "resolved" && choice.SelectedValue == option.Value).ToArray()
        }).ToList();
        foreach (var key in selections.Keys.Where(key => !keys.Contains(key)))
            issues.Add(new("class-skill-selection-stale", key, "No matching native Class entry Skill slot."));
        return new(skills, choices, issues);
    }
}
