using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Source-supported provisional Enchanting balance, not a rarity rule.
/// The caller supplies exact independently authorized source/revision references;
/// this class validates their native catalog identities, never display names.</summary>
public static class NativeCraftingEssenceIdentity
{
    public static int? NativePotency(NativeCatalogSnapshot catalog, NativeCraftingReference reference)
    {
        if (!NativeCraftingQuirks.ValidReference(reference) ||
            !catalog.TryGetById(reference.DefinitionId, out var entity) || entity?.Category != "item" ||
            !entity.Definition.TryGetProperty("inventoryCategory", out var category) ||
            category.ValueKind != JsonValueKind.String || category.GetString() != "essence" ||
            !entity.Definition.TryGetProperty("essenceGrade", out var grade) ||
            grade.ValueKind != JsonValueKind.String) return null;
        return (reference.DefinitionId, grade.GetString()) switch
        {
            ("item.crafting-essence.frail", "frail") => 1,
            ("item.crafting-essence.robust", "robust") => 2,
            ("item.crafting-essence.potent", "potent") => 3,
            ("item.crafting-essence.mythic", "mythic") => 4,
            ("item.crafting-essence.deific", "deific") => 5,
            _ => null
        };
    }

}

public static class NativeEnchantingEssence
{
    public const string ProvisionalPolicyId = "enchanting.essence-allowance.provisional-v1";
    public static IReadOnlyList<NativeCraftingPotencyBand> ProvisionalAllowance { get; } =
        Array.AsReadOnly<NativeCraftingPotencyBand>([
            new(0, 0), new(1, 1), new(2, 2), new(3, 3), new(4, 3), new(5, 3)]);
    public static int? NativePotency(NativeCatalogSnapshot catalog, NativeCraftingReference reference) =>
        NativeCraftingEssenceIdentity.NativePotency(catalog, reference);

    /// <summary>Read-only qualification against the provisional resource view.
    /// Null holding and zero quantity express an explicitly authored essence-free
    /// variation. No consumption or output rarity is inferred here.</summary>
    public static NativeCraftingPotencyResult? Evaluate(NativeCraftingScope scope,
        IReadOnlySet<NativeCraftingReference> authorizedEssences, string? holdingId, long quantity,
        int minimumPotency, int maximumPotency,
        IReadOnlyList<NativeCraftingPotencyBand> policy)
    {
        if (authorizedEssences is null || authorizedEssences.Count > 128 ||
            minimumPotency < 0 || maximumPotency > 5 || maximumPotency < minimumPotency ||
            (holdingId is null ? quantity != 0 : quantity <= 0))
            return null;
        var map = new Dictionary<NativeCraftingReference, int>();
        foreach (var reference in authorizedEssences)
        {
            var potency = NativePotency(scope.Catalog, reference);
            if (potency is null) return null;
            map.Add(reference, potency.Value);
        }
        if (holdingId is null) return NativeCraftingPotency.Evaluate(null, minimumPotency, policy);
        if (scope.RemainingHoldingQuantity(holdingId) is not long remaining || remaining < quantity)
            return null;
        var result = NativeCraftingPotency.EvaluateHolding(scope, holdingId, map, minimumPotency, policy);
        return result is null ? null : result with { Eligible = result.Eligible && result.Potency <= maximumPotency };
    }
}

/// <summary>Arithmetic for an already authorized Enchanting check context.
/// This is not a spellcasting entitlement resolver, roll authority, or procedure.
/// The caller must independently establish the spellcasting or Forging ability,
/// roll mode, applicable additional modifiers and dice before calling.</summary>
public static class NativeEnchantingChecks
{
    public static int? Total(NativeCatalogSnapshot catalog, NativeCraftingParticipant participant,
        string skillId, string authorizedAbility, NativeRollMode mode,
        int first, int? second = null, int authorizedAdditionalModifier = 0)
    {
        if (!NativeCraftingQuirks.Id(skillId) ||
            authorizedAbility is not ("strength" or "dexterity" or "constitution" or
                "intelligence" or "wisdom" or "charisma") ||
            !catalog.TryGetById(skillId, out var skill) || skill?.Category != "skill" ||
            skill.Definition.TryGetProperty("childSkills", out _) ||
            participant.Character.Skills is null ||
            !participant.Character.Skills.TryGetValue(skillId, out var existing) || existing is null)
            return null;

        // Keep native Skill composition (earned proficiency, fixed modifiers,
        // ability allocations and unresolved states) rather than recalculating it.
        // Override only this check's governing ability on an ephemeral request.
        var skills = new Dictionary<string, NativeSkillTraining>(participant.Character.Skills,
            StringComparer.Ordinal) { [skillId] = existing with { Ability = authorizedAbility } };
        var projection = new NativeCharacterProjector(catalog).Project(participant.Character with { Skills = skills });
        if (projection.Status == "invalid" ||
            !projection.Values.TryGetValue(skillId + ".total", out var modifier) ||
            modifier.Status != "resolved" || modifier.Value is not int bonus)
            return null;
        var roll = NativeRolls.Resolve(mode, first, second);
        if (roll.Status != "resolved" || roll.Selected is not int selected) return null;
        var total = (long)selected + bonus + authorizedAdditionalModifier;
        return total is >= int.MinValue and <= int.MaxValue ? (int)total : null;
    }
}
