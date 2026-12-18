using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Rules text and a bounded tabletop procedure. This does not verify
/// encounter facts, grant an action, modify a roll, or settle a use.</summary>
public sealed record NativeOriginNpcTalentPreview(string TraitId, string Name, string Description, string Procedure)
{
    private const string BonusDisengage = "bonus-disengage";
    private const string OpeningWeaponAdvantage = "opening-weapon-advantage";

    public bool Executable => false;

    internal static bool TryRead(string traitId, JsonElement trait, out NativeOriginNpcTalentPreview? preview)
    {
        preview = null;
        var name = Text(trait, "name");
        var description = Text(trait, "description");
        var procedure = Text(trait, "npcEncounterProcedure");
        if (trait.TryGetProperty("skillBonuses", out _) || string.IsNullOrWhiteSpace(name) ||
            string.IsNullOrWhiteSpace(description) || procedure is not (BonusDisengage or OpeningWeaponAdvantage) ||
            (procedure == BonusDisengage
                ? !NativeActivityCostTraits.Matches(trait, NativeActivityCostTraits.Disengage,
                    NativeCombatPayment.PrimaryAction, NativeCombatPayment.BonusAction)
                : trait.TryGetProperty("actionCostOverride", out _)))
            return false;
        preview = new(traitId, name, description, procedure);
        return true;
    }

    // Hypothetical DM-facing eligibility for comparing the two behaviors.
    // No claim about the validity or ownership of the supplied encounter facts.
    internal bool CouldOfferDisengage(bool onOwnTurn, bool bonusActionAvailable, bool ordinaryDisengageAllowed) =>
        Procedure == BonusDisengage && onOwnTurn && bonusActionAvailable && ordinaryDisengageAllowed;

    internal NativeRollMode? PreviewAttackRollMode(bool onOwnFirstTurn, bool targetFirstTurnStarted,
        bool ordinaryWeaponAttack, bool alreadyUsed) =>
        Procedure == OpeningWeaponAdvantage && onOwnFirstTurn && !targetFirstTurnStarted &&
        ordinaryWeaponAttack && !alreadyUsed ? NativeRollMode.Advantage : null;

    private static string? Text(JsonElement body, string name) =>
        body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ?
            value.GetString() : null;
}
