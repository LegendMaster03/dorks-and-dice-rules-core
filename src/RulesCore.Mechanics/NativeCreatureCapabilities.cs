using System.Collections.Frozen;
using System.Text.Json;

namespace RulesCore.Mechanics;

// These targets reuse existing typed profile identities. Other capabilities
// require a native owner adapter before a progression rule can govern them.
public enum NativeCreatureCapabilityKind { NaturalAttack, Movement, Sense, DamageDefense, InnateSpell, AttackDamageRider, AttackConditionRider, Regeneration, ActivatedTrait }
public enum NativeCreatureCapabilityPossession { Possessed, Absent, Unresolved }
public enum NativeCreatureCapabilityAvailability { Available, Unavailable, Unresolved }

public sealed record NativeCreatureCapabilityState(NativeCreatureCapabilityKind Kind, string TargetId,
    NativeCreatureCapabilityPossession Possession, NativeCreatureCapabilityAvailability Availability,
    IReadOnlyList<string> SourceOccurrenceIds, string? Reason = null);

// A bounded category can be complete only if explicitly authored. Imported
// numeric source facts can establish a known presence but not general absence.
public sealed record NativeCreatureCapabilityFacts(
    IReadOnlyList<NativeCreatureCapabilityKind> CompleteCategories,
    IReadOnlyList<NativeCreatureCapabilityState> States);
public enum NativeCreatureCapabilityRequirement { Possessed, Absent, Available, Unavailable }
public sealed record NativeCreatureCapabilityPredicate(NativeCreatureCapabilityKind? Kind,
    string TargetId, NativeCreatureCapabilityRequirement? Requirement);

/// <summary>A rule gates a typed possessed capability; it does not grant it,
/// authorize an activity, pay its costs, or bypass native dependencies.</summary>
internal sealed record NativeCreatureCapabilityRule(NativeCreatureCapabilityKind? Kind,
    string TargetId, bool? Available, int? MovementSpeed = null, int? SenseRange = null,
    NativeCreatureNaturalDamageProfile? DamageProfile = null, int? DefenseAmount = null,
    IReadOnlyList<NativeContextualDamageDice>? RiderDamageDice = null, int? RiderSaveDc = null,
    int? RegenerationAmount = null);
internal sealed record NativeCreatureCapabilityContribution(NativeCreatureCapabilityRule Rule,
    IReadOnlyList<string> SourceOccurrenceIds);

internal static class NativeCreatureCapabilities
{
    private static readonly string[] Modes = ["walk", "fly", "swim", "climb", "burrow"];
    internal static bool ValidRules(IReadOnlyList<NativeCreatureCapabilityRule>? rules) =>
        rules is null || rules.Count is > 0 and <= 100 &&
        rules.All(r => r is not null && r.Kind is { } kind && Enum.IsDefined(kind) &&
            r.TargetId is { Length: > 0 and <= 160 } && r.TargetId == r.TargetId.Trim() &&
            !r.TargetId.Any(char.IsControl) && r.Available is not null &&
            (kind != NativeCreatureCapabilityKind.Movement || Modes.Contains(r.TargetId, StringComparer.Ordinal)) &&
            (r.MovementSpeed is null || kind == NativeCreatureCapabilityKind.Movement &&
                r.MovementSpeed is >= 0 and <= 1000000) &&
            (r.SenseRange is null || kind == NativeCreatureCapabilityKind.Sense &&
                r.TargetId != NativePassiveLightTrait.SenseId &&
                r.SenseRange is >= 0 and <= 1000000) &&
            (r.DefenseAmount is null || kind == NativeCreatureCapabilityKind.DamageDefense &&
                r.DefenseAmount is >= 1 and <= 1000000) &&
            (r.RegenerationAmount is null || kind == NativeCreatureCapabilityKind.Regeneration &&
                r.RegenerationAmount is >= 1 and <= 1000000) &&
            (r.RiderSaveDc is null || kind == NativeCreatureCapabilityKind.AttackConditionRider &&
                r.RiderSaveDc is >= 1 and <= 1000) &&
            (r.RiderDamageDice is null || kind == NativeCreatureCapabilityKind.AttackDamageRider &&
                NativeCreatureAttackDamageRiders.ValidDice(r.RiderDamageDice)) &&
            (r.DamageProfile is null || kind == NativeCreatureCapabilityKind.NaturalAttack &&
                r.DamageProfile.DamageDice is { Count: > 0 } &&
                NativeContextualAttackProfiles.ValidDamageDice(r.DamageProfile.DamageDice) &&
                (r.DamageProfile.GoverningAbilityDamageGroupIndex is not int index ||
                    index >= 0 && index < r.DamageProfile.DamageDice.Count))) &&
        rules.Select(r => (r.Kind, r.TargetId)).Distinct().Count() == rules.Count;

