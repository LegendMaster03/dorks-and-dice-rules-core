using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only ordinary armor projection. Worn identity and manufactured
/// size come from inventory and its catalog definition; the wearer size comes
/// from the character Origin. Optional holding/size assertions are checked.</summary>
public sealed record NativeArmorPreviewInput(string? HoldingId = null,
    int? ManufacturedSizeIndex = null, int? WearerSizeIndex = null);

public sealed record NativeArmorPreviewResult(string Status, string? HoldingId = null,
    string? EquipmentTypeId = null, int? ProtectionContribution = null,
    int? AvoidanceContribution = null, int? ArmorCheckPenalty = null,
    int? SpeedAdjustmentFeet = null, bool? Proficient = null,
    int? AttackRollAdjustment = null, bool? AffectedSkillDisadvantage = null,
    IReadOnlyList<string>? AffectedSkillIds = null, string? Reason = null);

internal static class NativeArmorPreview
{
    internal static (NativeArmorPreviewResult Presentation, NativeOrdinaryArmorEffectProfile? Effects)
        Resolve(NativeCatalogSnapshot catalog, NativeCharacterRequest request)
    {
        var input = request.ArmorPreview!;
        (NativeArmorPreviewResult, NativeOrdinaryArmorEffectProfile?) Fail(string reason) =>
            (new("unresolved", input.HoldingId, Reason: reason), null);
        if (request.InventoryOccurrences is null ||
            request.DefenseContributions is not null &&
            !NativeArmorEffectReceiving.ExcludesWornArmor(request.DefenseContributions))
            return Fail("Current inventory and nonduplicated base defense contributions required.");
        var inventory = NativeInventoryResolver.Project(catalog, request.InventoryOccurrences);
        if (inventory.Status == "invalid") return Fail("Invalid inventory occurrence graph.");
        var byId = inventory.Items.ToDictionary(i => i.OccurrenceId, StringComparer.Ordinal);
        var equipped = request.InventoryOccurrences.Where(i => i.IsEquipped).ToArray();
        // A known ordinary non-armor item does not obstruct this preview.
        // Unknown equipped identities could represent an unresolved suit.
        if (equipped.Any(i => !byId.TryGetValue(i.OccurrenceId, out var item) ||
            item.InventoryCategory is null ||
            item.EquipmentCategory == "armor" && item.InventoryCategory != "armor"))
            return Fail("An equipped item has unresolved classification.");
        var suits = equipped.Where(i => byId[i.OccurrenceId].InventoryCategory == "armor").ToArray();
        if (suits.Length == 0)
            return input.HoldingId is null && input.ManufacturedSizeIndex is null
                ? (new("no-armor"), null) : Fail("Declared armor does not match equipped inventory.");
        if (suits.Length != 1 || input.HoldingId is not null && suits[0].OccurrenceId != input.HoldingId ||
            suits[0].DefinitionId is not { } definitionId || suits[0].Quantity != 1 ||
            !suits[0].IsCarried || suits[0].ContainerOccurrenceId is not null)
            return Fail("One individually carried equipped armor occurrence is required.");
        var holding = suits[0].OccurrenceId;
        if (byId[holding].ArmorManufacturedSizeIndex is not int manufactured ||
            input.WearerSizeIndex is not int wearer ||
            input.ManufacturedSizeIndex is int asserted && asserted != manufactured)
            return (new("unresolved", holding, Reason: "Manufactured size and current wearer size are required."), null);
        if (Math.Abs((long)manufactured - wearer) > 1)
            return (new("unresolved", holding, Reason: "Armor is outside the compatible size range."), null);
        var effects = new NativeEquipmentQualifications(catalog)
            .ResolveOrdinaryArmorPhysical(definitionId, holding, 0);
        if (effects.Status != "resolved") return Fail("Ordinary armor type statistics are unresolved.");
        return (new("training-unresolved", holding, effects.EquipmentTypeId,
            effects.DefenseContributions!["armor"], effects.DefenseContributions["armor-avoidance"],
            effects.ArmorCheckPenalty, effects.SpeedAdjustmentFeet,
            AffectedSkillIds: effects.AffectedSkillIds), effects);
    }

    internal static int? ReadManufacturedSize(NativeInventoryOccurrenceInput occurrence, JsonElement definition)
    {
        if (occurrence.ArmorManufacturedSizeIndex is int size) return size;
        if (!definition.TryGetProperty("manufacturedCreatureSize", out var field) ||
            field.ValueKind != JsonValueKind.String) return null;
        var name = field.GetString();
        if (name is null) return null;
        if (name.StartsWith("size.", StringComparison.Ordinal)) name = name[5..];
        string[] sizes = ["fine", "diminutive", "tiny", "small", "medium", "large", "huge", "gargantuan", "colossal"];
        var index = Array.IndexOf(sizes, name);
        if (index >= 0) return index - 4;
        return name.StartsWith("index.", StringComparison.Ordinal) &&
            int.TryParse(name.AsSpan(6), System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out int extended) &&
            name == "index." + extended.ToString(System.Globalization.CultureInfo.InvariantCulture)
                ? extended : null;
    }

    internal static NativeArmorPreviewResult WithKnownTraining(NativeArmorPreviewResult preview,
        NativeInventoryProjection? inventory)
    {
        if (preview.Status != "training-unresolved") return preview;
        var coverage = inventory?.Items.SingleOrDefault(i => i.OccurrenceId == preview.HoldingId)?.EquipmentCoverage;
        // A positive established floor proves proficiency for the binary
        // ordinary consequence. A missing positive floor never proves zero.
        if (coverage is { Status: "resolved", Proficient: true })
            return preview with { Status = "resolved", Proficient = true,
                AttackRollAdjustment = 0, AffectedSkillDisadvantage = false };
        if (coverage is { Status: "resolved", Scope: "composed", TrainingLevel: 0 })
            return preview with { Status = "resolved", Proficient = false,
                AttackRollAdjustment = preview.ArmorCheckPenalty, AffectedSkillDisadvantage = true };
        return preview;
    }

    internal static bool IsAffectedSkillTotal(NativeCatalogSnapshot catalog, string key)
    {
        const string suffix = ".total";
        if (!key.StartsWith("skill.", StringComparison.Ordinal) ||
            !key.EndsWith(suffix, StringComparison.Ordinal)) return false;
        var id = key[..^suffix.Length];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return Visit(id);

        bool Visit(string skillId)
        {
            if (NativeEquipmentQualifications.AffectedArmorSkillIds.Contains(skillId, StringComparer.Ordinal)) return true;
            if (!seen.Add(skillId) || !catalog.TryGetById(skillId, out var skill) || skill?.Category != "skill" ||
                !skill.Definition.TryGetProperty("childSkills", out var children) || children.ValueKind != JsonValueKind.Array)
                return false;
            return children.EnumerateArray().Any(child => child.ValueKind == JsonValueKind.String &&
                child.GetString() is { } childId && Visit(childId));
        }
    }
}
