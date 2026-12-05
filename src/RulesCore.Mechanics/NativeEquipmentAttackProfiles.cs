using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeStandardEquipmentAttackRequest(
    string EquipmentTypeId, sbyte SizeIndex, int Strength, int HandsUsed,
    string? ProfileId = null, string? Ability = null, string? DamageType = null,
    decimal? NaturalReachFeet = null, decimal? DistanceFeet = null,
    string? OperatingMode = null);

public sealed record NativeEquipmentDamageDice(int Count, int Sides);

/// <summary>A resolved standard profile and reference training, not a hit,
/// permission, resource payment, inventory mutation, or damage event.</summary>
public sealed record NativeStandardEquipmentAttackResult(
    string Status, NativeEquipmentHandlingAssessment? Handling = null,
    NativeEquipmentTrainingProfile? Training = null, string? ProfileId = null,
    string? Delivery = null, string? GoverningAbility = null, string? Defense = null,
    string? DamageType = null, NativeEquipmentDamageDice? Dice = null, int? FlatDamage = null,
    string? EffectTraitId = null, decimal? ReachFeet = null, decimal? NormalRangeFeet = null,
    decimal? MaximumRangeFeet = null, string? DistanceBand = null,
    bool VersatileBenefit = false, JsonElement? Ammunition = null);

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Standard-type profile selection only. Verify actual item
    /// occurrence, derived modifications, limbs, training sources, geometry,
    /// ammunition and activity receipts in the owning application. Incomplete
    /// special procedures are not treated as executable attacks.</summary>
    public NativeStandardEquipmentAttackResult ResolveStandardAttackProfile(
        NativeEquipmentQualificationProjection projection, NativeStandardEquipmentAttackRequest request) =>
        ResolveAttackProfileCore(projection, request);

    private NativeStandardEquipmentAttackResult ResolveAttackProfileCore(
        NativeEquipmentQualificationProjection projection, NativeStandardEquipmentAttackRequest request,
        NativeVerifiedEquipmentItem? actualItem = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(request);
        if (!ValidId(request.EquipmentTypeId) ||
            !catalog.TryGetById(request.EquipmentTypeId, out var type) || type?.Category != "equipment-type" ||
            !TrySelectedProfile(type.Definition, request.ProfileId, out var profile))
            return new("unresolved-attack-profile");

        var id = Text(profile, "id")!;
        var handling = AssessHandlingCore(type.Id, request.SizeIndex, request.Strength,
            request.HandsUsed, id, request.OperatingMode, actualItem?.Bulk, actualItem?.WeightPounds);
        if (handling.Status != "resolved") return new(handling.Status, handling);
        if (request.OperatingMode is not null)
            return new("operation-mode-integration-pending", handling);
        var training = DescribeResolvedEquipment(projection,
            actualItem?.Definition.DefinitionId ?? type.Id, handling.ToFacts(), actualItem?.CraftedItem);
        if (training.Coverage.Status != "resolved" || training.Traits.Status != "resolved")
            return new("unresolved-equipment-training", handling, training);
        bool Available(string name) => training.Traits.Traits.Any(t =>
            t.TraitId == "trait.equipment." + name && t.Status == "available");

        var delivery = Text(profile, "delivery");
        var governing = Text(profile, "governingAbility");
        var alternative = Text(profile, "alternativeAbility");
        if (delivery is not ("melee" or "thrown" or "projectile") ||
            governing is not ("strength" or "dexterity") ||
            (alternative is not null && alternative is not ("strength" or "dexterity")))
            return new("invalid-attack-profile", handling, training);
        var ability = request.Ability ?? governing;
        // An actual retained intrinsic Finesse property may add the ordinary
        // Strength/Dexterity choice without rewriting the base damage profile.
        // Other profile replacements still require explicit reconciliation.
        var finesseAlternative = alternative ??
            (actualItem is not null && governing == "strength" &&
             (delivery is "melee" or "thrown") ? "dexterity" : null);
        if (ability != governing && (ability != finesseAlternative || !Available("finesse")))
            return new("invalid-attack-ability", handling, training);

        var effect = Text(profile, "effectTraitId");
        var defense = Text(profile, "defense") ?? "normal";
        if (defense is not ("normal" or "touch"))
            return new("invalid-attack-defense", handling, training);
        NativeEquipmentDamageDice? dice = null;
        int? flat = null;
        string? damageType = null;
        var versatile = false;
        if (effect is null)
        {
            if (!TryArray(profile, "damageTypes", out var types) ||
                types.GetArrayLength() == 0 ||
                types.EnumerateArray().Any(t => t.ValueKind != JsonValueKind.String ||
                    !ValidId(t.GetString())))
                return new("invalid-damage-profile", handling, training);
            damageType = request.DamageType ?? types[0].GetString();
            if (!types.EnumerateArray().Any(t => t.GetString() == damageType))
                return new("invalid-damage-type", handling, training);
            var hasDice = profile.TryGetProperty("dice", out var authoredDice);
            var hasFlat = profile.TryGetProperty("flat", out _);
            if (hasDice == hasFlat) return new("invalid-damage-profile", handling, training);
            if (hasDice)
            {
                if (!ReadDice(authoredDice, out dice))
                    return new("invalid-damage-profile", handling, training);
                if (profile.TryGetProperty("versatileDice", out var alternateDice))
                {
                    if (!ReadDice(alternateDice, out var alternate))
                        return new("invalid-damage-profile", handling, training);
                    // Mandatory two-hand operation is not a voluntary additional grip.
                    versatile = handling.RequiredHands == 1 && Available("versatile") &&
                        (request.HandsUsed == 2 || (request.HandsUsed == 1 && Available("flex")));
                    if (versatile) dice = alternate;
                }
            }
            else if (Number(profile, "flat") is int amount && amount >= 0) flat = amount;
            else return new("invalid-damage-profile", handling, training);
        }
        else if (profile.TryGetProperty("dice", out _) || profile.TryGetProperty("flat", out _) ||
            profile.TryGetProperty("damageTypes", out _) || request.DamageType is not null ||
            !training.Traits.Traits.Any(t => t.TraitId == effect && t.Status == "available"))
            return new("invalid-control-profile", handling, training);

        decimal? reach = null, normal = null, maximum = null;
        string? band = null;
        if (request.DistanceFeet is < 0 || request.NaturalReachFeet is < 0)
            return new("invalid-attack-distance", handling, training);
        if (delivery == "melee")
        {
            if (request.NaturalReachFeet is not decimal natural)
                return new("natural-reach-required", handling, training);
            var extension = 0;
            if (profile.TryGetProperty("reachExtensionFeet", out _) &&
                (Number(profile, "reachExtensionFeet") is not int value || value < 0))
                return new("invalid-reach-extension", handling, training);
            extension = Number(profile, "reachExtensionFeet") ?? 0;
            try { reach = checked(natural + extension); }
            catch (OverflowException) { return new("invalid-attack-distance", handling, training); }
            if (request.DistanceFeet is decimal distance)
                band = distance <= reach.Value ? "melee" : "out-of-range";
        }
        else
        {
            if (!TryObject(profile, "rangeFeet", out var range) ||
                !TryDecimal(range, "normal", out var n) || !TryDecimal(range, "maximum", out var m) ||
                n <= 0 || m < n)
                return new("invalid-ranged-profile", handling, training);
            maximum = m;
            // Avoid overflow even on exceptionally large authored decimals.
            normal = Available("distant-striker") ? n + Math.Min(n / 2, m - n) : n;
            if (request.DistanceFeet is decimal distance)
                band = distance <= normal.Value ? "normal" :
                    distance <= maximum.Value ? "long" : "out-of-range";
        }
        JsonElement? ammunition = null;
        var status = band == "out-of-range" ? "out-of-range" : "resolved";
        if (delivery == "projectile")
        {
            if (!TryObject(type.Definition, "ammunition", out var ammo))
                return new("unresolved-ammunition", handling, training);
            ammunition = ammo;
            if (!TryObject(ammo, "replenishment", out var replenishment))
                return new("invalid-ammunition-profile", handling, training);
            if (Text(ammo, "status") is not null || Text(replenishment, "status") is not null)
            {
                if (status == "resolved") status = "ammunition-integration-pending";
            }
            else
            {
                var ammunitionId = Text(ammo, "itemId");
                var cost = Text(replenishment, "cost");
                if (!ValidId(ammunitionId) ||
                    !catalog.TryGetById(ammunitionId!, out var ammunitionType) ||
                    ammunitionType?.Category != "item" ||
                    Number(ammo, "perAttack") is not int consumption || consumption < 1 ||
                    cost is not ("integrated" or "object-interaction" or "action" or "extended") ||
                    Number(replenishment, "minimumHands") is not int preparationHands ||
                    preparationHands < 1)
                    return new("invalid-ammunition-profile", handling, training);
                if (cost == "integrated")
                {
                    // Integrated replenishment is part of this attack's operation,
                    // distinct from holding/firing minimums. A separately reloaded
                    // weapon can be fired with fewer hands than its reload requires.
                    if (request.HandsUsed < preparationHands)
                        return new("insufficient-ammunition-hands", handling, training);
                }
                else if (Number(replenishment, "capacity") is not int capacity || capacity < consumption ||
                    Number(replenishment, "quantity") is not int quantity || quantity < 1 ||
                    quantity > capacity)
                    return new("invalid-ammunition-profile", handling, training);
            }
        }
        if (status == "resolved" && effect is not null)
            status = "control-effect-integration-pending";
        if (status == "resolved" && Text(type.Definition, "specialProcedureStatus") is not null)
            status = "special-procedure-integration-pending";
        return new(status, handling, training, id, delivery, ability, defense, damageType,
            dice, flat, effect, reach, normal, maximum, band, versatile, ammunition);
    }

    private static bool ReadDice(JsonElement authored, out NativeEquipmentDamageDice? dice)
    {
        dice = null;
        if (Number(authored, "count") is not int count || count < 1 ||
            Number(authored, "sides") is not int sides || sides < 2) return false;
        dice = new(count, sides);
        return true;
    }

    private static bool TryDecimal(JsonElement obj, string key, out decimal value)
    {
        value = 0;
        return obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(key, out var raw) && raw.ValueKind == JsonValueKind.Number &&
            raw.TryGetDecimal(out value);
    }
}
