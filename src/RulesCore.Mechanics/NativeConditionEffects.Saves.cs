using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeConditionSaveAdjustment(string Status, int? Modifier,
    bool AutomaticFailure, IReadOnlyList<NativeIssue> Issues);

public static partial class NativeConditionEffects
{
    /// <summary>Evaluate typed save effects against the exact save identity.
    /// Governing ability changes are already in the verified ability input;
    /// no automatic transfer between an ability save and an extended save.</summary>
    internal static NativeConditionSaveAdjustment SaveAdjustment(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, string saveId, NativeEffectContext? facts)
    {
        var issues = new List<NativeIssue>();
        var additive = new List<int>();
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        bool failed = false;
        foreach (var (id, effect) in Effects(catalog, conditionIds, issues))
        {
            var type = ReadString(effect, "type");
            if (type != "saving-throw" && (type != "roll-modifier" ||
                ReadString(effect, "appliesTo") != "saving-throw")) continue;
            var ability = ReadString(effect, "ability");
            if (ability is not null && ability != saveId) continue;
            if (ReadString(effect, "subject") is { } subject && subject != "affected-creature")
            {
                issues.Add(new("save-effect-unsupported", id, "Unsupported save effect subject."));
                continue;
            }
            var match = Predicate(effect, facts);
            if (match is null)
            {
                issues.Add(new("save-effect-unresolved", id, "Exact save predicate evidence required."));
                continue;
            }
            if (match == false) continue;
            if (type == "saving-throw" && ReadString(effect, "result") == "automatic-failure")
            {
                failed = true;
                continue;
            }
            if (type == "roll-modifier" && ReadString(effect, "operation") == "add" &&
                ReadInt(effect, "value") is int modifier)
            {
                var group = ReadString(effect, "nonStackingGroup");
                if (group is null) additive.Add(modifier);
                else if (!groups.TryGetValue(group, out var existing) ||
                    Math.Abs((long)modifier) > Math.Abs((long)existing))
                    groups[group] = modifier;
                else if (Math.Abs((long)modifier) == Math.Abs((long)existing) && modifier != existing)
                    issues.Add(new("save-stacking-unresolved", id, "Conflicting equal-strength modifiers."));
                continue;
            }
            issues.Add(new("save-effect-unsupported", id, "Unsupported typed save effect."));
        }
        if (additive.Count > 1)
            issues.Add(new("save-stacking-unresolved", saveId, "Multiple ungrouped condition modifiers require a stacking ruling."));
        long total = additive.Sum(x => (long)x) + groups.Values.Sum(x => (long)x);
        if (total is < int.MinValue or > int.MaxValue)
            issues.Add(new("save-modifier-overflow", saveId, "Save modifier exceeds the supported range."));
        return issues.Count != 0 ? new("unsupported", null, false, issues.AsReadOnly()) :
            new("resolved", (int)total, failed, issues.AsReadOnly());
    }
}
