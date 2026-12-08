using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only declaration for one ordinary, usable equipped shield.
/// A null holding explicitly declares no shield. No combat, Block, handling,
/// or mutation authority is derived from this input.</summary>
public sealed record NativeShieldPreviewInput(string? HoldingId = null,
    bool? UsableOrdinaryUnmodified = null);

public sealed record NativeShieldPreviewResult(string Status, string? HoldingId = null,
    string? EquipmentTypeId = null, int? ShieldContribution = null,
    int? SpeedAdjustmentFeet = null, string? Reason = null);

internal static class NativeShieldPreview
{
    internal static NativeShieldPreviewResult Resolve(NativeCatalogSnapshot catalog, NativeCharacterRequest request)
    {
        var input = request.ShieldPreview!;
        NativeShieldPreviewResult Fail(string reason) => new("unresolved", input.HoldingId, Reason: reason);
        if (request.InventoryOccurrences is null ||
            (request.DefenseContributions?.GetValueOrDefault("shield") ?? 0) != 0)
            return Fail("Current inventory and nonduplicated base shield contribution required.");
        var inventory = NativeInventoryResolver.Project(catalog, request.InventoryOccurrences);
        if (inventory.Status == "invalid") return Fail("Invalid inventory occurrence graph.");
        var byId = inventory.Items.ToDictionary(i => i.OccurrenceId, StringComparer.Ordinal);
        var equipped = request.InventoryOccurrences.Where(i => i.IsEquipped).ToArray();
        if (equipped.Any(i => !byId.TryGetValue(i.OccurrenceId, out var item) || item.InventoryCategory is null ||
            item.EquipmentCategory == "shield" && item.InventoryCategory != "shield"))
            return Fail("An equipped item has unresolved classification.");
        var shields = equipped.Where(i => byId[i.OccurrenceId].InventoryCategory == "shield").ToArray();
        if (input.HoldingId is null)
            return shields.Length == 0 && input.UsableOrdinaryUnmodified is null
                ? new("no-shield") : Fail("Declared absence does not match equipped shields.");
        // Multiple shields require an explicit handling and movement
        // composition policy. Do not silently select or stack their penalties.
        if (shields.Length != 1 || shields[0].OccurrenceId != input.HoldingId ||
            shields[0].Quantity != 1 || !shields[0].IsCarried || shields[0].IsAttuned ||
            shields[0].ContainerOccurrenceId is not null || input.UsableOrdinaryUnmodified != true ||
            byId[input.HoldingId].EquipmentTypeId is not { } typeId ||
            shields[0].DefinitionId is not { } definitionId ||
            !catalog.TryGetById(definitionId, out var definition) || definition?.Category != "item" ||
            !definition.Definition.TryGetProperty("status", out var status) ||
            status.ValueKind != System.Text.Json.JsonValueKind.String || status.GetString() != "inventory-facts-only")
            return Fail("One individually carried, ordinary, usable equipped shield is required.");
        var stats = new NativeEquipmentQualifications(catalog).ReadOrdinaryShieldStatistics(typeId);
        return stats is { } value ? new("resolved", input.HoldingId, typeId, value.Ac, value.Speed) :
            Fail("Ordinary shield type statistics are unresolved.");
    }
}
