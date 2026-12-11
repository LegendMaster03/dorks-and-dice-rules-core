using System.Text.Json.Serialization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One exact save, not an attack or death-save roll. Ordinary ability
/// saves use PM only when proficient. Extended saves use their independently
/// verified save-specific contributions, never an automatic PM or BAB.</summary>
public sealed record NativeSavingThrowTraining(string GoverningAbility, int AbilityModifier,
    int OtherModifiers, bool? Proficient = null, string? ProgressionPolicyId = null,
    IReadOnlyList<NativeProficiencyContribution>? Progression = null, int? ExtendedSaveModifier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NativeProjectedSavingThrowProficiency? ProjectedProficiency = null);

/// <summary>Exact existing owner-projected ordinary proficiency, rather
/// than fabricated class progression points. A verified untrained save
/// can resolve without a PM; a trained save cannot.</summary>
public sealed record NativeProjectedSavingThrowProficiency(string IndividualOccurrenceId, int? ProficiencyModifier);

public sealed record NativeVerifiedSavingThrowRequest(string EncounterId, string EventId,
    string ActorId, string SourceId, string RulesetId, string Fingerprint, string SaveId, int Dc,
    NativeSavingThrowTraining Training, int? FirstDie, int? SecondDie, bool CriticalExtremesEnabled,
    IReadOnlyList<string> ConditionIds, NativeEffectContext? Facts = null,
    NativeDefensePosture? Posture = null, bool AdvantageGranted = false,
    bool DisadvantageGranted = false, bool Emphasis = false, bool VerifiedSqueezing = false,
    NativeCoverDegree? ProtectiveReflexCover = null);

public interface INativeSavingThrowAuthority
{
    /// <summary>Verify exact actor, event and source, catalog, applicable save
    /// and DC, effective governing ability (including condition changes),
    /// complete source-specific proficiency/class/other contributions, live
    /// conditions and posture, all roll grants, actual dice, and scope of the
    /// campaign's critical rules. Verify applicable protective Reflex cover
    /// including absence and exclude its bonus from other contributions.
    /// No replay or duplicate modifiers. Extended
    /// save contributions and other modifiers exclude separately evaluated
    /// condition effects. Save consequences require owning settlement.
    /// An owner implementing INativePassiveTraitSavingThrowAuthority supplies
    /// passive trait advantages separately through that verified read; the
    /// other roll grants here must not substitute for its required evidence.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request);
}

public interface INativeProjectedSavingThrowAuthority : INativeSavingThrowAuthority
{
    // Verify the exact current or retained ordinary projection, individual
    // to encounter actor mapping, governing ability, proficiency flag and
    // projected PM. This is not an independent progression owner.
    bool AuthorizesProjectedProficiency(NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request,
        NativeProjectedSavingThrowProficiency proficiency);
}

public sealed record NativeVerifiedSavingThrowResult(string Status, bool? Succeeded = null,
    int? Total = null, int? NaturalFace = null, NativeRollMode? Mode = null,
    int? Modifier = null, bool AutomaticFailure = false, IReadOnlyList<NativeIssue>? Issues = null,
    string? Reason = null);

