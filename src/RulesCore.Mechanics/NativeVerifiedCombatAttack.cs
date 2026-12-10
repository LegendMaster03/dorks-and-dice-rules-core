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
    NativeCombatWeaponQualification WeaponQualification = NativeCombatWeaponQualification.Unknown,
    NativeProjectedAttackProgression? ProjectedProgression = null);

/// <summary>Exact resolved ordinary progression from the existing projection
/// owner. This alternative to experimental point arithmetic is not accepted
/// by a raw preview or an unverified attack authority.</summary>
public sealed record NativeProjectedAttackProgression(string IndividualOccurrenceId, int BaseAttackBonus,
    int ProficiencyModifier);

public sealed record NativeCombatAttackTrainingResult(string Status, int? AttackBonus = null,
    int? BaseAttackBonus = null, int? ProficiencyModifier = null, int? TrainingContribution = null,
    string? Reason = null);

public static class NativeCombatAttackModifiers
{
    public static NativeCombatAttackTrainingResult Resolve(NativeCombatAttackTraining training) =>
        ResolveWithVerifiedArmor(training, null);

    // Owner must supply the exact current verified attacker armor effects and
    // exclude its penalty from OtherModifiers.
    internal static NativeCombatAttackTrainingResult ResolveWithVerifiedArmor(
        NativeCombatAttackTraining training, NativeOrdinaryArmorEffectProfile? armorEffects)
    {
        ArgumentNullException.ThrowIfNull(training);
        if (training.ProjectedProgression is not null)
            return new("unauthorized", Reason: "Resolved projected progression requires its existing owner receiving boundary.");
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
        return ResolveProjectedProgression(bab, pm, training.Kind, training.WeaponQualification,
            training.AbilityModifier, training.OtherModifiers,
            NativeArmorEffectReceiving.AttackPenalty(armorEffects, training.Kind));
    }

    // Shared accuracy composition for already resolved native progression.
    // The ordinary character projector uses its authored table values; the
    // opt-in four-point encounter path still derives BAB and PM from points.
    // This internal arithmetic is not an entitlement or progression authority.
    internal static NativeCombatAttackTrainingResult ResolveProjectedProgression(
        int bab, int pm, NativeCombatAttackSourceKind kind,
        NativeCombatWeaponQualification qualification, int abilityModifier,
        int otherModifiers, int armorAdjustment)
    {
        if (bab < 0 || pm < 0 || !Enum.IsDefined(kind) || !Enum.IsDefined(qualification) ||
            (kind != NativeCombatAttackSourceKind.Weapon && qualification != NativeCombatWeaponQualification.Unknown) ||
            (kind is NativeCombatAttackSourceKind.Unarmed or NativeCombatAttackSourceKind.Natural && armorAdjustment != 0))
            return new("invalid-input", Reason: "Invalid projected attack progression or source.");
        if (kind == NativeCombatAttackSourceKind.Weapon && qualification == NativeCombatWeaponQualification.Unknown)
            return new("qualification-required", Reason: "Weapon qualification is unresolved.");
        int contribution = kind == NativeCombatAttackSourceKind.Weapon &&
            qualification == NativeCombatWeaponQualification.Nonproficient ? bab - pm : bab;
        long total = (long)contribution + abilityModifier + otherModifiers + armorAdjustment;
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
    NativeGrappleAttackScope? GrappleScope = null, NativeContextualAttackProfile? ContextualProfile = null);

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

public interface INativeProjectedCombatAttackAuthority : INativeCombatAttackAuthority
{
    // Verify exact ordinary character/creature occurrence, current or retained
    // historical projection, progression and governing ability. This is not
    // a new progression or identity owner.
    bool AuthorizesProjectedProgression(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request,
        NativeProjectedAttackProgression progression);
}

public sealed record NativeVerifiedCombatAttackResult(string Status,
    NativeCombatAttackResult? Attack = null, NativeCombatAttackTrainingResult? Training = null,
    int? RelativeSizeModifier = null, string? Reason = null);

public static class NativeVerifiedCombatAttack
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;

    public static NativeVerifiedCombatAttackResult Resolve(NativeCatalogSnapshot catalog,
        NativeVerifiedCombatAttackRequest request, INativeCombatAttackAuthority authority) =>
        ResolveCore(catalog, request, authority, null, null);

