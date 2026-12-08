namespace RulesCore.Mechanics;

/// <summary>Read-only optional inventory encumbrance assessment. The caller
/// supplies effective, independently resolved capacity (including any scoped
/// feature modifiers) and actual carried weight. Never substitutes zero for
/// unknown mass or applies an effect when the rule is disabled.</summary>
public sealed record NativeEncumbranceInput(bool Enabled = false, int? EffectiveCapacitySizeIndex = null);

public sealed record NativeEncumbranceAssessment(string Status, int SpeedReductionFeet = 0,
    bool PhysicalAbilityDisadvantage = false, decimal? CarryCapacityPounds = null)
{
    public IReadOnlyList<string> DisadvantagedAbilityIds => PhysicalAbilityDisadvantage
        ? ["ability.strength", "ability.dexterity", "ability.constitution"] : [];

    public bool HasDisadvantage(string abilityId) =>
        DisadvantagedAbilityIds.Contains(abilityId, StringComparer.Ordinal);
}

public static class NativeEncumbrance
{
    public static NativeEncumbranceAssessment Project(NativeEncumbranceInput input,
        decimal? carriedWeightPounds, int? strength)
    {
        var capacity = strength is int score && input.EffectiveCapacitySizeIndex is int size
            ? NativeSpatialResolution.Load(score, size, 0, NativeSpatialLoadActivity.Carry).CarryCapacity
            : null;
        return Evaluate(carriedWeightPounds, capacity, input.Enabled) with { CarryCapacityPounds = capacity };
    }

    public static NativeEncumbranceAssessment Evaluate(decimal? carriedWeightPounds,
        decimal? effectiveCapacityPounds, bool enabled = false)
    {
        if (!enabled) return new("disabled");
        if (carriedWeightPounds is null || effectiveCapacityPounds is null)
            return new("unresolved");
        decimal weight = carriedWeightPounds.Value, capacity = effectiveCapacityPounds.Value;
        if (weight < 0 || capacity < 0) return new("invalid-input");
        if (weight > capacity) return new("assistance-required");
        // Division is safe across the decimal range. Use the same resolved
        // capacity as lifting/carrying, without a second Size/Strength table.
        if (weight > capacity / 3m * 2m) return new("heavily-encumbered", 20, true);
        if (weight > capacity / 3m) return new("encumbered", 10);
        return new("unencumbered");
    }
}
