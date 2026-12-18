namespace RulesCore.Mechanics;

// Trusted in-process snapshot from the holding/character owner, not a public
// equipment selection or proof of fit. Armor never requires weapon Bulk.
internal sealed record NativeVerifiedArmorHolding(
    string HoldingId, long Revision, NativeCraftingReference Definition,
    int ManufacturedSizeIndex, int WearerSizeIndex,
    bool EquippedAndPhysicalStateVerified);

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
    // Ordinary reference definitions describe the type; the actual instance
    // may be manufactured for any size; compare the actual dimensions and
    // require verified equipment state and revision.
    // Weight/material scaling and modified statistical effects are separate.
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
        if (!holding.EquippedAndPhysicalStateVerified ||
            Math.Abs((long)holding.ManufacturedSizeIndex - holding.WearerSizeIndex) > 1)
            return Fail("unresolved-armor-fit-or-equipment-state");
        if (Text(item.Definition, "status") != "ordinary-armor-reference")
            return Fail("unresolved-actual-armor-statistics");

        var effects = ResolveOrdinaryArmorPhysical(item.Id, holding.HoldingId, holding.Revision);
        if (effects.Status != "resolved") return effects;
        var training = DescribeTraining(projection, item.Id);
        if (training.Coverage.Status != "resolved" ||
            training.Coverage.TrainingLevel is not int level ||
            training.Traits.Status != "resolved")
            return Fail("unresolved-armor-training");
        return effects with
        {
            AttackRollAdjustment = level == 0 ? effects.ArmorCheckPenalty : 0,
            AffectedSkillDisadvantage = level == 0,
            Training = training
        };
    }

    // Physical reference arithmetic does not depend on training. The caller
    // establishes occurrence identity and fit, either as verified authority
    // or explicitly labelled read-only declared preview.
    internal NativeOrdinaryArmorEffectProfile ResolveOrdinaryArmorPhysical(
        string itemId, string holdingId, long revision)
    {
        NativeOrdinaryArmorEffectProfile Fail(string status) =>
            new(status, holdingId, revision);
        if (!catalog.TryGetById(itemId, out var item) || item?.Category != "item" ||
            Text(item.Definition, "inventoryCategory") != "armor" ||
            Text(item.Definition, "status") != "ordinary-armor-reference")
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

        // Factory-built variants are part of the catalog definition. They
        // inherit type, avoidance, speed and handling; no occurrence-level
        // modifier is read here or allowed to bypass the verified-fit gate.
        if (item.Definition.TryGetProperty("armorVariantAdjustments", out _))
        {
            if (!TryObject(item.Definition, "armorVariantAdjustments", out var variant) ||
                Number(variant, "protectionContribution") is not int addedProtection ||
                Number(variant, "armorCheckPenalty") is not int addedAcp ||
                addedProtection < 0 || addedProtection > 1_000_000 - protection ||
                addedAcp > 0 || addedAcp < -1_000_000 - acp)
                return Fail("invalid-ordinary-armor-variant");
            protection += addedProtection;
            acp += addedAcp;
        }

        return new("resolved", holdingId, revision, typeId,
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["armor"] = protection, ["armor-avoidance"] = avoidance
            },
            speed, acp, AffectedSkillIds: AffectedArmorSkillIds);
    }

    internal static IReadOnlyList<string> AffectedArmorSkillIds { get; } = Array.AsReadOnly(new[]
    {
        "skill.balance", "skill.climb", "skill.jump", "skill.swim",
        "skill.tumble", "skill.escape-artist", "skill.move-silently",
        "skill.perform-dance"
    });
}