    internal static bool ValidPredicates(IReadOnlyList<NativeCreatureCapabilityPredicate>? predicates) =>
        predicates is null || predicates.Count is > 0 and <= 100 &&
        predicates.All(p => p is not null && p.Kind is { } kind && Enum.IsDefined(kind) &&
            p.Requirement is { } requirement && Enum.IsDefined(requirement) &&
            p.TargetId is { Length: > 0 and <= 160 } && p.TargetId == p.TargetId.Trim() &&
            !p.TargetId.Any(char.IsControl) && (kind != NativeCreatureCapabilityKind.Movement ||
                Modes.Contains(p.TargetId, StringComparer.Ordinal))) &&
        predicates.Select(p => (p.Kind, p.TargetId, p.Requirement)).Distinct().Count() == predicates.Count;

    internal static IReadOnlyList<NativeCreatureCapabilityKind> CompleteCategories(JsonElement body,
        NativeCreatureInnateProfile innate)
    {
        // Match the statblock reader's explicit typed field precedence.
        // A parsed source subset or type defaults are not a complete
        // declaration that unlisted capabilities are absent.
        bool Explicit(string name, JsonValueKind kind)
        {
            if (body.TryGetProperty("nativeEffectiveProfile", out var profile) &&
                profile.ValueKind == JsonValueKind.Object && profile.TryGetProperty(name, out var overlay))
                return overlay.ValueKind == kind;
            return body.TryGetProperty(name, out var direct) && direct.ValueKind == kind;
        }
        var complete = new List<NativeCreatureCapabilityKind>();
        if (innate.MovementSpeeds is not null && Explicit("movementSpeeds", JsonValueKind.Object))
            complete.Add(NativeCreatureCapabilityKind.Movement);
        if (innate.Senses is not null && Explicit("senses", JsonValueKind.Object))
            complete.Add(NativeCreatureCapabilityKind.Sense);
        if (innate.NaturalAttacks is { } attacks && Explicit("naturalAttacks", JsonValueKind.Array) &&
            attacks.All(a => a is not null && !string.IsNullOrWhiteSpace(a.Id)) &&
            attacks.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() == attacks.Count)
            complete.Add(NativeCreatureCapabilityKind.NaturalAttack);
        if (NativeCreatureDamageDefenses.Valid(innate.DamageDefenses) &&
            Explicit("damageDefenses", JsonValueKind.Array))
            complete.Add(NativeCreatureCapabilityKind.DamageDefense);
        if (NativeCreatureInnateSpells.Valid(innate.InnateSpells) &&
            Explicit("innateSpells", JsonValueKind.Array))
            complete.Add(NativeCreatureCapabilityKind.InnateSpell);
        if (NativeCreatureAttackDamageRiders.Valid(innate.AttackDamageRiders, innate.NaturalAttacks) &&
            Explicit("attackDamageRiders", JsonValueKind.Array))
            complete.Add(NativeCreatureCapabilityKind.AttackDamageRider);
        if (innate.AttackConditionRiders is not null && Explicit("attackConditionRiders", JsonValueKind.Array))
            complete.Add(NativeCreatureCapabilityKind.AttackConditionRider);
        if (NativeCreatureRegeneration.Valid(innate.Regeneration) && Explicit("regeneration", JsonValueKind.Array))
            complete.Add(NativeCreatureCapabilityKind.Regeneration);
        return complete.AsReadOnly();
    }

