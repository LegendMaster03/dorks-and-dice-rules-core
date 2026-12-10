using System.Collections.Frozen;

namespace RulesCore.Mechanics;

// These targets reuse existing typed profile identities. Other capabilities
// require a native owner adapter before a progression rule can govern them.
public enum NativeCreatureCapabilityKind { NaturalAttack, Movement, Sense }
public enum NativeCreatureCapabilityPossession { Possessed, Absent, Unresolved }
public enum NativeCreatureCapabilityAvailability { Available, Unavailable, Unresolved }

public sealed record NativeCreatureCapabilityState(NativeCreatureCapabilityKind Kind, string TargetId,
    NativeCreatureCapabilityPossession Possession, NativeCreatureCapabilityAvailability Availability,
    IReadOnlyList<string> SourceOccurrenceIds, string? Reason = null);

/// <summary>A rule gates a typed possessed capability; it does not grant it,
/// authorize an activity, pay its costs, or bypass native dependencies.</summary>
internal sealed record NativeCreatureCapabilityRule(NativeCreatureCapabilityKind? Kind,
    string TargetId, bool? Available, int? MovementSpeed = null, int? SenseRange = null,
    NativeCreatureNaturalDamageProfile? DamageProfile = null);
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
                r.SenseRange is >= 0 and <= 1000000) &&
            (r.DamageProfile is null || kind == NativeCreatureCapabilityKind.NaturalAttack &&
                r.DamageProfile.DamageDice is { Count: > 0 } &&
                NativeContextualAttackProfiles.ValidDamageDice(r.DamageProfile.DamageDice) &&
                (r.DamageProfile.GoverningAbilityDamageGroupIndex is not int index ||
                    index >= 0 && index < r.DamageProfile.DamageDice.Count))) &&
        rules.Select(r => (r.Kind, r.TargetId)).Distinct().Count() == rules.Count;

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
                if (senses?.ContainsKey(target) != true) return null;
                senses[target] = ranges[0];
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
        return innate with { Senses = senses, NaturalAttacks = attacks };
    }

    /// <summary>Withhold gated outputs from the ordinary projection, not merely
    /// a parallel companion permission list. A true gate is only a prerequisite:
    /// ordinary profile, anatomy, conditions and native execution still govern.
    /// No resource entitlement or balance is changed by availability alone.</summary>
    internal static NativeEffectiveCreatureProjection? Apply(NativeCreatureInnateProfile innate,
        NativeEffectiveCreatureProjection effective, IReadOnlyList<NativeCreatureCapabilityContribution> contributions)
    {
        var groups = contributions.GroupBy(c => (c.Rule.Kind, c.Rule.TargetId)).ToArray();
        if (groups.Any(g => g.Select(c => c.Rule.Available).Distinct().Count() != 1)) return null;
        var values = new Dictionary<string, NativeNumeric>(effective.Values, StringComparer.Ordinal);
        var senses = effective.Senses is null ? null :
            new Dictionary<string, int>(effective.Senses, StringComparer.Ordinal);
        var accuracy = effective.NaturalAttackAccuracy.ToList();
        var profiles = (effective.NaturalAttackProfiles ?? []).ToList();
        var issues = effective.Issues.ToList();
        var states = new List<NativeCreatureCapabilityState>();
        foreach (var group in groups.OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.TargetId, StringComparer.Ordinal))
        {
            if (group.Key.Kind is not { } kind) return null;
            var target = group.Key.TargetId;
            bool gate = group.First().Rule.Available == true;
            bool? possessed;
            bool? executable;
            switch (kind)
            {
                case NativeCreatureCapabilityKind.NaturalAttack:
                    // Source prose and anatomy alone never establish a native attack.
                    possessed = innate.NaturalAttacks is { } authored && authored.All(a => a is not null)
                        ? authored.Any(a => a.Id == target) : null;
                    executable = accuracy.Any(a => a.ProfileId == target) &&
                        profiles.Any(a => a.ProfileId == target) ? true : null;
                    break;
                case NativeCreatureCapabilityKind.Movement:
                    // A typed added mode may establish possession as well as an
                    // innate mode. An unresolved speed does not establish it.
                    var baseSpeed = values.GetValueOrDefault("movement." + target + ".base");
                    possessed = baseSpeed is { Status: "resolved", Value: int } ? true :
                        innate.MovementSpeeds?.ContainsKey(target) == true ? true :
                        innate.MovementSpeeds is null || baseSpeed is not null ? null : false;
                    var speed = values.GetValueOrDefault("movement." + target);
                    executable = speed is { Status: "resolved", Value: int n } ? n > 0 : null;
                    break;
                case NativeCreatureCapabilityKind.Sense:
                    possessed = innate.Senses?.ContainsKey(target);
                    executable = senses?.ContainsKey(target) == true ? true : null;
                    break;
                default: return null;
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
                            if (values.ContainsKey(key + ".base") || possessed == true)
                                values[key + ".base"] = new("resolved", 0);
                            if (values.ContainsKey(key) || possessed == true)
                                values[key] = new("resolved", 0);
                        }
                        break;
                    case NativeCreatureCapabilityKind.Sense:
                        senses?.Remove(target);
                        break;
                }
                issues.Add(new("creature-capability-withheld", target, reason!));
            }
            states.Add(new(kind, target, possession, availability,
                Array.AsReadOnly(group.SelectMany(c => c.SourceOccurrenceIds)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()), reason));
        }
        return effective with
        {
            Values = values.ToFrozenDictionary(StringComparer.Ordinal),
            Senses = senses?.ToFrozenDictionary(StringComparer.Ordinal),
            NaturalAttackAccuracy = accuracy.AsReadOnly(),
            NaturalAttackProfiles = profiles.Count == 0 ? null : profiles.AsReadOnly(),
            Issues = issues.AsReadOnly(),
            CapabilityStates = states.AsReadOnly()
        };
    }
}