    // The owning encounter service must verify both current worn states,
    // exact actor/revision, complete training and composition (including
    // absence), and omit armor-derived modifiers from the base inputs.
    // This is not a public request shape or a replacement for attack authority.
    internal static NativeVerifiedCombatAttackResult ResolveWithVerifiedArmor(
        NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request,
        INativeCombatAttackAuthority authority, NativeVerifiedArmorState attacker,
        NativeVerifiedArmorState defender)
    {
        if (request is null || attacker is null || defender is null ||
            attacker.CharacterId != request.AttackerId || defender.CharacterId != request.DefenderId)
            return new("invalid-input", Reason: "Verified armor state must match both attack participants.");
        var a = NativeArmorEffectReceiving.ResolveState(catalog, attacker);
        var d = NativeArmorEffectReceiving.ResolveState(catalog, defender);
        if (a.Status != "resolved" || d.Status != "resolved" ||
            !NativeArmorEffectReceiving.ExcludesWornArmor(request.DefenderContributions))
            return new("unresolved-armor-effects", Reason: "Exact worn armor effects and nonduplicated base defenses required.");
        return ResolveCore(catalog, request, authority, a.Effects, d.Effects);
    }

    private static NativeVerifiedCombatAttackResult ResolveCore(NativeCatalogSnapshot catalog,
        NativeVerifiedCombatAttackRequest request, INativeCombatAttackAuthority authority,
        NativeOrdinaryArmorEffectProfile? attackerArmor, NativeOrdinaryArmorEffectProfile? defenderArmor)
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
        if (r.ContextualProfile is { } profile)
        {
            var profileStatus = NativeContextualAttackProfiles.Validate(r, profile);
            if (profileStatus is not null)
                return new(profileStatus, Reason: "Exact eligible contextual attack profile required.");
            if (authority is not INativeContextualAttackAuthority contextualAuthority ||
                !contextualAuthority.AuthorizesProfile(catalog, r, profile))
                return new("unauthorized", Reason: "Functional anatomy or DM-authorized profile not verified.");
        }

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
        NativeCombatAttackTrainingResult training;
        if (r.Training.ProjectedProgression is { } projected)
        {
            if (!Id(projected.IndividualOccurrenceId) || r.Training.Contributions is not null ||
                r.Training.PolicyId != "owner-projected" ||
                authority is not INativeProjectedCombatAttackAuthority projectedAuthority ||
                !projectedAuthority.AuthorizesProjectedProgression(catalog, r, projected))
                return new("unauthorized", Reason: "Exact owner-projected progression required; never infer point contributions.");
            training = NativeCombatAttackModifiers.ResolveProjectedProgression(projected.BaseAttackBonus,
                projected.ProficiencyModifier, r.Training.Kind, r.Training.WeaponQualification,
                r.Training.AbilityModifier, r.Training.OtherModifiers,
                NativeArmorEffectReceiving.AttackPenalty(attackerArmor, r.Training.Kind));
        }
        else training = NativeCombatAttackModifiers.ResolveWithVerifiedArmor(r.Training, attackerArmor);
        if (training.Status != "resolved" || training.AttackBonus is not int bonus)
            return new(training.Status, Training: training, Reason: training.Reason);

        // Retain intrinsic Size in Base AC; pass the verified relative Size
        // replacement to the shared profile modifier instead.
        var contributions = new Dictionary<string, int>(r.DefenderContributions, StringComparer.Ordinal);
        if (defenderArmor?.DefenseContributions is { } wornArmor)
            foreach (var pair in wornArmor)
                contributions[pair.Key] = pair.Value;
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
        var effectiveProfile = r.DefenseProfile;
        if (r.FeintGrant is not null || position.SuppressDefenderDexterityAndDodge)
        {
            effectiveProfile = NativeDefenses.WithoutActiveAvoidance(effectiveProfile);
            contributions["dexterity"] = Math.Min(0, contributions.GetValueOrDefault("dexterity"));
            contributions["dodge"] = 0;
        }
        var attack = NativeCombatAttackResolver.ResolveWithVerifiedDefenseAdjustment(catalog,
            new(r.RulesetId, r.Fingerprint, r.AttackKind, bonus, r.FirstDie, r.SecondDie,
                effectiveProfile, contributions, r.AttackerConditionIds, r.DefenderConditionIds,
                r.BaseRollMode, r.CriticalThreatMinimum, grappleFacts.AttackerFacts, grappleFacts.DefenderFacts),
            position.CoverBonus + (r.DefenderChargeExposure is null ? 0 : -2) + (r.DefensiveAcGrant?.Amount ?? 0) +
                (r.PassiveEquipmentDefense?.BraceBonus ?? 0),
            position.AttackerDisadvantage || r.DisadvantageGranted, position.AttackerAdvantage || r.AdvantageGranted,
            relativeSize: relative);
        return new(attack.Status, attack, training, relative, attack.Reason);
    }
}