public static class NativeVerifiedSavingThrow
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    public static NativeVerifiedSavingThrowResult Resolve(NativeCatalogSnapshot catalog,
        NativeVerifiedSavingThrowRequest request, INativeSavingThrowAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return new("ruleset-version-mismatch", Reason: "Current native catalog required.");
        string? ability = r.SaveId switch
        {
            "fortitude" => "constitution", "reflex" => "dexterity", "will" => "wisdom",
            "strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma" => r.SaveId,
            _ => null
        };
        bool extended = r.SaveId is "fortitude" or "reflex" or "will";
        if (!Id(r.EncounterId) || !Id(r.EventId) || !Id(r.ActorId) || !Id(r.SourceId) ||
            ability is null || r.Training is not { } training || training.GoverningAbility != ability ||
            r.ConditionIds is null || r.ConditionIds.Count > 100 ||
            !NativeCombatActivityResolution.ValidPosture(r.Posture, r.ActorId) ||
            (r.ProtectiveReflexCover is { } cover && (r.SaveId != "reflex" ||
                cover is not (NativeCoverDegree.None or NativeCoverDegree.Half or NativeCoverDegree.ThreeQuarters))) ||
            (extended
                ? training.ExtendedSaveModifier is null || training.Proficient is not null ||
                    training.ProgressionPolicyId is not null || training.Progression is not null ||
                    training.ProjectedProficiency is not null
                : training.ExtendedSaveModifier is not null || training.Proficient is null ||
                    (training.ProjectedProficiency is { } projected
                        ? training.ProgressionPolicyId != "owner-projected" || training.Progression is not null ||
                            !Id(projected.IndividualOccurrenceId) || projected.ProficiencyModifier is < 0 or > 1000000 ||
                            training.Proficient == true && projected.ProficiencyModifier is null
                        : training.ProgressionPolicyId is null || training.ProgressionPolicyId == "owner-projected" ||
                            training.Progression is null)))
            return new("invalid-input", Reason: "Exact save identity and its distinct training inputs required.");
        if (!authority.Authorizes(catalog, r))
            return new("unauthorized", Reason: "Exact current save context not verified.");

        int contribution;
        if (extended) contribution = training.ExtendedSaveModifier!.Value;
        else if (training.ProjectedProficiency is { } projectedBasis)
        {
            if (authority is not INativeProjectedSavingThrowAuthority projectedAuthority ||
                !projectedAuthority.AuthorizesProjectedProficiency(catalog,r,projectedBasis))
                return new("unauthorized",Reason:"Exact ordinary projected save proficiency required.");
            contribution = training.Proficient == true ? projectedBasis.ProficiencyModifier!.Value : 0;
        }
        else
        {
            var progression = NativeProficiencyPlaytest.Resolve(training.ProgressionPolicyId, training.Progression);
            if (progression.Status != "resolved" || progression.ProficiencyModifier is not int pm)
                return new(progression.Status, Reason: progression.Reason);
            contribution = training.Proficient == true ? pm : 0;
        }
        var adjustment = NativeConditionEffects.SaveAdjustment(catalog, r.ConditionIds, r.SaveId, r.Facts);
        if (adjustment.Status != "resolved" || adjustment.Modifier is not int condition)
            return new(adjustment.Status, Issues: adjustment.Issues, Reason: "Condition save effects unresolved.");
        if (adjustment.AutomaticFailure)
            return r.FirstDie is null && r.SecondDie is null
                ? new("resolved", false, AutomaticFailure: true)
                : new("invalid-input", Reason: "Automatic failure does not require a natural die.");
        var traitAdvantage = NativePassiveTraitSavingThrows.Read(catalog, r, authority);
        if (traitAdvantage.Status != "resolved")
            return new(traitAdvantage.Status, Reason: traitAdvantage.Reason);
        var mode = NativeDefensePostureEffects.ResolveSaveMode(catalog, r.ActorId, r.Posture,
            r.SaveId, r.ConditionIds, r.Facts, r.AdvantageGranted || traitAdvantage.Advantage, r.DisadvantageGranted,
            r.Emphasis, r.VerifiedSqueezing);
        if (mode.Status != "resolved" || mode.Mode is not { } rollMode)
            return new(mode.Status, Issues: mode.Issues, Reason: "Save roll mode unresolved.");
        if (r.FirstDie is not int first)
            return new("roll-required", Mode: rollMode, Reason: "Actual save dice required.");
        var roll = NativeRolls.Resolve(rollMode, first, r.SecondDie);
        if (roll.Status != "resolved" || roll.Selected is not int natural)
            return new(roll.Status, Mode: rollMode, Reason: "Save roll not settled.");
        int coverBonus = r.ProtectiveReflexCover switch
        {
            NativeCoverDegree.Half => 2,
            NativeCoverDegree.ThreeQuarters => 5,
            _ => 0
        };
        long modifier = (long)training.AbilityModifier + contribution + training.OtherModifiers + condition + coverBonus;
        long total = natural + modifier;
        if (modifier is < int.MinValue or > int.MaxValue || total is < int.MinValue or > int.MaxValue)
            return new("invalid-input", Reason: "Save total exceeds supported range.");
        if (r.CriticalExtremesEnabled && natural is 1 or 20)
            return new("critical-resolution-required", Total: (int)total, NaturalFace: natural,
                Mode: rollMode, Modifier: (int)modifier, Reason: "Settle the applicable critical rule before the save consequence.");
        return new("resolved", total >= r.Dc, (int)total, natural, rollMode, (int)modifier);
    }
}
