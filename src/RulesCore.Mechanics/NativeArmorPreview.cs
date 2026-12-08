using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only ordinary armor preview. All physical facts are owner
/// declarations. Null holding explicitly declares no worn suit; it does not
/// establish absence for an authoritative combat or equipment transition.</summary>
public sealed record NativeArmorPreviewInput(string? HoldingId = null,
    int? ManufacturedSizeIndex = null, int? WearerSizeIndex = null,
    bool? Fits = null, bool? OrdinaryUnmodified = null);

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
        if (input.HoldingId is null)
            return suits.Length == 0 && input.ManufacturedSizeIndex is null &&
                input.WearerSizeIndex is null && input.Fits is null && input.OrdinaryUnmodified is null
                ? (new("no-armor"), null) : Fail("Declared absence does not match the equipped armor.");
        if (suits.Length != 1 || suits[0].OccurrenceId != input.HoldingId ||
            suits[0].DefinitionId is not { } definitionId || suits[0].Quantity != 1 ||
            !suits[0].IsCarried || suits[0].ContainerOccurrenceId is not null || suits[0].IsAttuned ||
            input.Fits != true || input.OrdinaryUnmodified != true ||
            input.ManufacturedSizeIndex is not int manufactured || input.WearerSizeIndex is not int wearer ||
            (suits[0].ArmorManufacturedSizeIndex ?? 0) != manufactured ||
            Math.Abs((long)manufactured - wearer) > 1)
            return Fail("One individually carried, fitting, ordinary equipped armor occurrence is required.");
        var effects = new NativeEquipmentQualifications(catalog)
            .ResolveOrdinaryArmorPhysical(definitionId, input.HoldingId, 0);
        if (effects.Status != "resolved") return Fail("Ordinary armor type statistics are unresolved.");
        return (new("training-unresolved", input.HoldingId, effects.EquipmentTypeId,
            effects.DefenseContributions!["armor"], effects.DefenseContributions["armor-avoidance"],
            effects.ArmorCheckPenalty, effects.SpeedAdjustmentFeet,
            AffectedSkillIds: effects.AffectedSkillIds), effects);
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