    private static NativeCreatureCapabilityState EvaluateTarget(NativeCreatureInnateProfile innate,
        NativeEffectiveCreatureProjection effective, IReadOnlyList<NativeCreatureCapabilityKind> complete,
        NativeCreatureCapabilityKind kind, string target, bool gate, IReadOnlyList<string> sources)
    {
        bool? possessed;
        bool? executable;
        switch (kind)
        {
            case NativeCreatureCapabilityKind.NaturalAttack:
                possessed = innate.NaturalAttacks?.Any(a => a is not null && a.Id == target) == true
                    ? true : complete.Contains(kind) ? false : null;
                executable = effective.NaturalAttackAccuracy.Any(a => a.ProfileId == target) &&
                    effective.NaturalAttackProfiles?.Any(a => a.ProfileId == target) == true ? true : null;
                break;
            case NativeCreatureCapabilityKind.Movement:
                var baseSpeed = effective.Values.GetValueOrDefault("movement." + target + ".base");
                possessed = baseSpeed is { Status: "resolved", Value: int } ||
                    innate.MovementSpeeds?.ContainsKey(target) == true ? true :
                    baseSpeed is null && complete.Contains(kind) ? false : null;
                var speed = effective.Values.GetValueOrDefault("movement." + target);
                executable = speed is { Status: "resolved", Value: int n } ? n > 0 : null;
                break;
            case NativeCreatureCapabilityKind.Sense:
                // Light perception has no numeric range. A complete ranged
                // sense map does not establish absence of this distinct trait.
                if (target == NativePassiveLightTrait.SenseId)
                {
                    possessed = effective.PassiveLightTraits is { Count: > 0 } ? true : null;
                    executable = possessed;
                    break;
                }
                possessed = innate.Senses?.ContainsKey(target) == true ? true :
                    complete.Contains(kind) ? false : null;
                executable = effective.Senses?.TryGetValue(target, out int range) == true ? range > 0 : null;
                break;
            case NativeCreatureCapabilityKind.DamageDefense:
                possessed = innate.DamageDefenses?.Any(d => d.Id == target) == true ? true :
                    complete.Contains(kind) ? false : null;
                executable = effective.DamageDefenses?.Any(d => d.Id == target) == true ? true : null;
                break;
            case NativeCreatureCapabilityKind.InnateSpell:
                possessed = innate.InnateSpells?.Any(s => s.Id == target) == true ? true :
                    complete.Contains(kind) ? false : null;
                executable = effective.RecipientSpellAccess?.Any(s =>
                    s.InnateCapabilityId == target && s.Access.Status == "eligible") == true ? true : null;
                break;
            default:
                possessed = executable = null; break;
        }
        var possession = possessed switch
        {
            true => NativeCreatureCapabilityPossession.Possessed,
            false => NativeCreatureCapabilityPossession.Absent,
            _ => NativeCreatureCapabilityPossession.Unresolved
        };
        var availability = possessed == false || !gate
            ? NativeCreatureCapabilityAvailability.Unavailable
            : possessed is null || executable is null
                ? NativeCreatureCapabilityAvailability.Unresolved
                : executable == true ? NativeCreatureCapabilityAvailability.Available
                : NativeCreatureCapabilityAvailability.Unavailable;
        string? reason = availability == NativeCreatureCapabilityAvailability.Available ? null :
            !gate ? "Progression gate is closed." :
            possessed == false ? "Capability is not possessed; opening a gate is not a grant." :
            "Native capability dependencies are unavailable or unresolved.";
        return new(kind, target, possession, availability, sources, reason);
    }

