using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCombatAttackSourceKind { Weapon, Spell, Unarmed, Natural }
public enum NativeCombatWeaponQualification { Unknown, Proficient, Nonproficient }

/// <summary>Resolved applicable ability and other scoped modifiers. A
/// nonproficient result requires complete verified coverage or an exact
/// negative qualification, never a missing or partial positive projection.
/// Unarmed and natural attack kinds require independently verified functional
/// anatomy and an authorized attack profile; no equipment qualification applies.</summary>
public sealed record NativeCombatAttackTraining(
    string PolicyId, IReadOnlyList<NativeProficiencyContribution>? Contributions,
    NativeCombatAttackSourceKind Kind, int AbilityModifier, int OtherModifiers,
    NativeCombatWeaponQualification WeaponQualification = NativeCombatWeaponQualification.Unknown);

public sealed record NativeCombatAttackTrainingResult(string Status, int? AttackBonus = null,
    int? BaseAttackBonus = null, int? ProficiencyModifier = null, int? TrainingContribution = null,
    string? Reason = null);

public static class NativeCombatAttackModifiers
{
    public static NativeCombatAttackTrainingResult Resolve(NativeCombatAttackTraining training)
    {
        ArgumentNullException.ThrowIfNull(training);
        if (!Enum.IsDefined(training.Kind) || !Enum.IsDefined(training.WeaponQualification) ||
            (training.Kind != NativeCombatAttackSourceKind.Weapon &&
             training.WeaponQualification != NativeCombatWeaponQualification.Unknown))
            return new("invalid-input", Reason: "Invalid attack source or weapon qualification.");
        if (training.Kind == NativeCombatAttackSourceKind.Weapon &&
            training.WeaponQualification == NativeCombatWeaponQualification.Unknown)
            return new("qualification-required", Reason: "Weapon qualification is unresolved.");

        var progression = NativeProficiencyPlaytest.Resolve(training.PolicyId, training.Contributions);
        if (progression.Status != "resolved" || progression.BaseAttackBonus is not int bab ||
            progression.ProficiencyModifier is not int pm)
            return new(progression.Status, Reason: progression.Reason);
        int contribution = training.Kind == NativeCombatAttackSourceKind.Weapon &&
            training.WeaponQualification == NativeCombatWeaponQualification.Nonproficient ? bab - pm : bab;
        long total = (long)contribution + training.AbilityModifier + training.OtherModifiers;
        if (total is < int.MinValue or > int.MaxValue)
            return new("invalid-input", Reason: "Attack bonus exceeds supported numeric range.");
        return new("resolved", (int)total, bab, pm, contribution);
    }
}

/// <summary>Exact verified encounter attack context. No independent raw
/// attack bonus. Effective size facts may include scoped size exceptions
/// only where the source explicitly authorizes them for this interaction.</summary>
public sealed record NativeVerifiedCombatAttackRequest(
    string EncounterId, string EventId, string AttackerId, string DefenderId,
    string SourceId, string RulesetId, string Fingerprint, string AttackKind,
    string AttackerSizeId, string DefenderSizeId, NativeCombatAttackTraining Training,
    int FirstDie, int? SecondDie, NativeDefenseProfile DefenseProfile,
    IReadOnlyDictionary<string, int>? DefenderContributions,
    IReadOnlyList<string>? AttackerConditionIds = null,
    IReadOnlyList<string>? DefenderConditionIds = null,
    NativeRollMode BaseRollMode = NativeRollMode.Normal,
    int CriticalThreatMinimum = 20,
    NativeEffectContext? AttackerFacts = null, NativeEffectContext? DefenderFacts = null,
    NativeDefensePosture? AttackerPosture = null, NativeDefensePosture? DefenderPosture = null,
    NativeOffensiveAttackGrant? OffensiveGrant = null, NativeChargeExposure? DefenderChargeExposure = null,
    NativeFeintAttackGrant? FeintGrant = null, NativeAttackPositionFacts? PositionFacts = null,
    NativeDefensiveEffectGrant? DefensiveAcGrant = null,
    NativePassiveEquipmentDefenseGrant? PassiveEquipmentDefense = null,
    bool AdvantageGranted = false, bool DisadvantageGranted = false,
    NativeGrappleAttackScope? GrappleScope = null);

