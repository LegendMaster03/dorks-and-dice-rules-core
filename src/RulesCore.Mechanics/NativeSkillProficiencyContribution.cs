using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// One ordinary Skill-check proficiency contribution. Expertise doubles an
/// existing proficiency; half proficiency applies only without proficiency.
/// Neither changes training status or grants eligibility for trained tasks.
/// Scoped replacements may replace this contribution through the existing
/// check resolver, never add another proficiency contribution to it.
/// </summary>
public static class NativeSkillProficiencyContribution
{
    public static int? Evaluate(int? proficiencyBonus, bool proficient, bool expertise, bool halfProficiency)
    {
        if (expertise && !proficient) return null;
        if (!proficient && !halfProficiency) return 0;
        if (proficiencyBonus is null or < 0 or > 1_000_000) return null;
        return proficient ? checked(proficiencyBonus.Value * (expertise ? 2 : 1))
            : proficiencyBonus.Value / 2;
    }

    // Parent composites already derive their totals from their children.
    // No separate Expertise or half-proficiency term is applied to a parent.
    internal static bool IsEligibleLeaf(NativeCatalogSnapshot catalog, string id) =>
        NativeCharacterTrainingComposer.IsSelectableSkill(catalog, id) &&
        catalog.TryGetById(id, out var skill) && skill is not null &&
        (!skill.Definition.TryGetProperty("childSkills", out var children) ||
            children.ValueKind != JsonValueKind.Array);
}
