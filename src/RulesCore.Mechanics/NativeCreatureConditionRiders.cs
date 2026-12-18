using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Bounded single-target condition on failed save from an actual hit.
/// Duration is an authored owner scheduling obligation, not a new timer.</summary>
public sealed record NativeCreatureAttackConditionRider(string Id, string AttackProfileId,
    string Trigger, string SaveId, int SaveDc, string ConditionId, int DurationRounds,
    int? MaximumTargetSizeDifference = null)
{
    internal bool? EligibleTargetSize(string attackerSizeId, string targetSizeId) =>
        MaximumTargetSizeDifference is not int maximum ? true :
        NativeCombatSize.Difference(targetSizeId, attackerSizeId) is int difference ? difference <= maximum : null;
}

internal static class NativeCreatureConditionRiders
{
    internal static bool Valid(NativeCatalogSnapshot catalog, IReadOnlyList<NativeCreatureAttackConditionRider>? riders,
        IReadOnlyList<NativeCreatureNaturalAttack>? attacks) =>
        riders is { Count: <= 100 } && riders.All(r => r is not null &&
            NativeCreatureAdvancement.Id(r.Id) && NativeCreatureAdvancement.Id(r.AttackProfileId) &&
            r.Trigger is "successful-hit" or "damaging-hit" &&
            r.SaveId is "fortitude" or "reflex" or "will" or "strength" or "dexterity" or "constitution" or
                "intelligence" or "wisdom" or "charisma" &&
            r.SaveDc is >= 1 and <= 1000 && r.DurationRounds is >= 1 and <= 100 &&
            r.MaximumTargetSizeDifference is null or (>= -8 and <= 8) &&
            NativeCreatureAdvancement.Id(r.ConditionId) && r.ConditionId is not ("condition.grappled" or "condition.pinned" or "condition.dead") &&
            catalog.TryGetById(r.ConditionId, out var entry) && entry?.Category == "condition" &&
            attacks?.Count(a => a is not null && a.Id == r.AttackProfileId && a.DamageProfile is not null) == 1) &&
        riders.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == riders.Count;

    internal static NativeEffectiveCreatureProjection? Compose(NativeCatalogSnapshot catalog,
        NativeCreatureInnateProfile innate, NativeEffectiveCreatureProjection effective,
        IReadOnlyList<NativeCreatureCapabilityKind> complete, IReadOnlyList<NativeCreatureCapabilityContribution> contributions)
    {
        var rules = contributions.Where(c => c.Rule.Kind == NativeCreatureCapabilityKind.AttackConditionRider)
            .GroupBy(c => c.Rule.TargetId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        if (innate.AttackConditionRiders is null && rules.Count == 0) return effective;
        if (innate.AttackConditionRiders is not null && !Valid(catalog, innate.AttackConditionRiders, innate.NaturalAttacks))
            return null;
        var authored = (innate.AttackConditionRiders ?? []).ToDictionary(r => r.Id, StringComparer.Ordinal);
        var active = new List<NativeCreatureAttackConditionRider>();
        var states = (effective.CapabilityStates ?? []).ToList();
        foreach (var id in authored.Keys.Concat(rules.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var group = rules.GetValueOrDefault(id) ?? [];
            if (group.Select(c => c.Rule.Available).Distinct().Count() > 1) return null;
            var dc = group.Select(c => c.Rule.RiderSaveDc).OfType<int>().Distinct().ToArray();
            var rider = authored.GetValueOrDefault(id);
            if (dc.Length > 1 || rider is null && dc.Length != 0) return null;
            bool open = group.Length == 0 || group[0].Rule.Available == true;
            var possession = rider is not null ? NativeCreatureCapabilityPossession.Possessed :
                complete.Contains(NativeCreatureCapabilityKind.AttackConditionRider) ?
                    NativeCreatureCapabilityPossession.Absent : NativeCreatureCapabilityPossession.Unresolved;
            var parent = rider is null ? null : effective.NaturalAttackProfiles?.SingleOrDefault(p => p.ProfileId == rider.AttackProfileId);
            var parentState = rider is null ? null : effective.CapabilityStates?.SingleOrDefault(s =>
                s.Kind == NativeCreatureCapabilityKind.NaturalAttack && s.TargetId == rider.AttackProfileId);
            var availability = !open || possession == NativeCreatureCapabilityPossession.Absent ||
                parentState?.Availability == NativeCreatureCapabilityAvailability.Unavailable
                ? NativeCreatureCapabilityAvailability.Unavailable :
                parent is not null && rider is not null ? NativeCreatureCapabilityAvailability.Available :
                NativeCreatureCapabilityAvailability.Unresolved;
            if (availability == NativeCreatureCapabilityAvailability.Available && rider is not null)
                active.Add(dc.Length == 0 ? rider : rider with { SaveDc = dc[0] });
            states.Add(new(NativeCreatureCapabilityKind.AttackConditionRider, id, possession, availability,
                Array.AsReadOnly(group.SelectMany(c => c.SourceOccurrenceIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()),
                availability == NativeCreatureCapabilityAvailability.Available ? null : "Condition rider or parent attack withheld or unresolved."));
        }
        return effective with { AttackConditionRiders = active.AsReadOnly(), CapabilityStates = states.AsReadOnly() };
    }
}