public interface INativeCombatAttackAuthority
{
    /// <summary>Independently verify exact event/current participants, source,
    /// attack eligibility, applicable defense profile, resource commitment,
    /// progression policy and cumulative grants, actual weapon qualification,
    /// governing ability, exact functional anatomy and authorized profile for
    /// unarmed or natural attacks (not merely a supplied kind), scoped modifiers
    /// (without duplication), effective sizes,
    /// defense contributions (excluding separately supplied posture bonuses),
    /// complete current live attacker/defender postures, exact paid offensive grant
    /// and defender Charge exposure (including verified absence), exact consumed
    /// Feint grant (including verified absence), exact current position facts,
    /// actual mounted relationship, cover/access and squeezing (including verified
    /// absence and applicable exceptions), actual ranged distance band and
    /// complete hostile melee threat/perception/eligibility facts, including
    /// absence, verified close-range suppression and exact source entitlement;
    /// reject omitted applicable penalties and ineligible out-of-range delivery.
    /// Verify effective cover, actual perception in both directions, guessed
    /// location correctness and qualifying flank (including verified absence),
    /// excluding duplicate position contributions from OtherModifiers.
    /// Verify exact settled defensive AC grant
    /// and its applicability (including absence, suppression, stacking and
    /// excluded duplicated contributions), condition facts and dice.
    /// Verify actual complete applicable GrappleScope relationship/condition
    /// owner revisions and exact independent roots, including absence where
    /// omitted. Historical attacks retain the exact original scope and receipt;
    /// do not substitute later hold state for an already committed roll.
    /// Verify exact passive equipment grant and current source/posture applicability,
    /// including absence and exclusion from supplied shield/dodge/AC contributions.
    /// Verify independent scoped Advantage/Disadvantage grants (including actual
    /// committed timed-roll receipt for historical damage verification), not
    /// a collapsed mode or an additional attack. Verify that OtherModifiers
    /// excludes separately supplied posture penalties. Check replay
    /// and commit associated activity/event/resource/effect transitions at the
    /// owning host. A caller's supplied facts are not proof of authority.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request);
}

public sealed record NativeVerifiedCombatAttackResult(string Status,
    NativeCombatAttackResult? Attack = null, NativeCombatAttackTrainingResult? Training = null,
    int? RelativeSizeModifier = null, string? Reason = null);

