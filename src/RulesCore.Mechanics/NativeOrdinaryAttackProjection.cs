using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Independent accuracy for an authored ordinary weapon profile.
/// It is not an action, hit, handling, resource, damage, or encounter receipt.</summary>
public sealed record NativeOrdinaryAttackOption(string ProfileId, string Delivery, string GoverningAbility,
    int Modifier, int BaseAttackBonus, int ProficiencyModifier, int TrainingContribution,
    int AbilityModifier, int ArmorAdjustment, int ConditionAdjustment, string? RollMode,
    string? RollModeReason = null, int FeatAdjustment = 0);

public sealed record NativeOrdinaryWeaponAccuracy(string Status, string Scope,
    string? EquipmentTypeId = null, NativeInventoryEquipmentCoverage? Qualification = null,
    IReadOnlyList<NativeOrdinaryAttackOption>? Options = null, string? Reason = null);

/// <summary>Character-side spell accuracy only. The actual spell identity,
/// casting ability and earned source must be joined from verified spell access
/// at the same character revision. No ability row grants spell entitlement.</summary>
public sealed record NativeOrdinarySpellAccuracyBasis(string Status, string Scope,
    IReadOnlyList<NativeOrdinaryAttackOption> Options, string? Reason = null);

internal static class NativeOrdinaryAttackProjection
{
    // Training completeness does not establish that every equipped or attuned
    // item has only the ordinary modeled effects. Preserve armor training
    // independently, but refuse to advertise incomplete attack totals.
    internal static bool OrdinaryEquipmentComplete(NativeCatalogSnapshot catalog,
        NativeCharacterRequest primary, NativeCharacterProjection projection)
    {
        if (primary.InventoryOccurrences is null || projection.Inventory is not { Status: not "invalid" } inventory)
            return false;
        var byId = inventory.Items.ToDictionary(item => item.OccurrenceId, StringComparer.Ordinal);
        foreach (var occurrence in primary.InventoryOccurrences)
        {
            if (occurrence.IsAttuned) return false;
            if (!occurrence.IsEquipped) continue;
            if (!byId.TryGetValue(occurrence.OccurrenceId, out var item) ||
                occurrence.DefinitionId is not { } definitionId || item.DefinitionId != definitionId ||
                item.RequiresAttunement != false || item.EffectiveCarried != true ||
                !catalog.TryGetById(definitionId, out var definition) || definition?.Category != "item")
                return false;
            var status = Text(definition.Definition, "status");
            if (item.InventoryCategory == "armor")
            {
                if (status != "ordinary-armor-reference" ||
                    projection.ArmorPreview is not { Status: "resolved" or "training-unresolved" } armor ||
                    armor.HoldingId != occurrence.OccurrenceId || armor.EquipmentTypeId != item.EquipmentTypeId)
                    return false;
            }
            else if (status != "inventory-facts-only") return false;
            if (item.InventoryCategory == "shield" &&
                (projection.ShieldPreview is not { Status: "resolved" } shield ||
                    shield.HoldingId != occurrence.OccurrenceId || shield.EquipmentTypeId != item.EquipmentTypeId))
                return false;
        }
        return true;
    }

    internal static NativeOrdinarySpellAccuracyBasis SpellBasis(NativeCatalogSnapshot catalog,
        NativeCharacterProjection character, IReadOnlyList<string> conditions)
    {
        const string scope = "verified-owner-ordinary";
        NativeOrdinarySpellAccuracyBasis Fail(string reason) => new("unresolved", scope, [], reason);
        int? Resolved(string key) => character.Values.GetValueOrDefault(key) is
            { Status: "resolved", Value: int value } ? value : null;
        if (character.RulesetId != catalog.RulesetId || character.Fingerprint != catalog.Fingerprint ||
            character.Status == "invalid" || Resolved("combat.base-attack-bonus") is not int bab ||
            Resolved("proficiency.bonus") is not int pm)
            return Fail("Current authored BAB or proficiency progression is unresolved.");
        int? armor = character.ArmorPreview switch
        {
            { Status: "no-armor", HoldingId: null } => 0,
            { Status: "resolved", AttackRollAdjustment: int amount } => amount,
            _ => null
        };
        if (armor is not int adjustment) return Fail("Ordinary armor attack adjustment is unresolved.");
        var condition = NativeConditionEffects.OrdinaryAttackAdjustment(catalog, conditions);
        if (condition.Result is not { Status: "resolved", Value: int conditional })
            return Fail("Condition-based attack modifier is unresolved.");
        var options = new List<NativeOrdinaryAttackOption>();
        foreach (var ability in new[] { "strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma" })
        {
            if (Resolved("ability." + ability + ".modifier") is not int modifier) continue;
            var accuracy = NativeCombatAttackModifiers.ResolveProjectedProgression(bab, pm,
                NativeCombatAttackSourceKind.Spell, NativeCombatWeaponQualification.Unknown,
                modifier, conditional, adjustment);
            if (accuracy is not { Status: "resolved", AttackBonus: int total, TrainingContribution: int contribution })
                continue;
            var mode = AttackMode(catalog, conditions, ability, character.Encumbrance);
            options.Add(new("spell-attack", "spell", ability, total, bab, pm, contribution,
                modifier, adjustment, conditional,
                mode.Status == "resolved" ? mode.Mode?.ToString().ToLowerInvariant() : null,
                mode.Status == "resolved" ? null : mode.Issues.FirstOrDefault()?.Detail ?? "Condition roll mode requires context."));
        }
        return options.Count > 0 ? new("resolved", scope, options) : Fail("Casting ability values unresolved.");
    }

