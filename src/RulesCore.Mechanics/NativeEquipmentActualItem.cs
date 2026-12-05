using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Internal handoff from an inventory/composition owner. Bulk and
/// Weight are already resolved independently for the exact holding revision.
/// The owner must establish complete property composition and that the base
/// attack profiles and handling policies remain applicable. This record is
/// not proof of ownership and must never be accepted from a public client.</summary>
internal sealed record NativeVerifiedEquipmentItem(
    string HoldingId, long Revision, NativeCraftingReference Definition,
    sbyte Bulk, decimal WeightPounds, bool BaseProfilesAndPolicyVerified,
    NativeCraftingExistingItem? CraftedItem = null);

internal sealed record NativeVerifiedEquipmentProfileResult(
    string Status, string HoldingId, long Revision, string? EquipmentTypeId = null,
    NativeStandardEquipmentAttackResult? Profile = null);

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Compose the approved base type with the verified actual item's
    /// physical values and retained property grants. Do not invent unapproved
    /// material deltas, use a display-name lookup, or assume missing
    /// composition evidence means an unchanged standard item.</summary>
    internal NativeVerifiedEquipmentProfileResult ResolveVerifiedItemAttackProfile(
        NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeStandardEquipmentAttackRequest request)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        NativeVerifiedEquipmentProfileResult Fail(string status) =>
            new(status, item.HoldingId, item.Revision);
        if (!NativeCraftingQuirks.Id(item.HoldingId) || item.Revision < 0 ||
            item.WeightPounds <= 0 || item.Definition is null ||
            !TryNativeReference(item.Definition, out var definition) ||
            definition.Category != "item")
            return Fail("unresolved-actual-equipment");
        var typeId = Text(definition.Definition, "equipmentTypeId");
        if (typeId is null || typeId != request.EquipmentTypeId ||
            !catalog.TryGetById(typeId, out var type) || type?.Category != "equipment-type" ||
            CategoryOf(typeId) is not ("weapon" or "shield"))
            return Fail("unresolved-actual-equipment-type");
        if (!item.BaseProfilesAndPolicyVerified ||
            definition.Definition.TryGetProperty("attackProfiles", out _) ||
            definition.Definition.TryGetProperty("handlingPolicy", out _))
            return Fail("equipment-profile-composition-pending");

        // The existing retained-property adapter validates the entire product,
        // final quantity and current catalog references. Here additionally bind
        // that product to the exact same physical holding/revision.
        if (item.CraftedItem is { } crafted &&
            (crafted.HoldingId != item.HoldingId || crafted.Revision != item.Revision ||
             crafted.Product is null || crafted.Product.Definition != item.Definition))
            return Fail("unresolved-actual-equipment-holding");

        var resolved = ResolveAttackProfileCore(projection, request, item);
        return new(resolved.Status, item.HoldingId, item.Revision, typeId, resolved);
    }
}
