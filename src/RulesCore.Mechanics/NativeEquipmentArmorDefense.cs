namespace RulesCore.Mechanics;

// Trusted in-process snapshot from the holding/character owner, not a public
// equipment selection or proof of fit. Armor never requires weapon Bulk.
internal sealed record NativeVerifiedArmorHolding(
    string HoldingId, long Revision, NativeCraftingReference Definition,
    int ManufacturedSizeIndex, int WearerSizeIndex,
    bool EquippedAndPhysicalStateVerified, bool FitVerified,
    bool UnchangedOrdinaryStatisticsVerified);

internal sealed record NativeOrdinaryArmorEffectProfile(
    string Status, string HoldingId, long Revision,
    string? EquipmentTypeId = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    int? SpeedAdjustmentFeet = null, int? ArmorCheckPenalty = null,
    int? AttackRollAdjustment = null, bool? AffectedSkillDisadvantage = null,
    IReadOnlyList<string>? AffectedSkillIds = null,
    NativeEquipmentTrainingProfile? Training = null);

public sealed partial class NativeEquipmentQualifications
{
    // Only unmodified Medium humanoid reference suits are executable in this
    // slice. The owner independently verifies anatomy, fit, complete equipped
    // state, actual revision, absence of layering, and unchanged composition.
    // Nonstandard sizes, crafted/enchanted effects and donning state machines
    // require the owning composition/settlement adapter, not a silent fallback.
    internal NativeOrdinaryArmorEffectProfile ResolveVerifiedOrdinaryArmor(
        NativeEquipmentQualificationProjection projection, NativeVerifiedArmorHolding holding)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(holding);
        NativeOrdinaryArmorEffectProfile Fail(string status) =>
            new(status, holding.HoldingId, holding.Revision);
        if (!NativeCraftingQuirks.Id(holding.HoldingId) || holding.Revision < 0 ||
            holding.Definition is null || !TryNativeReference(holding.Definition, out var item) ||
            item.Category != "item" || Text(item.Definition, "inventoryCategory") != "armor")
            return Fail("unresolved-armor-holding");
        if (!holding.EquippedAndPhysicalStateVerified || !holding.FitVerified ||
            Math.Abs((long)holding.ManufacturedSizeIndex - holding.WearerSizeIndex) > 1)
            return Fail("unresolved-armor-fit-or-equipment-state");
        if (!holding.UnchangedOrdinaryStatisticsVerified ||
            Text(item.Definition, "status") != "ordinary-armor-reference" ||
            Text(item.Definition, "manufacturedCreatureSize") != "medium" ||
            Text(item.Definition, "designedAnatomy") != "humanoid" ||
            holding.ManufacturedSizeIndex != 0)
            return Fail("unresolved-actual-armor-statistics");

        var typeId = Text(item.Definition, "equipmentTypeId");
        if (typeId is null || CategoryOf(typeId) != "armor" ||
            !catalog.TryGetById(typeId, out var type) || type is null ||
            !TryObject(type.Definition, "armorStatistics", out var stats) ||
            Number(stats, "protectionContribution") is not int protection ||
            Number(stats, "avoidanceContribution") is not int avoidance ||
            Number(stats, "armorCheckPenalty") is not int acp ||
            Number(stats, "speedAdjustmentFeet") is not int speed ||
            protection is < 0 or > 1_000_000 ||
            avoidance is < -1_000_000 or > 0 ||
            acp is < -1_000_000 or > 0 || speed is < -1_000_000 or > 0)
            return Fail("invalid-ordinary-armor-statistics");

        var training = DescribeTraining(projection, item.Id);
        if (training.Coverage.Status != "resolved" ||
            training.Coverage.TrainingLevel is not int level ||
            training.Traits.Status != "resolved")
            return Fail("unresolved-armor-training");
        return new("resolved", holding.HoldingId, holding.Revision, typeId,
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["armor"] = protection, ["armor-avoidance"] = avoidance
            },
            speed, acp, level == 0 ? acp : 0, level == 0,
            ["skill.balance", "skill.climb", "skill.jump", "skill.swim",
             "skill.tumble", "skill.escape-artist", "skill.move-silently",
             "skill.perform-dance"], training);
    }
}