/// <summary>An exact owner-projected profile for an existing attack
/// occurrence, not a grant of an additional attack or a new equipment type.
/// Contact deliberately carries no damage dice. Improvised construction and
/// handling facts remain the responsibility of their equipment/DM owner.</summary>
public enum NativeContextualAttackKind { OrdinaryUnarmed, Natural, Improvised, AnatomicalContact }
public sealed record NativeContextualDamageDice(string DamageTypeId, int Count, int Faces,
    int StaticModifier = 0);
public sealed record NativeContextualAttackProfile(string EncounterId, string AttackEventId,
    string ActorId, string TargetId, string SourceId, string ProfileOccurrenceId,
    NativeContextualAttackKind Kind, string AbilityId, decimal DistanceFeet,
    IReadOnlyList<NativeContextualDamageDice> DamageDice, decimal? ReachFeet = null,
    decimal? NormalRangeFeet = null, decimal? MaximumRangeFeet = null,
    IReadOnlyList<string>? FunctionalAnatomyOccurrenceIds = null,
    string? ObjectOccurrenceId = null, string? DmAuthorizationId = null);

public interface INativeContextualAttackAuthority : INativeCombatAttackAuthority
{
    // Verify the exact authored/ordinary/DM profile, governing ability,
    // actual functional anatomy or object occurrence, reach/range, current
    // or historical geometry, source authorization, existing attack slot
    // and actual paid/committed occurrence. A profile is never an entitlement.
    bool AuthorizesProfile(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest attack,
        NativeContextualAttackProfile profile);
}

