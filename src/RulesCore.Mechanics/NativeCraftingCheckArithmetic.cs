using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Arithmetic for an independently authorized native check. This
/// helper never authorizes a mechanic, event, contextual ability or modifier.
/// Procedure-specific qualification and outcome policies remain with callers.</summary>
public static class NativeCraftingCheckArithmetic
{
    public static bool ValidAbility(string? ability) => ability is
        "strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma";

    public static (int SelectedDie, int Total)? Competency(NativeCatalogSnapshot catalog,
        NativeCraftingParticipant actor, string competencyId, string ability, NativeRollMode mode,
        int first, int? second = null, int additionalModifier = 0)
    {
        if (!ValidAbility(ability) ||
            !catalog.TryGetById(competencyId, out var definition) || definition?.Category != "competency" ||
            actor.Competencies is null)
            return null;
        // Verified sparse training maps use the same zero-level default as
        // native qualification and Manufacturing. An absent map is not proof.
        var training = actor.Competencies.TryGetValue(competencyId, out var known)
            ? known : new NativeCompetencyTrainingState(0, false);
        if (training is null || NativeCompetencyRankNames.ForRank(training.Ranks) is null)
            return null;
        var projection = new NativeCharacterProjector(catalog).Project(actor.Character with {
            IncludeProvisionalAbilityValues = false, IncludeManualConditionBaselines = false
        });
        if (projection.Status == "invalid" ||
            projection.AbilityImprovementChoices?.Any(c => c.Status != "resolved") == true ||
            !projection.Values.TryGetValue("ability." + ability + ".modifier", out var modifier) ||
            modifier.Status != "resolved" || modifier.Value is not int bonus)
            return null;
        return Total(mode, first, second, bonus, NativeCompetencyRankNames.CapEffectiveLevel(training.Ranks),
            additionalModifier);
    }

    // These flags preserve the existing caller-specific training and
    // projection requirements. They are not permission to choose an ability
    // or apply a modifier supplied by an untrusted client.
    public static (int SelectedDie, int Total)? Skill(NativeCatalogSnapshot catalog,
        NativeCraftingParticipant actor, string skillId, string ability, NativeRollMode mode,
        int first, int? second = null, int additionalModifier = 0,
        bool requireTrainingEntry = false, bool strictProjection = true)
    {
        if (!NativeCraftingQuirks.Id(skillId) || !ValidAbility(ability) ||
            !catalog.TryGetById(skillId, out var definition) || definition?.Category != "skill" ||
            definition.Definition.TryGetProperty("childSkills", out _) || actor.Character.Skills is null ||
            (requireTrainingEntry && (!actor.Character.Skills.TryGetValue(skillId, out var existing) ||
                existing is null)))
            return null;
        var skills = new Dictionary<string, NativeSkillTraining>(actor.Character.Skills, StringComparer.Ordinal);
        skills[skillId] = (skills.GetValueOrDefault(skillId) ?? new()) with { Ability = ability };
        var request = actor.Character with { Skills = skills };
        if (strictProjection)
            request = request with { IncludeProvisionalAbilityValues = false, IncludeManualConditionBaselines = false };
        var projection = new NativeCharacterProjector(catalog).Project(request);
        if (projection.Status == "invalid" ||
            (strictProjection && projection.AbilityImprovementChoices?.Any(c => c.Status != "resolved") == true) ||
            !projection.Values.TryGetValue(skillId + ".total", out var modifier) ||
            modifier.Status != "resolved" || modifier.Value is not int bonus)
            return null;
        return Total(mode, first, second, bonus, 0, additionalModifier);
    }

    private static (int SelectedDie, int Total)? Total(NativeRollMode mode, int first, int? second,
        int bonus, int level, int additionalModifier)
    {
        var die = NativeRolls.Resolve(mode, first, second);
        if (die.Status != "resolved" || die.Selected is not int selected) return null;
        var total = (long)selected + bonus + level + additionalModifier;
        return total is >= int.MinValue and <= int.MaxValue ? (selected, (int)total) : null;
    }
}