    internal static NativeCreatureCapabilityFacts Facts(NativeCreatureInnateProfile innate,
        NativeEffectiveCreatureProjection effective, IReadOnlyList<NativeCreatureCapabilityKind> complete)
    {
        var states = (effective.CapabilityStates ?? []).ToDictionary(s => (s.Kind, s.TargetId));
        void Add(NativeCreatureCapabilityKind kind, IEnumerable<string> ids)
        {
            foreach (var id in ids.Distinct(StringComparer.Ordinal))
                if (!states.ContainsKey((kind, id)))
                    states.Add((kind, id), EvaluateTarget(innate, effective, complete, kind, id, true, []));
        }
        Add(NativeCreatureCapabilityKind.NaturalAttack, (innate.NaturalAttacks ?? [])
            .Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Id)).Select(a => a.Id));
        Add(NativeCreatureCapabilityKind.Movement, Modes.Where(mode =>
            innate.MovementSpeeds?.ContainsKey(mode) == true ||
            effective.Values.ContainsKey("movement." + mode + ".base")));
        Add(NativeCreatureCapabilityKind.Sense, innate.Senses?.Keys ?? []);
        if (effective.PassiveLightTraits is { Count: > 0 })
            Add(NativeCreatureCapabilityKind.Sense, [NativePassiveLightTrait.SenseId]);
        Add(NativeCreatureCapabilityKind.DamageDefense, (innate.DamageDefenses ?? []).Select(d => d.Id));
        Add(NativeCreatureCapabilityKind.InnateSpell, (innate.InnateSpells ?? []).Select(s => s.Id));
        return new(complete, Array.AsReadOnly(states.Values.OrderBy(s => s.Kind)
            .ThenBy(s => s.TargetId, StringComparer.Ordinal).ToArray()));
    }

    internal static bool? Matches(NativeCreatureCapabilityFacts? facts, NativeCreatureCapabilityPredicate predicate)
    {
        if (facts is null || !ValidPredicates([predicate]) || predicate.Kind is not { } kind ||
            predicate.Requirement is not { } requirement) return null;
        var state = facts.States.SingleOrDefault(s => s.Kind == kind && s.TargetId == predicate.TargetId);
        if (state is null && kind == NativeCreatureCapabilityKind.Sense &&
            predicate.TargetId == NativePassiveLightTrait.SenseId) return null;
        if (state is null)
            return facts.CompleteCategories.Contains(kind) ?
                requirement is NativeCreatureCapabilityRequirement.Absent or NativeCreatureCapabilityRequirement.Unavailable : null;
        return requirement switch
        {
            NativeCreatureCapabilityRequirement.Possessed => state.Possession == NativeCreatureCapabilityPossession.Unresolved
                ? null : state.Possession == NativeCreatureCapabilityPossession.Possessed,
            NativeCreatureCapabilityRequirement.Absent => state.Possession == NativeCreatureCapabilityPossession.Unresolved
                ? null : state.Possession == NativeCreatureCapabilityPossession.Absent,
            NativeCreatureCapabilityRequirement.Available => state.Availability == NativeCreatureCapabilityAvailability.Unresolved
                ? null : state.Availability == NativeCreatureCapabilityAvailability.Available,
            NativeCreatureCapabilityRequirement.Unavailable => state.Availability == NativeCreatureCapabilityAvailability.Unresolved
                ? null : state.Availability == NativeCreatureCapabilityAvailability.Unavailable,
            _ => null
        };
    }

    private static bool SameDamage(NativeCreatureNaturalDamageProfile x, NativeCreatureNaturalDamageProfile y) =>
        x.ReachFeet == y.ReachFeet && x.NormalRangeFeet == y.NormalRangeFeet &&
        x.MaximumRangeFeet == y.MaximumRangeFeet &&
        x.GoverningAbilityDamageGroupIndex == y.GoverningAbilityDamageGroupIndex &&
        x.DamageDice.SequenceEqual(y.DamageDice);

    // Apply typed effectiveness inputs before the ordinary arithmetic. A
    // replacement must address an existing authored capability; it cannot
    // invent a new sense, anatomical attack or movement mode.
    internal static NativeCreatureInnateProfile? Prepare(NativeCreatureInnateProfile innate,
        IReadOnlyList<NativeCreatureCapabilityContribution> contributions,
        out IReadOnlyDictionary<string, int>? speedReplacements)
    {
        speedReplacements = null;
        var speeds = new Dictionary<string, int>(StringComparer.Ordinal);
        var senses = innate.Senses is null ? null : new Dictionary<string, int>(innate.Senses, StringComparer.Ordinal);
        var attacks = innate.NaturalAttacks?.ToArray();
        if (innate.DamageDefenses is not null && !NativeCreatureDamageDefenses.Valid(innate.DamageDefenses))
            return null;
        var defenses = innate.DamageDefenses?.ToArray();
        foreach (var group in contributions.GroupBy(c => (c.Rule.Kind, c.Rule.TargetId)))
        {
            if (group.Select(c => c.Rule.Available).Distinct().Count() != 1) return null;
            var target = group.Key.TargetId;
            var rules = group.Select(c => c.Rule).ToArray();
            var replacements = rules.Select(r => r.MovementSpeed).OfType<int>().Distinct().ToArray();
            if (replacements.Length > 1) return null;
            if (replacements.Length == 1)
            {
                if (innate.MovementSpeeds?.ContainsKey(target) != true) return null;
                speeds.Add(target, replacements[0]);
            }
            var ranges = rules.Select(r => r.SenseRange).OfType<int>().Distinct().ToArray();
            if (ranges.Length > 1) return null;
            if (ranges.Length == 1)
            {
                if (target == NativePassiveLightTrait.SenseId ||
                    senses?.ContainsKey(target) != true) return null;
                senses[target] = ranges[0];
            }
            var amounts = rules.Select(r => r.DefenseAmount).OfType<int>().Distinct().ToArray();
            if (amounts.Length > 1) return null;
            if (amounts.Length == 1)
            {
                if (defenses is null) return null;
                var index = Array.FindIndex(defenses, d => d.Id == target);
                if (index < 0 || defenses[index].Kind == "immunity") return null;
                defenses[index] = defenses[index] with { Amount = amounts[0] };
                if (!NativeCreatureDamageDefenses.Valid(defenses)) return null;
            }
            var damage = rules.Select(r => r.DamageProfile).OfType<NativeCreatureNaturalDamageProfile>().ToArray();
            if (damage.Length > 0)
            {
                if (damage.Skip(1).Any(p => !SameDamage(damage[0], p)) || attacks is null) return null;
                var matches = Enumerable.Range(0, attacks.Length)
                    .Where(i => attacks[i] is { } attack && attack.Id == target).ToArray();
                if (matches.Length != 1) return null;
                var i = matches[0];
                var profile = damage[0];
                if (!NativeContextualAttackProfiles.ValidDeliveryRanges(attacks[i].Delivery,
                        profile.ReachFeet, profile.NormalRangeFeet, profile.MaximumRangeFeet)) return null;
                attacks[i] = attacks[i] with { DamageProfile = profile };
            }
        }
        speedReplacements = speeds.Count == 0 ? null : speeds.ToFrozenDictionary(StringComparer.Ordinal);
        return innate with { Senses = senses, NaturalAttacks = attacks, DamageDefenses = defenses };
    }

    /// <summary>Withhold gated outputs from the ordinary projection, not merely
    /// a parallel companion permission list. A true gate is only a prerequisite:
    /// ordinary profile, anatomy, conditions and native execution still govern.
    /// No resource entitlement or balance is changed by availability alone.</summary>
    internal static NativeEffectiveCreatureProjection? Apply(NativeCreatureInnateProfile innate,
        NativeEffectiveCreatureProjection effective, IReadOnlyList<NativeCreatureCapabilityContribution> contributions,
        IReadOnlyList<NativeCreatureCapabilityKind> complete)
    {
        // Riders depend on the final parent attack profile. Compose them
        // after all ordinary attack gates, not in alphabetical gate order.
        var groups = contributions.Where(c => c.Rule.Kind is not (NativeCreatureCapabilityKind.AttackDamageRider or NativeCreatureCapabilityKind.AttackConditionRider or NativeCreatureCapabilityKind.Regeneration or NativeCreatureCapabilityKind.ActivatedTrait))
            .GroupBy(c => (c.Rule.Kind, c.Rule.TargetId)).ToArray();
        if (groups.Any(g => g.Select(c => c.Rule.Available).Distinct().Count() != 1)) return null;
        var values = new Dictionary<string, NativeNumeric>(effective.Values, StringComparer.Ordinal);
        var senses = effective.Senses is null ? null :
            new Dictionary<string, int>(effective.Senses, StringComparer.Ordinal);
        var accuracy = effective.NaturalAttackAccuracy.ToList();
        var profiles = (effective.NaturalAttackProfiles ?? []).ToList();
        var issues = effective.Issues.ToList();
        var defenses = effective.DamageDefenses?.ToList();
        var spells = effective.RecipientSpellAccess?.ToList();
        var states = new List<NativeCreatureCapabilityState>();
        foreach (var group in groups.OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.TargetId, StringComparer.Ordinal))
        {
            if (group.Key.Kind is not { } kind) return null;
            var target = group.Key.TargetId;
            bool gate = group.First().Rule.Available == true;
            var state = EvaluateTarget(innate, effective, complete, kind, target, gate,
                Array.AsReadOnly(group.SelectMany(c => c.SourceOccurrenceIds)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()));
            var possession = state.Possession;
            var availability = state.Availability;
            var reason = state.Reason;

            if (availability != NativeCreatureCapabilityAvailability.Available)
            {
                switch (kind)
                {
                    case NativeCreatureCapabilityKind.NaturalAttack:
                        accuracy.RemoveAll(a => a.ProfileId == target);
                        profiles.RemoveAll(a => a.ProfileId == target);
                        break;
                    case NativeCreatureCapabilityKind.Movement:
                        // Only a closed progression gate suppresses the base.
                        // An open gate preserves native condition/composition
                        // results, including unresolved or temporarily zero speed.
                        if (!gate)
                        {
                            var key = "movement." + target;
                            if (values.ContainsKey(key + ".base") || possession == NativeCreatureCapabilityPossession.Possessed)
                                values[key + ".base"] = new("resolved", 0);
                            if (values.ContainsKey(key) || possession == NativeCreatureCapabilityPossession.Possessed)
                                values[key] = new("resolved", 0);
                        }
                        break;
                    case NativeCreatureCapabilityKind.Sense:
                        senses?.Remove(target);
                        break;
                    case NativeCreatureCapabilityKind.DamageDefense:
                        defenses?.RemoveAll(d => d.Id == target);
                        break;
                    case NativeCreatureCapabilityKind.InnateSpell:
                        spells?.RemoveAll(s => s.InnateCapabilityId == target);
                        break;
                }
                issues.Add(new("creature-capability-withheld", target, reason!));
            }
            states.Add(state);
        }
        return effective with
        {
            Values = values.ToFrozenDictionary(StringComparer.Ordinal),
            Senses = senses?.ToFrozenDictionary(StringComparer.Ordinal),
            NaturalAttackAccuracy = accuracy.AsReadOnly(),
            NaturalAttackProfiles = profiles.Count == 0 ? null : profiles.AsReadOnly(),
            Issues = issues.AsReadOnly(),
            CapabilityStates = states.AsReadOnly(),
            DamageDefenses = defenses?.AsReadOnly(),
            RecipientSpellAccess = spells is { Count: > 0 } ? spells.AsReadOnly() : null
        };
    }
}
