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

internal sealed record NativeVerifiedEquipmentHandlingResult(
    string Status, NativeEquipmentHandlingAssessment? Handling = null,
    NativeEquipmentTrainingProfile? Training = null);

internal sealed record NativeEquipmentLowLightRead(string Status, NativeEquipmentLowLightContribution? Contribution = null);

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
        var status = ValidateVerifiedItemType(item, request.EquipmentTypeId);
        if (status != "resolved") return Fail(status);
        var resolved = ResolveAttackProfileCore(projection, request, item);
        return new(resolved.Status, item.HoldingId, item.Revision, request.EquipmentTypeId, resolved);
    }

    // A handling-only effect does not require an outgoing attack.
    internal NativeVerifiedEquipmentHandlingResult ResolveVerifiedItemHandling(
        NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeStandardEquipmentAttackRequest request)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        var status = ValidateVerifiedItemType(item, request.EquipmentTypeId);
        if (status != "resolved") return new(status);
        var handling = AssessHandlingCore(request.EquipmentTypeId, request.SizeIndex,
            request.Strength, request.HandsUsed, request.ProfileId, request.OperatingMode,
            item.Bulk, item.WeightPounds);
        if (handling.Status != "resolved") return new(handling.Status, handling);
        if (request.OperatingMode is not null)
            return new("operation-mode-integration-pending", handling);
        var training = DescribeResolvedEquipment(projection, item.Definition.DefinitionId,
            handling.ToFacts(), item.CraftedItem);
        return training.Coverage.Status == "resolved" && training.Traits.Status == "resolved"
            ? new("resolved", handling, training) : new("unresolved-equipment-training", handling, training);
    }

    // Reuse actual item validation, current handling, retained properties
    // and qualification. This is a scoped light contribution, not personal
    // acquisition or authorization to wield/equip the item. The existing
    // owner verifies its actual current custody, applicability and revision.
    internal NativeEquipmentLowLightRead ResolveVerifiedItemLowLight(
        NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeStandardEquipmentAttackRequest request)
    {
        var resolved = ResolveVerifiedItemHandling(projection, item, request);
        if (resolved.Status != "resolved" || resolved.Training is null)
            return new(resolved.Status);
        var trait = resolved.Training.Traits.Traits.SingleOrDefault(t =>
            t.TraitId == "trait.low-light-vision");
        if (trait is null) return new("none");
        if (trait.Status != "available") return new(trait.Status);
        if (!catalog.TryGetById(trait.TraitId, out var definition) ||
            !NativeTraitDefinitionCatalog.SupportsDirectGrantTarget(catalog, definition) ||
            !NativeTraitDefinitionCatalog.TryReadFlatMechanicalPayload(definition, out var effect) ||
            !NativePassiveLightTrait.TryRead(catalog, effect, out _, "trait.low-light-vision"))
            return new("unresolved");
        return new("resolved", new(catalog.RulesetId, catalog.Fingerprint,
            item.HoldingId, item.Revision, trait.Routes.Where(r => r.Status == "available").ToArray()));
    }

    private string ValidateVerifiedItemType(NativeVerifiedEquipmentItem item, string equipmentTypeId)
    {
        if (!NativeCraftingQuirks.Id(item.HoldingId) || item.Revision < 0 ||
            item.WeightPounds <= 0 || item.Definition is null ||
            !TryNativeReference(item.Definition, out var definition) ||
            definition.Category != "item")
            return "unresolved-actual-equipment";
        var typeId = Text(definition.Definition, "equipmentTypeId");
        if (typeId is null || typeId != equipmentTypeId ||
            !catalog.TryGetById(typeId, out var type) || type?.Category != "equipment-type" ||
            CategoryOf(typeId) is not ("weapon" or "shield"))
            return "unresolved-actual-equipment-type";
        if (!item.BaseProfilesAndPolicyVerified ||
            definition.Definition.TryGetProperty("attackProfiles", out _) ||
            definition.Definition.TryGetProperty("handlingPolicy", out _))
            return "equipment-profile-composition-pending";

        // The existing retained-property adapter validates the entire product,
        // final quantity and current catalog references. Here additionally bind
        // that product to the exact same physical holding/revision.
        if (item.CraftedItem is { } crafted &&
            (crafted.HoldingId != item.HoldingId || crafted.Revision != item.Revision ||
             crafted.Product is null || crafted.Product.Definition != item.Definition))
            return "unresolved-actual-equipment-holding";

        return "resolved";
    }

}
