using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public static partial class NativeConditionEffects
{
    /// <summary>Bounded native casting restrictions. Reuses canonical condition
    /// effect resolution rather than condition display labels. Pending checks and
    /// contextual exceptions require separate rule authority; they do not pass.</summary>
    internal static NativeCastingTransition? CastingRestrictions(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, string timingUnit, bool verbal, bool physical,
        bool verifiedPinRestrictions = false)
    {
        NativeCastingTransition Unresolved(string reason) => new("unresolved", reason);
        NativeCastingTransition Denied(string reason) => new("ineligible", reason);
        if (conditionIds.Count > 64 || conditionIds.Any(string.IsNullOrWhiteSpace))
            return Unresolved("condition-state-invalid");

        // Explicit unconditional applied conditions are part of the same
        // condition record. No inference from descriptions or contingent links.
        var expanded = new HashSet<string>(conditionIds, StringComparer.Ordinal);
        var queue = new Queue<string>(expanded);
        while (queue.TryDequeue(out var id))
        {
            if (!catalog.TryGetById(id, out var condition) || condition is null ||
                condition.Category != "condition")
                return Unresolved("condition-state-unresolved");
            if (!condition.Definition.TryGetProperty("appliesConditions", out var linked)) continue;
            if (linked.ValueKind != JsonValueKind.Array ||
                linked.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(x.GetString())))
                return Unresolved("condition-link-unresolved");
            foreach (var item in linked.EnumerateArray())
                if (expanded.Add(item.GetString()!)) queue.Enqueue(item.GetString()!);
            if (expanded.Count > 128) return Unresolved("condition-link-limit");
        }

        var issues = new List<NativeIssue>();
        bool pending = false;
        var action = timingUnit == "bonus" ? "bonus-action" : timingUnit;
        static bool Has(JsonElement e, string key, string value) =>
            e.TryGetProperty(key, out var a) && a.ValueKind == JsonValueKind.Array &&
            a.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == value);
        foreach (var (sourceId, effect) in Effects(catalog, expanded.ToArray(), issues))
        {
            var type = ReadString(effect, "type");
            // Only the exact two Pin restrictions already received through
            // the source-aware lifecycle gate are accounted for. All other
            // condition and action restrictions remain independently active.
            if (verifiedPinRestrictions && sourceId == "condition.pinned" &&
                type is ("speech" or "spellcasting-restriction"))
                continue;
            var conditional = effect.TryGetProperty("when", out _);
            switch (type)
            {
                case "action-restriction":
                    if (Has(effect, "cannotTake", action))
                    {
                        if (conditional || effect.TryGetProperty("exceptions", out _)) pending = true;
                        else return Denied("condition-action-prohibited");
                    }
                    else if (physical && Has(effect, "prohibited", "physical-action"))
                    {
                        if (conditional) pending = true;
                        else return Denied("condition-physical-action-prohibited");
                    }
                    break;
                case "speech" when verbal:
                    if (ReadString(effect, "availability") == "none" && !conditional)
                        return Denied("condition-speech-prohibited");
                    pending = true;
                    break;
                case "turn-activity-limit":
                    if (Has(effect, "prohibited", "cast-spell") && !conditional)
                        return Denied("condition-casting-prohibited");
                    // Escape-only casting and contextual restrictions require
                    // actual combat authority and reconciled execution rules.
                    pending = true;
                    break;
                case "spellcasting-restriction":
                case "spellcasting-disruption":
                    pending = true;
                    break;
            }
        }
        if (issues.Count > 0 || pending) return Unresolved("condition-casting-restriction-unresolved");
        return null;
    }
}