public static class NativeVerifiedCombatAttack
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;

    public static NativeVerifiedCombatAttackResult Resolve(NativeCatalogSnapshot catalog,
        NativeVerifiedCombatAttackRequest request, INativeCombatAttackAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (r.RulesetId != catalog.RulesetId || r.Fingerprint != catalog.Fingerprint)
            return new("ruleset-version-mismatch", Reason: "Current native catalog required.");
        if (!Id(r.EncounterId) || !Id(r.EventId) || !Id(r.AttackerId) ||
            !Id(r.DefenderId) || !Id(r.SourceId) || r.Training is null ||
            r.DefenderContributions is null ||
            NativeCombatSize.Difference(r.AttackerSizeId, r.DefenderSizeId) is not int relative)
            return new("invalid-input", Reason: "Exact attack identity, size and defense facts required.");
        if (!NativeCombatActivityResolution.ValidPosture(r.AttackerPosture, r.AttackerId) ||
            !NativeCombatActivityResolution.ValidPosture(r.DefenderPosture, r.DefenderId))
            return new("invalid-input", Reason: "Invalid defensive posture occurrence.");
        if (!NativeOffensiveFullTurn.ValidExposure(r.DefenderChargeExposure, r.DefenderId) ||
            r.OffensiveGrant is { } grant && (!NativeOffensiveFullTurn.ValidGrant(grant) ||
                grant.EncounterId != r.EncounterId || grant.EventId != r.EventId || grant.ActorId != r.AttackerId ||
                grant.TargetId != r.DefenderId || grant.SourceId != r.SourceId || r.AttackKind != "melee" ||
                grant.Kind == NativeOffensiveFullTurnKind.WhirlwindAttack && r.Training.Kind != NativeCombatAttackSourceKind.Weapon))
            return new("invalid-input", Reason: "Exact offensive constituent grant and live Charge exposure required.");
        if (r.FeintGrant is { } feint && (!Id(feint.OccurrenceId) || feint.EncounterId != r.EncounterId ||
            feint.ActorId != r.AttackerId || feint.TargetId != r.DefenderId || feint.AttackEventId != r.EventId || r.AttackKind != "melee"))
            return new("invalid-input", Reason: "Feint must authorize this exact melee attack against its target.");
        if (r.DefensiveAcGrant is { } defense && (!NativeDefensiveResponseResolution.ValidGrant(defense) ||
            defense.Kind != NativeDefensiveEffectKind.AttackArmorClass || defense.EncounterId != r.EncounterId ||
            defense.AttackEventId != r.EventId || defense.AttackerId != r.AttackerId || defense.ProtectedTargetId != r.DefenderId))
            return new("invalid-input", Reason: "Defensive AC grant must match the exact incoming attack.");
        if (r.PassiveEquipmentDefense is { } passive &&
            (passive.EncounterId != r.EncounterId || passive.AttackEventId != r.EventId ||
                passive.AttackerId != r.AttackerId || passive.DefenderId != r.DefenderId ||
                passive.ShieldBonus is not (0 or 1) || passive.DodgeBonus is not (0 or 1) ||
                passive.BraceBonus is not (0 or 2) || passive.ShieldBonus != 0 && passive.DodgeBonus != 0 ||
                (passive.DodgeBonus == 0 ? passive.PartialDefenseOccurrenceId is not null :
                    r.DefenderPosture is not { Mode: NativeDefensePostureMode.Partial } partial ||
                    partial.Id != passive.PartialDefenseOccurrenceId) ||
                (passive.BraceBonus == 0 ? passive.BraceOccurrenceId is not null :
                    !Id(passive.BraceOccurrenceId) || r.AttackKind != "melee")))
            return new("invalid-input", Reason: "Exact incoming attack and applicable passive posture required.");
        if (!authority.Authorizes(catalog, r))
            return new("unauthorized", Reason: "Exact attack and modifier evidence not verified.");

        var grappleFacts = NativeGrappleAttackEffects.Resolve(catalog, r);
        if (grappleFacts.Status != "resolved")
            return new(grappleFacts.Status, Reason: grappleFacts.Reason);
        if (r.AttackerPosture?.Mode == NativeDefensePostureMode.Total)
            return new("incompatible-activity", Reason: "Total Defense prohibits the attack.");
        if (r.OffensiveGrant?.Kind == NativeOffensiveFullTurnKind.CoupDeGrace)
            return new("automatic-critical-required", Reason: "Coup de Grace uses its verified automatic critical path, not a natural attack roll.");
        var position = NativePositionDefense.Resolve(r);
        if (position.Status != "resolved")
            return new(position.Status, Reason: position.Reason);
        var training = NativeCombatAttackModifiers.Resolve(r.Training);
        if (training.Status != "resolved" || training.AttackBonus is not int bonus)
            return new(training.Status, Training: training, Reason: training.Reason);

        // Replace rather than add. Never mutate the persistent Base AC input.
        var contributions = new Dictionary<string, int>(r.DefenderContributions, StringComparer.Ordinal)
        {
            ["size"] = relative
        };
        try
        {
            bonus = checked(bonus + position.FlankBonus + (r.AttackerPosture?.Mode == NativeDefensePostureMode.Partial ? -4 : 0) +
                (r.OffensiveGrant?.Kind == NativeOffensiveFullTurnKind.Charge ? 2 : 0));
            if (r.DefenderPosture is { } posture)
                contributions["dodge"] = checked(contributions.GetValueOrDefault("dodge") +
                    (posture.Mode == NativeDefensePostureMode.Partial ? 2 : 4));
            if (r.PassiveEquipmentDefense is { } equipment)
            {
                contributions["shield"] = checked(contributions.GetValueOrDefault("shield") + equipment.ShieldBonus);
                contributions["dodge"] = checked(contributions.GetValueOrDefault("dodge") + equipment.DodgeBonus);
            }
        }
        catch (OverflowException)
        {
            return new("invalid-input", Reason: "Defensive posture modifier exceeds supported numeric range.");
        }
        if (r.FeintGrant is not null || position.SuppressDefenderDexterityAndDodge)
        {
            contributions["dexterity"] = Math.Min(0, contributions.GetValueOrDefault("dexterity"));
            contributions["dodge"] = 0;
        }
        var attack = NativeCombatAttackResolver.ResolveWithVerifiedDefenseAdjustment(catalog,
            new(r.RulesetId, r.Fingerprint, r.AttackKind, bonus, r.FirstDie, r.SecondDie,
                r.DefenseProfile, contributions, r.AttackerConditionIds, r.DefenderConditionIds,
                r.BaseRollMode, r.CriticalThreatMinimum, grappleFacts.AttackerFacts, grappleFacts.DefenderFacts),
            position.CoverBonus + (r.DefenderChargeExposure is null ? 0 : -2) + (r.DefensiveAcGrant?.Amount ?? 0) +
                (r.PassiveEquipmentDefense?.BraceBonus ?? 0),
            position.AttackerDisadvantage || r.DisadvantageGranted, position.AttackerAdvantage || r.AdvantageGranted);
        return new(attack.Status, attack, training, relative, attack.Reason);
    }
}
