using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only candidate for the character action surface, not an execution authorization.</summary>
public sealed record NativeCharacterAction(
    string ActionKey, string DisplayName, string Kind, string State,
    string SourceConceptKey, string? SourceOccurrenceId = null,
    string? ActionType = null, bool LimitedUse = false,
    string? Description = null, string? UnresolvedReason = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeActionFeatureGrant? FeatureGrant = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeOrdinaryWeaponAccuracy? OrdinaryAccuracy = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeOrdinaryActionDamage>? OrdinaryDamage = null);

// A baseline roll input, not calculated damage, a hit, or a cast. Additional
// modifiers, damage types, criticals and target effects have separate owners.
public sealed record NativeOrdinaryActionDamage(string ProfileId, string Delivery, string? GoverningAbility,
    int Count, int Sides, int Modifier, string DamageType);

/// <summary>Occurrence-bound provenance of the already earned feature.
/// This is not an action execution receipt.</summary>
public sealed record NativeActionFeatureGrant(string ClassId, string ClassOccurrenceId,
    int AcquisitionLevel, string? AcquisitionDecisionId, int? DecisionAcquisitionLevel);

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
        IEnumerable<NativeGrantedFeaturePresentation> earnedFeatures, IReadOnlyList<NativeInventoryOccurrenceInput>? occurrences,
        NativeInventoryProjection? inventory)
    {
        var actions = new List<NativeCharacterAction>();
        var issues = new List<NativeIssue>
        {
            new("action-coverage-partial", "actions",
                "Native action composition is limited to authored progression grants and equipped weapon candidates. Effective combat, spell, anatomy and resource execution are not fully projected.")
        };

        foreach (var grant in earnedFeatures.DistinctBy(f => f.Id).OrderBy(f => f.Id, StringComparer.Ordinal))
        {
            var id = grant.Id;
            var provenance = grant.SourceId is { Length: > 0 } classId &&
                grant.ClassOccurrenceId is { Length: > 0 } occurrence && grant.AcquisitionLevel is int level
                ? new NativeActionFeatureGrant(classId, occurrence, level,
                    grant.AcquisitionDecisionId, grant.DecisionAcquisitionLevel) : null;
            // The supplied IDs are already earned by the projector/binding.
            // An authored presentation is opt-in, independent of feature kind.
            if (!catalog.TryGetById(id, out var feature) || feature is null)
                continue;
            var body = feature.Definition.TryGetProperty("definition", out var nested) &&
                nested.ValueKind == JsonValueKind.Object ? nested : feature.Definition;
            if (body.TryGetProperty("actionPresentation", out var single))
                Add(single, null);
            if (body.TryGetProperty("actionPresentations", out var multiple))
            {
                if (multiple.ValueKind != JsonValueKind.Array || multiple.GetArrayLength() > 32)
                {
                    issues.Add(new("action-definition-unresolved", id, "Authored action presentations are incomplete."));
                    continue;
                }
                var entries = multiple.EnumerateArray().ToArray();
                var keys = entries.Select(entry => Text(entry, "id")).ToArray();
                if (keys.Any(key => string.IsNullOrWhiteSpace(key) || key.Length > 100 ||
                    key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '.')) ||
                    keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                {
                    issues.Add(new("action-definition-unresolved", id, "Authored action identities must be distinct."));
                    continue;
                }
                foreach (var entry in entries) Add(entry, Text(entry, "id"));
            }

            void Add(JsonElement action, string? suffix)
            {
                var kind = Text(action, "kind");
                var reason = Text(action, "unresolvedReason");
                var type = Text(action, "actionType");
                var name = suffix is null ? feature.Name : Text(action, "name");
                if (action.ValueKind != JsonValueKind.Object || kind is not ("attack" or "activity") ||
                    string.IsNullOrWhiteSpace(reason) || string.IsNullOrWhiteSpace(name) ||
                    (action.TryGetProperty("actionType", out _) && string.IsNullOrWhiteSpace(type)) ||
                    !action.TryGetProperty("limitedUse", out var limited) ||
                    limited.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    issues.Add(new("action-definition-unresolved", id, "Authored action presentation is incomplete."));
                    return;
                }
                actions.Add(new("feature:" + id + (suffix is null ? "" : ":" + suffix),
                    name, kind, "partial", id, ActionType: type, LimitedUse: limited.GetBoolean(),
                    Description: Text(action, "description") ?? Text(body, "description"), UnresolvedReason: reason,
                    FeatureGrant: provenance, OrdinaryDamage:
                        kind == "attack" && !limited.GetBoolean() && provenance is not null &&
                        action.TryGetProperty("baseDamagePerBeam", out var beam)
                        && ReadSingleDamage(beam, "beam", "spell", null, 0) is { } damage
                            ? [damage] : null));
            }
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

    internal static NativeOrdinaryActionDamage? ReadSingleDamage(JsonElement profile, string profileId,
        string delivery, string? ability, int modifier)
    {
        if (profile.ValueKind != JsonValueKind.Object ||
            !profile.TryGetProperty("dice", out var dice) || dice.ValueKind != JsonValueKind.Object ||
            !dice.TryGetProperty("count", out var countField) || countField.ValueKind != JsonValueKind.Number ||
            !countField.TryGetInt32(out var count) || count is < 1 or > 100 ||
            !dice.TryGetProperty("sides", out var sidesField) || sidesField.ValueKind != JsonValueKind.Number ||
            !sidesField.TryGetInt32(out var sides) || sides is < 2 or > 100 ||
            !profile.TryGetProperty("damageTypes", out var types) || types.ValueKind != JsonValueKind.Array ||
            types.GetArrayLength() != 1 || types[0].ValueKind != JsonValueKind.String ||
            types[0].GetString() is not { Length: > 0 and <= 32 } type ||
            type.Any(c => !char.IsAsciiLetterLower(c) && c != '-'))
            return null;
        return new(profileId, delivery, ability, count, sides, modifier, type);
    }

    private static string? Text(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;
}