public static class NativeContextualAttackProfiles
{
    private static bool Id(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 160;

    internal static bool ValidDamageDice(IReadOnlyList<NativeContextualDamageDice>? dice) =>
        dice is { Count: <= 100 } && !dice.Any(d => d is null || !Id(d.DamageTypeId) ||
            d.Count is < 0 or > 100_000 ||
            (d.Count == 0 ? d.Faces != 0 : d.Faces is < 2 or > 100_000));

    internal static bool ValidDeliveryRanges(string delivery, decimal? reach, decimal? normal, decimal? maximum) =>
        delivery switch
        {
            "melee" => reach is >= 0 && normal is null && maximum is null,
            "ranged" => reach is null && normal is >= 0 && maximum is decimal max && max >= normal.Value,
            _ => false
        };

    // Returns an exact failure status; successful shape/eligibility still
    // requires the independent owner authority above.
    internal static string? Validate(NativeVerifiedCombatAttackRequest attack,
        NativeContextualAttackProfile profile)
    {
        if (profile.EncounterId != attack.EncounterId || profile.AttackEventId != attack.EventId ||
            profile.ActorId != attack.AttackerId || profile.TargetId != attack.DefenderId ||
            profile.SourceId != attack.SourceId || !Id(profile.ProfileOccurrenceId) ||
            !Id(profile.AbilityId) || !Enum.IsDefined(profile.Kind) || profile.DistanceFeet < 0 ||
            !ValidDamageDice(profile.DamageDice))
            return "invalid-input";
        bool improvised = profile.Kind == NativeContextualAttackKind.Improvised;
        var anatomy = profile.FunctionalAnatomyOccurrenceIds;
        if (improvised
            ? attack.Training.Kind != NativeCombatAttackSourceKind.Weapon ||
                !Id(profile.ObjectOccurrenceId) || !Id(profile.DmAuthorizationId)
            : profile.ObjectOccurrenceId is not null || profile.DmAuthorizationId is not null ||
                anatomy is null || anatomy.Count is < 1 or > 100 ||
                anatomy.Any(x => !Id(x)) || anatomy.Distinct(StringComparer.Ordinal).Count() != anatomy.Count)
            return "invalid-input";
        if (profile.Kind == NativeContextualAttackKind.Natural &&
            attack.Training.Kind != NativeCombatAttackSourceKind.Natural ||
            profile.Kind == NativeContextualAttackKind.AnatomicalContact &&
            (attack.Training.Kind is not (NativeCombatAttackSourceKind.Natural or NativeCombatAttackSourceKind.Unarmed) ||
                profile.DamageDice.Count != 0) ||
            profile.Kind == NativeContextualAttackKind.OrdinaryUnarmed &&
            (attack.Training.Kind != NativeCombatAttackSourceKind.Unarmed || attack.AttackKind != "melee" ||
                profile.AbilityId != "strength" || profile.DamageDice.Count != 1 ||
                profile.DamageDice[0] != new NativeContextualDamageDice("bludgeoning", 1, 4,
                    attack.Training.AbilityModifier)))
            return "invalid-input";
        if (!ValidDeliveryRanges(attack.AttackKind, profile.ReachFeet, profile.NormalRangeFeet, profile.MaximumRangeFeet))
            return "invalid-input";
        if (attack.AttackKind == "melee")
        {
            if (profile.DistanceFeet > profile.ReachFeet!.Value) return "ineligible";
        }
        else
        {
            if (profile.DistanceFeet > profile.MaximumRangeFeet!.Value) return "ineligible";
            if (attack.PositionFacts?.RangedPenalties is not { } penalties ||
                penalties.LongRange != (profile.DistanceFeet > profile.NormalRangeFeet!.Value))
                return "invalid-input";
        }
        return null;
    }

    /// <summary>Exact ordinary rolls for the profile's own damage, in
    /// profile order. Other independently entitled originating riders remain
    /// separate contributions of the same event. The damage owner verifies
    /// complete source coverage and actual dice before receiving.</summary>
    internal static bool MatchesOrdinaryDamage(NativeContextualAttackProfile profile,
        IReadOnlyList<IReadOnlyList<int>>? rolls, IReadOnlyList<NativeCombatDamageGroup> groups)
    {
        if (profile.DamageDice.Count == 0 || rolls is null || rolls.Count != profile.DamageDice.Count ||
            groups.Any(g => g is null || g.Contributions is null) ||
            groups.Select(g => g.DamageTypeId).Distinct(StringComparer.Ordinal).Count() != groups.Count)
            return false;
        var remaining = groups.ToDictionary(g => g.DamageTypeId,
            g => g.Contributions.ToList(), StringComparer.Ordinal);
        for (int i = 0; i < profile.DamageDice.Count; i++)
        {
            var d = profile.DamageDice[i];
            var faces = rolls[i];
            if (faces is null || faces.Count != d.Count || faces.Any(x => x < 1 || x > d.Faces) ||
                !remaining.TryGetValue(d.DamageTypeId, out var amounts))
                return false;
            long subtotal = faces.Sum(x => (long)x) + d.StaticModifier;
            if (subtotal is < int.MinValue or > int.MaxValue || !amounts.Remove((int)subtotal))
                return false;
        }
        return true;
    }

    internal static bool MatchesCriticalDamage(NativeContextualAttackProfile profile,
        NativeTypedCriticalDamage composition)
    {
        if (profile.DamageDice.Count == 0 || composition.Groups is null ||
            composition.Groups.Any(g => g is null || g.EligibleDice is null) ||
            composition.Groups.Select(g => g.DamageTypeId).Distinct(StringComparer.Ordinal).Count() != composition.Groups.Count)
            return false;
        var remaining = composition.Groups.ToDictionary(g => g.DamageTypeId,
            g => g.EligibleDice.ToList(), StringComparer.Ordinal);
        foreach (var d in profile.DamageDice)
        {
            if (!remaining.TryGetValue(d.DamageTypeId, out var dice))
                return false;
            if (d.Count == 0) continue;
            int index = dice.FindIndex(x => x is not null && x.Count == d.Count && x.Faces == d.Faces);
            if (index < 0) return false;
            dice.RemoveAt(index);
        }
        return true;
    }
}
