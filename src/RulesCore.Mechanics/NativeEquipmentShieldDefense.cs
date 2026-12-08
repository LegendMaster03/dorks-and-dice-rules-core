namespace RulesCore.Mechanics;

// Exact actual shield stats may be supplied only by the trusted equipment
// composition owner. Without a verified unchanged standard shield or actual
// resolved statistics, do not fall back to base type AC/Speed.
internal sealed record NativeVerifiedShieldStatistics(string HoldingId, long HoldingRevision,
    int ShieldAcBonus, int SpeedAdjustmentFeet);

internal sealed record NativeEquipmentShieldDefenseProfile(
    string Status, string? HoldingId = null, long? HoldingRevision = null,
    int? ShieldAcBonus = null, int? SpeedAdjustmentFeet = null,
    bool? BlockEligibleByTraining = null, bool? Untrained = null,
    NativeEquipmentHandlingAssessment? Handling = null);

public sealed partial class NativeEquipmentQualifications
{
    // Shared catalog reading, not an assertion that an actual shield is usable
    // or unmodified. The verified and declared preview callers bind that separately.
    internal (int Ac, int Speed)? ReadOrdinaryShieldStatistics(string typeId)
    {
        if (CategoryOf(typeId) != "shield" ||
            !catalog.TryGetById(typeId, out var type) || type is null ||
            !TryObject(type.Definition, "shieldStatistics", out var stats) ||
            Number(stats, "acBonus") is not int ac || ac is < 0 or > 1_000_000 ||
            Number(stats, "speedAdjustmentFeet") is not int speed || speed is < -1_000_000 or > 0)
            return null;
        return (ac, speed);
    }

    internal NativeEquipmentShieldDefenseProfile ResolveVerifiedShieldDefense(
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeStandardEquipmentAttackRequest source, bool equippedAndPhysicalStateVerified,
        bool baseShieldStatisticsVerified, NativeVerifiedShieldStatistics? actualStatistics = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(source);
        NativeEquipmentShieldDefenseProfile Fail(string status) => new(status, item.HoldingId, item.Revision);
        if (!equippedAndPhysicalStateVerified || CategoryOf(source.EquipmentTypeId) != "shield" ||
            !catalog.TryGetById(source.EquipmentTypeId, out var type) || type is null)
            return Fail("unresolved-shield-defense-source");
        var resolved = ResolveVerifiedItemHandling(projection, item, source with { ProfileId = null });
        if (resolved.Status != "resolved" || resolved.Training?.Coverage.TrainingLevel is not int level)
            return Fail(resolved.Status);
        int ac, speed;
        if (actualStatistics is { } stats)
        {
            if (stats.HoldingId != item.HoldingId || stats.HoldingRevision != item.Revision)
                return Fail("unresolved-actual-shield-statistics");
            ac = stats.ShieldAcBonus;
            speed = stats.SpeedAdjustmentFeet;
        }
        else
        {
            if (!baseShieldStatisticsVerified || ReadOrdinaryShieldStatistics(source.EquipmentTypeId) is not { } ordinary)
                return Fail("unresolved-actual-shield-statistics");
            ac = ordinary.Ac;
            speed = ordinary.Speed;
        }
        if (ac is < 0 or > 1_000_000 || speed is < -1_000_000 or > 0)
            return Fail("invalid-shield-statistics");
        // Shield contribution and speed adjustment remain for untrained
        // users. The defense owner selects only the highest applicable
        // ordinary shield AC and applies normal touch/suppression rules.
        // No duplicate AC, automatic reaction, or final Speed arithmetic.
        return new("resolved", item.HoldingId, item.Revision, ac, speed,
            level >= 1, level == 0, resolved.Handling);
    }
}