    internal static NativeCharacterActionProjection Attach(NativeCatalogSnapshot catalog,
        NativeCharacterActionProjection actions, NativeInventoryProjection? inventory,
        NativeArmorPreviewResult? armor, IReadOnlyDictionary<string, NativeNumeric> values,
        IReadOnlyList<string> conditions, bool verifiedOwner, NativeEncumbranceAssessment? encumbrance = null)
    {
        var scope = verifiedOwner ? "verified-owner-ordinary" : "preview";
        var byOccurrence = inventory?.Items.ToDictionary(item => item.OccurrenceId, StringComparer.Ordinal);
        int? Resolved(string key) => values.GetValueOrDefault(key) is { Status: "resolved", Value: int value }
            ? value : null;
        var bab = Resolved("combat.base-attack-bonus");
        var pm = Resolved("proficiency.bonus");
        var condition = NativeConditionEffects.OrdinaryAttackAdjustment(catalog, conditions);
        var engine = new NativeEquipmentQualifications(catalog);
        return actions with
        {
            Actions = actions.Actions.Select(action =>
                action.SourceOccurrenceId is { } id && action.ActionKey == "weapon:" + id
                    ? ResolveAction(action, byOccurrence?.GetValueOrDefault(id))
                    : action).ToArray()
        };

        NativeCharacterAction ResolveAction(NativeCharacterAction action, NativeInventoryItemProjection? item)
        {
            var accuracy = Resolve(action, item);
            // Use the same authored and verified profile that supplied the
            // governing ability. Never choose Finesse or weapon delivery for the player.
            IReadOnlyList<NativeOrdinaryActionDamage>? damage = null;
            if (verifiedOwner && accuracy is { Status: "resolved", EquipmentTypeId: { } type, Options: { } options } &&
                catalog.TryGetById(type, out var equipment) && equipment is not null)
            {
                var profiles = equipment.Definition.GetProperty("attackProfiles").EnumerateArray()
                    .ToDictionary(profile => Text(profile, "id")!, StringComparer.Ordinal);
                var entries = options.Select(option => NativeCharacterActions.ReadSingleDamage(
                    profiles[option.ProfileId], option.ProfileId, option.Delivery, option.GoverningAbility,
                    option.AbilityModifier)).ToArray();
                if (entries.All(entry => entry is not null)) damage = entries.OfType<NativeOrdinaryActionDamage>().ToArray();
            }
            return action with { OrdinaryAccuracy = accuracy, OrdinaryDamage = damage };
        }

        NativeOrdinaryWeaponAccuracy Resolve(NativeCharacterAction action, NativeInventoryItemProjection? item)
        {
            var coverage = item?.EquipmentCoverage;
            var type = item?.EquipmentTypeId;
            NativeOrdinaryWeaponAccuracy Fail(string reason) =>
                new("unresolved", scope, type, coverage, Reason: reason);
            if (inventory?.Status == "invalid" || item is null || item.DefinitionId != action.SourceConceptKey ||
                type is null || item.EquipmentCategory != "weapon" || item.EffectiveCarried != true ||
                !catalog.TryGetById(item.DefinitionId!, out var definition) || definition?.Category != "item" ||
                Text(definition.Definition, "status") != "inventory-facts-only" ||
                item.RequiresAttunement != false ||
                !catalog.TryGetById(type, out var equipment) || equipment?.Category != "equipment-type")
                return Fail("Ordinary unmodified manufactured weapon profile unavailable.");
            var qualification = coverage switch
            {
                { Status: "resolved", Proficient: true, TrainingLevel: > 0 } =>
                    NativeCombatWeaponQualification.Proficient,
                { Status: "resolved", Proficient: true, EstablishedTrainingLevel: > 0 } =>
                    NativeCombatWeaponQualification.Proficient,
                { Status: "resolved", Scope: "composed", Proficient: false, TrainingLevel: 0 } =>
                    NativeCombatWeaponQualification.Nonproficient,
                _ => NativeCombatWeaponQualification.Unknown
            };
            if (qualification == NativeCombatWeaponQualification.Unknown)
                return Fail("Weapon qualification coverage is unresolved.");
            if (bab is not int baseAttack || pm is not int proficiency)
                return Fail("Current authored BAB or proficiency progression is unresolved.");
            int? armorAdjustment = armor switch
            {
                { Status: "no-armor", HoldingId: null } => 0,
                { Status: "resolved", AttackRollAdjustment: int amount } => amount,
                _ => null
            };
            if (armorAdjustment is not int acp)
                return Fail("Ordinary armor attack adjustment is unresolved.");
            if (condition.Result is not { Status: "resolved", Value: int conditional })
                return Fail("Condition-based attack modifier is unresolved.");
            if (!equipment.Definition.TryGetProperty("attackProfiles", out var profiles) ||
                profiles.ValueKind != JsonValueKind.Array || profiles.GetArrayLength() is < 1 or > 32)
                return Fail("Native weapon attack profile unavailable.");
            var options = new List<NativeOrdinaryAttackOption>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            // Finesse is intrinsic only when independently available at zero
            // training; a mastery-dependent alternative is not inferred.
            var traits = engine.ResolveEquipmentTraits(item.DefinitionId!, 0,
                new Dictionary<string, bool>(StringComparer.Ordinal));
            bool finesse = traits.Status == "resolved" && traits.Traits.Any(t =>
                t.TraitId == "trait.equipment.finesse" && t.Status == "available");
            foreach (var profile in profiles.EnumerateArray())
            {
                var profileId = Text(profile, "id");
                var delivery = Text(profile, "delivery");
                var ability = Text(profile, "governingAbility");
                var alternative = Text(profile, "alternativeAbility");
                if (profileId is not { Length: > 0 } || !ids.Add(profileId) ||
                    delivery is not ("melee" or "thrown" or "projectile") ||
                    ability is not ("strength" or "dexterity") ||
                    alternative is not (null or "strength" or "dexterity") ||
                    Text(profile, "effectTraitId") is not null ||
                    Text(equipment.Definition, "specialProcedureStatus") is not null)
                    return Fail("Native profile requires a separate authored attack procedure.");
                if (alternative is not null && !finesse)
                    return Fail("Alternate attack ability requires independently resolved Finesse.");
                if (!Add(ability) || alternative is not null && alternative != ability && !Add(alternative))
                    return Fail("Governing ability or numeric attack modifier is unresolved.");

                bool Add(string governing)
                {
                    if (Resolved("ability." + governing + ".modifier") is not int modifier) return false;
                    var accuracy = NativeCombatAttackModifiers.ResolveProjectedProgression(baseAttack, proficiency,
                        NativeCombatAttackSourceKind.Weapon, qualification, modifier, conditional, acp);
                    if (accuracy is not { Status: "resolved", AttackBonus: int total, TrainingContribution: int contribution })
                        return false;
                    // Roll-mode conditions can depend on the actual governing
                    // ability. Do not collapse alternate profiles to one mode.
                    var mode = AttackMode(catalog, conditions, governing, encumbrance);
                    // Archery follows the actual projectile profile; thrown
                    // and melee attacks with a multi-mode item are distinct.
                    var featBonus = delivery == "projectile" ? Resolved("feat.projectile-attack-bonus") ?? 0 : 0;
                    options.Add(new(profileId, delivery, governing, total + featBonus, baseAttack, proficiency,
                        contribution, modifier, acp, conditional,
                        mode.Status == "resolved" ? mode.Mode?.ToString().ToLowerInvariant() : null,
                        mode.Status == "resolved" ? null : mode.Issues.FirstOrDefault()?.Detail ?? "Condition roll mode requires context.",
                        FeatAdjustment: featBonus));
                    return true;
                }
            }
            return new("resolved", scope, type, coverage, options);
        }
    }

    private static NativeConditionRollMode AttackMode(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditions, string ability, NativeEncumbranceAssessment? encumbrance)
    {
        if (encumbrance?.Status is "unresolved" or "invalid-input" or "assistance-required")
            return new("unresolved", null, [new("encumbrance-unresolved", "inventory", "Carried load requires adjudication.")]);
        return NativeConditionEffects.RollMode(catalog, conditions,
            new("attack-roll", "attacks-by-affected-creature", ability), null,
            encumbrance?.HasDisadvantage("ability." + ability) == true);
    }

    private static string? Text(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
        field.ValueKind == JsonValueKind.String ? field.GetString() : null;
}
