using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Ordinal comparison only; not physical dimensions or pounds.</summary>
public enum NativeEquipmentHandlingCategory : byte { Light, Normal, Heavy, Excessive }

public sealed record NativeEquipmentHandlingAssessment(
    string Status, string EquipmentTypeId, sbyte? Bulk = null,
    int? EffectiveCapacity = null, int? RelativeBulk = null,
    NativeEquipmentHandlingCategory? Handling = null, int? RequiredHands = null,
    int? HandsUsed = null, decimal? StandardWeightPounds = null,
    decimal? ActualWeightPounds = null)
{
    internal NativeEquipmentHandlingFacts ToFacts() => new(
        Heavy: Handling is null ? null : Handling == NativeEquipmentHandlingCategory.Heavy,
        Light: Handling is null ? null : Handling == NativeEquipmentHandlingCategory.Light,
        Oversized: Handling is null ? null : Handling == NativeEquipmentHandlingCategory.Excessive,
        RequiredHands: RequiredHands, HandsUsed: HandsUsed);
}

/// <summary>Signed size index and Bulk use independent authored ordinal values.
/// The caller supplies the creature's verified signed Size index and actual
/// Strength. Named size labels do not limit the numeric range.</summary>
public static class NativeEquipmentHandling
{
    public static int? Capacity(int sizeIndex, int strength)
    {
        if (strength < 0) return null;
        // Floor((Strength - 5) / 10): C# truncates negative division toward zero.
        // Keep the adjustment in int; exceptional Strength has no gameplay cap.
        var strengthAdjustment = strength < 5 ? -1 : (strength - 5) / 10;
        long capacity = (long)sizeIndex + strengthAdjustment;
        return capacity is >= int.MinValue and <= int.MaxValue ? (int)capacity : null;
    }

