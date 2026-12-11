namespace RulesCore.Mechanics;

/// <summary>Originating damage dice on a particular native natural attack.
/// All dice participate in the attack's ordinary and critical damage rules.
/// This is not a separate save, once-only supplemental roll, condition,
/// activity, magic effect, resource or on-hit authorization.</summary>
public sealed record NativeCreatureAttackDamageRider(string Id, string AttackProfileId,
    IReadOnlyList<NativeContextualDamageDice> DamageDice);

internal static class NativeCreatureAttackDamageRiders
{
    internal static bool ValidDice(IReadOnlyList<NativeContextualDamageDice>? dice) =>
        dice is { Count: > 0 and <= 100 } && NativeContextualAttackProfiles.ValidDamageDice(dice) &&
        dice.All(d => d.Count > 0 && d.StaticModifier == 0);

    internal static bool Valid(IReadOnlyList<NativeCreatureAttackDamageRider>? riders,
        IReadOnlyList<NativeCreatureNaturalAttack>? attacks) =>
        riders is { Count: <= 100 } && riders.All(r => r is not null &&
            NativeCreatureAdvancement.Id(r.Id) && NativeCreatureAdvancement.Id(r.AttackProfileId) &&
            ValidDice(r.DamageDice) && attacks?.Count(a => a is not null && a.Id == r.AttackProfileId) == 1 &&
            attacks!.Single(a => a is not null && a.Id == r.AttackProfileId).DamageProfile is not null) &&
        riders.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == riders.Count;

    internal static NativeEffectiveCreatureProjection? Compose(NativeCreatureInnateProfile innate,
        NativeEffectiveCreatureProjection effective, IReadOnlyList<NativeCreatureCapabilityKind> complete,
        IReadOnlyList<NativeCreatureCapabilityContribution> contributions)
    {
        var rules = contributions.Where(c => c.Rule.Kind == NativeCreatureCapabilityKind.AttackDamageRider)
            .GroupBy(c => c.Rule.TargetId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        if (innate.AttackDamageRiders is null && rules.Count == 0) return effective;
        if (innate.AttackDamageRiders is not null && !Valid(innate.AttackDamageRiders, innate.NaturalAttacks))
            return null;
        var authored = (innate.AttackDamageRiders ?? []).ToDictionary(r => r.Id, StringComparer.Ordinal);
        var profiles = (effective.NaturalAttackProfiles ?? []).ToArray();
        var states = (effective.CapabilityStates ?? []).ToList();
        var active = new List<NativeCreatureAttackDamageRider>();
        foreach (var id in authored.Keys.Concat(rules.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var group = rules.GetValueOrDefault(id) ?? [];
            if (group.Select(c => c.Rule.Available).Distinct().Count() > 1) return null;
            var replacements = group.Select(c => c.Rule.RiderDamageDice)
                .OfType<IReadOnlyList<NativeContextualDamageDice>>().ToArray();
            if (replacements.Length > 0 && replacements.Skip(1).Any(d => !d.SequenceEqual(replacements[0])))
                return null;
            bool open = group.Length == 0 || group[0].Rule.Available == true;
            var provenance = group.SelectMany(c => c.SourceOccurrenceIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var rider = authored.GetValueOrDefault(id);
            if (rider is null && replacements.Length != 0) return null;
            var possession = rider is not null ? NativeCreatureCapabilityPossession.Possessed :
                complete.Contains(NativeCreatureCapabilityKind.AttackDamageRider) ? NativeCreatureCapabilityPossession.Absent :
                NativeCreatureCapabilityPossession.Unresolved;
            var parent = rider is null ? -1 : Array.FindIndex(profiles, p => p.ProfileId == rider.AttackProfileId);
            var parentState = rider is null ? null : effective.CapabilityStates?.SingleOrDefault(s =>
                s.Kind == NativeCreatureCapabilityKind.NaturalAttack && s.TargetId == rider.AttackProfileId);
            var availability = !open || possession == NativeCreatureCapabilityPossession.Absent ||
                parentState?.Availability == NativeCreatureCapabilityAvailability.Unavailable
                ? NativeCreatureCapabilityAvailability.Unavailable :
                parent >= 0 && rider is not null ? NativeCreatureCapabilityAvailability.Available :
                NativeCreatureCapabilityAvailability.Unresolved;
            if (availability == NativeCreatureCapabilityAvailability.Available && rider is not null)
            {
                var dice = replacements.FirstOrDefault() ?? rider.DamageDice;
                if (!ValidDice(dice)) return null;
                var composed = profiles[parent].DamageDice.Concat(dice).ToArray();
                if (!NativeContextualAttackProfiles.ValidDamageDice(composed)) return null;
                profiles[parent] = profiles[parent] with { DamageDice = Array.AsReadOnly(composed) };
                active.Add(rider with { DamageDice = Array.AsReadOnly(dice.ToArray()) });
            }
            states.Add(new(NativeCreatureCapabilityKind.AttackDamageRider, id, possession, availability,
                Array.AsReadOnly(provenance), availability == NativeCreatureCapabilityAvailability.Available ? null :
                    "Originating rider or its parent attack is withheld or unresolved."));
        }
        return effective with
        {
            NaturalAttackProfiles = profiles.Length == 0 ? null : Array.AsReadOnly(profiles),
            CapabilityStates = states.Count == 0 ? null : states.AsReadOnly(),
            AttackDamageRiders = active.AsReadOnly()
        };
    }
}
