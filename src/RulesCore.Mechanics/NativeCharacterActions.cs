using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only candidate for the character action surface, not an execution authorization.</summary>
public sealed record NativeCharacterAction(
    string ActionKey, string DisplayName, string Kind, string State,
    string SourceConceptKey, string? SourceOccurrenceId = null,
    string? ActionType = null, bool LimitedUse = false,
    string? Description = null, string? UnresolvedReason = null);

/// <summary>Coverage is independent of the ordinary numeric character projection.</summary>
public sealed record NativeCharacterActionProjection(
    string Status, IReadOnlyList<NativeCharacterAction> Actions, IReadOnlyList<NativeIssue> Issues);

/// <summary>
/// Compose only known action identities from verified progression and inventory facts.
/// Do not substitute source-edition formulas, parse descriptive prose, or authorize execution.
/// </summary>
internal static class NativeCharacterActions
{
    internal static NativeCharacterActionProjection Project(NativeCatalogSnapshot catalog,
        IEnumerable<string> earnedFeatures, IReadOnlyList<NativeInventoryOccurrenceInput>? occurrences,
        NativeInventoryProjection? inventory)
    {
        var actions = new List<NativeCharacterAction>();
        var issues = new List<NativeIssue>
        {
            new("action-coverage-partial", "actions",
                "Native action composition is limited to authored progression grants and equipped weapon candidates. Effective combat, spell, anatomy and resource execution are not fully projected.")
        };

        foreach (var id in earnedFeatures.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!catalog.TryGetById(id, out var feature) || feature is null ||
                feature.Category is not ("classFeature" or "subclassFeature") ||
                !feature.Definition.TryGetProperty("definition", out var body) ||
                body.ValueKind != JsonValueKind.Object ||
                !body.TryGetProperty("actionPresentation", out var action))
                continue;
            var kind = Text(action, "kind");
            var reason = Text(action, "unresolvedReason");
            var type = Text(action, "actionType");
            if (action.ValueKind != JsonValueKind.Object || kind is not ("attack" or "activity") ||
                string.IsNullOrWhiteSpace(reason) ||
                (action.TryGetProperty("actionType", out _) && string.IsNullOrWhiteSpace(type)) ||
                !action.TryGetProperty("limitedUse", out var limited) ||
                limited.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                issues.Add(new("action-definition-unresolved", id, "Authored action presentation is incomplete."));
                continue;
            }

            actions.Add(new("feature:" + id, feature.Name, kind, "partial", id,
                ActionType: type, LimitedUse: limited.GetBoolean(),
                Description: Text(body, "description"), UnresolvedReason: reason));
        }

        if (occurrences is null || inventory is null || inventory.Status == "invalid")
        {
            issues.Add(new("action-inventory-unavailable", "actions",
                "Equipped weapon candidates require a valid inventory projection."));
        }
        else
        {
            // The inventory resolver validates unique occurrence identities and container graphs.
            var byId = occurrences.ToDictionary(item => item.OccurrenceId, StringComparer.Ordinal);
            foreach (var item in inventory.Items.OrderBy(item => item.OccurrenceId, StringComparer.Ordinal))
            {
                if (!byId.TryGetValue(item.OccurrenceId, out var occurrence) || !occurrence.IsEquipped)
                    continue;
                if (item.InventoryCategory != "weapon" && item.EquipmentCategory != "weapon")
                {
                    if (item.InventoryCategory is null && item.EquipmentCategory is null)
                        issues.Add(new("action-equipment-classification-unresolved", item.OccurrenceId,
                            "The equipped occurrence has no verified native equipment classification."));
                    continue;
                }
                if (item.DefinitionId is not { } id ||
                    !catalog.TryGetById(id, out var definition) || definition?.Category != "item" ||
                    item.EquipmentCategory != "weapon" || item.EquipmentTypeId is null ||
                    occurrence.Quantity != 1 || item.EffectiveCarried != true ||
                    item.RequiresAttunement is null ||
                    occurrence.IsAttuned != item.RequiresAttunement.Value)
                {
                    issues.Add(new("action-equipment-unresolved", item.OccurrenceId,
                        "Weapon candidate requires a concrete individual, carried native weapon with verified attunement metadata and compatible saved state."));
                    continue;
                }
                actions.Add(new("weapon:" + item.OccurrenceId, definition.Name, "attack", "partial",
                    id, item.OccurrenceId,
                    UnresolvedReason: "Effective weapon attack, damage, reach, critical and action-cost mechanics are not yet composed."));
            }
        }
        return new("partial", actions.OrderBy(action => action.ActionKey, StringComparer.Ordinal).ToArray(),
            issues.ToArray());
    }

    private static string? Text(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;
}