    public static NativeEquipmentHandlingCategory Classify(int relativeBulk) =>
        relativeBulk <= -1 ? NativeEquipmentHandlingCategory.Light :
        relativeBulk == 0 ? NativeEquipmentHandlingCategory.Normal :
        relativeBulk == 1 ? NativeEquipmentHandlingCategory.Heavy :
        NativeEquipmentHandlingCategory.Excessive;
}

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Resolve a standard catalog type, not an owned item or a
    /// crafted variant. Actual ownership, available limbs, mount/clearance
    /// and configuration evidence remain the equipment owner's responsibility.
    /// A successful assessment does not authorize an attack.</summary>
    public NativeEquipmentHandlingAssessment AssessStandardHandling(
        string equipmentTypeId, int sizeIndex, int strength, int handsUsed,
        string? profileId = null, string? operatingMode = null) =>
        AssessHandlingCore(equipmentTypeId, sizeIndex, strength, handsUsed, profileId, operatingMode);

    private NativeEquipmentHandlingAssessment AssessHandlingCore(
        string equipmentTypeId, int sizeIndex, int strength, int handsUsed,
        string? profileId, string? operatingMode,
        sbyte? actualBulk = null, decimal? actualWeight = null)
    {
        NativeEquipmentHandlingAssessment Fail(string status) => new(status, equipmentTypeId);
        if (!ValidId(equipmentTypeId) || handsUsed < 1 ||
            NativeEquipmentHandling.Capacity(sizeIndex, strength) is not int capacity ||
            !catalog.TryGetById(equipmentTypeId, out var type) || type?.Category != "equipment-type" ||
            CategoryOf(equipmentTypeId) is not ("weapon" or "shield"))
            return Fail("invalid-equipment-handling");
        if (Number(type.Definition, "bulk") is not int rawBulk ||
            rawBulk is < sbyte.MinValue or > sbyte.MaxValue ||
            Text(type.Definition, "weightUnit") != "lb" ||
            !type.Definition.TryGetProperty("weight", out var weight) ||
            weight.ValueKind != JsonValueKind.Number || !weight.TryGetDecimal(out var pounds) ||
            pounds <= 0 || ResolveDirectGroupClosure(equipmentTypeId) is not { } groups)
            return Fail("unresolved-equipment-statistics");

        if (actualWeight is <= 0) return Fail("invalid-actual-equipment-weight");
        var bulk = actualBulk ?? (sbyte)rawBulk;
        long difference = (long)bulk - capacity;
        if (difference is < int.MinValue or > int.MaxValue) return Fail("equipment-handling-overflow");
        var relative = (int)difference;
        var category = NativeEquipmentHandling.Classify(relative);
        var policies = new Dictionary<string, (int Light, int Normal, int Heavy)>(StringComparer.Ordinal);
        foreach (var groupId in groups)
        {
            if (!catalog.TryGetById(groupId, out var group) || group is null)
                return Fail("unresolved-handling-policy");
            if (!group.Definition.TryGetProperty("handlingPolicy", out var raw)) continue;
            if (!TryPolicy(raw, out var policy)) return Fail("invalid-handling-policy");
            policies.Add(groupId, policy);
        }
        (int Light, int Normal, int Heavy) selected;
        if (type.Definition.TryGetProperty("handlingPolicy", out var own))
        {
            if (!TryPolicy(own, out selected)) return Fail("invalid-handling-policy");
        }
        else
        {
            // Discard overridden ancestors, independent of enumeration order.
            // Equivalent incomparable policies are harmless, contradictory ones fail closed.
            var maximal = policies.Keys.Where(id => !policies.Keys.Any(other =>
                other != id && IsAncestor(id, other))).Select(id => policies[id]).Distinct().ToArray();
            if (maximal.Length != 1) return Fail("unresolved-handling-policy");
            selected = maximal[0];
        }
        if (category == NativeEquipmentHandlingCategory.Excessive)
            return new("unusable", equipmentTypeId, bulk, capacity, relative, category,
                null, handsUsed, pounds, actualWeight);
        var required = category switch
        {
            NativeEquipmentHandlingCategory.Light => selected.Light,
            NativeEquipmentHandlingCategory.Normal => selected.Normal,
            _ => selected.Heavy
        };

        if (profileId is not null)
        {
            if (!TrySelectedProfile(type.Definition, profileId, out var profile))
                return Fail("unresolved-attack-profile");
            if (profile.TryGetProperty("minimumHands", out _))
            {
                if (Number(profile, "minimumHands") is not int minimum || minimum < 1)
                    return Fail("invalid-operation-requirement");
                required = Math.Max(required, minimum);
            }
        }
        if (operatingMode is not null)
        {
            if (!TryArray(type.Definition, "operationRequirements", out var modes))
                return Fail("unresolved-operation-mode");
            var matching = modes.EnumerateArray().Where(m => Text(m, "mode") == operatingMode).ToArray();
            if (matching.Length != 1 || Number(matching[0], "minimumHands") is not int minimum ||
                minimum < 1) return Fail("unresolved-operation-mode");
            required = Math.Max(required, minimum);
        }

        return new(handsUsed < required ? "insufficient-hands" : "resolved", equipmentTypeId,
            bulk, capacity, relative, category, required, handsUsed, pounds, actualWeight);

        bool IsAncestor(string ancestor, string descendant)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>();
            pending.Push(descendant);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (!seen.Add(current)) continue;
                if (!catalog.TryGetById(current, out var group) || group is null ||
                    !TryArray(group.Definition, "parentGroupIds", out var parents)) continue;
                foreach (var parent in parents.EnumerateArray())
                {
                    var id = parent.GetString()!;
                    if (id == ancestor) return true;
                    pending.Push(id);
                }
            }
            return false;
        }
    }

    private static bool TryPolicy(JsonElement raw, out (int Light, int Normal, int Heavy) policy)
    {
        policy = default;
        if (raw.ValueKind != JsonValueKind.Object ||
            raw.EnumerateObject().Count() != 4 ||
            Number(raw, "light") is not int light || light < 1 ||
            Number(raw, "normal") is not int normal || normal < 1 ||
            Number(raw, "heavy") is not int heavy || heavy < 1 ||
            !raw.TryGetProperty("excessive", out var excessive) ||
            excessive.ValueKind != JsonValueKind.Null) return false;
        policy = (light, normal, heavy);
        return true;
    }

    private static bool TrySelectedProfile(JsonElement definition, string? id, out JsonElement profile)
    {
        profile = default;
        if (!TryArray(definition, "attackProfiles", out var profiles)) return false;
        var matches = profiles.EnumerateArray().Where(p =>
            id is null || Text(p, "id") == id).ToArray();
        if (matches.Length != 1 || !ValidId(Text(matches[0], "id"))) return false;
        profile = matches[0];
        return true;
    }
}
