namespace RulesCore.Mechanics;

/// <summary>Explicit living-creature ordinary HP regeneration on the
/// original logical turn boundary. Minimum current HP is authored and
/// positive in this bounded receiver; zero-HP and revival have different
/// dependent procedures. Suppression types are checked by the existing
/// effect/damage owner against actual history, not by a second damage log.</summary>
public sealed record NativeCreatureRegenerationProfile(string Id, string Boundary,
    int Amount, int MinimumCurrentHitPoints, IReadOnlyList<string>? SuppressingDamageTypes = null);

internal static class NativeCreatureRegeneration
{
    internal static bool Valid(IReadOnlyList<NativeCreatureRegenerationProfile>? profiles) =>
        profiles is { Count: <= 100 } && profiles.All(p => p is not null &&
            NativeCreatureAdvancement.Id(p.Id) && p.Boundary is "start" or "end" &&
            p.Amount is >= 1 and <= 1000000 && p.MinimumCurrentHitPoints is >= 1 and <= 1000000 &&
            (p.SuppressingDamageTypes is null || p.SuppressingDamageTypes.Count is > 0 and <= 100 &&
                p.SuppressingDamageTypes.All(NativeCreatureAdvancement.Id) &&
                p.SuppressingDamageTypes.Distinct(StringComparer.Ordinal).Count() == p.SuppressingDamageTypes.Count)) &&
        profiles.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() == profiles.Count;

    internal static NativeEffectiveCreatureProjection? Compose(NativeCreatureInnateProfile innate,
        NativeEffectiveCreatureProjection effective, IReadOnlyList<NativeCreatureCapabilityKind> complete,
        IReadOnlyList<NativeCreatureCapabilityContribution> contributions)
    {
        var rules = contributions.Where(c => c.Rule.Kind == NativeCreatureCapabilityKind.Regeneration)
            .GroupBy(c => c.Rule.TargetId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        if (innate.Regeneration is null && rules.Count == 0) return effective;
        if (innate.Regeneration is not null && !Valid(innate.Regeneration)) return null;
        var authored = (innate.Regeneration ?? []).ToDictionary(p => p.Id, StringComparer.Ordinal);
        var active = new List<NativeCreatureRegenerationProfile>();
        var states = (effective.CapabilityStates ?? []).ToList();
        foreach (var id in authored.Keys.Concat(rules.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var group = rules.GetValueOrDefault(id) ?? [];
            if (group.Select(c => c.Rule.Available).Distinct().Count() > 1) return null;
            var amounts = group.Select(c => c.Rule.RegenerationAmount).OfType<int>().Distinct().ToArray();
            var profile = authored.GetValueOrDefault(id);
            if (amounts.Length > 1 || profile is null && amounts.Length != 0) return null;
            bool open = group.Length == 0 || group[0].Rule.Available == true;
            var possession = profile is not null ? NativeCreatureCapabilityPossession.Possessed :
                complete.Contains(NativeCreatureCapabilityKind.Regeneration) ?
                    NativeCreatureCapabilityPossession.Absent : NativeCreatureCapabilityPossession.Unresolved;
            var availability = !open || possession == NativeCreatureCapabilityPossession.Absent
                ? NativeCreatureCapabilityAvailability.Unavailable :
                profile is not null ? NativeCreatureCapabilityAvailability.Available : NativeCreatureCapabilityAvailability.Unresolved;
            if (availability == NativeCreatureCapabilityAvailability.Available && profile is not null)
                active.Add(amounts.Length == 0 ? profile : profile with { Amount = amounts[0] });
            states.Add(new(NativeCreatureCapabilityKind.Regeneration, id, possession, availability,
                Array.AsReadOnly(group.SelectMany(c => c.SourceOccurrenceIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()),
                availability == NativeCreatureCapabilityAvailability.Available ? null : "Regeneration capability withheld or unresolved."));
        }
        return effective with { Regeneration = active.AsReadOnly(), CapabilityStates = states.AsReadOnly() };
    }
}
