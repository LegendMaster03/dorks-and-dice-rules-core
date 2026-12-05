using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Shared save-mode composition for an already verified current
/// posture, save identity and condition context. Does not authorize a save,
/// infer ability/defense totals or change the posture. All non-condition
/// grants are supplied as independent flags, never a collapsed mode.</summary>
public static class NativeDefensePostureEffects
{
    public static NativeConditionRollMode ResolveSaveMode(NativeCatalogSnapshot catalog,
        string actorId, NativeDefensePosture? posture, string saveId,
        IReadOnlyList<string> conditionIds, NativeEffectContext? facts = null,
        bool otherAdvantageGranted = false, bool otherDisadvantageGranted = false,
        bool emphasis = false, bool verifiedSqueezing = false)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(conditionIds);
        if (string.IsNullOrWhiteSpace(actorId) ||
            !NativeCombatActivityResolution.ValidPosture(posture, actorId) ||
            saveId is not ("strength" or "dexterity" or "constitution" or "intelligence" or
                "wisdom" or "charisma" or "fortitude" or "reflex" or "will"))
            return new("invalid-input", null, [new("save-context-invalid", "saving-throw",
                "Exact save identity and valid current posture required.")]);
        var result = NativeConditionEffects.RollModeWithVerifiedGrants(catalog, conditionIds,
            new("saving-throw", "affected-creature", saveId), facts,
            otherAdvantageGranted || posture?.Mode == NativeDefensePostureMode.Total &&
                saveId is "dexterity" or "reflex",
            otherDisadvantageGranted || verifiedSqueezing && saveId == "reflex",
            out var advantage, out var disadvantage);
        if (result.Status != "resolved" || !emphasis) return result;
        return advantage || disadvantage
            ? new("unsupported", null, [new("roll-mode-unsupported", "saving-throw",
                "Combining Emphasis with Advantage or Disadvantage is not approved.")])
            : result with { Mode = NativeRollMode.Emphasis };
    }
}
